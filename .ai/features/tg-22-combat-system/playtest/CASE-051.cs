// MS-05 CASE-051 (FEAT-018 N2 / AC-016, Solo mass combat; DEC-008 P-2, P-4..P-7). Round 3 (MS-05-r3).
// Level I1 (virtual gamepad: West = Attack, RightShoulder = CycleAttack to Spin, South = Dodge, stick) and I3 (cheat commands, HP support of
// the player, direct hit at the end). Fresh session. Writes <evidence>/solo/perf.json (per-second frame and tick rows, totals).
// Stress 48 is observation only (no verdict).
// r3 corrections:
//  - Attack index: Spin (1) is set explicitly before match_start (taps RightShoulder, max 6, 1.5 s per tap, then stable for 1 s).
//  - Per-tick observer: SimulationBehaviour.FixedUpdateNetwork (Ticks must be > 0).
//  - Dodge probe: South re-pressed about every 0.1 s until Dodge starts, limit 1.0 s from the first press; settle time of every probe
//    (up to 3 s, until not in Hitstun) and latency from the moment the probe was due are recorded; the verdict is the press latency.
//  - H3 (correction E): for every enemy id seen since the wave (incl. top-ups and match spawns): last HP == max(0, firstHP - 8 * n),
//    n = lastRx - firstRx; at least one hit enemy. Dead enemies leave the registry, so the last values seen by the per-tick observer are used.
//  - Player accounting (P-6): 100 - HP + refills = 5 per received hit, over the fight window.
//  - H4 (player): after death ReceivedHitId and ConfirmedHitId do not change for 8 s.
//  - J: after the fight, 5 s with the per-tick observer disabled (attention only: GC median with and without the observer).
//  - MS-05-VER-001: the longest fight frame, its index and time from the wave call are reported; a frame over 250 ms needs the DIAG script.
// Expected:
//  - match_start, then enemy_spawn_wave 24 3 -> EnemyCount 24, of them 8 Dash (every 3rd); the wave call returns within 0.5 s (F1).
//  - 30 s of fight: the player attacks with Spin every ~0.7 s; HP support keeps the player alive; enemies are topped up to 24 when fewer
//    than 16 are alive (1 s check), the top-up calls return within 0.5 s.
//    F1: no rendered frame longer than 250 ms in the fight. F2: forward ticks >= 54 in every 1 s window (60 ticks/s).
//    C1: continuous player Hitstun <= 16 ticks. C2: between Hitstun entries >= 60 ticks.
//    C3: every 3 s the Dodge probe (stick right, South) starts Dodge within 1.0 s of its first press.
//    H1: per forward tick each enemy's ReceivedHitId grows by at most 1 (one attacker).
//    H3 and the player accounting as above.
//  - Defeat: the player is damaged to death; Defeated no later than 1 tick after the death tick; window IsOpen and IsDrawn; screenshot
//    CASE-051_defeated shows "Match: Defeated" with Restart. For 8 s: SpawnedEnemyCount and EnemyCount do not grow; H4 holds.
//  - match_restart under load: returns within 0.5 s (F1); EnemyCount 0 within 1 s; the player object is new, Health 100, Idle; State Waiting.
//    match_digest: "Match Waiting | ... enemies 0 (alive 0, dead 0) ...".
//  - Stress observation (not a verdict): match_start, enemy_spawn_wave 48 3, 15 s, player kept alive; counts and max frame recorded.
//  - Console clean.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectCore.GameCore;
using ProjectCore.Template;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    public sealed class EnemyRec { public int FirstHp, LastHp; public uint FirstRx, LastRx; }

    // Per-tick observer (SimulationBehaviour.FixedUpdateNetwork, forward ticks only).
    public sealed class MassProbe : SimulationBehaviour
    {
        public bool Active, KeepAlive, Track;
        public PlayerNetworkEntityComponent Player;
        public NetworkEntityRegistry Reg;
        public MatchComponent Match;
        public int Ticks, Refilled;
        public int HitstunRun, MaxHitstunRun, HitstunEntries, MinEntryGap = int.MaxValue, LastHitstunStart = int.MinValue;
        public bool InHitstun;
        public int HitViolations, DeathTick = -1, DefeatTick = -1;
        public readonly Dictionary<string, uint> LastRx = new Dictionary<string, uint>();
        public readonly Dictionary<string, EnemyRec> Seen = new Dictionary<string, EnemyRec>();

        public override void FixedUpdateNetwork()
        {
            if (!Active || !Runner.IsForward) return;
            Ticks++;
            int t = Runner.Tick.Raw;
            if (Player != null)
            {
                bool hs = Player.IsHitstunActive;
                if (hs && !InHitstun)
                {
                    HitstunEntries++;
                    if (LastHitstunStart != int.MinValue) MinEntryGap = Math.Min(MinEntryGap, t - LastHitstunStart);
                    LastHitstunStart = t;
                }
                HitstunRun = hs ? HitstunRun + 1 : 0;
                MaxHitstunRun = Math.Max(MaxHitstunRun, HitstunRun);
                InHitstun = hs;
                if (DeathTick < 0 && Player.IsDead) DeathTick = t;
                int hp = Player.Health;
                if (KeepAlive && Runner.IsServer && !Player.IsDead && hp < 100)
                {
                    Refilled += 100 - hp;
                    var h = Player.CombatHealth;
                    h.Health = 100;
                    Player.SetCombatHealth(h);
                }
            }
            if (DefeatTick < 0 && Match != null && Match.State == MatchState.Defeated) DefeatTick = t;
            if (Reg != null)
            {
                foreach (var e in Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>())
                {
                    string k = e.EntityId.ToString();
                    uint rx = e.CombatHitReaction.ReceivedHitId;
                    if (LastRx.TryGetValue(k, out uint prev) && rx > prev && rx - prev > 1) HitViolations++;
                    LastRx[k] = rx;
                    if (Track)
                    {
                        if (!Seen.TryGetValue(k, out var r)) { r = new EnemyRec { FirstHp = e.Health, FirstRx = rx }; Seen[k] = r; }
                        r.LastHp = e.Health; r.LastRx = rx;
                    }
                }
            }
        }
    }

    sealed class ProbeRec { public bool Ok, FirstLost; public float Settle, Latency, FromDue; public string FirstState = ""; public int Presses; }

    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>(), FrameGc = new List<float>();
    static readonly List<int> FrameTicks = new List<int>();
    static MassProbe _probe;
    static ProfilerRecorder _gc;
    static bool _gcOk;

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
        FrameTicks.Add(_probe != null ? _probe.Ticks : 0);
        FrameGc.Add(_gcOk ? (float)_gc.LastValue : -1f);
    }

    static List<EnemyNetworkEntityComponent> Enemies() =>
        _probe.Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    static bool ExecuteCheat(Playtest pt, string command, out string output, out float seconds)
    {
        float t0 = Time.realtimeSinceStartup;
        var result = pt.Resolve<ICheatService>().ExecuteAsync(command, CancellationToken.None).GetAwaiter().GetResult();
        seconds = Time.realtimeSinceStartup - t0;
        output = result.IsSuccess ? result.Value.Value?.ToString() : string.Join("; ", result.Errors.Select(error => error.ToString()));
        return result.IsSuccess;
    }

    static float Percentile(List<float> values, double p)
    {
        if (values.Count == 0) return -1f;
        var s = values.OrderBy(v => v).ToList();
        int i = (int)Math.Ceiling(p * s.Count) - 1;
        return s[Math.Max(0, Math.Min(s.Count - 1, i))];
    }

    static float Median(List<float> values) => Percentile(values, 0.5);

    static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    static void KeepHp(PlayerNetworkEntityComponent p)
    {
        if (p == null || p.IsDead || p.Health >= 100) return;
        var h = p.CombatHealth;
        h.Health = 100;
        p.SetCombatHealth(h);
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    // Settle time is the wait before the press; latency is from the first press; fromDue is from the moment the probe was due.
    static async Task<ProbeRec> Probe(Playtest pt, PlayerNetworkEntityComponent p, float limit, float due)
    {
        float s0 = Time.realtimeSinceStartup;
        await Settle(p, 3f);
        float settle = Time.realtimeSinceStartup - s0;
        var r = await DodgeProbe(pt, p, limit);
        return new ProbeRec { Ok = r.ok, Settle = settle, Latency = r.latency, FromDue = Time.realtimeSinceStartup - due, FirstLost = r.firstLost, FirstState = r.firstState, Presses = r.presses };
    }

    static async Task<(bool ok, float latency, bool firstLost, string firstState, int presses)> DodgeProbe(Playtest pt, PlayerNetworkEntityComponent p, float limit)
    {
        float t0 = Time.realtimeSinceStartup;
        string firstState = $"state={p.CurrentState} hitstun={p.IsHitstunActive}";
        pt.Pad.Stick(Vector2.right);
        bool dodged = false; int presses = 0;
        while (!dodged && Time.realtimeSinceStartup - t0 < limit)
        {
            presses++;
            await pt.Pad.Tap(GamepadButton.South, 0.05f);
            dodged = await pt.Until(() => p.CurrentState == PlayerEntityState.Dodge, 0.05f);
        }
        pt.Pad.Stick(Vector2.zero);
        float latency = Time.realtimeSinceStartup - t0;
        return (dodged && latency <= limit, latency, !(dodged && presses == 1), firstState, presses);
    }

    // Sets the own attack index: taps RightShoulder (max 6, waits up to 1.5 s after each tap), then the index must stay for 1 s.
    static async Task<(int taps, bool ok, int index)> SelectOwn(Playtest pt, PlayerNetworkEntityComponent own, int desired)
    {
        int taps = 0;
        for (int i = 0; i < 6 && own.SelectedAttackIndex != desired; i++)
        {
            taps++;
            int before = own.SelectedAttackIndex;
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            float until = Time.realtimeSinceStartup + 1.5f;
            while (own.SelectedAttackIndex == before && Time.realtimeSinceStartup < until) await Playtest.NextFrame();
        }
        float since = -1f, deadline = Time.realtimeSinceStartup + 3f;
        bool ok = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (own.SelectedAttackIndex == desired)
            {
                if (since < 0f) since = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - since >= 1f) { ok = true; break; }
            }
            else since = -1f;
            await Playtest.NextFrame();
        }
        return (taps, ok, own.SelectedAttackIndex);
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1-gamepad+I3");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        Fusion.NetworkObject obj = null;
        bool spawned = await pt.Until(() => (obj = pt.PlayerObject(me)) != null && obj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        pt.Check("cheats.enabled", pt.SetDebugTool("Cheats", true));
        var p = obj.GetComponent<PlayerNetworkEntityComponent>();
        var hurt = p.GetComponentInChildren<CombatHurtboxComponent>();
        var reg = pt.Resolve<NetworkEntityRegistry>();
        var spawner = pt.Resolve<IEnemySpawner>();
        var match = Object.FindFirstObjectByType<MatchComponent>();
        var window = Object.FindFirstObjectByType<MatchWindowComponent>();
        var matchController = pt.Resolve<IMatchController>();
        try { _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 600); _gcOk = _gc.Valid; }
        catch { _gcOk = false; }
        _probe = new GameObject("CASE-051 mass probe").AddComponent<MassProbe>();
        _probe.Player = p; _probe.Reg = reg; _probe.Match = match;
        pt.Runner.AddGlobal(_probe);
        Application.onBeforeRender += OnFrame;
        float fightStartAt = -1f, fightEndAt = -1f;
        try
        {
            await Body(pt, p, hurt, reg, spawner, match, window, matchController, (s, e) => { fightStartAt = s; fightEndAt = e; });
        }
        finally
        {
            Application.onBeforeRender -= OnFrame;
            _probe.Active = false; _probe.KeepAlive = false; _probe.Track = false;
            if (fightStartAt > 0f && fightEndAt > fightStartAt) WritePerf(pt, fightStartAt, fightEndAt);
            else pt.Note("perf.json not written: the fight window did not complete");
            if (_gcOk) _gc.Dispose();
            pt.Pad.Neutral();
            pt.Check("tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
            pt.Runner.RemoveGlobal(_probe);
            Object.Destroy(_probe.gameObject);
            _probe = null;
        }
        pt.Check("console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static async Task Body(Playtest pt, PlayerNetworkEntityComponent p, CombatHurtboxComponent hurt, NetworkEntityRegistry reg, IEnemySpawner spawner,
        MatchComponent match, MatchWindowComponent window, IMatchController mc, Action<float, float> fightWindow)
    {
        // Setup: Spin (index 1) set explicitly, before match_start.
        var sel = await SelectOwn(pt, p, 1);
        pt.Check("setup.spin_selected", sel.ok, $"taps={sel.taps} index={sel.index}");
        if (!sel.ok) return;
        _probe.KeepAlive = true; _probe.Active = true; _probe.Track = true;
        pt.Check("match.start", ExecuteCheat(pt, "match_start", out string s1, out _), s1);
        int waveIdx = FrameAt.Count; float waveAt = Time.realtimeSinceStartup; // MS-05-VER-001: frame index and time of the wave call
        pt.Check("wave24.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 24 3", out string w1, out float waveCost), w1);
        pt.Check("wave24.call_under_500ms", waveCost <= 0.5f, $"call={waveCost:0.000}s");
        bool waveDone = await pt.Until(() => spawner.EnemyCount == 24, 2f);
        var en = Enemies();
        int dash = en.Count(e => e.GetComponentInChildren<EnemyDashAbilityComponent>(true) != null);
        pt.Check("wave24.count_24_dash_8", waveDone && dash == 8, $"enemies={spawner.EnemyCount} dash={dash}");

        // Fight: 30 s, Spin every ~0.7 s, top-up below 16, Dodge probe every 3 s.
        int hpStart = p.Health; uint rxStart = p.CombatHitReaction.ReceivedHitId; int refillStart = _probe.Refilled;
        float fightStart = Time.realtimeSinceStartup, nextProbe = fightStart + 3f, nextTopUp = fightStart + 1f;
        var probes = new List<ProbeRec>();
        var topUps = new List<float>();
        while (Time.realtimeSinceStartup - fightStart < 30f)
        {
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f);
            if (Time.realtimeSinceStartup >= nextTopUp)
            {
                nextTopUp = Time.realtimeSinceStartup + 1f;
                int alive = spawner.EnemyCount;
                if (alive < 16 && alive > 0)
                {
                    ExecuteCheat(pt, "enemy_spawn_wave " + (24 - alive) + " 3", out string tu, out float tuCost);
                    topUps.Add(tuCost);
                }
            }
            if (Time.realtimeSinceStartup >= nextProbe && !p.IsDead)
            {
                float due = nextProbe;
                nextProbe = Time.realtimeSinceStartup + 3f;
                probes.Add(await Probe(pt, p, 1.0f, due));
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        fightWindow(fightStart, fightEnd);
        pt.Pad.Neutral();
        int probesN = probes.Count, probesOk = probes.Count(r => r.Ok);
        float worstLatency = probes.Count > 0 ? probes.Max(r => r.Latency) : -1f;
        var settles = probes.Select(r => r.Settle).ToList();
        var fromDue = probes.Select(r => r.FromDue).ToList();
        pt.Check("fight.dodge_probes_within_1s", probesN >= 5 && probesOk == probesN,
            $"probes={probesN} ok={probesOk} press latency worst={worstLatency:0.00}s; " + string.Join(";", probes.Where(r => !r.Ok).Select(r => $"latency={r.Latency:0.00}s presses={r.Presses} first: {r.FirstState}")));
        int lost = probes.Count(r => r.FirstLost);
        pt.Note($"dodge probes (observation): settle max={(settles.Count > 0 ? settles.Max() : -1):0.000}s median={Median(settles):0.000}s; " +
                $"latency from due max={(fromDue.Count > 0 ? fromDue.Max() : -1):0.000}s median={Median(fromDue):0.000}s; first presses lost={lost} of {probesN}: " +
                string.Join(" | ", probes.Where(r => r.FirstLost).Select(r => r.FirstState)));

        // F1/F2/C1/C2/H1 over the fight.
        var fightDt = FrameDt.Where((d, i) => FrameAt[i] >= fightStart && FrameAt[i] <= fightEnd).DefaultIfEmpty(0f).ToList();
        float maxFrame = fightDt.Max();
        pt.Check("fight.max_frame_250ms", maxFrame <= 0.25f, $"max frame={maxFrame * 1000:0.0} ms");
        pt.Check("fight.topups_under_500ms", topUps.All(c => c <= 0.5f), $"top-ups={topUps.Count} max call={(topUps.Count > 0 ? topUps.Max() : 0):0.000}s");
        var secOk = new List<string>();
        bool f2 = true;
        for (float a = fightStart + 1f; a + 1f <= fightEnd; a += 1f)
        {
            float ta = TicksAt(a), tb = TicksAt(a + 1f);
            secOk.Add((tb - ta).ToString(CultureInfo.InvariantCulture));
            if (tb - ta < 54f) f2 = false;
        }
        pt.Check("fight.forward_ticks_ge_54_per_s", f2 && secOk.Count > 0, "per second: " + string.Join(",", secOk));
        pt.Check("fight.hitstun_run_le_16", _probe.MaxHitstunRun <= 16, $"max run={_probe.MaxHitstunRun}");
        pt.Check("fight.hitstun_gap_ge_60", _probe.MinEntryGap == int.MaxValue || _probe.MinEntryGap >= 60,
            $"entries={_probe.HitstunEntries} min gap={(_probe.MinEntryGap == int.MaxValue ? -1 : _probe.MinEntryGap)}");
        pt.Check("fight.hit_uniqueness_H1", _probe.HitViolations == 0, $"violations={_probe.HitViolations}");

        // H3 (correction E): every enemy seen since the wave, from its first and last observation.
        int hitEnemies = 0, n_seen = 0; var bad = new List<string>();
        foreach (var kv in _probe.Seen)
        {
            var r = kv.Value; n_seen++;
            int n = (int)(r.LastRx - r.FirstRx);
            if (n > 0) hitEnemies++;
            int expect = Math.Max(0, r.FirstHp - 8 * n);
            if (r.LastHp != expect) bad.Add($"{kv.Key}:first={r.FirstHp} n={n} last={r.LastHp} expected={expect}");
        }
        pt.Check("fight.enemy_hp_formula_H3", hitEnemies > 0 && bad.Count == 0,
            $"enemies seen={n_seen} hit={hitEnemies} mismatches={bad.Count} {string.Join(",", bad.Take(5))}");

        // Player accounting (P-6): lost HP plus refills equals 5 per received hit.
        int lostHp = hpStart - p.Health + (_probe.Refilled - refillStart);
        int hitsOnPlayer = (int)(p.CombatHitReaction.ReceivedHitId - rxStart);
        pt.Check("fight.player_5_per_hit_P6", lostHp == 5 * hitsOnPlayer, $"lost+refilled={lostHp} hits={hitsOnPlayer} expected={5 * hitsOnPlayer}");

        // MS-05-VER-001 measurement: the longest fight frame, its index and time relative to the wave call.
        int li = -1; float lmax = 0f;
        for (int i = waveIdx; i < FrameDt.Count && FrameAt[i] <= fightEnd; i++) if (FrameDt[i] > lmax) { lmax = FrameDt[i]; li = i; }
        if (li >= 0) pt.Note($"MS-05-VER-001 longest fight frame: index {li - waveIdx} after the wave call, at +{(FrameAt[li] - waveAt) * 1000:0} ms from the wave call, dt {lmax * 1000:0.0} ms");

        // J (attention only): 5 s with the per-tick observer disabled; HP support and Spin continue in the await loop.
        var gcOn = new List<float>();
        for (int i = 0; i < FrameGc.Count; i++) if (FrameAt[i] >= fightStart && FrameAt[i] <= fightEnd && FrameGc[i] >= 0f) gcOn.Add(FrameGc[i]);
        _probe.Active = false;
        int offFrom = FrameGc.Count;
        float offStart = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - offStart < 5f)
        {
            KeepHp(p);
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f, _ => KeepHp(p));
        }
        _probe.Active = true;
        var gcOff = new List<float>();
        for (int i = offFrom; i < FrameGc.Count; i++) if (FrameGc[i] >= 0f) gcOff.Add(FrameGc[i]);
        pt.Note($"J GC (attention only, bytes per frame median): observer on in fight={(gcOn.Count > 0 ? Median(gcOn).ToString("0") : "unavailable")} observer off 5 s={(gcOff.Count > 0 ? Median(gcOff).ToString("0") : "unavailable")}");

        // Defeat.
        _probe.KeepAlive = false;
        for (int i = 0; i < 40 && !p.IsDead; i++) { hurt.TryApplyDamage(20); await pt.Seconds(0.25f); }
        bool defeated = await pt.Until(() => match.State == MatchState.Defeated, 2f);
        pt.Check("defeat.state", defeated, match.State.ToString());
        pt.Check("defeat.next_tick", _probe.DeathTick >= 0 && _probe.DefeatTick >= 0 && _probe.DefeatTick - _probe.DeathTick <= 1,
            $"death={_probe.DeathTick} defeat={_probe.DefeatTick}");
        bool drawn = await pt.Until(() => window.IsDrawn, 2f);
        pt.Check("defeat.window_open_drawn", drawn && window.IsOpen, $"open={window.IsOpen} drawn={window.IsDrawn}");
        uint rxDead = p.CombatHitReaction.ReceivedHitId, cxDead = p.CombatHitReaction.ConfirmedHitId;
        pt.Note("screenshot defeated: " + await pt.CaptureScreen("CASE-051_defeated"));
        pt.SetDebugTool("Cheats", true); // CaptureScreen hides the Cheats tool; cheats are needed again for the restart
        int sp0 = match.SpawnedEnemyCount, en0 = spawner.EnemyCount;
        await pt.Seconds(8f);
        pt.Check("defeat.no_growth_8s", match.SpawnedEnemyCount == sp0 && spawner.EnemyCount <= en0, $"spawned {sp0}->{match.SpawnedEnemyCount} enemies {en0}->{spawner.EnemyCount}");
        uint rxAfter = p.CombatHitReaction.ReceivedHitId, cxAfter = p.CombatHitReaction.ConfirmedHitId;
        pt.Check("defeat.h4_dead_counters_frozen_8s", rxAfter == rxDead && cxAfter == cxDead,
            $"ReceivedHitId {rxDead}->{rxAfter} ConfirmedHitId {cxDead}->{cxAfter}");

        // Restart under load.
        pt.Check("restart.cheat_ok", ExecuteCheat(pt, "match_restart", out string r1, out float restartCost), r1);
        pt.Check("restart.call_under_500ms", restartCost <= 0.5f, $"call={restartCost:0.000}s");
        _probe.Player = null; _probe.Track = false; // the old player object is gone after Restart (DEC-006)
        bool clean = await pt.Until(() => spawner.EnemyCount == 0 && match.State == MatchState.Waiting, 1f);
        pt.Check("restart.enemies_0_waiting", clean, $"enemies={spawner.EnemyCount} state={match.State}");
        PlayerNetworkEntityComponent p1 = null;
        bool newObj = await pt.Until(() => (p1 = pt.PlayerObject(pt.Runner.LocalPlayer.PlayerId)?.GetComponent<PlayerNetworkEntityComponent>()) != null && p1 != p, 5f);
        pt.Check("restart.new_player_object_full_idle", newObj && p1.Health == 100 && p1.CurrentState == PlayerEntityState.Idle,
            newObj ? $"hp={p1.Health} state={p1.CurrentState}" : "no new object");
        ExecuteCheat(pt, "match_digest", out string digest, out _);
        pt.Note("digest after restart: " + digest);
        pt.Check("restart.digest_clean", digest != null && digest.StartsWith("Match Waiting") && digest.Contains("enemies 0 (alive 0, dead 0)"), digest ?? "");

        // Stress 48: observation only. The probe follows the new player object (Restart re-creates it, DEC-006).
        if (newObj && p1 != null)
        {
            _probe.Player = p1;
            _probe.KeepAlive = true;
            ExecuteCheat(pt, "match_start", out _, out _);
            ExecuteCheat(pt, "enemy_spawn_wave 48 3", out string w48, out float cost48);
            float s0 = Time.realtimeSinceStartup;
            await pt.Seconds(15f);
            pt.Note($"stress 48 (observation, no verdict): cheat={w48} call={cost48:0.000}s enemies={spawner.EnemyCount} " +
                    $"max frame={FrameDt.Where((d, i) => FrameAt[i] >= s0).DefaultIfEmpty(0f).Max() * 1000:0.0} ms");
            _probe.KeepAlive = false;
        }
    }

    // Forward tick count at the first frame at or after time t.
    static float TicksAt(float t)
    {
        for (int i = 0; i < FrameAt.Count; i++) if (FrameAt[i] >= t) return FrameTicks[i];
        return FrameTicks.Count > 0 ? FrameTicks[FrameTicks.Count - 1] : 0f;
    }

    static void WritePerf(Playtest pt, float fightStartAt, float fightEndAt)
    {
        var fight = Enumerable.Range(0, FrameDt.Count).Where(i => FrameAt[i] >= fightStartAt && FrameAt[i] <= fightEndAt).ToList();
        var dts = fight.Select(i => FrameDt[i]).ToList();
        var gcs = fight.Select(i => FrameGc[i]).Where(g => g >= 0f).ToList();
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"case\": \"CASE-051\", \"role\": \"{pt.Role}\", \"network_profile\": \"{pt.NetworkProfile}\",\n");
        sb.Append($"  \"frame_ms\": {{ \"p50\": {F(Percentile(dts, 0.5) * 1000)}, \"p95\": {F(Percentile(dts, 0.95) * 1000)}, \"p99\": {F(Percentile(dts, 0.99) * 1000)}, \"max\": {F(dts.Count > 0 ? dts.Max() * 1000 : -1)} }},\n");
        sb.Append($"  \"frames_over_50ms\": {dts.Count(d => d > 0.05f)}, \"frames_over_100ms\": {dts.Count(d => d > 0.1f)}, \"frames_over_250ms\": {dts.Count(d => d > 0.25f)},\n");
        sb.Append($"  \"gc_bytes_per_frame_median\": {(gcs.Count > 0 ? F(Percentile(gcs, 0.5)) : "\"unavailable\"")},\n");
        sb.Append("  \"fusion_statistics\": \"not sampled (Solo, no network traffic)\",\n");
        sb.Append("  \"per_second\": [\n");
        var rows = new List<string>();
        for (int sec = 0; fightStartAt + sec + 1 <= fightEndAt; sec++)
        {
            float a = fightStartAt + sec, b = a + 1f;
            var idx = Enumerable.Range(0, FrameDt.Count).Where(i => FrameAt[i] >= a && FrameAt[i] < b).ToList();
            if (idx.Count == 0) continue;
            float tA = FrameTicks[idx.First()], tB = FrameTicks[idx.Last()];
            rows.Add($"    {{ \"t\": {sec}, \"frames\": {idx.Count}, \"frame_max_ms\": {F(idx.Max(i => FrameDt[i]) * 1000)}, \"forward_ticks\": {tB - tA} }}");
        }
        sb.Append(string.Join(",\n", rows)).Append("\n  ],\n");
        sb.Append($"  \"host_probe\": {{ \"max_hitstun_run\": {_probe.MaxHitstunRun}, \"hitstun_entries\": {_probe.HitstunEntries}, \"min_entry_gap_ticks\": {(_probe.MinEntryGap == int.MaxValue ? "null" : _probe.MinEntryGap.ToString(CultureInfo.InvariantCulture))}, \"hit_violations\": {_probe.HitViolations} }}\n");
        sb.Append("}\n");
        string dir = Path.Combine(pt.EvidenceDirectory, pt.Role);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "perf.json"), sb.ToString());
        pt.Note("perf.json: " + Path.Combine(dir, "perf.json") + " (fight frames " + dts.Count + ")");
    }
}
