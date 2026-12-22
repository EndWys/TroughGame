// r2 (Milestone Rework attempt 1 re-run): only the wall-time measurement changed. The wall-time watch starts before the press
// (press, short wait, release, then await the watch). Tolerances are unchanged.
// MS-05 CASE-050 (FEAT-018 N1 / AC-015: timings do not depend on frame rate; Solo). Level I1 (virtual gamepad: West = Attack,
// South = Dodge, stick) and I3 (direct hit on the player's hurtbox, no enemy). Phases: 60 (baseline), 20, unlimited (-1); the frame rate
// is restored to 60 at the end. No enemy is spawned (Match stays Waiting).
// Expected per phase (forward ticks counted in AfterTick, Runner.IsForward):
//  - Attack (Sword, index 0): 36 ticks (+-1), wall-time = ticks/60 within 2 frames + 1 tick.
//  - Dodge: forward ticks equal to the 60-fps baseline (+-1); wall-time = ticks/60 within 2 frames + 1 tick.
//  - Hitstun on a direct hit: 15 ticks (+-1) (CombatHitReaction timing); the same at every frame rate.
//  - Measured frame rate within 20% of the target for 20 and 60 (Р-3); the unlimited phase is recorded only.
//  - Console clean; Application.targetFrameRate is back to 60 after the case.
using System;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    public sealed class StateProbe : SimulationBehaviour, IAfterTick
    {
        public PlayerNetworkEntityComponent Player;
        public bool Enabled;
        public int Attack, Dodge, Hitstun;

        public void AfterTick()
        {
            if (!Enabled || Player == null || !Runner.IsForward) return;
            if (Player.CurrentState == PlayerEntityState.Attack) Attack++;
            if (Player.CurrentState == PlayerEntityState.Dodge) Dodge++;
            if (Player.IsHitstunActive) Hitstun++;
        }
    }

    static StateProbe _probe;

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion)
                 && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    // Wall-time from the first frame in the state to the first frame out of it.
    static async Task<float> WallTime(Func<bool> inState, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout, t0 = -1f;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool s = inState();
            if (s && t0 < 0f) t0 = Time.realtimeSinceStartup;
            if (!s && t0 >= 0f) return Time.realtimeSinceStartup - t0;
            await Playtest.NextFrame();
        }
        return -1f;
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
        _probe = pt.Runner.gameObject.AddComponent<StateProbe>();
        _probe.Player = p;
        pt.Runner.AddGlobal(_probe);
        int baselineDodge = -1;
        try
        {
            int[] targets = { 60, 20, -1 };
            foreach (int fps in targets)
            {
                Application.targetFrameRate = fps;
                await pt.Seconds(1f);
                string tag = fps < 0 ? "unlimited" : fps.ToString();
                int f0 = Time.frameCount; float r0 = Time.realtimeSinceStartup; int k0 = pt.Runner.Tick.Raw;
                await pt.Seconds(2f);
                float measured = (Time.frameCount - f0) / (Time.realtimeSinceStartup - r0);
                // Forward ticks per real second (AC-015: ForwardTicks за 1 с = 60 +-2, independent of the frame rate).
                float ticksPerSecond = (pt.Runner.Tick.Raw - k0) / (Time.realtimeSinceStartup - r0);
                pt.Check($"fps{tag}.ticks_per_second_60", Math.Abs(ticksPerSecond - 60f) <= 2f, $"ticks/s={ticksPerSecond:0.0}");
                float frameTol = 2f / measured + 1f / 60f;
                if (fps > 0) pt.Check($"fps{tag}.measured_within_20pct", Math.Abs(measured - fps) / fps <= 0.2f, $"target={fps} measured={measured:0.0}");
                else pt.Note($"fps unlimited measured={measured:0.0} (record only)");

                // Attack (Sword).
                await Settle(p, 3f);
                _probe.Attack = 0; _probe.Enabled = true;
                // r2: the wall-time watch starts before the press (run 1 started after the release and read late).
                var attackWallTask = WallTime(() => p.CurrentState == PlayerEntityState.Attack, 3f);
                pt.Pad.Down(GamepadButton.West);
                await pt.Seconds(0.1f);
                pt.Pad.Up(GamepadButton.West);
                float attackWall = await attackWallTask;
                _probe.Enabled = false;
                await Settle(p, 3f);
                int attackTicks = _probe.Attack;
                pt.Check($"fps{tag}.attack_36_ticks", Math.Abs(attackTicks - 36) <= 1, $"ticks={attackTicks}");
                pt.Check($"fps{tag}.attack_wall_time", attackWall > 0 && Math.Abs(attackWall - attackTicks / 60f) <= frameTol,
                    $"wall={attackWall:0.000}s ticks/60={attackTicks / 60f:0.000}s tol={frameTol:0.000}");

                // Dodge with the stick.
                await pt.Seconds(0.5f);
                _probe.Dodge = 0; _probe.Enabled = true;
                pt.Pad.Stick(Vector2.right);
                var dodgeWallTask = WallTime(() => p.CurrentState == PlayerEntityState.Dodge, 3f);
                pt.Pad.Down(GamepadButton.South);
                await pt.Seconds(0.1f);
                pt.Pad.Up(GamepadButton.South);
                float dodgeWall = await dodgeWallTask;
                pt.Pad.Stick(Vector2.zero);
                _probe.Enabled = false;
                await Settle(p, 3f);
                int dodgeTicks = _probe.Dodge;
                if (baselineDodge < 0) baselineDodge = dodgeTicks;
                pt.Check($"fps{tag}.dodge_ticks_equal_baseline", dodgeTicks > 0 && Math.Abs(dodgeTicks - baselineDodge) <= 1,
                    $"ticks={dodgeTicks} baseline={baselineDodge}");
                pt.Check($"fps{tag}.dodge_wall_time", dodgeWall > 0 && Math.Abs(dodgeWall - dodgeTicks / 60f) <= frameTol,
                    $"wall={dodgeWall:0.000}s ticks/60={dodgeTicks / 60f:0.000}s tol={frameTol:0.000}");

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
        }
        finally
        {
            Application.targetFrameRate = 60;
            if (_probe != null) { _probe.Enabled = false; }
            pt.Pad.Neutral();
        }
        pt.Check("framerate_restored_60", Application.targetFrameRate == 60, $"target={Application.targetFrameRate}");
        pt.Check("console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }
}
