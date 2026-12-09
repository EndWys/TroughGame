# Bug Case tg-18: fusion-session-restart

## Run

- **Mode:** automatic. Developer: «Режим: Automatic. ID задачи: tg-18.»
- **Branch / base:** current branch `tooling/tg-17-mppm-network-playtest` (no separate bugfix
  branch). Developer: «работаем в текущей ветке tooling/tg-17-mppm-network-playtest, новую ветку
  не создаём (моё решение: исправление должно войти в main вместе с сетевым плейтестом).»
- **PR:** #14 https://github.com/EndWys/TroughGame/pull/14 (together with tg-17, branch `tooling/tg-17-mppm-network-playtest`).
- **Limits (developer):** Fusion SDK (`Assets/ThirdParty/Photon`) unchanged; stop and ask if the fix
  needs scene/asset changes or changes to the Initialization Flow rules in
  `docs/ARCHITECTURE_RULES.md`.

## Expected and Actual

- **Reproducer:** Play Mode in `Scene_TechnicalPrototype` → session start through `FusionBootstrap`
  (`StartSinglePlayer`, `StartHost` or `StartClient`) → `FusionBootstrap.Shutdown()` → new start in
  the same Play Mode.
- **Expected:** after leaving the session and starting again in the same Play Mode, input moves the
  player and the console has no errors (player scenario "leave the match and join again").
- **Actual (reported, spike tg-16 finding 7):** the session reconnects, but every frame
  `InvalidOperationException: LocalInputProvider is not initialized`
  (`LocalInputProvider.EnsureInitialized` ← `Capture` ← `PlayerNetworkInputComponent.OnInput`);
  input no longer moves the player. Similar cases: `Network entity id 'Player:N' is already
  registered`.

## Cause and Agreed Action

**Confirmed mechanism** (reproduced 2026-12-09, scenario
`playtest/Restart-SinglePlayer-TechnicalPrototype.cs`, evidence
`.ai/evidence/playtest/tg-18/repro-before/20261209-195530-3a7957/`):

1. `FusionBootstrap.ShutdownAll()` (also called by the Fusion debug GUI "Shutdown" button) stops the
   runners and calls `SceneManager.LoadSceneAsync(_initialScenePath)`; `_initialScenePath` is the
   active scene at bootstrap `Start`, i.e. `Scene_TechnicalPrototype`.
2. Unity reloads the scene outside `SceneFlowService`: a new `SceneContext` (73288 → 73560) installs
   new feature bindings (new `LocalInputProvider`, new `NetworkEntityRegistry`), but nobody resolves
   its `IGameSceneLifecycle`, so `InputFeature.InitializeAsync` never runs: `inputInitialized=False`.
   `SceneFlowService.CurrentSceneDefinition` still names the previous (destroyed) scene; its
   `ExitAsync` was not called.
3. The second `StartSinglePlayer` does not reload the scene (same `SceneContext` 73560, one scene
   loaded); the player spawns and `PlayerNetworkInputComponent.OnInput` calls
   `LocalInputProvider.Capture()` on the uninitialized provider: 217 x
   `InvalidOperationException: LocalInputProvider is not initialized`, `dx=0`.

The developer hypothesis is confirmed for the shutdown reload; the "Fusion loads the network scene
on the next start" part is not observed in single-player mode (no reload on the second start).
`Network entity id 'Player:N' is already registered` is not reproduced in this path (the reloaded
scene has a fresh registry with 0 players).

`FusionBootstrap.Shutdown/ShutdownAll` are not virtual, so the SDK reload cannot be intercepted
from code without changing the SDK, the scene components or the Initialization Flow rules: each
remaining fix option hits a developer stop condition. Decision requested from the developer.

**Agreed action:** option A, developer 2026-12-09: «Вариант А». A project-owned leave path shuts
down the Fusion runners and reloads the scene through `ISceneFlowService`; the in-game Fusion
debug window no longer offers the SDK "Shutdown" while a session runs. This authorizes the
required `Scene_TechnicalPrototype` change.

