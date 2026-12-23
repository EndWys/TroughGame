// MS-05 CASE-054 (FEAT-018 N3: two-peer reconciliation, Host + Client, standard: ideal and poor). Round 3 (MS-05-r3). Fresh session per profile.
// Level I1 on both peers (virtual gamepads: West = Attack, South = Dodge, RightShoulder = CycleAttack, stick) and I3 on the Host (cheats,
// HP support, direct damage to kill the client). Wave 6 (enemy_spawn_wave 6 3 = 4 Enemy + 2 Dash). AI is Disabled by the Host from the rest on.
// r3 corrections:
//  C. Attack index is set explicitly before match_start: Host Sword (0), client Thrust (2). Own player only: taps RightShoulder (max 6, 1.5 s
//     wait after each tap), then both peers must read the same index for each player for 1 s. Tap counts, the Host's per-tick changes of the
//     client index and the longest frame of the selection are recorded (lost-press observation, not a check).
//  B. HP support of both players runs from the Host's per-tick observer (flag on from before the wave until the kill), not from the await loops.
//  D. AgreeRest: a peer that agrees latches the result and signals rest.agreed.<role>, keeps publishing until it sees the peer's signal; only
//     then leaves. The Host changes nothing (apart from keeping the AI Disabled) before both signals exist. Times and ticks of the tables are printed.
//  A. Publish/Read/WaitValue go through wrappers that retry an IOException for 1 s; an empty value counts as not written yet.
//  G. Dodge probes: settle before each probe (up to 3 s, not in Hitstun), settle time recorded; latency from the due time recorded; the threshold
//     is the press latency (1.0 s, + RTT on poor).
//  E/H4/H5. Dead player: ReceivedHitId and ConfirmedHitId stay unchanged after death (H4, seen by each peer's per-tick observer);
//     proxy counters never decrease on either peer (H5).
//  I. MS-03-VER-001 (P-8), record only: after AgreeRest, enemies Disabled, both players idle: the Host applies 10 direct hits to the client's
//     player, 90 ticks apart (5 with the client idle, 5 with the client holding the stick right). Host: Hitstun ticks per hit. Client: its own
//     Hitstun ticks per hit and the largest position jump between consecutive rendered frames per hit. A measurement check only.
// Per-tick observers: SimulationBehaviour.FixedUpdateNetwork on each peer, Ticks > 0 asserted.
// Expected:
//  - Attack choice is individual: Host Sword (index 0), client Thrust (index 2); both peers agree on both indexes for 1 s.
//  - Wave 6 on the Host: 6 enemies. Fight 20 s with Attacks and Dodge probes on both peers: Dodge starts within 1.0 s (+ RTT on poor) of
//    the first press; Host forward ticks >= 54 in every 1 s window; no rendered frame > 250 ms on either peer.
//  - Rest: the per-entity table and the match_digest equal on both peers; no player invulnerable at rest.
//  - The Host kills the client: client Dead on both peers; its Attack and stick do not change ExecutionId, ConfirmedHitId or position.
//    H4: the counters of the dead client do not change on either peer.
//  - Host match_restart: digest "players 2 (alive 2, dead 0)" and "enemies 0 (alive 0, dead 0)" on both peers.
//  - H5: no counter decreases on either peer. Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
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

    sealed class Agree
    {
        public string Mine, Theirs, Digest, TheirsDigest, Diff = "", Stamp, TheirsStamp, LatchedStamp;
        public int Rounds, Count, TheirsCount;
        public bool Agreed;
    }

    sealed class Sel { public int Taps; public bool Ok; public int Index; }

    sealed class ProbeRec { public bool Ok, FirstLost; public float Settle, Latency, FromDue; public string FirstState = ""; public int Presses; }

    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>();
    static readonly List<int> FrameTick = new List<int>();
    static readonly List<(float t, int tick)> TickLog = new List<(float t, int tick)>();
    static readonly List<string> SelChanges = new List<string>();
    static readonly Track HostTrack = new Track(), ClientTrack = new Track();
    static readonly DeadWatch HostWatch = new DeadWatch(), ClientWatch = new DeadWatch();
    static readonly Dictionary<string, (uint rx, uint cx)> LastCounters = new Dictionary<string, (uint rx, uint cx)>();
    static readonly List<(int tick, bool hs)> Ms03Ticks = new List<(int tick, bool hs)>();
    static readonly List<(int tick, Vector3 pos)> Ms03Pos = new List<(int tick, Vector3 pos)>();
    static Playtest _pt;
    static NetworkRunner _runner;
    static TickProbe _probe;
    static bool _recording, _support, _track, _ms03, _selLog;
    static int _lastCi, H5Decreases;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static int HostId, ClientId;

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
        int tick = _runner != null && _runner.IsRunning ? _runner.Tick.Raw : -1;
        FrameTick.Add(tick);
        if (_ms03 && ClientP != null) Ms03Pos.Add((tick, ClientP.transform.position));
    }

    static float MaxDt(int i0, int i1)
    {
        float m = 0f;
        for (int i = Math.Max(0, i0); i <= i1 && i < FrameDt.Count; i++) m = Math.Max(m, FrameDt[i]);
        return m;
    }

    static float Median(List<float> values)
    {
        if (values.Count == 0) return -1f;
        var s = values.OrderBy(v => v).ToList();
        return s[s.Count / 2];
    }

    // Shared-file access (correction A): retry an IOException for up to 1 s, then rethrow. An empty value is "not written yet".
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

    static bool ExecuteCheat(Playtest pt, string command, out string output)
    {
        var result = pt.Resolve<ICheatService>().ExecuteAsync(command, CancellationToken.None).GetAwaiter().GetResult();
        output = result.IsSuccess ? result.Value.Value?.ToString() : string.Join("; ", result.Errors.Select(error => error.ToString()));
        return result.IsSuccess;
    }

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    // HP support (correction B): runs in the Host's per-tick observer while the flag is on.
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

    // H5: proxy counters never decrease (players and enemies).
    static void Mono(string key, uint rx, uint cx)
    {
        if (LastCounters.TryGetValue(key, out var prev) && (rx < prev.rx || cx < prev.cx)) H5Decreases++;
        LastCounters[key] = (rx, cx);
    }

    static void OnTick()
    {
        if (_pt == null) return;
        int t = _runner.Tick.Raw;
        if (_support && _pt.IsHost) KeepBoth();
        if (_recording)
        {
            TickLog.Add((Time.realtimeSinceStartup, t));
            Track1(HostTrack, HostP, t);
            Track1(ClientTrack, ClientP, t);
        }
        if (_selLog && _pt.IsHost && ClientP != null)
        {
            int ci = ClientP.SelectedAttackIndex;
            if (ci != _lastCi) { SelChanges.Add($"t={Time.realtimeSinceStartup:0.000} tick={t} client index {_lastCi}->{ci}"); _lastCi = ci; }
        }
        if (_ms03 && ClientP != null) Ms03Ticks.Add((t, ClientP.IsHitstunActive));
        if (_track)
        {
            DeadTick(HostP, HostWatch);
            DeadTick(ClientP, ClientWatch);
            if (HostP != null) Mono("P" + HostP.EntityId, HostP.CombatHitReaction.ReceivedHitId, HostP.CombatHitReaction.ConfirmedHitId);
            if (ClientP != null) Mono("P" + ClientP.EntityId, ClientP.CombatHitReaction.ReceivedHitId, ClientP.CombatHitReaction.ConfirmedHitId);
            if (Reg != null)
                foreach (var e in Enemies()) Mono("E" + e.EntityId, e.CombatHitReaction.ReceivedHitId, e.CombatHitReaction.ConfirmedHitId);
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
        float s0 = Time.realtimeSinceStartup;
        await Settle(p, 3f);
        float settle = Time.realtimeSinceStartup - s0;
        var r = await DodgeProbe(pt, p, limit);
        return new ProbeRec { Ok = r.ok, Settle = settle, Latency = r.latency, FromDue = Time.realtimeSinceStartup - due, FirstLost = r.firstLost, FirstState = r.firstState, Presses = r.presses };
    }

    // Dodge limit: 1.0 s + the larger RTT of the two peers (the client publishes its RTT; the Host's own is 0).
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
            $"{who} probes={n} ok={ok} press latency worst={worst:0.00}s; " + string.Join(";", probes.Where(r => !r.Ok).Select(r => $"latency={r.Latency:0.00}s presses={r.Presses} first: {r.FirstState}")));
        pt.Note($"{who} probes (observation): settle max={(n > 0 ? settles.Max() : -1):0.000}s median={Median(settles):0.000}s; latency from due max={(n > 0 ? due.Max() : -1):0.000}s median={Median(due):0.000}s; " +
                $"first presses lost={probes.Count(r => r.FirstLost)}: " + string.Join(" | ", probes.Where(r => r.FirstLost).Select(r => r.FirstState)));
    }

    // Own attack index: taps RightShoulder (max 6, up to 1.5 s after each tap), then the index must stay for 1 s.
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

    // Both peers publish their view (HostP index, ClientP index) and wait until the views equal the desired pair and each other for 1 s.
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
        pt.SetDebugTool("Cheats", true);
        _pt = pt;
        _runner = pt.Runner;
        _probe = new GameObject("CASE-054 tick probe").AddComponent<TickProbe>();
        _probe.OnForwardTick = OnTick;
        pt.Runner.AddGlobal(_probe);
        return MatchC != null;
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
        Application.onBeforeRender += OnFrame;
        try
        {
            if (pt.IsHost) await Host(pt); else await Client(pt);
        }
        finally
        {
            Application.onBeforeRender -= OnFrame;
            _recording = false; _support = false; _track = false; _ms03 = false; _selLog = false;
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
                await SignalSafe(pt, "rest.agreed." + me);
            }
            if (latched && await pt.WaitSignal("rest.agreed." + peer, 0.01f)) { a.Agreed = true; break; }
            await pt.Seconds(0.5f);
        }
        a.Diff = a.Agreed ? "" : DiffRows(a.Mine, a.Theirs, me, peer);
        return a;
    }

    static string AgreeText(Agree a, string me, string peer) =>
        $"rounds={a.Rounds} {me} table {a.Stamp} (latched {a.LatchedStamp ?? "-"}), {peer} table {a.TheirsStamp ?? "-"}, enemies {me}={a.Count} {peer}={a.TheirsCount}";

    static async Task Host(Playtest pt)
    {
        // Attack selection before match_start (correction C): Host Sword (0). The client selects Thrust (2) at the same time.
        float selFrom = FrameAt.Count;
        _lastCi = ClientP.SelectedAttackIndex;
        _selLog = true;
        var sel = await SelectOwn(pt, HostP, 0);
        pt.Check("select.host_sword", sel.Ok, $"taps={sel.Taps} index={sel.Index}");
        string agreed = await AgreeSelection(pt, "host", "client", 0, 2);
        _selLog = false;
        pt.Check("select.both_agree_0_2_for_1s", agreed.StartsWith("ok"), agreed);
        string clientSel = await WaitValueSafe(pt, "sel.report.client", 60f);
        pt.Note($"selection report (Host, observation): host taps={sel.Taps} longest frame={MaxDt((int)selFrom, FrameAt.Count - 1) * 1000:0.0} ms; " +
                $"per-tick client index changes: {string.Join(" | ", SelChanges)}; client: {clientSel}");
        await SignalSafe(pt, "sel.host.ok");
        pt.Check("select.client_reported", clientSel != null && clientSel.Contains("ok=True"), clientSel ?? "no report");

        // Wave 6; HP support on from before the wave until the kill (correction B).
        _track = true; _support = true;
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("wave6.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 6 3", out string w), w);
        bool six = await pt.Until(() => Enemies().Count == 6, 3f);
        int dash = Enemies().Count(e => e.GetComponentInChildren<EnemyDashAbilityComponent>(true) != null);
        pt.Check("wave6.enemies_6", six, $"enemies={Enemies().Count} dash={dash}");
        await SignalSafe(pt, "host.wave");

        // Fight 20 s: Host attacks every ~0.9 s and probes Dodge every 5 s; the client does the same on its own pad.
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 5f;
        var probes = new List<ProbeRec>();
        TickLog.Clear(); _recording = true;
        await SignalSafe(pt, "fight.start");
        while (Time.realtimeSinceStartup - t0 < 20f)
        {
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.8f);
            if (Time.realtimeSinceStartup >= nextProbe && !HostP.IsDead)
            {
                float due = nextProbe;
                nextProbe = Time.realtimeSinceStartup + 5f;
                probes.Add(await Probe(pt, HostP, await DodgeLimit(pt), due));
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        _recording = false;
        pt.Pad.Neutral();
        await SignalSafe(pt, "host.fight.done");
        ProbeCheck(pt, "fight.host_dodge_probes", "Host", probes, 3);
        var secTicks = new List<int>();
        for (float a = t0; a + 1f <= fightEnd; a += 1f) secTicks.Add(TickLog.Count(x => x.t >= a && x.t < a + 1f));
        pt.Check("fight.host_ticks_ge_54_per_s", secTicks.Count > 0 && secTicks.All(v => v >= 54), "forward ticks per 1 s window: " + string.Join(",", secTicks));
        float hostMax = MaxDt(FrameAt.FindIndex(x => x >= t0), FrameAt.FindLastIndex(x => x <= fightEnd));
        pt.Check("fight.host_max_frame_250ms", hostMax <= 0.25f, $"max={hostMax * 1000:0.0} ms");

        // Rest: the Host keeps the AI disabled; the tables are compared when the set is stable.
        var ag = await AgreeRest(pt, "host", "client", true);
        pt.Check("rest.tables_equal_stable", ag.Agreed, $"{AgreeText(ag, "host", "client")} rows: {ag.Diff}");
        pt.Check("rest.digest_equal", ag.Agreed && ag.Digest != null && ag.Digest == ag.TheirsDigest, $"host={ag.Digest} | client={ag.TheirsDigest}");
        pt.Check("rest.no_invulnerable", !HostP.IsInvulnerable && !ClientP.IsInvulnerable, $"host={HostP.IsInvulnerable} client={ClientP.IsInvulnerable}");
        if (!ag.Agreed) { pt.Note("rest not agreed: the kill and the restart are not run"); await SignalSafe(pt, "host.abort"); return; }

        // MS-03-VER-001 (P-8, record only): 10 direct hits on the client's player, 90 ticks apart, the AI disabled.
        await Ms03Host(pt);

        // Kill the client (direct damage on the Host). HP support ends here.
        _support = false;
        for (int i = 0; i < 40 && !ClientP.IsDead; i++)
        {
            ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        pt.Check("kill.client_dead_on_host", ClientP.IsDead, $"hp={ClientP.Health}");
        await pt.Seconds(3f);
        pt.Check("h4.host_view_dead_client_counters_frozen", ClientWatch.Seen && ClientWatch.Violations == 0,
            $"dead ticks observed={ClientWatch.Ticks} changes={ClientWatch.Violations}");
        await SignalSafe(pt, "host.dead");
        await pt.WaitSignal("client.dead.checked", 60f);
        string deadResult = await WaitValueSafe(pt, "client.dead.result", 30f);
        pt.Check("dead.client_input_ignored_on_host", deadResult == "ok", $"client reported {deadResult}");

        // Restart: digests are clean on both peers.
        _track = false;
        pt.Check("restart.cheat_ok", ExecuteCheat(pt, "match_restart", out string r), r);
        bool clean = await pt.Until(() =>
        {
            var h = PlayerOf(pt, HostId); var c = PlayerOf(pt, ClientId);
            if (h == null || c == null || h.IsDead || c.IsDead) return false;
            HostP = h; ClientP = c;
            return Enemies().Count == 0;
        }, 5f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        await PublishSafe(pt, "digest2.host", d2);
        await SignalSafe(pt, "host.restart.digest");
        await pt.WaitSignal("client.digest2", 60f);
        string d2c = await WaitValueSafe(pt, "digest2.client", 30f);
        pt.Check("restart.digest_clean_both", clean && d2 != null && d2.Contains("players 2 (alive 2, dead 0)") && d2.Contains("enemies 0 (alive 0, dead 0)") && d2c == d2,
            $"host={d2} | client={d2c}");
        pt.Check("h5.host_counters_never_decrease", H5Decreases == 0, $"decreases={H5Decreases}");
        await SignalSafe(pt, "host.done");
        await pt.WaitSignal("client.done", 60f);
    }

    static async Task Ms03Host(Playtest pt)
    {
        Ms03Ticks.Clear();
        _ms03 = true;
        await SignalSafe(pt, "ms03.begin");
        bool ready = await pt.WaitSignal("client.ms03.ready", 60f);
        var hitTicks = new List<int>();
        int prev = -1, applied = 0;
        for (int h = 0; h < 10; h++)
        {
            if (h == 5) await SignalSafe(pt, "ms03.stick.on");
            if (prev >= 0) await pt.Until(() => _runner.Tick.Raw >= prev + 90, 15f);
            await Settle(ClientP, 3f);
            int ht = _runner.Tick.Raw;
            if (ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(5)) applied++;
            hitTicks.Add(ht);
            prev = ht;
        }
        await SignalSafe(pt, "ms03.stick.off");
        await pt.Until(() => _runner.Tick.Raw >= prev + 90, 15f);
        _ms03 = false;
        var hostHs = hitTicks.Select(ht => Ms03Ticks.Count(x => x.tick >= ht && x.tick < ht + 90 && x.hs)).ToList();
        await PublishSafe(pt, "ms03.ticks", string.Join(",", hitTicks));
        await SignalSafe(pt, "ms03.end");
        string cr = await WaitValueSafe(pt, "ms03.client", 60f);
        pt.Check("ms03.hits_applied_and_reported", ready && applied == 10 && cr != null,
            $"hits applied={applied}/10 ticks={string.Join(",", hitTicks)} host hitstun ticks per hit={string.Join(",", hostHs)} | client: {cr}");
    }

    static async Task Ms03Client(Playtest pt)
    {
        Ms03Ticks.Clear(); Ms03Pos.Clear();
        await pt.WaitSignal("ms03.begin", 120f);
        _ms03 = true;
        await SignalSafe(pt, "client.ms03.ready");
        await pt.WaitSignal("ms03.stick.on", 120f);
        pt.Pad.Stick(Vector2.right);
        await pt.WaitSignal("ms03.stick.off", 120f);
        pt.Pad.Stick(Vector2.zero);
        await pt.WaitSignal("ms03.end", 120f);
        _ms03 = false;
        string csv = await WaitValueSafe(pt, "ms03.ticks", 30f) ?? "";
        var hts = csv.Split(',').Where(s => s.Length > 0).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToList();
        var hs = hts.Select(ht => Ms03Ticks.Count(x => x.tick >= ht && x.tick < ht + 90 && x.hs)).ToList();
        var jumps = new List<float>();
        foreach (int ht in hts)
        {
            float m = 0f;
            for (int k = 1; k < Ms03Pos.Count; k++)
                if (Ms03Pos[k].tick >= ht && Ms03Pos[k].tick < ht + 90) m = Math.Max(m, Vector3.Distance(Ms03Pos[k].pos, Ms03Pos[k - 1].pos));
            jumps.Add(m);
        }
        string report = $"hits={hts.Count} client hitstun ticks per hit={string.Join(",", hs)} max position jump per rendered frame (m) per hit={string.Join(",", jumps.Select(j => j.ToString("0.000", CultureInfo.InvariantCulture)))}";
        await PublishSafe(pt, "ms03.client", report);
        pt.Check("ms03.client_measured", hts.Count == 10, report);
    }

    static async Task Client(Playtest pt)
    {
        // Attack selection before match_start (correction C): client Thrust (2).
        float selFrom = FrameAt.Count;
        var sel = await SelectOwn(pt, ClientP, 2);
        pt.Check("select.client_thrust", sel.Ok, $"taps={sel.Taps} index={sel.Index}");
        string agreed = await AgreeSelection(pt, "client", "host", 0, 2);
        pt.Check("select.both_agree_0_2_for_1s", agreed.StartsWith("ok"), agreed);
        await PublishSafe(pt, "sel.report.client", $"taps={sel.Taps} ok={sel.Ok} index={sel.Index} longest frame={MaxDt((int)selFrom, FrameAt.Count - 1) * 1000:0.0} ms");
        await SignalSafe(pt, "sel.client.ok");
        await pt.WaitSignal("sel.host.ok", 60f);

        await pt.WaitSignal("host.wave", 60f);
        await pt.Until(() => Match.State == MatchState.Running, 3f);
        _track = true;
        await pt.WaitSignal("fight.start", 60f);

        // Fight: attack every 1.0 s, Dodge probe every 4 s.
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 4f;
        var probes = new List<ProbeRec>();
        var pad = pt.Pad;
        while (!(await pt.WaitSignal("host.fight.done", 0.01f)) && Time.realtimeSinceStartup - t0 < 22f)
        {
            await PublishSafe(pt, "rtt.client", pt.Rtt);
            await pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(1.0f);
            if (Time.realtimeSinceStartup >= nextProbe && !ClientP.IsDead)
            {
                float due = nextProbe;
                nextProbe = Time.realtimeSinceStartup + 4f;
                probes.Add(await Probe(pt, ClientP, await DodgeLimit(pt), due));
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        pad.Neutral();
        float cMax = MaxDt(FrameAt.FindIndex(x => x >= t0), FrameAt.FindLastIndex(x => x <= fightEnd));
        ProbeCheck(pt, "fight.client_dodge_probes", "Client", probes, 2);
        pt.Check("fight.client_max_frame_250ms", cMax <= 0.25f, $"max={cMax * 1000:0.0} ms");
        await PublishSafe(pt, "client.fight", $"{cMax.ToString("0.####", CultureInfo.InvariantCulture)}|{(probes.Count >= 2 && probes.All(r => r.Ok) ? "ok" : "fail")}");

        var ag = await AgreeRest(pt, "client", "host", false);
        pt.Check("rest.client_agrees_with_host", ag.Agreed && ag.Digest != null && ag.Digest == ag.TheirsDigest,
            $"{AgreeText(ag, "client", "host")} rows: {ag.Diff}");
        if (!ag.Agreed) { await pt.WaitSignal("host.abort", 120f); pt.Signal("client.done"); return; }

        await Ms03Client(pt);

        // Dead client: attack and stick must not change the client's combat state; H4 on the client's own counters.
        await pt.WaitSignal("host.dead", 90f);
        await pt.Until(() => ClientP.IsDead, 15f);
        var exec0 = ClientP.CombatAction.ExecutionId;
        uint conf0 = ClientP.CombatHitReaction.ConfirmedHitId;
        Vector3 pos0 = ClientP.transform.position;
        await pad.Tap(GamepadButton.West, 0.1f);
        pad.Stick(Vector2.right);
        await pt.Seconds(1f);
        pad.Stick(Vector2.zero);
        await pt.Seconds(2f);
        bool unchanged = ClientP.CombatAction.ExecutionId.Equals(exec0) && ClientP.CombatHitReaction.ConfirmedHitId == conf0
            && Vector3.Distance(ClientP.transform.position, pos0) < 0.01f;
        pt.Check("dead.client_input_no_effect", unchanged && ClientP.IsDead, $"dead={ClientP.IsDead} conf {conf0}->{ClientP.CombatHitReaction.ConfirmedHitId}");
        pt.Check("h4.client_view_dead_counters_frozen", ClientWatch.Seen && ClientWatch.Violations == 0,
            $"dead ticks observed={ClientWatch.Ticks} changes={ClientWatch.Violations}");
        await PublishSafe(pt, "client.dead.result", unchanged ? "ok" : "changed");
        await SignalSafe(pt, "client.dead.checked");

        _track = false;
        await pt.WaitSignal("host.restart.digest", 90f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        await PublishSafe(pt, "digest2.client", d2);
        await SignalSafe(pt, "client.digest2");
        pt.Check("h5.client_counters_never_decrease", H5Decreases == 0, $"decreases={H5Decreases}");
        await pt.WaitSignal("host.done", 90f);
        await SignalSafe(pt, "client.done");
    }
}
