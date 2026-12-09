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

## Report

- **Answer:**
- **Evidence:**
- **Learned:**
- **Risks:**
- **Recommendation:**
- **Usage spent:**
- **Report accepted:**
