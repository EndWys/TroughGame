// MS-05 CASE-055 (FEAT-018 N4: two-peer timing with different frame rates; Host + Client, standard: ideal and poor). Fresh session.
// Level I1 (virtual gamepads on both peers: West = Attack, South = Dodge, stick). Phase A: Host 60 fps, client 20 fps.
// Phase B: Host 20 fps, client 60 fps. Both frame rates are restored to 60 at the end.
// r2 (Milestone Rework attempt 1 re-run), corrections:
//  1. Tick spans come from a SimulationBehaviour observer (FixedUpdateNetwork) on each peer: the tick number at the first forward tick in
//     the state and at the first forward tick out of it. The observer's Ticks must be > 0 on each peer. No rendered-frame sampling.
//     Tick tolerance is +-2 ticks (restored; the previous +-7 was rejected).
//  2. Phase B: the client starts its watch on the Host's state before the Host presses (handshake "client.b.ready"), so the span is not missed.
//  5. Fusion statistics on both peers (per-frame sums of CompleteSnapshot, divided by the seconds of the case) are written to
//     <evidence>/<role>/stats.json: InBandwidth, OutBandwidth, InPackets, OutPackets, TimeResets, Resimulations, ForwardTicks, RTT.
// Expected:
//  Phase A (client attacks and dodges):
//    - the client's Attack lasts 36 ticks (+-2) on the client (owner) and on the Host (authority view); the two agree within 2.
//    - the client's Dodge tick span is equal on the Host and on the client (+-2) and greater than 0.
//  Phase B (Host attacks):
//    - the Host's Attack lasts 36 ticks (+-2) on the Host.
//    - the wall-time of that Attack on the client (replicated state) agrees with the Host's wall-time within 1 Host frame + 1 tick +
//      RTT jitter (0.15 s here).
//  Measured frame rate within 20% of the target on both peers (recorded).
//  Console clean on both peers.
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

    static int HostId, ClientId;
    static Playtest _pt;
    static TickProbe _probe;
    static readonly List<Watch> Watches = new List<Watch>();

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
        int k = _pt.Runner.Tick.Raw;
        float now = Time.realtimeSinceStartup;
        foreach (var w in Watches)
        {
            if (w.Ended) continue;
            bool s = w.InState();
            if (s && !w.Started) { w.Started = true; w.StartTick = k; w.StartWall = now; }
            else if (!s && w.Started) { w.Ended = true; w.EndTick = k; w.EndWall = now; }
        }
    }

    static void OnRender()
    {
        if (_pt == null || _pt.Runner == null) return;
        if (!_pt.Runner.TryGetFusionStatistics(out FusionStatisticsManager m)) return;
        var s = m.CompleteSnapshot;
        _inBw += s.InBandwidth; _outBw += s.OutBandwidth; _inPk += s.InPackets; _outPk += s.OutPackets;
        _resets += s.TimeResets; _resim += s.Resimulations; _fwd += s.ForwardTicks;
        if (s.RoundTripTime > 0) _rtt = s.RoundTripTime;
        _statFrames++;
    }

    static async Task FrameRate(Playtest pt, int target, string tag)
    {
        Application.targetFrameRate = target;
        await pt.Seconds(1f);
        int f0 = Time.frameCount; float r0 = Time.realtimeSinceStartup;
        await pt.Seconds(2f);
        float measured = (Time.frameCount - f0) / (Time.realtimeSinceStartup - r0);
        pt.Check($"{pt.Role}.{tag}.fps_within_20pct", Math.Abs(measured - target) / target <= 0.2f, $"target={target} measured={measured:0.0}");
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
        pt.Publish("pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        HostId = int.Parse(await pt.WaitValue("pid.host"), CultureInfo.InvariantCulture);
        ClientId = int.Parse(await pt.WaitValue("pid.client"), CultureInfo.InvariantCulture);
        bool ok = await pt.Until(() => PlayerOf(pt, HostId) != null && PlayerOf(pt, ClientId) != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok);
        if (!ok) return;
        _pt = pt;
        _probe = new GameObject("CASE-055 tick probe").AddComponent<TickProbe>();
        _probe.OnForwardTick = OnTick;
        pt.Runner.AddGlobal(_probe);
        Application.onBeforeRender += OnRender;
        float t0 = Time.realtimeSinceStartup;
        try
        {
            if (pt.IsHost) await Host(pt); else await Client(pt);
        }
        finally
        {
            Application.onBeforeRender -= OnRender;
            WriteStats(pt, Time.realtimeSinceStartup - t0);
            Application.targetFrameRate = 60;
            pt.Pad.Neutral();
            pt.Check(pt.Role + ".tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
            pt.Runner.RemoveGlobal(_probe);
            UnityEngine.Object.Destroy(_probe.gameObject);
            _probe = null;
        }
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static async Task Host(Playtest pt)
    {
        var client = PlayerOf(pt, ClientId);
        var own = PlayerOf(pt, HostId);
        // Phase A: Host 60 fps; it watches the client's attack and dodge (authority view).
        await FrameRate(pt, 60, "phaseA");
        var oa = StartWatch(() => client.CurrentState == PlayerEntityState.Attack);
        var od = StartWatch(() => client.CurrentState == PlayerEntityState.Dodge);
        pt.Signal("a.go");
        await pt.Until(() => oa.Ended, 5f);
        await pt.Until(() => od.Ended, 6f);
        await pt.WaitSignal("client.a.done", 60f);
        string[] c = (await pt.WaitValue("client.a.counts", 30f) ?? "-1|-1").Split('|');
        int ca = int.Parse(c[0], CultureInfo.InvariantCulture), cd = int.Parse(c[1], CultureInfo.InvariantCulture);
        int tol = 2;
        pt.Check("A.attack_36_host_vs_client", oa.Ticks > 0 && Math.Abs(oa.Ticks - 36) <= tol && Math.Abs(ca - 36) <= tol && Math.Abs(oa.Ticks - ca) <= tol,
            $"host={oa.Ticks} client={ca} wall host={oa.Wall:0.000}s tol={tol}");
        pt.Check("A.dodge_equal_host_client", od.Ticks > 0 && cd > 0 && Math.Abs(od.Ticks - cd) <= tol, $"host dodge={od.Ticks} client dodge={cd} tol={tol}");
        await pt.Seconds(1f);

        // Phase B: Host 20 fps; the Host attacks and the client measures the replicated attack.
        await FrameRate(pt, 20, "phaseB");
        var ob = StartWatch(() => own.CurrentState == PlayerEntityState.Attack);
        pt.Signal("b.go_pending");
        await pt.WaitSignal("client.b.ready", 60f);
        pt.Signal("b.go");
        await pt.Pad.Tap(GamepadButton.West, 0.1f);
        await pt.Until(() => ob.Ended, 3f);
        await Settle(own, 3f);
        pt.Check("B.host_attack_36_ticks", ob.Ticks > 0 && Math.Abs(ob.Ticks - 36) <= tol, $"ticks={ob.Ticks} wall={ob.Wall:0.000}s tol={tol}");
        pt.Publish("host.b.wall", ob.Wall.ToString("0.0000", CultureInfo.InvariantCulture));
        string cw = await pt.WaitValue("client.b.wall", 30f);
        float clientWall = cw == null ? -1f : float.Parse(cw, CultureInfo.InvariantCulture);
        float wtol = 1f / 20f + 1f / 60f + 0.15f;
        pt.Check("B.client_wall_agrees_with_host", ob.Wall > 0 && clientWall > 0 && Math.Abs(clientWall - ob.Wall) <= wtol,
            $"host={ob.Wall:0.000}s client={clientWall:0.000}s tol={wtol:0.000}s");
        pt.Signal("host.b.done");
        await pt.WaitSignal("client.b.done", 60f);
        pt.Signal("host.end");
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    static async Task Client(Playtest pt)
    {
        var mine = PlayerOf(pt, ClientId);
        var host = PlayerOf(pt, HostId);
        // Phase A: client 20 fps; attack, then dodge; the client's own tick spans.
        await FrameRate(pt, 20, "phaseA");
        var oa = StartWatch(() => mine.CurrentState == PlayerEntityState.Attack);
        var od = StartWatch(() => mine.CurrentState == PlayerEntityState.Dodge);
        await pt.WaitSignal("a.go", 60f);
        await pt.Pad.Tap(GamepadButton.West, 0.1f);
        await pt.Until(() => oa.Ended, 4f);
        await pt.Seconds(1.2f);
        pt.Pad.Stick(Vector2.right);
        await pt.Pad.Tap(GamepadButton.South, 0.1f);
        await pt.Until(() => od.Ended, 4f);
        pt.Pad.Stick(Vector2.zero);
        await Settle(mine, 3f);
        pt.Publish("client.a.counts", $"{oa.Ticks}|{od.Ticks}");
        pt.Signal("client.a.done");

        // Phase B: client 60 fps. The watch on the Host's state is started before the Host presses (handshake), so the span is not missed.
        await FrameRate(pt, 60, "phaseB");
        var ow = StartWatch(() => host.CurrentState == PlayerEntityState.Attack);
        pt.Signal("client.b.ready");
        await pt.WaitSignal("b.go", 60f);
        await pt.Until(() => ow.Ended, 4f);
        pt.Publish("client.b.wall", ow.Wall.ToString("0.0000", CultureInfo.InvariantCulture));
        pt.Signal("client.b.done");
        await pt.WaitSignal("host.end", 60f);
    }
}
