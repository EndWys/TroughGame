# Spike tg-16: mppm-playtest

Branch: `spike/tg-16-mppm-playtest` from `origin/main` at `108bd9e`.
Follows spike tg-15 (`spike/tg-15-network-playtest`, answer: partial; in-process Multi-Peer is
blocked by the game's DI and scene initialization).

## Frame

- **Question:** Can the agent playtest start a host in the main Editor and a client in an MPPM
  virtual player, give the client input and check replicated state in both processes, without
  network simulation and with it?
- **Answer criterion:** the client joins the host's session; each process has 2 players in its
  `NetworkEntityRegistry`; a client attack shows the same phase order in both processes;
  with 150 ms delay the RTT rises; no game errors in either console.
- **Hypothesis:** host via `FusionBootstrap.StartHost()` in the main Editor, client via
  `StartClient()` in the clone with the same session name; client input through `script eval`
  in the clone; network conditions set in memory in each process, as in tg-15.
- **Budget:** 20% of the 5-hour limit; start usage 16% (5-hour) / 63% (weekly), 2026-12-09.
  Stop at 36% 5-hour.
- **Allowed on the spike branch only (developer permission):** package
  `com.unity.multiplayer.playmode` (`Packages/manifest.json`, `packages-lock.json`) and one MPPM
  scenario asset under `Assets/Settings/PlayMode/`.
- **Out of scope:** clean harness implementation, Fusion update, game code changes, dedicated server.
- **Frame accepted:** developer, 2026-12-09: «Да, начинай» (frame, budget, package and scenario asset).

## Findings

1. **Package installed.** `unity command package add --name com.unity.multiplayer.playmode@2.0.2`
   (the only registry version found): applied, `requiresRecompile: true`; committed on the spike
   branch (`Packages/manifest.json`, `packages-lock.json`).
2. **Scenario commands not registered.** After the install, a forced `script recompile` and
   `unity status --until-ready`, `unity command editor.playmode` still lists only
   `list_instances, pause, set_run_in_background, start, stop`; `list_scenarios` and
   `get_scenario_status` fail as unknown commands. Pipeline 1.0.1 docs
   (`Documentation~/commands/multiplayer-play-mode.md`) say the group needs Unity 6000.3+ and
   MPPM, gated by the asmdef version define `MPPM_AVAILABLE` (`#if UNITY_6000_3_OR_NEWER &&
   MPPM_AVAILABLE`). `Library/ScriptAssemblies/Unity.Pipeline.Editor.dll` was last built at 17:11,
   before the install, so the Pipeline editor assembly was not rebuilt with the define.
   Next step: an Editor restart by the developer (agents do not start or restart the Editor).
3. **Editor restart fixed it.** After the developer restarted the Editor, the group lists
   `create_scenario, add_player, set_active_scenario, start_scenario, get_scenario_status,
   stop_scenario, list_players, list_scenarios, remove_player`.
4. **Scenario and clone.** `create_scenario --name AgentNetTest` → `Assets/Settings/PlayMode/AgentNetTest.asset`,
   `set_active_scenario`, `add_player --type clone`. `start_scenario` → clone `Player 2`
   (vpId `mppmf004d65e`, `Library/VP/mppmf004d65e`) listed by `list_instances` and
   `playMode: playing`, `runInBackground: true` within ~2 min. MPPM also created the untracked
   `ProjectSettings/VirtualProjectsConfig.json` (`PlayerTags: []`, version).
5. **Host + client across processes, no conditions.** `script eval` on the main Editor:
   `FusionBootstrap.DefaultRoomName="agent-tg16"; StartHost()`; on the clone (`--instance mppmf004d65e`):
   same room, `StartClient()`. Both reach `AllConnected`; host `GameMode=Host`, client `Client`;
   `NetworkEntityRegistry` (resolved from the `SceneContext` container) has 2 players in **each**
   process; client RTT 0.030 s. The tg-15 DI blocker does not occur: each process has one scene
   initialized by the normal flow.
6. **Client input replicates.** A virtual gamepad (`InputSystem.AddDevice<Gamepad>("AgentPad")` +
   `QueueStateEvent` with left stick) in the clone moves the client player P2 from x=1.60 to x=4.21;
   the host shows the same position; host player P1 unchanged. Device lookup must iterate
   `InputSystem.devices` by name (`GetDevice<Gamepad>(name)` returned null for the second call).
7. **Session restart inside one Play session breaks the game.** `FusionBootstrap.Shutdown()` then
   `StartHost/StartClient` again in the same Play session: both reconnect, but both consoles fill
   with `InvalidOperationException: LocalInputProvider is not initialized` every frame and client
   input no longer moves the player. A fresh `stop_scenario` / `start_scenario` clears it.
   Each network test run therefore needs its own scenario start.
8. **Network conditions.** Fresh scenario start, then on each process before starting:
   `NetworkProjectConfig.Global.NetworkConditions` = enabled, delay 0.15 s, loss 5% (in memory).
   Client RTT 0.180–0.198 s (vs 0.030 s without); client movement P2 1.60 → 4.21 seen in both
   processes; 0 console errors in both.
9. **Attack not testable on `main`.** No attack code exists on `main` (combat is on the paused
   `combat-system` branch). Replacement check: replicated `CurrentState` of
   `ProjectCore.TechnicalPrototype.PlayerNetworkEntityComponent` under conditions:
   Idle → Locomotion (stick held) → Idle in **both** processes, same order; P1 stays Idle.
   A jump via gamepad South did not change state (jump binding or state not on this player; not
   investigated).
10. **Cleanup.** `stop_scenario` → `Idle`. Clone Editor stays running (MPPM keeps it active).

## Report

- **Answer:** yes, with one limit. MPPM 2.0.2 + Pipeline 1.0.1 let the agent start a host in the
  main Editor and a client in a clone, drive client input, read replicated state in both
  processes, and run with simulated latency/loss, without game code changes. Limit: each run
  needs a fresh scenario start (finding 7). The attack criterion was replaced by replicated
  movement state, because `main` has no attack (finding 9).
- **Evidence:** command outputs in this session (findings 4–9); no evidence files were saved.
- **Learned:** installing MPPM needs an Editor restart before the Pipeline scenario commands
  appear; clones are addressed with `--instance <vpId>`; in-memory `NetworkConditions` work per
  process; registry access via `SceneContext.Container.Resolve<NetworkEntityRegistry>()` works.
- **Risks:** clone start ~1–2 min per scenario start; extra RAM for a second Editor; the
  `LocalInputProvider` failure after a Fusion restart is a real game defect (also affects a
  player who leaves and rejoins), outside this spike; `ProjectSettings/VirtualProjectsConfig.json`
  ownership in `main` undecided.
- **Recommendation:** choose path B (MPPM) instead of the class L Multi-Peer refactoring. Next: a
  tooling task (class M): MPPM package + scenario asset in `main`; an `Invoke-Playtest` network
  mode that starts the scenario, assigns host/client roles, runs scenario steps per instance by
  `--instance`, applies a network profile and stops the scenario; verification rules for network
  `CASE-*`. Separately, a bugfix candidate: `LocalInputProvider is not initialized` after a Fusion
  session restart (developer decides).
- **Usage spent:** 16% → 24% of the 5-hour limit (8%); weekly 63% → 64%.
- **Report accepted:** developer, 2026-12-09: «Да, пуш»
