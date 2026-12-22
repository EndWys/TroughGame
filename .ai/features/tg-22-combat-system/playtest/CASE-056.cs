// MS-05 CASE-056 (FEAT-018 N5: two-peer mass combat, Host + Client, standard: ideal and poor; DEC-008 P-2, P-4..P-7). Fresh session.
// Level I1 on both peers (virtual gamepads: RightShoulder -> Spin, West = Attack, South = Dodge, stick) and I3 on the Host (wave, HP
// support of both players from the wave on, direct damage to kill both, Restart). Each peer writes <evidence>/<role>/perf.json and stats.json.
// r2 (Milestone Rework attempt 1 re-run), corrections:
//  1. Ticks come from a SimulationBehaviour observer (FixedUpdateNetwork) on each peer; its Ticks must be > 0. On the Host the same observer
//     runs the per-tick checks: Hitstun run (C1) and gap (C2) per player, and hit uniqueness per tick (H1: the growth of each enemy's
//     ReceivedHitId per forward tick is at most 2, one per attacker in Active; both players attack with Spin).
//  3. Dodge probes: stick held right, South re-pressed about every 0.1 s until Dodge starts; the limit (1.0 s + RTT on poor) is measured from
//     the FIRST press. Lost first presses and the state at that moment are reported. The Host's limit uses the client's published RTT.
//  4. Rest comparison: only when the set is stable (equal tables and counts, no hitstun, players Idle or Locomotion), both peers publish
//     until both agree (deadline 25 s); a disagreement prints the differing rows.
//  5. Fusion statistics on both peers (fight window: InBandwidth, OutBandwidth, InPackets, OutPackets, TimeResets, Resimulations,
//     ForwardTicks; RTT). GC per frame from the profiler recorder (attention only; the per-tick Host check allocates, so GC includes it).
// Expected:
//  - enemy_spawn_wave 24 3 on the Host: 24 enemies on both peers (8 Dash); both players select Spin (index 1) and see each other's index.
//  - 30 s fight: both players attack every ~0.7 s and probe Dodge every 3 s (Dodge starts within 1.0 s + RTT of the first press).
//    F1: no rendered frame > 250 ms on either peer during the fight. F2: Host forward ticks >= 54 in every 1 s window (ticks 60/s).
//    F3: client TimeResets 0 on ideal, <= 1 on poor (fight window). C1: Hitstun run <= 16 ticks per player. C2: gap between Hitstun entries
//    >= 60 ticks. H1: per tick each enemy's ReceivedHitId grows by at most 2. H3: at the end of the fight each enemy's HP = max(0, 50 - 8 * hits
//    since the wave) (Host; Spin = 8 damage).
//  - Rest (Host disables the AI): the per-entity table and the match_digest are equal on both peers when the set is stable.
//  - Defeat of both players on the Host: Defeated on both; the Host window IsOpen and IsDrawn; the client window not drawn; no growth
//    of spawned or enemy counts for 8 s on either peer.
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
    // Forward-tick observer: FixedUpdateNetwork runs before the entities simulate, so at tick T it sees the state after T-1.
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
        public int Run, MaxRun, Entries, LastStart, MinGap;
        public void Reset() { InHs = false; Run = 0; MaxRun = 0; Entries = 0; LastStart = int.MinValue; MinGap = int.MaxValue; }
    }

    sealed class Agree
    {
        public string Mine, Theirs, Digest, TheirsDigest, Diff = "";
        public int Rounds, Count, TheirsCount;
        public bool Agreed;
    }

    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>(), FrameGc = new List<float>();
    static readonly List<(float t, int tick)> TickLog = new List<(float t, int tick)>();
    static readonly Dictionary<string, (int hp, uint rx)> HpAtWave = new Dictionary<string, (int hp, uint rx)>();
    static readonly Dictionary<string, uint> LastRx = new Dictionary<string, uint>();
    static readonly Track HostTrack = new Track(), ClientTrack = new Track();
    // Fusion sums: 0 InBandwidth, 1 OutBandwidth, 2 InPackets, 3 OutPackets, 4 TimeResets, 5 Resimulations, 6 ForwardTicks.
    static readonly double[] S = new double[7];
    static float _rtt = -1f;
    static int _statFrames, H1Violations;
    static ProfilerRecorder _gc;
    static bool _gcOk;
    static Playtest _pt;
    static TickProbe _probe;
    static bool _recording;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static IEnemySpawner Spawner;
    static MatchWindowComponent Window;
    static int HostId, ClientId;

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
        FrameGc.Add(_gcOk ? (float)_gc.LastValue : -1f);
    }

    static void OnRender()
    {
        if (_pt == null || _pt.Runner == null) return;
        if (!_pt.Runner.TryGetFusionStatistics(out FusionStatisticsManager m)) return;
        var s = m.CompleteSnapshot;
        S[0] += s.InBandwidth; S[1] += s.OutBandwidth; S[2] += s.InPackets; S[3] += s.OutPackets;
        S[4] += s.TimeResets; S[5] += s.Resimulations; S[6] += s.ForwardTicks;
        if (s.RoundTripTime > 0) _rtt = s.RoundTripTime;
        _statFrames++;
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

    static void OnTick()
    {
        if (!_recording || _pt == null) return;
        int t = _pt.Runner.Tick.Raw;
        TickLog.Add((Time.realtimeSinceStartup, t));
        Track1(HostTrack, HostP, t);
        Track1(ClientTrack, ClientP, t);
        if (Reg == null) return;
        foreach (var e in Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>())
        {
            string k = e.EntityId.ToString();
            uint rx = e.CombatHitReaction.ReceivedHitId;
            if (LastRx.TryGetValue(k, out uint prev) && rx > prev && rx - prev > 2) H1Violations++;
            LastRx[k] = rx;
        }
    }

    static List<EnemyNetworkEntityComponent> Enemies() =>
        Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    static bool ExecuteCheat(Playtest pt, string command, out string output)
    {
        var result = pt.Resolve<ICheatService>().ExecuteAsync(command, CancellationToken.None).GetAwaiter().GetResult();
        output = result.IsSuccess
            ? result.Value.Value?.ToString()
            : string.Join("; ", result.Errors.Select(error => error.ToString()));
        return result.IsSuccess;
    }

    static void KeepBoth()
    {
        foreach (var p in new[] { HostP, ClientP })
        {
            if (p == null || p.IsDead || p.Health >= 100) continue;
            var h = p.CombatHealth;
            h.Health = 100;
            p.SetCombatHealth(h);
        }
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    // Dodge probe (correction 3): stick right; South re-pressed about every 0.1 s until Dodge starts; limit from the FIRST press.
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

    static float RttLimit(Playtest pt)
    {
        double client = double.TryParse(pt.Read("rtt.client") ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture, out double c) ? c : 0;
        return (float)Math.Max(Math.Max(0, pt.Rtt), client);
    }

    static float Percentile(List<float> sorted, double q) =>
        sorted.Count == 0 ? -1f : sorted[Math.Max(0, Math.Min(sorted.Count - 1, (int)Math.Ceiling(q * sorted.Count) - 1))];

    // Perf and statistics of the fight window of this peer (attention only, DEC-008 P-7).
    static void WritePerf(Playtest pt, float a, float b, double[] s0, double[] s1, string extra)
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
        sb.Append($"  \"fusion\": {{ \"in_bandwidth_bytes_per_s\": {Rate(0)}, \"out_bandwidth_bytes_per_s\": {Rate(1)}, \"in_packets_per_s\": {Rate(2)}, \"out_packets_per_s\": {Rate(3)}, \"time_resets\": {(s1[4] - s0[4]).ToString("0", inv)}, \"resimulations_per_s\": {Rate(5)}, \"forward_ticks_per_s\": {Rate(6)}, \"rtt_s\": {_rtt.ToString("0.000", inv)} }},\n");
        sb.Append(extra);
        sb.Append("}\n");
        string dir = Path.Combine(pt.EvidenceDirectory, pt.Role);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "perf.json"), sb.ToString(), Encoding.UTF8);
        pt.Note($"{pt.Role} perf.json: frame p95={Percentile(dts, 0.95) * 1000:0.0} ms max={(dts.Count > 0 ? dts[dts.Count - 1] * 1000 : -1):0.0} ms; fusion in={Rate(0)} B/s out={Rate(1)} B/s resets={s1[4] - s0[4]:0} resim/s={Rate(5)} fwd/s={Rate(6)} rtt={_rtt:0.000}s gc median={(gcs.Count > 0 ? Percentile(gcs, 0.5).ToString("0", inv) : "n/a")} B");
    }

    static async Task<bool> Setup(Playtest pt)
    {
        if (!await pt.StartNetwork()) return false;
        pt.Publish("pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        HostId = int.Parse(await pt.WaitValue("pid.host"), CultureInfo.InvariantCulture);
        ClientId = int.Parse(await pt.WaitValue("pid.client"), CultureInfo.InvariantCulture);
        bool ok = await pt.Until(() => PlayerOf(pt, HostId) != null && PlayerOf(pt, ClientId) != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok);
        if (!ok) return false;
        HostP = PlayerOf(pt, HostId); ClientP = PlayerOf(pt, ClientId);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        Match = pt.Resolve<IMatchController>();
        MatchC = Object.FindFirstObjectByType<MatchComponent>();
        Spawner = pt.Resolve<IEnemySpawner>();
        Window = Object.FindFirstObjectByType<MatchWindowComponent>();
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
        _probe = new GameObject("CASE-056 tick probe").AddComponent<TickProbe>();
        _probe.OnForwardTick = OnTick;
        pt.Runner.AddGlobal(_probe);
        try { _gc = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 600); _gcOk = _gc.Valid; }
        catch { _gcOk = false; }
        Application.onBeforeRender += OnFrame;
        Application.onBeforeRender += OnRender;
        float fightStart = -1f, fightEnd = -1f;
        double[] s0 = null, s1 = null; string extra = "";
        try
        {
            if (pt.IsHost) await Host(pt, (s, e, a0, a1, extra0) => { fightStart = s; fightEnd = e; s0 = a0; s1 = a1; extra = extra0; });
            else await Client(pt, (s, e, a0, a1, extra0) => { fightStart = s; fightEnd = e; s0 = a0; s1 = a1; extra = extra0; });
        }
        finally
        {
            Application.onBeforeRender -= OnFrame;
            Application.onBeforeRender -= OnRender;
            if (fightEnd > fightStart && fightStart > 0f && s0 != null && s1 != null) WritePerf(pt, fightStart, fightEnd, s0, s1, extra);
            else pt.Note("perf.json not written: the fight window did not complete");
            if (_gcOk) _gc.Dispose();
            _recording = false;
            pt.Pad.Neutral();
            pt.Check(pt.Role + ".tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
            pt.Runner.RemoveGlobal(_probe);
            Object.Destroy(_probe.gameObject);
            _probe = null;
        }
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static string Table()
    {
        var lines = new List<string>();
        foreach (var p in new[] { HostP, ClientP })
            lines.Add($"{p.EntityId}|{p.Health}|{p.IsDead}|{p.CombatHitReaction.ReceivedHitId}|{p.CombatHitReaction.ConfirmedHitId}|{p.SelectedAttackIndex}|{p.IsInvulnerable}|{p.IsHitstunActive}");
        foreach (var e in Enemies())
            lines.Add($"{e.EntityId}|{e.Health}|{e.IsDead}|{e.CombatHitReaction.ReceivedHitId}|{e.CombatHitReaction.ConfirmedHitId}|-|false|{e.IsHitstunActive}");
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

    // Rest comparison (correction 4), as in CASE-054: publish until both agree on a quiet, stable set; the Host keeps the AI disabled.
    static async Task<Agree> AgreeRest(Playtest pt, string me, string peer, bool isHost)
    {
        var a = new Agree();
        float deadline = Time.realtimeSinceStartup + 25f;
        while (Time.realtimeSinceStartup < deadline)
        {
            a.Rounds++;
            if (isHost) foreach (var e in Enemies()) e.ChangeState(EnemyBehaviourStateType.Disabled);
            a.Mine = Table();
            ExecuteCheat(pt, "match_digest", out string digest);
            a.Digest = digest;
            a.Count = Enemies().Count;
            bool quiet = Quiet();
            pt.Publish("table." + me, a.Mine);
            pt.Publish("digest." + me, digest);
            pt.Publish("count." + me, a.Count);
            pt.Publish("quiet." + me, quiet ? "1" : "0");
            a.Theirs = pt.Read("table." + peer);
            a.TheirsDigest = pt.Read("digest." + peer);
            string theirsCount = pt.Read("count." + peer), theirsQuiet = pt.Read("quiet." + peer);
            a.TheirsCount = int.TryParse(theirsCount, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tc) ? tc : -1;
            bool mineAgreed = a.Theirs != null && a.Theirs == a.Mine && a.TheirsDigest == digest && a.TheirsCount == a.Count && quiet && theirsQuiet == "1";
            pt.Publish("agreed." + me, mineAgreed ? "1" : "0");
            if (mineAgreed && pt.Read("agreed." + peer) == "1") { a.Agreed = true; break; }
            await pt.Seconds(0.5f, _ => KeepBoth());
        }
        a.Diff = a.Agreed ? "" : DiffRows(a.Mine, a.Theirs, me, peer);
        return a;
    }

    static double[] SnapS() => (double[])S.Clone();

    static async Task Host(Playtest pt, Action<float, float, double[], double[], string> fight)
    {
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("wave24.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 24 3", out string w), w);
        pt.Signal("wave");
        bool twentyFour = await pt.Until(() => { KeepBoth(); return Enemies().Count == 24; }, 3f);
        pt.Check("wave24.host_24", twentyFour, $"enemies={Enemies().Count}");
        foreach (var e in Enemies()) HpAtWave[e.EntityId.ToString()] = (e.Health, e.CombatHitReaction.ReceivedHitId);
        pt.Check("spin.client_done", await pt.WaitSignal("client.spin", 60f), "client did not select Spin");
        bool spin = false;
        for (int i = 0; i < 2 && !spin; i++)
        {
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            spin = await pt.Until(() => HostP.SelectedAttackIndex == 1 && ClientP.SelectedAttackIndex == 1, 2f);
        }
        pt.Check("spin.both_selected_replica", spin, $"host={HostP.SelectedAttackIndex} client(replica)={ClientP.SelectedAttackIndex}");

        // Fight 30 s: both attack and probe Dodge on their own pads; HP support on the Host from the wave on.
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 3f;
        LastRx.Clear(); H1Violations = 0; HostTrack.Reset(); ClientTrack.Reset(); TickLog.Clear();
        double[] s0 = SnapS();
        _recording = true;
        pt.Signal("fight.go");
        int probes = 0, ok = 0; float worst = 0f; int lost = 0; var lostStates = new List<string>();
        while (Time.realtimeSinceStartup - t0 < 30f)
        {
            KeepBoth();
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f, _ => KeepBoth());
            if (Time.realtimeSinceStartup >= nextProbe && !HostP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 3f;
                await Settle(HostP, 3f);
                probes++;
                var pr = await DodgeProbe(pt, HostP, 1.0f + RttLimit(pt));
                worst = Math.Max(worst, pr.latency);
                if (pr.ok) ok++;
                if (pr.firstLost) { lost++; lostStates.Add(pr.firstState); }
                await Settle(HostP, 3f);
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        _recording = false;
        double[] s1 = SnapS();
        pt.Signal("host.fight.done");
        pt.Pad.Neutral();
        pt.Check("fight.dodge_probes_host", probes >= 5 && ok == probes,
            $"probes={probes} ok={ok} worst={worst:0.00}s rtt_limit={RttLimit(pt):0.000}s first presses lost={lost} [{string.Join(" | ", lostStates)}]");

        float hostMax = FrameDt.Where((d, i) => FrameAt[i] >= t0 && FrameAt[i] <= fightEnd).DefaultIfEmpty(0f).Max();
        pt.Check("fight.host_max_frame_250ms", hostMax <= 0.25f, $"max={hostMax * 1000:0.0} ms");
        var clientFight = (await pt.WaitValue("client.fight", 60f) ?? "").Split('|');
        pt.Check("fight.client_summary", clientFight.Length == 4 && clientFight[1] == "ok" && float.TryParse(clientFight[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float cMax) && cMax <= 0.25f,
            string.Join("|", clientFight));

        var secTicks = new List<int>();
        for (float a = t0; a + 1f <= fightEnd; a += 1f) secTicks.Add(TickLog.Count(x => x.t >= a && x.t < a + 1f));
        pt.Check("fight.host_ticks_ge_54_per_s", secTicks.Count > 0 && secTicks.All(v => v >= 54), "forward ticks per 1 s window: " + string.Join(",", secTicks));
        pt.Check("fight.hitstun_run_le_16", HostTrack.MaxRun <= 16 && ClientTrack.MaxRun <= 16, $"host player run={HostTrack.MaxRun} client player run={ClientTrack.MaxRun}");
        pt.Check("fight.hitstun_gap_ge_60", HostTrack.MinGap >= 60 && ClientTrack.MinGap >= 60,
            $"host entries={HostTrack.Entries} min gap={(HostTrack.MinGap == int.MaxValue ? -1 : HostTrack.MinGap)}; client entries={ClientTrack.Entries} min gap={(ClientTrack.MinGap == int.MaxValue ? -1 : ClientTrack.MinGap)}");
        pt.Check("fight.hit_uniqueness_H1", H1Violations == 0, $"violations={H1Violations} (per tick growth above 2)");

        // H3: enemy HP against the hits received since the wave (Spin = 8 damage, 50 HP at spawn).
        int hit = 0; var bad = new List<string>();
        foreach (var e in Enemies())
        {
            if (!HpAtWave.TryGetValue(e.EntityId.ToString(), out var b)) continue;
            int n = (int)(e.CombatHitReaction.ReceivedHitId - b.rx);
            if (n > 0) hit++;
            if (e.Health != Math.Max(0, b.hp - 8 * n)) bad.Add($"{e.EntityId}:{e.Health}");
        }
        pt.Check("fight.enemy_hp_formula_H3", hit > 0 && bad.Count == 0, $"hit enemies={hit} mismatches={string.Join(",", bad.Take(5))}");

        string extra = $"  \"host_probe\": {{ \"host_player_max_hitstun_run\": {HostTrack.MaxRun}, \"host_player_hitstun_entries\": {HostTrack.Entries}, \"host_player_min_gap_ticks\": {(HostTrack.MinGap == int.MaxValue ? "null" : HostTrack.MinGap.ToString(CultureInfo.InvariantCulture))}, \"client_player_max_hitstun_run\": {ClientTrack.MaxRun}, \"client_player_hitstun_entries\": {ClientTrack.Entries}, \"client_player_min_gap_ticks\": {(ClientTrack.MinGap == int.MaxValue ? "null" : ClientTrack.MinGap.ToString(CultureInfo.InvariantCulture))}, \"h1_violations\": {H1Violations}, \"forward_ticks_per_1s_window\": [{string.Join(",", secTicks)}] }}\n";
        fight(t0, fightEnd, s0, s1, extra);

        // Rest: AI off, the tables are compared when the set is stable.
        var ag = await AgreeRest(pt, "host", "client", true);
        pt.Check("rest.tables_equal_stable", ag.Agreed, $"rounds={ag.Rounds} enemies host={ag.Count} client={ag.TheirsCount} rows: {ag.Diff}");
        pt.Check("rest.digest_equal", ag.Agreed && ag.Digest != null && ag.Digest == ag.TheirsDigest, $"host={ag.Digest} | client={ag.TheirsDigest}");

        // Defeat both on the Host.
        for (int i = 0; i < 40 && !(HostP.IsDead && ClientP.IsDead); i++)
        {
            if (!HostP.IsDead) HostP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            if (!ClientP.IsDead) ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 2f);
        bool drawn = await pt.Until(() => Window.IsDrawn, 2f);
        pt.Check("defeat.host_state_window", defeated && drawn && Window.IsOpen, $"state={Match.State} open={Window.IsOpen} drawn={Window.IsDrawn}");
        pt.Signal("host.defeated");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        pt.Check("defeat.host_no_growth_8s", MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Check("defeat.client_no_growth_8s", (await pt.WaitValue("client.noGrowth", 30f)) == "ok", "client report");

        // Restart under load; the players are re-created (DEC-006).
        pt.Check("restart.cheat_ok", ExecuteCheat(pt, "match_restart", out string r), r);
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
        pt.Publish("digest2.host", d2);
        pt.Signal("host.restart.digest");
        await pt.WaitSignal("client.digest2", 60f);
        string d2c = await pt.WaitValue("digest2.client", 30f);
        pt.Check("restart.digest_clean_both", d2 != null && d2 == d2c && d2.Contains("players 2 (alive 2, dead 0)") && d2.Contains("enemies 0 (alive 0, dead 0)"),
            $"host={d2} | client={d2c}");
        pt.Signal("host.done");
        await pt.WaitSignal("client.done", 60f);
    }

    static async Task Client(Playtest pt, Action<float, float, double[], double[], string> fight)
    {
        await pt.WaitSignal("wave", 60f);
        bool count = await pt.Until(() => Enemies().Count == 24, 5f);
        pt.Check("wave24.client_24", count, $"enemies={Enemies().Count}");
        await pt.Until(() => Match.State == MatchState.Running, 3f);
        await pt.Seconds(0.5f);
        bool spin = false;
        for (int i = 0; i < 2 && !spin; i++)
        {
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            spin = await pt.Until(() => ClientP.SelectedAttackIndex == 1, 2f);
        }
        pt.Check("spin.client_selected", spin, $"index={ClientP.SelectedAttackIndex}");
        pt.Signal("client.spin");

        await pt.WaitSignal("fight.go", 60f);
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 3f;
        double[] s0 = SnapS();
        int probes = 0, ok = 0; float worst = 0f; int lost = 0; var lostStates = new List<string>();
        var pad = pt.Pad;
        while (Time.realtimeSinceStartup - t0 < 30f)
        {
            pt.Publish("rtt.client", pt.Rtt);
            await pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f);
            if (Time.realtimeSinceStartup >= nextProbe && !ClientP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 3f;
                await Settle(ClientP, 3f);
                probes++;
                var pr = await DodgeProbe(pt, ClientP, 1.0f + (float)Math.Max(0, pt.Rtt));
                worst = Math.Max(worst, pr.latency);
                if (pr.ok) ok++;
                if (pr.firstLost) { lost++; lostStates.Add(pr.firstState); }
                await Settle(ClientP, 3f);
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        double[] s1 = SnapS();
        pad.Neutral();
        float cMax = FrameDt.Where((d, i) => FrameAt[i] >= t0 && FrameAt[i] <= fightEnd).DefaultIfEmpty(0f).Max();
        bool okProbes = probes >= 5 && ok == probes;
        double resetsFight = s1[4] - s0[4];
        pt.Publish("client.fight", $"{cMax.ToString("0.####", CultureInfo.InvariantCulture)}|{(okProbes ? "ok" : "fail")}|{worst.ToString("0.00", CultureInfo.InvariantCulture)}|{resetsFight.ToString("0", CultureInfo.InvariantCulture)}");
        pt.Check("fight.client_max_frame_250ms", cMax <= 0.25f, $"max={cMax * 1000:0.0} ms");
        pt.Check("fight.client_dodge_probes", okProbes, $"probes={probes} ok={ok} worst={worst:0.00}s rtt={pt.Rtt:0.000} first presses lost={lost} [{string.Join(" | ", lostStates)}]");
        // F3: client TimeResets in the fight window: 0 on ideal, at most 1 on poor (DEC-008 P-4).
        double maxResets = pt.NetworkProfile == "poor" ? 1 : 0;
        pt.Check("fight.client_time_resets_F3", resetsFight <= maxResets, $"TimeResets in fight={resetsFight:0} limit={maxResets}");
        fight(t0, fightEnd, s0, s1, "  \"host_probe\": \"recorded on the Host\"\n");

        await pt.WaitSignal("host.fight.done", 60f);
        var ag = await AgreeRest(pt, "client", "host", false);
        pt.Check("rest.client_agrees_with_host", ag.Agreed && ag.Digest != null && ag.Digest == ag.TheirsDigest,
            $"client={ag.Mine?.Length} chars host={ag.Theirs?.Length} rounds={ag.Rounds} rows: {ag.Diff}");

        await pt.WaitSignal("host.defeated", 60f);
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 3f);
        pt.Check("defeat.client_state_window", defeated && !Window.IsDrawn, $"state={Match.State} window drawn={Window.IsDrawn}");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        bool noGrowth = MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0;
        pt.Check("defeat.client_no_growth_8s", noGrowth, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Publish("client.noGrowth", noGrowth ? "ok" : "fail");

        await pt.WaitSignal("host.restart.digest", 60f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        pt.Publish("digest2.client", d2);
        pt.Signal("client.digest2");
        await pt.WaitSignal("host.done", 60f);
        pt.Signal("client.done");
    }
}
