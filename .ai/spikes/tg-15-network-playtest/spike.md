# Spike tg-15: network-playtest

Branch: `spike/tg-15-network-playtest` from `origin/main` at `108bd9e`.

## Frame

- **Question:** Can the agent playtest start a host and a client in one Unity Editor through
  Fusion 2.0.9 Multi-Peer mode, give input to a chosen peer and check replicated state on
  each peer, without network simulation and with simulated delay and loss?
- **Answer criterion:** the scenario "the client attacks → host and client see the same
  attack phase" passes in both network profiles (none; 150 ms delay with 5% loss); no
  `project_changed`, no console errors.
- **Hypothesis:** `PeerMode = Multiple` and `NetworkConditions` can be set on the in-memory
  `NetworkProjectConfig` before start (no asset edit); `FusionBootstrap.StartHostPlusClients(1)`
  starts both peers; the per-scene Zenject `SceneContext` works per peer copy; input reaches a
  chosen peer by replacing its input reader (I2).
- **Budget:** 40% of the 5-hour limit; start usage 8% (5-hour) / 62% (weekly), 2026-12-09.
  Stop at 48% 5-hour.
- **Out of scope:** Fusion update, MPPM, clean harness implementation, game code changes.
- **Frame accepted:** developer, 2026-12-09: «Да, начинай» (to the proposed frame, 40% budget,
  task ID tg-15).

## Findings

1. **Editor available.** `validate-unity.ps1 -Mode Diagnose`: Unity 6000.3.14f1, Pipeline ready
   (`.ai/evidence/validation/20261209-170902-817-c8d1d4de-Diagnose/`).
2. **Multi-Peer starts without an asset edit** (probe 1,
   `playtest/probe-01-multipeer-start.cs`). Setting `NetworkProjectConfig.Global.PeerMode =
   Multiple` in memory before `FusionBootstrap.StartHostPlusClients(1)` gives `AllConnected`,
   2 running runners and 2 scene copies (`Host_[Player:1]`, `Client A_[Player:2]`), each with
   one Zenject `SceneContext`. `project_check.unchanged = true`.
   Evidence: `.ai/evidence/playtest/tg-15/probe-01/20261209-170953-4e6394/`.
3. **The game's DI is not multi-peer safe** (probe 1). Host registry: 2 players; client
   registry: 0. Console: `Network entity id 'Player:1' is already registered`,
   `'Player:0' is already registered` and repeated `LocalInputProvider is not initialized`.
   Causes found in code:
   - `ZenjectNetworkObjectProvider` (`GameCore/Features/NetworkEntities/.../Providers/`) injects
     spawned network objects with its own `[Inject] DiContainer`; client-side objects end up
     registered in the host's `NetworkEntityRegistry`.
   - Scene features (`InputFeature.InitializeAsync` → `LocalInputProvider.Initialize`) run only
     through `SceneFlowService` → `IGameSceneLifecycle` (ARCHITECTURE_RULES "Initialization
     Flow", step 8). Fusion loads the per-peer scene copies itself, so the client copy's
     features are never initialized.
   Per-peer input (`ProvideInput`, I2 reader) and the attack scenario could not be tested:
   the client peer has no initialized input and no own entities.
4. **Network conditions work in 2.0.9 and are set in memory** (probe 2,
   `playtest/probe-02-conditions-off.cs` / `-on.cs`): same start, `NetworkConditions`
   changed on the in-memory config (150 ms delay, 5% loss). Client RTT average 0.035 s
   (max 0.062, 72 samples) without conditions, 0.224 s (max 0.291, 65 samples) with them;
   host-side RTT of the client 0.052 → 0.220 s. Assets unchanged in both runs.
   Evidence: `.ai/evidence/playtest/tg-15/probe-02-off/`, `probe-02-on/`.
5. **Side result:** Play Mode stopped cleanly after every probe and the snapshot with
   ignored files stayed identical (PR #11 items that had no live check before).

## Report

- **Answer:** partial. Fusion 2.0.9 supports the mechanism without an update or asset edit
  (Multi-Peer start and network conditions, both set in memory). The answer criterion is
  not met: the game's DI and initialization assume one gameplay scene per process, so the
  client peer has no initialized features and its entities register in the host's registry.
- **Evidence:** findings 2–4; probes in `playtest/`; evidence under `.ai/evidence/playtest/tg-15/`.
- **Learned:** no Fusion update and no MPPM are needed; `StartHostPlusClients` and in-memory
  `PeerMode`/`NetworkConditions` are enough for the harness; the blocker is project
  architecture, not tooling.
- **Risks:** the fix touches GameCore DI and the initialization flow (every scene); Fusion
  docs advise against static and singleton state in Multi-Peer, which the fix must check
  across features; ProjectContext services stay shared between peers.
- **Recommendation:** 1) a feature or refactoring task (class L: GameCore DI and
  initialization, networking) "Multi-Peer support": per-peer container for network object
  injection, per-peer scene feature initialization when Fusion loads a scene copy, a check of
  shared ProjectContext services; 2) then a tooling task (class M) for the harness: host plus
  clients start, per-peer access and input (`ProvideInput`), a `-Network` profile in
  `Invoke-Playtest.ps1`, verification rules for network `CASE-*`. Fusion update: not needed.
- **Usage spent:** 4% of the 5-hour limit (8% → 12%); weekly 62% → 62%.
- **Report accepted:** developer, 2026-12-09: «Окей, сделаем пуш».
