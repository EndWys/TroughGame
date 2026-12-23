// MS-05 CASE-055 (FEAT-018 N4: two-peer timing with different frame rates; Host + Client, standard: ideal and poor). Round 3 (MS-05-r3). Fresh session per profile.
// Level I1 (virtual gamepads on both peers: RightShoulder = CycleAttack, West = Attack, South = Dodge, stick). No match, no wave.
// Phase A: Host 60 fps, client 20 fps. Phase B: Host 20 fps, client 60 fps. Both frame rates are restored to 60 at the end.
// r3 corrections:
//  C. Attack index is set explicitly before the phases: both players Sword (0), own player only (taps RightShoulder, max 6, 1.5 s per tap),
//     then both peers must read 0 for both players for 1 s. The earlier 45 and 39 ticks came from a reused session (index 1 and 2).
//  H. Every TimeResets event of the Fusion statistics is logged with its time, tick and phase (session join, selection, fps change, attack,
//     dodge, idle) on each peer; the fps changes are the phase markers.
//  A. Publish/Read/WaitValue through wrappers that retry an IOException for 1 s; an empty value counts as not written yet.
// Tick observers: SimulationBehaviour.FixedUpdateNetwork on each peer; Ticks > 0 asserted.
// Expected:
//  Phase A (client attacks and dodges):
//    - the client's Attack lasts 36 ticks (+-2) on the client and on the Host; the two agree within 2.
//    - the client's Dodge tick span is equal on the Host and on the client (+-2) and greater than 0.
//  Phase B (Host attacks):
//    - the Host's Attack lasts 36 ticks (+-2) on the Host.
//    - the wall-time of that Attack on the client agrees with the Host's within 1 Host frame + 1 tick + RTT jitter (0.15 s).
//  Measured frame rate within 20% of the target on both peers (recorded). Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Fusion;
using Fusion.Statistics;
using UnityEngine;
using UnityEngine.InputSystem;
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

    sealed class Watch
    {
        public Func<bool> InState;
        public bool Started, Ended;
        public int StartTick = -1, EndTick = -1;
        public float StartWall = -1f, EndWall = -1f;
        public int Ticks => Started && Ended ? EndTick - StartTick : -1;
        public float Wall => Started && Ended ? EndWall - StartWall : -1f;
    }

    sealed class Sel { public int Taps; public bool Ok; public int Index; }

    static int HostId, ClientId;
    static Playtest _pt;
    static NetworkRunner _runner;
    static TickProbe _probe;
    static string _phase = "join";
    static readonly List<Watch> Watches = new List<Watch>();
    static readonly List<string> ResetLog = new List<string>();
    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>();

    // Fusion statistics sums (per-frame values of CompleteSnapshot).
    static double _inBw, _outBw, _inPk, _outPk, _resets, _resim, _fwd;
    static float _rtt = -1f;
    static int _statFrames;

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    static Watch StartWatch(Func<bool> inState)
    {
        var w = new Watch { InState = inState };
        Watches.Add(w);
        return w;
    }

    static void OnTick()
    {
        int k = _runner.Tick.Raw;
        float now = Time.realtimeSinceStartup;
        foreach (var w in Watches)
        {
            if (w.Ended) continue;
            bool s = w.InState();
            if (s && !w.Started) { w.Started = true; w.StartTick = k; w.StartWall = now; }
            else if (!s && w.Started) { w.Ended = true; w.EndTick = k; w.EndWall = now; }
        }
    }

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
    }

    static void OnRender()
    {
        if (_pt == null || _runner == null || !_runner.IsRunning) return;
        if (!_runner.TryGetFusionStatistics(out FusionStatisticsManager m)) return;
        var s = m.CompleteSnapshot;
        _inBw += s.InBandwidth; _outBw += s.OutBandwidth; _inPk += s.InPackets; _outPk += s.OutPackets;
        _resets += s.TimeResets; _resim += s.Resimulations; _fwd += s.ForwardTicks;
        if (s.RoundTripTime > 0) _rtt = s.RoundTripTime;
        _statFrames++;
        if (s.TimeResets > 0)
            ResetLog.Add($"{_pt.Role} t={Time.realtimeSinceStartup:0.000} tick={_runner.Tick.Raw} phase=\"{_phase}\" resets={s.TimeResets}");
    }

    static float MaxDt(int i0, int i1)
    {
        float m = 0f;
        for (int i = Math.Max(0, i0); i <= i1 && i < FrameDt.Count; i++) m = Math.Max(m, FrameDt[i]);
        return m;
    }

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

    static async Task FrameRate(Playtest pt, int target, string tag)
    {
        _phase = $"fps change to {target} ({tag})";
        Application.targetFrameRate = target;
        await pt.Seconds(1f);
        int f0 = Time.frameCount; float r0 = Time.realtimeSinceStartup;
        await pt.Seconds(2f);
        float measured = (Time.frameCount - f0) / (Time.realtimeSinceStartup - r0);
        pt.Check($"{pt.Role}.{tag}.fps_within_20pct", Math.Abs(measured - target) / target <= 0.2f, $"target={target} measured={measured:0.0}");
        _phase = $"{tag} steady {target} fps";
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

    // Both peers publish their view (Host index, client index as seen locally) and wait until both equal 0,0 for 1 s.
    static async Task<string> AgreeSelection(Playtest pt, string me, string peer, PlayerNetworkEntityComponent hostP, PlayerNetworkEntityComponent clientP)
    {
        float deadline = Time.realtimeSinceStartup + 12f, since = -1f, nextPub = 0f;
        string local = null, remote = null;
        while (Time.realtimeSinceStartup < deadline)
        {
            local = $"{hostP.SelectedAttackIndex},{clientP.SelectedAttackIndex}";
            if (Time.realtimeSinceStartup >= nextPub)
            {
                nextPub = Time.realtimeSinceStartup + 0.1f;
                await PublishSafe(pt, "selview." + me, local);
                remote = await ReadSafe(pt, "selview." + peer);
            }
            bool ok = local == "0,0" && remote == local;
            if (ok) { if (since < 0f) since = Time.realtimeSinceStartup; if (Time.realtimeSinceStartup - since >= 1f) return $"ok view={local}"; }
            else since = -1f;
            await Playtest.NextFrame();
        }
        return $"fail local={local} peer={remote}";
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1-gamepad");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;
        await PublishSafe(pt, "pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        string hostPid = await WaitValueSafe(pt, "pid.host", 60f), clientPid = await WaitValueSafe(pt, "pid.client", 60f);
        if (hostPid == null || clientPid == null) { pt.Check("setup.player_ids", false, "player ids not published"); return; }
        HostId = int.Parse(hostPid, CultureInfo.InvariantCulture);
        ClientId = int.Parse(clientPid, CultureInfo.InvariantCulture);
        bool ok = await pt.Until(() => PlayerOf(pt, HostId) != null && PlayerOf(pt, ClientId) != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok);
        if (!ok) return;
        _pt = pt;
        _runner = pt.Runner;
        _probe = new GameObject("CASE-055 tick probe").AddComponent<TickProbe>();
        _probe.OnForwardTick = OnTick;
        pt.Runner.AddGlobal(_probe);
        Application.onBeforeRender += OnRender;
        Application.onBeforeRender += OnFrame;
        float t0 = Time.realtimeSinceStartup;
        try
        {
            var hostP = PlayerOf(pt, HostId); var clientP = PlayerOf(pt, ClientId);
            // Attack index: both Sword (0), set before the phases and agreed on both peers.
            _phase = "selection";
            int f0 = FrameAt.Count;
            var own = pt.IsHost ? hostP : clientP;
            var sel = await SelectOwn(pt, own, 0);
            pt.Check(pt.Role + ".sword_selected", sel.Ok, $"taps={sel.Taps} index={sel.Index}");
            string agreed = await AgreeSelection(pt, pt.Role, pt.IsHost ? "client" : "host", hostP, clientP);
            pt.Check(pt.Role + ".both_sword_agreed", agreed.StartsWith("ok"), agreed);
            pt.Note($"{pt.Role} selection: taps={sel.Taps}; longest frame during selection={MaxDt(f0, FrameAt.Count - 1) * 1000:0.0} ms");
            await SignalSafe(pt, "sel." + pt.Role + ".ok");
            await pt.WaitSignal("sel." + (pt.IsHost ? "client" : "host") + ".ok", 60f);
            if (pt.IsHost) await Host(pt, hostP, clientP); else await Client(pt, hostP, clientP);
        }
        finally
        {
            Application.onBeforeRender -= OnRender;
            Application.onBeforeRender -= OnFrame;
            _phase = "end";
            float seconds = Time.realtimeSinceStartup - t0;
            WriteStats(pt, seconds);
            foreach (var line in ResetLog) pt.Note("TimeResets event: " + line);
            pt.Note($"{pt.Role} TimeResets total={_resets:0} events={ResetLog.Count}");
            Application.targetFrameRate = 60;
            pt.Pad.Neutral();
            pt.Check(pt.Role + ".tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
            pt.Runner.RemoveGlobal(_probe);
            UnityEngine.Object.Destroy(_probe.gameObject);
            _probe = null;
        }
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static void WriteStats(Playtest pt, float seconds)
    {
        string dir = Path.Combine(pt.EvidenceDirectory, pt.Role);
        Directory.CreateDirectory(dir);
        var inv = CultureInfo.InvariantCulture;
        double sec = Math.Max(0.001, seconds);
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"case\": \"CASE-055\", \"role\": \"{pt.Role}\", \"network_profile\": \"{pt.NetworkProfile}\", \"seconds\": {sec.ToString("0.00", inv)},\n");
        sb.Append($"  \"in_bandwidth_bytes_per_s\": {(_inBw / sec).ToString("0.0", inv)}, \"out_bandwidth_bytes_per_s\": {(_outBw / sec).ToString("0.0", inv)},\n");
        sb.Append($"  \"in_packets_per_s\": {(_inPk / sec).ToString("0.0", inv)}, \"out_packets_per_s\": {(_outPk / sec).ToString("0.0", inv)},\n");
        sb.Append($"  \"time_resets_total\": {_resets.ToString("0", inv)}, \"resimulations_per_s\": {(_resim / sec).ToString("0.0", inv)},\n");
        sb.Append($"  \"forward_ticks_per_s\": {(_fwd / sec).ToString("0.0", inv)}, \"rtt_s\": {_rtt.ToString("0.000", inv)}, \"stat_frames\": {_statFrames}\n");
        sb.Append("}\n");
        File.WriteAllText(Path.Combine(dir, "stats.json"), sb.ToString(), Encoding.UTF8);
        pt.Note($"{pt.Role} fusion stats: in={_inBw / sec:0} B/s out={_outBw / sec:0} B/s in_pk={_inPk / sec:0.0}/s out_pk={_outPk / sec:0.0}/s time_resets={_resets:0} resim/s={_resim / sec:0.00} fwd/s={_fwd / sec:0.0} rtt={_rtt:0.000}s");
    }

    static async Task Host(Playtest pt, PlayerNetworkEntityComponent hostP, PlayerNetworkEntityComponent clientP)
    {
        // Phase A: Host 60 fps; it watches the client's attack and dodge (authority view).
        await FrameRate(pt, 60, "phaseA");
        var oa = StartWatch(() => clientP.CurrentState == PlayerEntityState.Attack);
        var od = StartWatch(() => clientP.CurrentState == PlayerEntityState.Dodge);
        _phase = "phase A attack and dodge (client acts)";
        await SignalSafe(pt, "a.go");
        await pt.Until(() => oa.Ended, 5f);
        await pt.Until(() => od.Ended, 6f);
        await pt.WaitSignal("client.a.done", 60f);
        string[] c = (await WaitValueSafe(pt, "client.a.counts", 30f) ?? "-1|-1").Split('|');
        int ca = int.Parse(c[0], CultureInfo.InvariantCulture), cd = int.Parse(c[1], CultureInfo.InvariantCulture);
        int tol = 2;
        pt.Check("A.attack_36_host_vs_client", oa.Ticks > 0 && Math.Abs(oa.Ticks - 36) <= tol && Math.Abs(ca - 36) <= tol && Math.Abs(oa.Ticks - ca) <= tol,
            $"host={oa.Ticks} client={ca} wall host={oa.Wall:0.000}s tol={tol}");
        pt.Check("A.dodge_equal_host_client", od.Ticks > 0 && cd > 0 && Math.Abs(od.Ticks - cd) <= tol, $"host dodge={od.Ticks} client dodge={cd} tol={tol}");
        _phase = "idle";
        await pt.Seconds(1f);

        // Phase B: Host 20 fps; the Host attacks and the client measures the replicated attack.
        await FrameRate(pt, 20, "phaseB");
        var ob = StartWatch(() => hostP.CurrentState == PlayerEntityState.Attack);
        await SignalSafe(pt, "b.go_pending");
        await pt.WaitSignal("client.b.ready", 60f);
        _phase = "phase B attack (host acts)";
        await SignalSafe(pt, "b.go");
        await pt.Pad.Tap(GamepadButton.West, 0.1f);
        await pt.Until(() => ob.Ended, 3f);
        await pt.Seconds(0.5f);
        pt.Check("B.host_attack_36_ticks", ob.Ticks > 0 && Math.Abs(ob.Ticks - 36) <= tol, $"ticks={ob.Ticks} wall={ob.Wall:0.000}s tol={tol}");
        await PublishSafe(pt, "host.b.wall", ob.Wall.ToString("0.0000", CultureInfo.InvariantCulture));
        string cw = await WaitValueSafe(pt, "client.b.wall", 30f);
        float clientWall = cw == null ? -1f : float.Parse(cw, CultureInfo.InvariantCulture);
        float wtol = 1f / 20f + 1f / 60f + 0.15f;
        pt.Check("B.client_wall_agrees_with_host", ob.Wall > 0 && clientWall > 0 && Math.Abs(clientWall - ob.Wall) <= wtol,
            $"host={ob.Wall:0.000}s client={clientWall:0.000}s tol={wtol:0.000}s");
        _phase = "idle";
        await SignalSafe(pt, "host.b.done");
        await pt.WaitSignal("client.b.done", 60f);
        await SignalSafe(pt, "host.end");
    }

    static async Task Client(Playtest pt, PlayerNetworkEntityComponent hostP, PlayerNetworkEntityComponent clientP)
    {
        // Phase A: client 20 fps; attack, then dodge; the client's own tick spans.
        await FrameRate(pt, 20, "phaseA");
        var oa = StartWatch(() => clientP.CurrentState == PlayerEntityState.Attack);
        var od = StartWatch(() => clientP.CurrentState == PlayerEntityState.Dodge);
        await pt.WaitSignal("a.go", 60f);
        _phase = "phase A attack (client acts)";
        await pt.Pad.Tap(GamepadButton.West, 0.1f);
        await pt.Until(() => oa.Ended, 4f);
        await pt.Seconds(1.2f);
        _phase = "phase A dodge (client acts)";
        pt.Pad.Stick(Vector2.right);
        await pt.Pad.Tap(GamepadButton.South, 0.1f);
        await pt.Until(() => od.Ended, 4f);
        pt.Pad.Stick(Vector2.zero);
        await pt.Seconds(1f);
        await PublishSafe(pt, "client.a.counts", $"{oa.Ticks}|{od.Ticks}");
        await SignalSafe(pt, "client.a.done");

        // Phase B: client 60 fps. The watch on the Host's state starts before the Host presses (handshake).
        await FrameRate(pt, 60, "phaseB");
        var ow = StartWatch(() => hostP.CurrentState == PlayerEntityState.Attack);
        await SignalSafe(pt, "client.b.ready");
        await pt.WaitSignal("b.go", 60f);
        _phase = "phase B attack observed (host acts)";
        await pt.Until(() => ow.Ended, 4f);
        await PublishSafe(pt, "client.b.wall", ow.Wall.ToString("0.0000", CultureInfo.InvariantCulture));
        _phase = "idle";
        await SignalSafe(pt, "client.b.done");
        await pt.WaitSignal("host.end", 60f);
    }
}
