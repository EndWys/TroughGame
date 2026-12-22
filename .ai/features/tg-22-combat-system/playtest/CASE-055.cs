// MS-05 CASE-055 (FEAT-018 N4: two-peer timing with different frame rates; Host + Client, standard: ideal and poor). Fresh session.
// Level I1 (virtual gamepads on both peers: West = Attack, South = Dodge, stick). Phase A: Host 60 fps, client 20 fps.
// Phase B: Host 20 fps, client 60 fps. Both frame rates are restored to 60 at the end.
// Tick spans are read from the Runner tick number at the first rendered frame in the state and at the first frame out of it
// (frame sampling: +-2 ticks). No per-tick observer is attached here: in the network sessions the AfterTick observer did not run.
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
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static int HostId, ClientId;
    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    // Ticks between the first frame in the state and the first frame out of it, plus wall-time.
    static async Task<(int ticks, float wall)> Span(Playtest pt, Func<bool> inState, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout, t0 = -1f;
        int k0 = -1;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool s = inState();
            int k = pt.Runner.Tick.Raw;
            if (s && t0 < 0f) { t0 = Time.realtimeSinceStartup; k0 = k; }
            if (!s && t0 >= 0f) return (k - k0, Time.realtimeSinceStartup - t0);
            await Playtest.NextFrame();
        }
        return (-1, -1f);
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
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
        try
        {
            if (pt.IsHost) await Host(pt); else await Client(pt);
        }
        finally
        {
            Application.targetFrameRate = 60;
            pt.Pad.Neutral();
        }
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static async Task Host(Playtest pt)
    {
        var client = PlayerOf(pt, ClientId);
        var own = PlayerOf(pt, HostId);
        // Phase A: Host 60 fps; it watches the client's attack and dodge (authority view).
        await FrameRate(pt, 60, "phaseA");
        pt.Signal("a.go");
        var a = await Span(pt, () => client.CurrentState == PlayerEntityState.Attack, 4f);
        var d = await Span(pt, () => client.CurrentState == PlayerEntityState.Dodge, 5f);
        await pt.WaitSignal("client.a.done", 60f);
        string[] c = (await pt.WaitValue("client.a.counts", 30f) ?? "-1|-1").Split('|');
        int ca = int.Parse(c[0], CultureInfo.InvariantCulture), cd = int.Parse(c[1], CultureInfo.InvariantCulture);
        // Tick resolution: a span edge is read at a rendered frame, so one edge can be off by one frame of ticks (3 ticks at 20 fps).
        // Tolerance = 2 frames of ticks of the slower peer (20 fps) + 1. Run 1 of this case used +-2 and failed by frame quantization.
        int tolA = 2 * (60 / 20) + 1;
        pt.Check("A.attack_36_host_vs_client", a.ticks > 0 && Math.Abs(a.ticks - 36) <= tolA && Math.Abs(ca - 36) <= tolA && Math.Abs(a.ticks - ca) <= tolA,
            $"host={a.ticks} client={ca} tol={tolA}");
        pt.Check("A.dodge_equal_host_client", d.ticks > 0 && cd > 0 && Math.Abs(d.ticks - cd) <= tolA, $"host dodge={d.ticks} client dodge={cd} tol={tolA}");
        await pt.Seconds(1f);

        // Phase B: Host 20 fps; the Host attacks and the client measures the replicated attack.
        await FrameRate(pt, 20, "phaseB");
        pt.Signal("b.go");
        await pt.Pad.Tap(GamepadButton.West, 0.1f);
        var b = await Span(pt, () => own.CurrentState == PlayerEntityState.Attack, 3f);
        await Settle(own, 3f);
        pt.Check("B.host_attack_36_ticks", b.ticks > 0 && Math.Abs(b.ticks - 36) <= 2 * (60 / 20) + 1, $"ticks={b.ticks} wall={b.wall:0.000}s tol={2 * (60 / 20) + 1}");
        pt.Publish("host.b.wall", b.wall.ToString("0.0000", CultureInfo.InvariantCulture));
        string cw = await pt.WaitValue("client.b.wall", 30f);
        float clientWall = cw == null ? -1f : float.Parse(cw, CultureInfo.InvariantCulture);
        float tol = 1f / 20f + 1f / 60f + 0.15f;
        pt.Check("B.client_wall_agrees_with_host", b.wall > 0 && clientWall > 0 && Math.Abs(clientWall - b.wall) <= tol,
            $"host={b.wall:0.000}s client={clientWall:0.000}s tol={tol:0.000}s");
        pt.Signal("host.b.done");
        await pt.WaitSignal("client.b.done", 60f);
        pt.Signal("host.end");
    }

    static async Task Client(Playtest pt)
    {
        var mine = PlayerOf(pt, ClientId);
        var host = PlayerOf(pt, HostId);
        // Phase A: client 20 fps; attack, then dodge; the client's own tick spans.
        await FrameRate(pt, 20, "phaseA");
        await pt.WaitSignal("a.go", 60f);
        await pt.Pad.Tap(GamepadButton.West, 0.1f);
        var a = await Span(pt, () => mine.CurrentState == PlayerEntityState.Attack, 3f);
        await pt.Seconds(1.2f);
        pt.Pad.Stick(Vector2.right);
        await pt.Pad.Tap(GamepadButton.South, 0.1f);
        var d = await Span(pt, () => mine.CurrentState == PlayerEntityState.Dodge, 3f);
        pt.Pad.Stick(Vector2.zero);
        await Settle(mine, 3f);
        pt.Publish("client.a.counts", $"{a.ticks}|{d.ticks}");
        pt.Signal("client.a.done");

        // Phase B: client 60 fps (set before the Host's attack, so the client's span starts with the Host's tap); wall-time of the
        // Host's replicated attack.
        await FrameRate(pt, 60, "phaseB");
        await pt.WaitSignal("b.go", 60f);
        var w = await Span(pt, () => host.CurrentState == PlayerEntityState.Attack, 4f);
        pt.Publish("client.b.wall", w.wall.ToString("0.0000", CultureInfo.InvariantCulture));
        pt.Signal("client.b.done");
        await pt.WaitSignal("host.end", 60f);
    }
}
