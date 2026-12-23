// MS-05 CASE-056 (FEAT-018 N5: two-peer mass combat, Host + Client, standard: ideal and poor; DEC-008 P-2, P-4..P-7). Round 3 (MS-05-r3). Fresh session per profile.
// Level I1 on both peers (virtual gamepads: RightShoulder -> Spin, West = Attack, South = Dodge, stick) and I3 on the Host (wave, HP support of both
// players from before the wave until the defeat step, direct damage to defeat both, Restart). Each peer writes <evidence>/<role>/perf.json and stats.json.
// r3 corrections:
//  C. Both players set Spin (index 1) explicitly before match_start (own player: taps RightShoulder, max 6; both peers must read 1,1 for 1 s).
//  B. HP support of both players runs from the Host's per-tick observer (flag on from before the wave until the defeat step), not from the await loops.
//  D. AgreeRest latches the result, signals rest.agreed.<role>, keeps publishing until it sees the peer's signal; times and ticks of the tables are printed.
//  E. H3 for every enemy seen since the wave (per-tick observer, first and last observation, dead enemies included): last HP == max(0, firstHP - 8*n),
//     n = lastRx - firstRx, at least one hit enemy. Players (P-6, Host view): lost HP + refills == 5 per received hit over the fight.
//     H1: per forward tick each enemy's ReceivedHitId grows by at most 2 (both attack). H2 is not measured (needs each attack's Active span).
//     H4 (dead players: ReceivedHitId and ConfirmedHitId unchanged, each peer), H5 (no proxy counter decreases, each peer).
//  F/H. Fusion TimeResets: every event logged with time, tick and phase (fight, rest, defeat, selection); F3 counts the client's fight window.
//  A. Publish/Read/WaitValue through wrappers that retry an IOException for 1 s; an empty value counts as not written yet.
//  G. Dodge probes: settle before each probe (up to 3 s, not in Hitstun), settle and latency-from-due recorded; threshold is the press latency (+ RTT on poor).
// Per-tick observers: SimulationBehaviour.FixedUpdateNetwork on each peer, Ticks > 0 asserted.
// Expected:
//  - Both players select Spin (index 1), and each sees the other's index. enemy_spawn_wave 24 3 on the Host: 24 enemies on both peers (8 Dash).
//  - 30 s fight: both players attack every ~0.7 s and probe Dodge every 3 s (Dodge starts within 1.0 s + RTT of the first press).
//    F1: no rendered frame > 250 ms on either peer in the fight. F2: Host forward ticks >= 54 in every 1 s window. F3: client TimeResets 0 on ideal,
//    <= 1 on poor (fight window). C1: Hitstun run <= 16 ticks per player. C2: gap between Hitstun entries >= 60 ticks. H1, H3, P-6 and H4/H5 as above.
//  - Rest (Host disables the AI): the per-entity table and the match_digest equal on both peers when the set is stable.
//  - Defeat of both players on the Host: Defeated on both; the Host window IsOpen and IsDrawn; the client window not drawn; no growth of spawned or
//    enemy counts for 8 s on either peer; H4 holds for both players.
//  - Host match_restart under load: enemies 0 on both; digest "players 2 (alive 2, dead 0)" and "enemies 0 (alive 0, dead 0)" on both.
//  - Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using Fusion.Statistics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectCore.GameCore;
using ProjectCore.Template;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    // Per-tick observer: FixedUpdateNetwork runs before the entities simulate, so at tick T it sees the state after T-1.
    public sealed class TickProbe : SimulationBehaviour
    {
        public Action OnForwardTick;
        public int Ticks;
        public override void FixedUpdateNetwork()
        {
            if (!Runner.IsForward) return;
            Ticks++;
            OnForwardTick?.Invoke();
        }
    }

    sealed class Track
    {
        public bool InHs;
        public int Run, MaxRun, Entries, LastStart, MinGap = int.MaxValue;
        public void Reset() { InHs = false; Run = 0; MaxRun = 0; Entries = 0; LastStart = int.MinValue; MinGap = int.MaxValue; }
    }

    sealed class DeadWatch
    {
        public PlayerNetworkEntityComponent Obj;
        public uint Rx, Cx;
        public int Ticks, Violations;
        public bool Seen;
    }

    sealed class EnemyRec { public int FirstHp, LastHp; public uint FirstRx, LastRx; }

    sealed class Agree
    {
        public string Mine, Theirs, Digest, TheirsDigest, Diff = "", Stamp, TheirsStamp, LatchedStamp, LatchDigest, LatchPeerDigest;
        public int Rounds, Count, TheirsCount;
        public bool Agreed;
    }

    sealed class Sel { public int Taps; public bool Ok; public int Index; }

    sealed class ProbeRec { public bool Ok, FirstLost; public float Settle, Latency, FromDue; public string FirstState = ""; public int Presses; }

    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>(), FrameGc = new List<float>();
    static readonly List<int> FrameTick = new List<int>();
    static readonly List<string> FrameAct = new List<string>();
    static float _waveAt = -1f;
    static string _activity = "wait";
    static readonly List<(float t, int tick)> TickLog = new List<(float t, int tick)>();
    static readonly Dictionary<string, uint> LastRx = new Dictionary<string, uint>();
    static readonly Dictionary<string, EnemyRec> Seen = new Dictionary<string, EnemyRec>();
    static readonly Dictionary<string, (uint rx, uint cx)> LastCounters = new Dictionary<string, (uint rx, uint cx)>();
    static readonly List<string> ResetLog = new List<string>();
    static readonly Track HostTrack = new Track(), ClientTrack = new Track();
    static readonly DeadWatch HostWatch = new DeadWatch(), ClientWatch = new DeadWatch();
    // Fusion sums: 0 InBandwidth, 1 OutBandwidth, 2 InPackets, 3 OutPackets, 4 TimeResets, 5 Resimulations, 6 ForwardTicks.
    static readonly double[] S = new double[7];
    static float _rtt = -1f;
    static int _statFrames, H1Violations, H5Decreases, RefillHost, RefillClient;
    static ProfilerRecorder _gc;
    static bool _gcOk;
    static Playtest _pt;
    static NetworkRunner _runner;
    static TickProbe _probe;
    static bool _recording, _support, _track;
    static string _phase = "join";
    static PlayerNetworkEntityComponent HostP, ClientP;
    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static MatchWindowComponent Window;
    static int HostId, ClientId;

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
        FrameGc.Add(_gcOk ? (float)_gc.LastValue : -1f);
        FrameTick.Add(_runner != null && _runner.IsRunning ? _runner.Tick.Raw : -1);
        FrameAct.Add(_activity);
    }

    // Max frame length of the frames rendered in [a, b].
    static float MaxDtBetween(float a, float b)
    {
        float m = 0f;
        for (int i = 0; i < FrameAt.Count; i++) if (FrameAt[i] >= a && FrameAt[i] <= b) m = Math.Max(m, FrameDt[i]);
        return m;
    }

    // Frame(s) that contain a synchronous call: from the frame before the call start to the first frame rendered after the call end.
    static float FrameMaxAround(float a, float b)
    {
        int i0 = FrameAt.FindIndex(x => x >= a);
        if (i0 < 0) return 0f;
        i0 = Math.Max(0, i0 - 1);
        int i1 = FrameAt.FindIndex(x => x >= b);
        if (i1 < 0) i1 = FrameAt.Count - 1;
        return MaxDt(i0, i1);
    }

    // Every frame longer than 50 ms from the wave to the end of the fight: offset, length, forward ticks, GC bytes, activity.
    static void LogLongFrames(Playtest pt, float endAt)
    {
        for (int i = 0; i < FrameAt.Count; i++)
        {
            if (FrameAt[i] < _waveAt || FrameAt[i] > endAt || FrameDt[i] <= 0.05f) continue;
            int ticks = i > 0 ? FrameTick[i] - FrameTick[i - 1] : 0;
            pt.Note($"{pt.Role} long frame offset={(FrameAt[i] - _waveAt) * 1000:0} ms dt={FrameDt[i] * 1000:0.0} ms forward_ticks={ticks} gc={FrameGc[i]:0} B activity={FrameAct[i]}");
        }
    }

    // Accepted rule (DEC-008 P-4 F1): wave..wave+1 s <= 500 ms; wave+1 s..end of fight <= 250 ms. The whole-window maximum is reported only.
    static float FightFrameChecks(Playtest pt, string who, float t0, float fightEnd)
    {
        float first = MaxDtBetween(_waveAt, _waveAt + 1f);
        float after = MaxDtBetween(_waveAt + 1f, fightEnd);
        float whole = MaxDtBetween(t0, fightEnd);
        pt.Check($"wave.{who}_first_second_500ms", first <= 0.5f, $"max frame wave..wave+1s={first * 1000:0.0} ms");
        pt.Check($"fight.{who}_after_wave1s_250ms", after <= 0.25f, $"max frame wave+1s..end={after * 1000:0.0} ms");
        pt.Note($"{who} whole fight window max (old check, observation)={whole * 1000:0.0} ms");
        LogLongFrames(pt, fightEnd);
        return after;
    }

    static void OnRender()
    {
        if (_pt == null || _runner == null || !_runner.IsRunning) return;
        if (!_runner.TryGetFusionStatistics(out FusionStatisticsManager m)) return;
        var s = m.CompleteSnapshot;
        S[0] += s.InBandwidth; S[1] += s.OutBandwidth; S[2] += s.InPackets; S[3] += s.OutPackets;
        S[4] += s.TimeResets; S[5] += s.Resimulations; S[6] += s.ForwardTicks;
        if (s.RoundTripTime > 0) _rtt = s.RoundTripTime;
        _statFrames++;
        if (s.TimeResets > 0) ResetLog.Add($"{_pt.Role} t={Time.realtimeSinceStartup:0.000} tick={_runner.Tick.Raw} phase=\"{_phase}\" resets={s.TimeResets}");
    }

    static float MaxDt(int i0, int i1)
    {
        float m = 0f;
        for (int i = Math.Max(0, i0); i <= i1 && i < FrameDt.Count; i++) m = Math.Max(m, FrameDt[i]);
        return m;
    }

    static float Percentile(List<float> sorted, double q) =>
        sorted.Count == 0 ? -1f : sorted[Math.Max(0, Math.Min(sorted.Count - 1, (int)Math.Ceiling(q * sorted.Count) - 1))];

    static float Median(List<float> values) => Percentile(values.OrderBy(v => v).ToList(), 0.5);

    static async Task PublishSafe(Playtest pt, string key, object value)
    {
        float deadline = Time.realtimeSinceStartup + 1f;
        while (true)
        {
            try { pt.Publish(key, value); return; }
            catch (IOException) { if (Time.realtimeSinceStartup >= deadline) throw; await Playtest.NextFrame(); }
        }
    }

    static async Task SignalSafe(Playtest pt, string name)
    {
        float deadline = Time.realtimeSinceStartup + 1f;
        while (true)
        {
            try { pt.Signal(name); return; }
            catch (IOException) { if (Time.realtimeSinceStartup >= deadline) throw; await Playtest.NextFrame(); }
        }
    }

    static async Task<string> ReadSafe(Playtest pt, string key)
    {
        float deadline = Time.realtimeSinceStartup + 1f;
        while (true)
        {
            try
            {
                string v = pt.Read(key);
                return string.IsNullOrEmpty(v) ? null : v;
            }
            catch (IOException) { if (Time.realtimeSinceStartup >= deadline) throw; await Playtest.NextFrame(); }
        }
    }

    static async Task<string> WaitValueSafe(Playtest pt, string key, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (true)
        {
            string v = await ReadSafe(pt, key);
            if (v != null || Time.realtimeSinceStartup >= deadline) return v;
            await Playtest.NextFrame();
        }
    }

    static List<EnemyNetworkEntityComponent> Enemies() =>
        Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    static bool ExecuteCheat(Playtest pt, string command, out string output)
    {
        var result = pt.Resolve<ICheatService>().ExecuteAsync(command, CancellationToken.None).GetAwaiter().GetResult();
        output = result.IsSuccess ? result.Value.Value?.ToString() : string.Join("; ", result.Errors.Select(error => error.ToString()));
        return result.IsSuccess;
    }

    // HP support (correction B) with refill accounting: runs in the Host's per-tick observer while the flag is on.
    static void KeepBothRefill()
    {
        if (HostP != null && !HostP.IsDead && HostP.Health < 100)
        {
            RefillHost += 100 - HostP.Health;
            var h = HostP.CombatHealth; h.Health = 100; HostP.SetCombatHealth(h);
        }
        if (ClientP != null && !ClientP.IsDead && ClientP.Health < 100)
        {
            RefillClient += 100 - ClientP.Health;
            var c = ClientP.CombatHealth; c.Health = 100; ClientP.SetCombatHealth(c);
        }
    }

    static void Track1(Track tr, PlayerNetworkEntityComponent p, int t)
    {
        if (p == null) return;
        bool hs = p.IsHitstunActive;
        if (hs && !tr.InHs)
        {
            tr.Entries++;
            if (tr.LastStart != int.MinValue) tr.MinGap = Math.Min(tr.MinGap, t - tr.LastStart);
            tr.LastStart = t;
        }
        tr.Run = hs ? tr.Run + 1 : 0;
        tr.MaxRun = Math.Max(tr.MaxRun, tr.Run);
        tr.InHs = hs;
    }

    static void DeadTick(PlayerNetworkEntityComponent p, DeadWatch w)
    {
        if (p == null || !p.IsDead) return;
        uint rx = p.CombatHitReaction.ReceivedHitId, cx = p.CombatHitReaction.ConfirmedHitId;
        if (w.Obj != p) { w.Obj = p; w.Seen = true; w.Rx = rx; w.Cx = cx; w.Ticks = 0; return; }
        w.Ticks++;
        if (rx != w.Rx || cx != w.Cx) w.Violations++;
    }

    static void Mono(string key, uint rx, uint cx)
    {
        if (LastCounters.TryGetValue(key, out var prev) && (rx < prev.rx || cx < prev.cx)) H5Decreases++;
        LastCounters[key] = (rx, cx);
    }

    static void OnTick()
    {
        if (_pt == null) return;
        int t = _runner.Tick.Raw;
        if (_support && _pt.IsHost) KeepBothRefill();
        if (_recording)
        {
            TickLog.Add((Time.realtimeSinceStartup, t));
            Track1(HostTrack, HostP, t);
            Track1(ClientTrack, ClientP, t);
        }
        if (!_track) return;
        DeadTick(HostP, HostWatch);
        DeadTick(ClientP, ClientWatch);
        if (HostP != null) Mono("P" + HostP.EntityId, HostP.CombatHitReaction.ReceivedHitId, HostP.CombatHitReaction.ConfirmedHitId);
        if (ClientP != null) Mono("P" + ClientP.EntityId, ClientP.CombatHitReaction.ReceivedHitId, ClientP.CombatHitReaction.ConfirmedHitId);
        if (Reg == null) return;
        foreach (var e in Enemies())
        {
            string k = e.EntityId.ToString();
            uint rx = e.CombatHitReaction.ReceivedHitId;
            if (_recording && LastRx.TryGetValue(k, out uint prev) && rx > prev && rx - prev > 2) H1Violations++;
            LastRx[k] = rx;
            if (!Seen.TryGetValue(k, out var r)) { r = new EnemyRec { FirstHp = e.Health, FirstRx = rx }; Seen[k] = r; }
            r.LastHp = e.Health; r.LastRx = rx;
            Mono("E" + k, rx, e.CombatHitReaction.ConfirmedHitId);
        }
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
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

    static async Task<ProbeRec> Probe(Playtest pt, PlayerNetworkEntityComponent p, float limit, float due)
    {
        _activity = "dodge probe";
        float s0 = Time.realtimeSinceStartup;
        await Settle(p, 3f);
        float settle = Time.realtimeSinceStartup - s0;
        var r = await DodgeProbe(pt, p, limit);
        _activity = "attack/wait";
        return new ProbeRec { Ok = r.ok, Settle = settle, Latency = r.latency, FromDue = Time.realtimeSinceStartup - due, FirstLost = r.firstLost, FirstState = r.firstState, Presses = r.presses };
    }

    static async Task<float> DodgeLimit(Playtest pt)
    {
        string c = await ReadSafe(pt, "rtt.client");
        double client = double.TryParse(c ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
        return 1.0f + (float)Math.Max(Math.Max(0, pt.Rtt), client);
    }

    static void ProbeCheck(Playtest pt, string id, string who, List<ProbeRec> probes, int minProbes)
    {
        int n = probes.Count, ok = probes.Count(r => r.Ok);
        var settles = probes.Select(r => r.Settle).ToList();
        var due = probes.Select(r => r.FromDue).ToList();
        float worst = n > 0 ? probes.Max(r => r.Latency) : -1f;
        pt.Check(id, n >= minProbes && ok == n,
            $"{who} probes={n} ok={ok} press latency worst={worst:0.00}s rtt_limit={(1.0f + (float)Math.Max(0, pt.Rtt)):0.000}s; " + string.Join(";", probes.Where(r => !r.Ok).Select(r => $"latency={r.Latency:0.00}s presses={r.Presses} first: {r.FirstState}")));
        pt.Note($"{who} probes (observation): settle max={(n > 0 ? settles.Max() : -1):0.000}s median={Median(settles):0.000}s; latency from due max={(n > 0 ? due.Max() : -1):0.000}s median={Median(due):0.000}s; " +
                $"first presses lost={probes.Count(r => r.FirstLost)}: " + string.Join(" | ", probes.Where(r => r.FirstLost).Select(r => r.FirstState)));
    }

    static async Task<Sel> SelectOwn(Playtest pt, PlayerNetworkEntityComponent own, int desired)
    {
        var r = new Sel();
        for (int i = 0; i < 6 && own.SelectedAttackIndex != desired; i++)
        {
            r.Taps++;
            int before = own.SelectedAttackIndex;
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            float until = Time.realtimeSinceStartup + 1.5f;
            while (own.SelectedAttackIndex == before && Time.realtimeSinceStartup < until) await Playtest.NextFrame();
        }
        float since = -1f, deadline = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (own.SelectedAttackIndex == desired)
            {
                if (since < 0f) since = Time.realtimeSinceStartup;
                if (Time.realtimeSinceStartup - since >= 1f) { r.Ok = true; break; }
            }
            else since = -1f;
            await Playtest.NextFrame();
        }
        r.Index = own.SelectedAttackIndex;
        return r;
    }

    static async Task<string> AgreeSelection(Playtest pt, string me, string peer, int hostIdx, int clientIdx)
    {
        float deadline = Time.realtimeSinceStartup + 12f, since = -1f, nextPub = 0f;
        string local = null, remote = null;
        string want = $"{hostIdx},{clientIdx}";
        while (Time.realtimeSinceStartup < deadline)
        {
            local = $"{HostP.SelectedAttackIndex},{ClientP.SelectedAttackIndex}";
            if (Time.realtimeSinceStartup >= nextPub)
            {
                nextPub = Time.realtimeSinceStartup + 0.1f;
                await PublishSafe(pt, "selview." + me, local);
                remote = await ReadSafe(pt, "selview." + peer);
            }
            bool ok = local == want && remote == local;
            if (ok) { if (since < 0f) since = Time.realtimeSinceStartup; if (Time.realtimeSinceStartup - since >= 1f) return $"ok view={local}"; }
            else since = -1f;
            await Playtest.NextFrame();
        }
        return $"fail local={local} peer={remote} want={want}";
    }

    static async Task<bool> Setup(Playtest pt)
    {
        if (!await pt.StartNetwork()) return false;
        await PublishSafe(pt, "pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        string hostPid = await WaitValueSafe(pt, "pid.host", 60f), clientPid = await WaitValueSafe(pt, "pid.client", 60f);
        if (hostPid == null || clientPid == null) { pt.Check("setup.player_ids", false, "player ids not published"); return false; }
        HostId = int.Parse(hostPid, CultureInfo.InvariantCulture);
        ClientId = int.Parse(clientPid, CultureInfo.InvariantCulture);
        bool ok = await pt.Until(() => PlayerOf(pt, HostId) != null && PlayerOf(pt, ClientId) != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok);
        if (!ok) return false;
        HostP = PlayerOf(pt, HostId); ClientP = PlayerOf(pt, ClientId);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        Match = pt.Resolve<IMatchController>();
        MatchC = UnityEngine.Object.FindFirstObjectByType<MatchComponent>();
        Window = UnityEngine.Object.FindFirstObjectByType<MatchWindowComponent>();
        pt.SetDebugTool("Cheats", true);
        return MatchC != null && Window != null;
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
        if (!await Setup(pt)) return;
        _pt = pt;
        _runner = pt.Runner;
        _probe = new GameObject("CASE-056 tick probe").AddComponent<TickProbe>();
        _probe.OnForwardTick = OnTick;
        pt.Runner.AddGlobal(_probe);
        try { _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 600); _gcOk = _gc.Valid; }
        catch { _gcOk = false; }
        Application.onBeforeRender += OnFrame;
        Application.onBeforeRender += OnRender;
        float fightStart = -1f, fightEnd = -1f;
        double[] s0 = null, s1 = null;
        try
        {
            if (pt.IsHost) await Host(pt, (s, e, a0, a1) => { fightStart = s; fightEnd = e; s0 = a0; s1 = a1; });
            else await Client(pt, (s, e, a0, a1) => { fightStart = s; fightEnd = e; s0 = a0; s1 = a1; });
        }
        finally
        {
            Application.onBeforeRender -= OnFrame;
            Application.onBeforeRender -= OnRender;
            if (fightEnd > fightStart && fightStart > 0f && s0 != null && s1 != null) WritePerf(pt, fightStart, fightEnd, s0, s1);
            else pt.Note("perf.json not written: the fight window did not complete");
            foreach (var line in ResetLog) pt.Note("TimeResets event: " + line);
            if (_gcOk) _gc.Dispose();
            _recording = false; _support = false; _track = false;
            pt.Pad.Neutral();
            pt.Check(pt.Role + ".tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
            pt.Runner.RemoveGlobal(_probe);
            UnityEngine.Object.Destroy(_probe.gameObject);
            _probe = null;
        }
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static string Line(string id, int hp, bool dead, uint rx, uint cx, string sel, bool inv, bool hs) =>
        $"{id}|{hp}|{dead}|{rx}|{cx}|{sel}|{inv}|{hs}";

    static string Table()
    {
        var lines = new List<string>();
        foreach (var p in new[] { HostP, ClientP })
            lines.Add(Line(p.EntityId.ToString(), p.Health, p.IsDead, p.CombatHitReaction.ReceivedHitId, p.CombatHitReaction.ConfirmedHitId,
                p.SelectedAttackIndex.ToString(CultureInfo.InvariantCulture), p.IsInvulnerable, p.IsHitstunActive));
        foreach (var e in Enemies())
            lines.Add(Line(e.EntityId.ToString(), e.Health, e.IsDead, e.CombatHitReaction.ReceivedHitId, e.CombatHitReaction.ConfirmedHitId, "-", false, e.IsHitstunActive));
        lines.Sort(StringComparer.Ordinal);
        return string.Join(";", lines);
    }

    static bool Quiet() =>
        HostP != null && ClientP != null && !HostP.IsHitstunActive && !ClientP.IsHitstunActive
        && (HostP.CurrentState == PlayerEntityState.Idle || HostP.CurrentState == PlayerEntityState.Locomotion)
        && (ClientP.CurrentState == PlayerEntityState.Idle || ClientP.CurrentState == PlayerEntityState.Locomotion)
        && !Enemies().Any(e => e.IsHitstunActive);

    static string DiffRows(string mine, string theirs, string mineName, string theirsName)
    {
        if (mine == null || theirs == null) return "no table from a peer";
        var a = mine.Split(';'); var b = theirs.Split(';');
        return $"{mineName}-only [{string.Join(" ; ", a.Except(b).Take(6))}] {theirsName}-only [{string.Join(" ; ", b.Except(a).Take(6))}]";
    }

    // Rest comparison (correction D): latch on agreement, signal, keep publishing until the peer's signal exists; deadline 25 s.
    static async Task<Agree> AgreeRest(Playtest pt, string me, string peer, bool isHost)
    {
        var a = new Agree();
        _activity = "rest publish";
        float deadline = Time.realtimeSinceStartup + 25f;
        bool latched = false;
        while (Time.realtimeSinceStartup < deadline)
        {
            a.Rounds++;
            if (isHost && !latched) foreach (var e in Enemies()) e.ChangeState(EnemyBehaviourStateType.Disabled);
            string mine = Table();
            ExecuteCheat(pt, "match_digest", out string digest);
            int count = Enemies().Count;
            bool quiet = Quiet();
            string stamp = $"t={Time.realtimeSinceStartup:0.000}s tick={_runner.Tick.Raw}";
            await PublishSafe(pt, "table." + me, mine);
            await PublishSafe(pt, "digest." + me, digest);
            await PublishSafe(pt, "count." + me, count);
            await PublishSafe(pt, "quiet." + me, quiet ? "1" : "0");
            await PublishSafe(pt, "tabletime." + me, stamp);
            a.Mine = mine; a.Digest = digest; a.Count = count; a.Stamp = stamp;
            a.Theirs = await ReadSafe(pt, "table." + peer);
            a.TheirsDigest = await ReadSafe(pt, "digest." + peer);
            string tc = await ReadSafe(pt, "count." + peer), tq = await ReadSafe(pt, "quiet." + peer);
            a.TheirsCount = int.TryParse(tc, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c2) ? c2 : -1;
            a.TheirsStamp = await ReadSafe(pt, "tabletime." + peer);
            bool mineAgreed = a.Theirs != null && a.Theirs == mine && a.TheirsDigest == digest && a.TheirsCount == count && quiet && tq == "1";
            if (!latched && mineAgreed)
            {
                latched = true;
                a.LatchedStamp = stamp;
                a.LatchDigest = digest;
                a.LatchPeerDigest = a.TheirsDigest;
                await SignalSafe(pt, "rest.agreed." + me);
            }
            if (latched && await pt.WaitSignal("rest.agreed." + peer, 0.01f)) { a.Agreed = true; break; }
            await pt.Seconds(0.5f);
        }
        a.Diff = a.Agreed ? "" : DiffRows(a.Mine, a.Theirs, me, peer);
        if (a.Digest == null || a.TheirsDigest == null || a.Digest != a.TheirsDigest)
            pt.Note($"{me} last round digest (not the latched one): own={a.Digest ?? "null"} | peer={a.TheirsDigest ?? "null"}");
        return a;
    }

    static string AgreeText(Agree a, string me, string peer) =>
        $"rounds={a.Rounds} {me} table {a.Stamp} (latched {a.LatchedStamp ?? "-"}), {peer} table {a.TheirsStamp ?? "-"}, enemies {me}={a.Count} {peer}={a.TheirsCount}";

    static async Task Host(Playtest pt, Action<float, float, double[], double[]> fight)
    {
        // Selection: both Spin (index 1), before match_start (correction C).
        _phase = "selection";
        float selFrom = FrameAt.Count;
        var sel = await SelectOwn(pt, HostP, 1);
        pt.Check("select.host_spin", sel.Ok, $"taps={sel.Taps} index={sel.Index}");
        string agreed = await AgreeSelection(pt, "host", "client", 1, 1);
        pt.Check("select.both_spin_agreed", agreed.StartsWith("ok"), agreed);
        string clientSel = await WaitValueSafe(pt, "sel.report.client", 60f);
        pt.Note($"selection (Host, observation): host taps={sel.Taps} longest frame={MaxDt((int)selFrom, FrameAt.Count - 1) * 1000:0.0} ms; client: {clientSel}");
        await SignalSafe(pt, "sel.host.ok");

        // Wave 24; HP support on from before the wave until the defeat step (correction B).
        _phase = "wave";
        _track = true; _support = true;
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        _waveAt = Time.realtimeSinceStartup;
        _activity = "wave call";
        pt.Check("wave24.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 24 3", out string w), w);
        _activity = "wait";
        bool twentyFour = await pt.Until(() => Enemies().Count == 24, 3f);
        pt.Check("wave24.host_24", twentyFour, $"enemies={Enemies().Count}");
        await SignalSafe(pt, "wave");

        // Fight 30 s: both attack and probe Dodge on their own pads.
        _phase = "fight";
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 3f;
        LastRx.Clear(); H1Violations = 0; HostTrack.Reset(); ClientTrack.Reset(); TickLog.Clear();
        double[] s0 = (double[])S.Clone();
        int hpH0 = HostP.Health, hpC0 = ClientP.Health, rfH0 = RefillHost, rfC0 = RefillClient;
        uint rxH0 = HostP.CombatHitReaction.ReceivedHitId, rxC0 = ClientP.CombatHitReaction.ReceivedHitId;
        _recording = true;
        await SignalSafe(pt, "fight.go");
        var probes = new List<ProbeRec>();
        while (Time.realtimeSinceStartup - t0 < 30f)
        {
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f);
            if (Time.realtimeSinceStartup >= nextProbe && !HostP.IsDead)
            {
                float due = nextProbe;
                nextProbe = Time.realtimeSinceStartup + 3f;
                probes.Add(await Probe(pt, HostP, await DodgeLimit(pt), due));
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        _recording = false;
        double[] s1 = (double[])S.Clone();
        pt.Pad.Neutral();
        await SignalSafe(pt, "host.fight.done");
        ProbeCheck(pt, "fight.dodge_probes_host", "Host", probes, 5);

        FightFrameChecks(pt, "host", t0, fightEnd);
        var clientFight = (await WaitValueSafe(pt, "client.fight", 60f) ?? "").Split('|');
        pt.Check("fight.client_summary", clientFight.Length == 4 && clientFight[1] == "ok" && float.TryParse(clientFight[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float cMax) && cMax <= 0.25f,
            "client: " + string.Join("|", clientFight));

        var secTicks = new List<int>();
        for (float a = t0; a + 1f <= fightEnd; a += 1f) secTicks.Add(TickLog.Count(x => x.t >= a && x.t < a + 1f));
        pt.Check("fight.host_ticks_ge_54_per_s", secTicks.Count > 0 && secTicks.All(v => v >= 54), "forward ticks per 1 s window: " + string.Join(",", secTicks));
        pt.Check("fight.hitstun_run_le_16", HostTrack.MaxRun <= 16 && ClientTrack.MaxRun <= 16, $"host player run={HostTrack.MaxRun} client player run={ClientTrack.MaxRun}");
        pt.Check("fight.hitstun_gap_ge_60", HostTrack.MinGap >= 60 && ClientTrack.MinGap >= 60,
            $"host entries={HostTrack.Entries} min gap={(HostTrack.MinGap == int.MaxValue ? -1 : HostTrack.MinGap)}; client entries={ClientTrack.Entries} min gap={(ClientTrack.MinGap == int.MaxValue ? -1 : ClientTrack.MinGap)}");
        pt.Check("fight.hit_uniqueness_H1", H1Violations == 0, $"violations={H1Violations} (per tick growth above 2)");

        // H3 (correction E): every enemy seen since the wave; first and last observation.
        int hit = 0; var bad = new List<string>();
        foreach (var kv in Seen)
        {
            var rec = kv.Value;
            int n = (int)(rec.LastRx - rec.FirstRx);
            if (n > 0) hit++;
            if (rec.LastHp != Math.Max(0, rec.FirstHp - 8 * n)) bad.Add($"{kv.Key}:first={rec.FirstHp} n={n} last={rec.LastHp}");
        }
        pt.Check("fight.enemy_hp_formula_H3", hit > 0 && bad.Count == 0, $"enemies seen={Seen.Count} hit={hit} mismatches={bad.Count} {string.Join(",", bad.Take(5))}");

        // P-6 for the players (Host view): lost HP plus refills = 5 per received hit.
        int lostH = hpH0 - HostP.Health + (RefillHost - rfH0), hitsH = (int)(HostP.CombatHitReaction.ReceivedHitId - rxH0);
        int lostC = hpC0 - ClientP.Health + (RefillClient - rfC0), hitsC = (int)(ClientP.CombatHitReaction.ReceivedHitId - rxC0);
        pt.Check("fight.player_5_per_hit_P6", lostH == 5 * hitsH && lostC == 5 * hitsC,
            $"host lost+refill={lostH} hits={hitsH}; client lost+refill={lostC} hits={hitsC}");
        fight(t0, fightEnd, s0, s1);

        // Rest: AI off, the tables are compared when the set is stable.
        _phase = "rest";
        var ag = await AgreeRest(pt, "host", "client", true);
        pt.Check("rest.tables_equal_stable", ag.Agreed, $"{AgreeText(ag, "host", "client")} rows: {ag.Diff}");
        pt.Check("rest.digest_equal", ag.Agreed && ag.LatchDigest != null && ag.LatchDigest == ag.LatchPeerDigest, $"latched host={ag.LatchDigest} | latched client={ag.LatchPeerDigest}");
        if (!ag.Agreed) { await SignalSafe(pt, "host.abort"); return; }

        // Defeat both on the Host. HP support ends here.
        _phase = "defeat";
        _support = false;
        for (int i = 0; i < 40 && !(HostP.IsDead && ClientP.IsDead); i++)
        {
            if (!HostP.IsDead) HostP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            if (!ClientP.IsDead) ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 2f);
        bool drawn = await pt.Until(() => Window.IsDrawn, 2f);
        pt.Check("defeat.host_state_window", defeated && drawn && Window.IsOpen, $"state={Match.State} open={Window.IsOpen} drawn={Window.IsDrawn}");
        await SignalSafe(pt, "host.defeated");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        pt.Check("defeat.host_no_growth_8s", MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Check("h4.host_view_dead_players_frozen", HostWatch.Seen && ClientWatch.Seen && HostWatch.Violations == 0 && ClientWatch.Violations == 0,
            $"host dead ticks={HostWatch.Ticks} changes={HostWatch.Violations}; client dead ticks={ClientWatch.Ticks} changes={ClientWatch.Violations}");
        string noGrowth = await WaitValueSafe(pt, "client.noGrowth", 30f);
        pt.Check("defeat.client_no_growth_8s", noGrowth == "ok", "client report " + noGrowth);

        // Restart under load; the players are re-created (DEC-006). Tracking ends before the restart.
        _track = false;
        _activity = "restart call";
        float rs = Time.realtimeSinceStartup;
        bool restartOk = ExecuteCheat(pt, "match_restart", out string r);
        float re = Time.realtimeSinceStartup;
        _activity = "wait";
        pt.Check("restart.cheat_ok", restartOk, r);
        float restartFrame = FrameMaxAround(rs, re);
        pt.Check("restart.frame_500ms", restartFrame <= 0.5f, $"restart call={(re - rs) * 1000:0} ms; max frame around the call={restartFrame * 1000:0.0} ms");
        bool clean = await pt.Until(() =>
        {
            var h = PlayerOf(pt, HostId); var c = PlayerOf(pt, ClientId);
            if (h == null || c == null || h.IsDead || c.IsDead) return false;
            HostP = h; ClientP = c;
            return Enemies().Count == 0 && Match.State == MatchState.Waiting;
        }, 5f);
        pt.Check("restart.enemies_0_players_alive", clean, $"enemies={Enemies().Count} state={Match.State}");
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        await PublishSafe(pt, "digest2.host", d2);
        await SignalSafe(pt, "host.restart.digest");
        await pt.WaitSignal("client.digest2", 60f);
        string d2c = await WaitValueSafe(pt, "digest2.client", 30f);
        pt.Check("restart.digest_clean_both", d2 != null && d2 == d2c && d2.Contains("players 2 (alive 2, dead 0)") && d2.Contains("enemies 0 (alive 0, dead 0)"),
            $"host={d2} | client={d2c}");
        pt.Check("h5.host_counters_never_decrease", H5Decreases == 0, $"decreases={H5Decreases}");
        await SignalSafe(pt, "host.done");
        await pt.WaitSignal("client.done", 60f);
    }

    static async Task Client(Playtest pt, Action<float, float, double[], double[]> fight)
    {
        // Selection: both Spin (index 1), before match_start (correction C).
        _phase = "selection";
        float selFrom = FrameAt.Count;
        var sel = await SelectOwn(pt, ClientP, 1);
        pt.Check("select.client_spin", sel.Ok, $"taps={sel.Taps} index={sel.Index}");
        string agreed = await AgreeSelection(pt, "client", "host", 1, 1);
        pt.Check("select.both_spin_agreed", agreed.StartsWith("ok"), agreed);
        await PublishSafe(pt, "sel.report.client", $"taps={sel.Taps} ok={sel.Ok} index={sel.Index} longest frame={MaxDt((int)selFrom, FrameAt.Count - 1) * 1000:0.0} ms");
        await SignalSafe(pt, "sel.client.ok");
        await pt.WaitSignal("sel.host.ok", 60f);

        await pt.WaitSignal("wave", 60f);
        _waveAt = Time.realtimeSinceStartup;
        _phase = "wave";
        _track = true;
        bool count = await pt.Until(() => Enemies().Count == 24, 5f);
        pt.Check("wave24.client_24", count, $"enemies={Enemies().Count}");
        await pt.Until(() => Match.State == MatchState.Running, 3f);

        // Fight 30 s: attack every 0.7 s and Dodge probe every 3 s; the client's fight window (F1, F3).
        _phase = "fight";
        await pt.WaitSignal("fight.go", 60f);
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 3f;
        double[] s0 = (double[])S.Clone();
        _recording = true;
        var probes = new List<ProbeRec>();
        var pad = pt.Pad;
        while (Time.realtimeSinceStartup - t0 < 30f)
        {
            await PublishSafe(pt, "rtt.client", pt.Rtt);
            await pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f);
            if (Time.realtimeSinceStartup >= nextProbe && !ClientP.IsDead)
            {
                float due = nextProbe;
                nextProbe = Time.realtimeSinceStartup + 3f;
                probes.Add(await Probe(pt, ClientP, await DodgeLimit(pt), due));
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        _recording = false;
        double[] s1 = (double[])S.Clone();
        pad.Neutral();
        float cMax = FightFrameChecks(pt, "client", t0, fightEnd);
        int okP = probes.Count(r => r.Ok);
        bool okProbes = probes.Count >= 5 && okP == probes.Count;
        double resetsFight = s1[4] - s0[4];
        await PublishSafe(pt, "client.fight", $"{cMax.ToString("0.####", CultureInfo.InvariantCulture)}|{(okProbes ? "ok" : "fail")}|{probes.Select(r => r.Latency).DefaultIfEmpty(0f).Max().ToString("0.00", CultureInfo.InvariantCulture)}|{resetsFight.ToString("0", CultureInfo.InvariantCulture)}");
        ProbeCheck(pt, "fight.dodge_probes_client", "Client", probes, 5);
        double maxResets = pt.NetworkProfile == "poor" ? 1 : 0;
        pt.Check("fight.client_time_resets_F3", resetsFight <= maxResets, $"TimeResets in fight={resetsFight:0} limit={maxResets}");
        fight(t0, fightEnd, s0, s1);

        await pt.WaitSignal("host.fight.done", 60f);
        _phase = "rest";
        var ag = await AgreeRest(pt, "client", "host", false);
        pt.Check("rest.client_agrees_with_host", ag.Agreed && ag.LatchDigest != null && ag.LatchDigest == ag.LatchPeerDigest, $"{AgreeText(ag, "client", "host")} latched digest client={ag.LatchDigest} | host={ag.LatchPeerDigest} rows: {ag.Diff}");
        if (!ag.Agreed) { await pt.WaitSignal("host.abort", 120f); await SignalSafe(pt, "client.done"); return; }

        // Defeat on the Host: the client's window is not drawn and nothing grows for 8 s.
        _phase = "defeat";
        await pt.WaitSignal("host.defeated", 60f);
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 3f);
        pt.Check("defeat.client_state_window", defeated && !Window.IsDrawn, $"state={Match.State} window drawn={Window.IsDrawn}");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        bool noGrowth = MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0;
        pt.Check("defeat.client_no_growth_8s", noGrowth, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Check("h4.client_view_dead_client_frozen", ClientWatch.Seen && ClientWatch.Violations == 0,
            $"dead ticks={ClientWatch.Ticks} changes={ClientWatch.Violations}");
        await PublishSafe(pt, "client.noGrowth", noGrowth ? "ok" : "fail");

        // Restart: tracking ends before the restart.
        _track = false;
        await pt.WaitSignal("host.restart.digest", 60f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        await PublishSafe(pt, "digest2.client", d2);
        await SignalSafe(pt, "client.digest2");
        pt.Check("h5.client_counters_never_decrease", H5Decreases == 0, $"decreases={H5Decreases}");
        await pt.WaitSignal("host.done", 60f);
        await SignalSafe(pt, "client.done");
    }

    static void WritePerf(Playtest pt, float a, float b, double[] s0, double[] s1)
    {
        var inv = CultureInfo.InvariantCulture;
        var idx = Enumerable.Range(0, FrameDt.Count).Where(i => FrameAt[i] >= a && FrameAt[i] <= b).ToList();
        var dts = idx.Select(i => FrameDt[i]).OrderBy(d => d).ToList();
        var gcs = idx.Select(i => FrameGc[i]).Where(g => g >= 0f).OrderBy(g => g).ToList();
        double sec = Math.Max(0.001, b - a);
        string Rate(int k) => ((s1[k] - s0[k]) / sec).ToString("0.0", inv);
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"case\": \"CASE-056\", \"role\": \"{pt.Role}\", \"network_profile\": \"{pt.NetworkProfile}\", \"fight_s\": {sec.ToString("0.0", inv)},\n");
        sb.Append($"  \"frame_ms\": {{ \"p50\": {(Percentile(dts, 0.5) * 1000).ToString("0.0", inv)}, \"p95\": {(Percentile(dts, 0.95) * 1000).ToString("0.0", inv)}, \"p99\": {(Percentile(dts, 0.99) * 1000).ToString("0.0", inv)}, \"max\": {(dts.Count > 0 ? dts[dts.Count - 1] * 1000 : -1).ToString("0.0", inv)} }},\n");
        sb.Append($"  \"frames_over_50ms\": {dts.Count(d => d > 0.05f)}, \"frames_over_100ms\": {dts.Count(d => d > 0.1f)}, \"frames_over_250ms\": {dts.Count(d => d > 0.25f)},\n");
        sb.Append($"  \"gc_bytes_per_frame_median\": {(gcs.Count > 0 ? Percentile(gcs, 0.5).ToString("0", inv) : "\"unavailable\"")},\n");
        sb.Append($"  \"fusion\": {{ \"in_bandwidth_bytes_per_s\": {Rate(0)}, \"out_bandwidth_bytes_per_s\": {Rate(1)}, \"in_packets_per_s\": {Rate(2)}, \"out_packets_per_s\": {Rate(3)}, \"time_resets\": {(s1[4] - s0[4]).ToString("0", inv)}, \"resimulations_per_s\": {Rate(5)}, \"forward_ticks_per_s\": {Rate(6)}, \"rtt_s\": {_rtt.ToString("0.000", inv)} }}\n");
        sb.Append("}\n");
        string dir = Path.Combine(pt.EvidenceDirectory, pt.Role);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "perf.json"), sb.ToString(), Encoding.UTF8);
        pt.Note($"{pt.Role} perf.json: frame p95={Percentile(dts, 0.95) * 1000:0.0} ms max={(dts.Count > 0 ? dts[dts.Count - 1] * 1000 : -1):0.0} ms; fusion in={Rate(0)} B/s out={Rate(1)} B/s resets={s1[4] - s0[4]:0} resim/s={Rate(5)} fwd/s={Rate(6)} rtt={_rtt:0.000}s gc median={(gcs.Count > 0 ? Percentile(gcs, 0.5).ToString("0", inv) : "n/a")} B");
    }
}
