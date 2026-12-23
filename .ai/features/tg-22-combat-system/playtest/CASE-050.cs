// MS-05 CASE-050 (FEAT-018 N1 / AC-015: timings do not depend on frame rate; Solo). Round 3 (MS-05-r3 re-run of the failed wall-time check).
// Level I1 (virtual gamepad: RightShoulder = CycleAttack, West = Attack, South = Dodge, stick) and I3 (direct hit on the player's hurtbox,
// no enemy). Phases: 60 fps (baseline), 20 fps, unlimited (-1); then three more Attacks at 60 fps. The frame rate is restored to 60 at the end.
// Attack index is set explicitly to Sword (0) before the first phase (the selection survives Restart and session reuse, DEC-006).
// Per-tick observer: SimulationBehaviour.FixedUpdateNetwork (Ticks must be > 0).
// Frame log (correction F): every rendered frame gets its realtime, unscaledDeltaTime and Runner.Tick; each timed action notes the frames
// in which its start and its end were observed (one frame before and after included).
// Attack and Dodge wall-time verdict (correction F, "2 frames + 1 tick" computed from the actual frames): the start and the end were observed
// in frames i0 and i1; |wall - ticks/60| <= dt(i0) + dt(i1) + 1/60. Reported, not a verdict: the old average-based tolerance
// 2/measured + 1/60, and the longest frame in the action.
// Repeats at 60 fps (k = 1..3): pass when the average-based tolerance holds, or when the actual tolerance holds and a frame of the action is
// longer than 50 ms (the logged long frame that explains it; the 50 ms level is the playtester's definition, recorded in the check detail).
// Expected per phase (forward ticks):
//  - Attack (Sword, index 0): 36 ticks (+-1); wall-time within the actual tolerance.
//  - Dodge: forward ticks equal to the 60-fps baseline (+-1); wall-time within the actual tolerance.
//  - Hitstun on a direct hit: 15 ticks (+-1) at every frame rate.
//  - Measured frame rate within 20% of the target for 20 and 60 (P-3); the unlimited phase is recorded only.
//  - Console clean; Application.targetFrameRate is back to 60 after the case.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    // Per-tick observer: FixedUpdateNetwork, forward ticks only.
    public sealed class TickProbe : SimulationBehaviour
    {
        public PlayerNetworkEntityComponent Player;
        public bool Enabled;
        public int Attack, Dodge, Hitstun, Ticks;
        public override void FixedUpdateNetwork()
        {
            if (!Runner.IsForward) return;
            Ticks++;
            if (!Enabled || Player == null) return;
            if (Player.CurrentState == PlayerEntityState.Attack) Attack++;
            if (Player.CurrentState == PlayerEntityState.Dodge) Dodge++;
            if (Player.IsHitstunActive) Hitstun++;
        }
    }

    sealed class Timed
    {
        public float Wall = -1f, MaxDt, Dt0, Dt1, TolActual, TolAvg;
        public int Ticks, I0, I1;
    }

    sealed class Sel { public int Taps; public bool Ok; public int Index; }

    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>();
    static readonly List<int> FrameTick = new List<int>();
    static NetworkRunner _runner;
    static TickProbe _probe;

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
        FrameTick.Add(_runner != null && _runner.IsRunning ? _runner.Tick.Raw : -1);
    }

    // Length of frame i (clamped to the logged frames).
    static float DtAt(int i) => FrameDt.Count == 0 ? 0f : FrameDt[Math.Max(0, Math.Min(FrameDt.Count - 1, i))];

    static float MaxDt(int i0, int i1)
    {
        float m = 0f;
        for (int i = Math.Max(0, i0); i <= i1 && i < FrameDt.Count; i++) m = Math.Max(m, FrameDt[i]);
        return m;
    }

    // Frames from one before the start frame to one after the end frame: index, realtime, unscaled dt, tick.
    static string FrameLog(int i0, int i1)
    {
        var parts = new List<string>();
        for (int i = Math.Max(0, i0 - 1); i <= i1 + 1 && i < FrameDt.Count; i++)
            parts.Add(string.Format(CultureInfo.InvariantCulture, "[{0} t={1:0.000} dt={2:0.0}ms tick={3}]", i, FrameAt[i], FrameDt[i] * 1000f, FrameTick[i]));
        return string.Join(" ", parts);
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    // Wall-time from the first observation in the state to the first observation out of it, with the frame index of each observation.
    static async Task<(float wall, int i0, int i1)> WallTime(Func<bool> inState, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout, t0 = -1f;
        int f0 = -1;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool s = inState();
            if (s && t0 < 0f) { t0 = Time.realtimeSinceStartup; f0 = FrameAt.Count; }
            if (!s && t0 >= 0f) return (Time.realtimeSinceStartup - t0, f0, FrameAt.Count);
            await Playtest.NextFrame();
        }
        return (-1f, f0, FrameAt.Count);
    }

    // Attack Sword: the wall watch starts before the press; the frames are read after two more rendered frames.
    static async Task<Timed> TimedAttack(Playtest pt, PlayerNetworkEntityComponent p, float measured)
    {
        await Settle(p, 3f);
        _probe.Attack = 0; _probe.Enabled = true;
        var watch = WallTime(() => p.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Down(GamepadButton.West);
        await pt.Seconds(0.1f);
        pt.Pad.Up(GamepadButton.West);
        var (wall, i0, i1) = await watch;
        _probe.Enabled = false;
        await Settle(p, 3f);
        await Playtest.NextFrame(); await Playtest.NextFrame();
        return new Timed
        {
            Wall = wall, Ticks = _probe.Attack, I0 = i0, I1 = i1, Dt0 = DtAt(i0), Dt1 = DtAt(i1),
            MaxDt = MaxDt(i0, i1), TolActual = DtAt(i0) + DtAt(i1) + 1f / 60f, TolAvg = 2f / measured + 1f / 60f
        };
    }

    // Sets the own player's attack index: taps RightShoulder, waits up to 1.5 s per tap, at most 6 taps; then the index must stay for 1 s.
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
        var p = obj.GetComponent<PlayerNetworkEntityComponent>();
        var hurt = p.GetComponentInChildren<CombatHurtboxComponent>();
        _runner = pt.Runner;
        _probe = new GameObject("CASE-050 tick probe").AddComponent<TickProbe>();
        _probe.Player = p;
        pt.Runner.AddGlobal(_probe);
        Application.onBeforeRender += OnFrame;
        int baselineDodge = -1;
        try
        {
            var sel = await SelectOwn(pt, p, 0);
            pt.Check("setup.sword_selected", sel.Ok, $"taps={sel.Taps} index={sel.Index}");
            if (!sel.Ok) return;

            int[] targets = { 60, 20, -1 };
            foreach (int fps in targets)
            {
                Application.targetFrameRate = fps;
                await pt.Seconds(1f);
                string tag = fps < 0 ? "unlimited" : fps.ToString(CultureInfo.InvariantCulture);
                int f0 = Time.frameCount; float r0 = Time.realtimeSinceStartup; int k0 = pt.Runner.Tick.Raw;
                await pt.Seconds(2f);
                float measured = (Time.frameCount - f0) / (Time.realtimeSinceStartup - r0);
                float ticksPerSecond = (pt.Runner.Tick.Raw - k0) / (Time.realtimeSinceStartup - r0);
                pt.Check($"fps{tag}.ticks_per_second_60", Math.Abs(ticksPerSecond - 60f) <= 2f, $"ticks/s={ticksPerSecond:0.0}");
                if (fps > 0) pt.Check($"fps{tag}.measured_within_20pct", Math.Abs(measured - fps) / fps <= 0.2f, $"target={fps} measured={measured:0.0}");
                else pt.Note($"fps unlimited measured={measured:0.0} (record only)");

                // Attack (Sword, index 0).
                var a = await TimedAttack(pt, p, measured);
                double attackErrActual = Math.Abs(a.Wall - a.Ticks / 60f), attackErrAvg = attackErrActual;
                pt.Check($"fps{tag}.attack_36_ticks", Math.Abs(a.Ticks - 36) <= 1, $"ticks={a.Ticks}");
                pt.Check($"fps{tag}.attack_wall_time", a.Wall > 0 && attackErrActual <= a.TolActual,
                    $"wall={a.Wall:0.000}s ticks/60={a.Ticks / 60f:0.000}s tol(actual frames)={a.TolActual:0.000}s dt(start frame)={a.Dt0 * 1000:0.0}ms dt(end frame)={a.Dt1 * 1000:0.0}ms longest frame in action={a.MaxDt * 1000:0.0}ms");
                pt.Note($"fps{tag} attack: average-based tolerance {a.TolAvg:0.000}s -> {(a.Wall > 0 && attackErrAvg <= a.TolAvg ? "would pass" : "would fail")}; frames: {FrameLog(a.I0, a.I1)}");

                // Dodge with the stick.
                await pt.Seconds(0.5f);
                _probe.Dodge = 0; _probe.Enabled = true;
                pt.Pad.Stick(Vector2.right);
                var dodgeWatch = WallTime(() => p.CurrentState == PlayerEntityState.Dodge, 3f);
                pt.Pad.Down(GamepadButton.South);
                await pt.Seconds(0.1f);
                pt.Pad.Up(GamepadButton.South);
                var (dodgeWall, d0, d1) = await dodgeWatch;
                pt.Pad.Stick(Vector2.zero);
                _probe.Enabled = false;
                await Settle(p, 3f);
                await Playtest.NextFrame(); await Playtest.NextFrame();
                int dodgeTicks = _probe.Dodge;
                if (baselineDodge < 0) baselineDodge = dodgeTicks;
                float dodgeTol = DtAt(d0) + DtAt(d1) + 1f / 60f;
                pt.Check($"fps{tag}.dodge_ticks_equal_baseline", dodgeTicks > 0 && Math.Abs(dodgeTicks - baselineDodge) <= 1,
                    $"ticks={dodgeTicks} baseline={baselineDodge}");
                pt.Check($"fps{tag}.dodge_wall_time", dodgeWall > 0 && Math.Abs(dodgeWall - dodgeTicks / 60f) <= dodgeTol,
                    $"wall={dodgeWall:0.000}s ticks/60={dodgeTicks / 60f:0.000}s tol(actual frames)={dodgeTol:0.000}s");
                pt.Note($"fps{tag} dodge frames: {FrameLog(d0, d1)}");

                // Hitstun from a direct hit (I3).
                await pt.Seconds(0.5f);
                _probe.Hitstun = 0; _probe.Enabled = true;
                bool hit = hurt != null && hurt.TryApplyDamage(5);
                await pt.Seconds(0.8f);
                _probe.Enabled = false;
                await Settle(p, 3f);
                pt.Check($"fps{tag}.hit_applied", hit, $"hp={p.Health}");
                pt.Check($"fps{tag}.hitstun_15_ticks", Math.Abs(_probe.Hitstun - 15) <= 1, $"ticks={_probe.Hitstun}");
                await pt.Seconds(0.5f);
            }

            // Repeats of the Attack at 60 fps (k = 1..3).
            Application.targetFrameRate = 60;
            await pt.Seconds(1f);
            for (int k = 1; k <= 3; k++)
            {
                await pt.Seconds(0.5f);
                float r0 = Time.realtimeSinceStartup; int f0 = Time.frameCount;
                await pt.Seconds(1f);
                float measured = (Time.frameCount - f0) / (Time.realtimeSinceStartup - r0);
                var a = await TimedAttack(pt, p, measured);
                bool avgPass = a.Wall > 0 && Math.Abs(a.Wall - a.Ticks / 60f) <= a.TolAvg;
                bool actPass = a.Wall > 0 && Math.Abs(a.Wall - a.Ticks / 60f) <= a.TolActual;
                bool longFrame = a.MaxDt > 0.05f;
                pt.Check($"fps60.repeat{k}.attack_36_ticks", Math.Abs(a.Ticks - 36) <= 1, $"ticks={a.Ticks}");
                pt.Check($"fps60.repeat{k}.attack_wall_time", avgPass || (actPass && longFrame),
                    $"wall={a.Wall:0.000}s ticks/60={a.Ticks / 60f:0.000}s tol(average)={a.TolAvg:0.000}s avg_pass={avgPass} tol(actual)={a.TolActual:0.000}s actual_pass={actPass} longest frame={a.MaxDt * 1000:0.0}ms (long if > 50 ms)");
                pt.Note($"fps60 repeat{k} frames: {FrameLog(a.I0, a.I1)}");
            }
        }
        finally
        {
            Application.onBeforeRender -= OnFrame;
            Application.targetFrameRate = 60;
            if (_probe != null) _probe.Enabled = false;
            pt.Pad.Neutral();
            if (_probe != null)
            {
                pt.Check("tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
                pt.Runner.RemoveGlobal(_probe);
                UnityEngine.Object.Destroy(_probe.gameObject);
                _probe = null;
            }
        }
        pt.Check("framerate_restored_60", Application.targetFrameRate == 60, $"target={Application.targetFrameRate}");
        pt.Check("console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }
}