## Change and Verification

- New TechnicalPrototype feature `NetworkSession`: `INetworkSessionService.LeaveAsync(FusionBootstrap)`
  (`NetworkSessionService`) awaits `NetworkRunner.Shutdown()` for running runners, destroys the
  bootstrap's DontDestroyOnLoad leftovers and reloads `TechnicalPrototypeScene` through
  `ISceneFlowService` (application-lifetime token). Installed in `TechnicalPrototypeContextInstaller`.
- `NetworkSessionDebugGUIComponent` added to `NetworkBootstrap` in `Scene_TechnicalPrototype`
  (through the Editor): the SDK `FusionBootstrapDebugGUI` stays enabled only while disconnected (start
  buttons); while a session runs the component shows "Leave Session" calling the service. A first
  attempt that subclassed `FusionBootstrapDebugGUI` was reverted (`VIEW001`: components must inherit
  MonoBehaviour directly as seen by the validator).
- Review round 1 (`unity-code-reviewer`): no P0/P1; P2-1 fixed: `LeaveAsync` refuses while
  `ISceneFlowService.IsTransitioning` before tearing the session down. P3 fixes: leave allowed only at
  `Stage.AllConnected` (no runners mid-start), SDK window toggled also in `OnGUI`. Round 2: no open
  P0-P2.
- Known limits: `FusionBootstrap.Shutdown()` / its inspector button and the SDK start-failure path
  (`FusionBootstrap.cs:538`, `ShutdownAll`) still reload outside Scene Flow (SDK unchanged). While a
  start never reaches `AllConnected`, no in-game leave exists (debug-only; exit Play Mode).
- Self-check before review: `playtest/Restart-Leave-SinglePlayer-TechnicalPrototype.cs` passed
  (`dx` 2.081 then 1.927, 0 console errors; evidence `.ai/evidence/playtest/tg-18/leave-self-check/`).
- Checks: Editor compile passed; Validate-Architecture Strict 0/0; `git diff --check` clean.
- Independent playtest (`unity-playtester`), before the review fixes: CASE-01 single-player
  leave/restart passed (dx 1.885 after rejoin, 0 errors); CASE-02 network leave/rejoin
  (`playtest/Network-LeaveRejoin-TechnicalPrototype.cs`) passed for ideal/good/typical/poor, both
  consoles clean; CASE-03 `Network-Move-TechnicalPrototype.cs -Network -NetworkProfile standard`
  passed (4 profiles); CASE-04 stock `Smoke-TechnicalPrototype.cs` does not compile on this branch
  (references attack API absent from the code; not caused by tg-18), adapted copy
  `playtest/Smoke-NoAttack-TechnicalPrototype.cs` passed.
- After the review fixes: CASE-01 passed (`.ai/evidence/playtest/tg-18/CASE-01-r2/`), CASE-02 ideal passed
  (`.ai/evidence/playtest/tg-18/CASE-02-r2/`); Editor compile passed; Strict 0/0; `git diff --check` clean.
- Not verified by the agent: the "Leave Session" button click and its look (service called
  directly), keyboard/mouse input, host leaving first, single-peer leave with immediate rejoin.
- Developer manual check and acceptance, 2026-12-09: «Исправления работают» and «Окей, исправление
  достойное и мы можем сделать коммит в ветку». Fix commit: `e82b8d5`.
- PR review (`unity-pr-reviewer`, PR #14): no P0-P2; two P3 accepted as is by the developer,
  2026-12-09 («Да, принять»): PR-14-REV-001 (a failed scene reload in `LeaveAsync` leaves no
  session and no bootstrap; debug path, `IsTransitioning` pre-check covers the common cause) and
  PR-14-REV-002 (`INetworkSessionService` takes the SDK type `FusionBootstrap`; TechnicalPrototype
  only). Review not posted to the PR.
