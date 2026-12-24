// tg-31 MS-01 CASE-001 (AC-04; RQ-02). Solo, Level I1: the scenario adds its own Gamepad device and sends full
// GamepadState frames (leftStick = move, rightStick = aim stick, buttonWest = attack). Start: Scene_TechnicalPrototype,
// Fusion single player. Written before the first run.
// Expected:
//  - before any press ILocalInputReader.ReadButton(Attack).LastPressDevice is Unknown; after the first press it is Gamepad;
//  - attack 1: walking right, right stick up-left (-0.707, 0.707), buttonWest tap: CombatAction.Direction within 0.5 degree
//    of up-left, facing NorthWest (nearest of four), LatestAim.Kind is Direction;
//  - stick released, walking left, second tap: the same up-left direction (last stick direction kept);
//  - stick deflected 0.15 the other way (down-right), walking right, third tap: ignored, still up-left (the 0.15 deflection
//    is inside the stick dead zone, AC-04).
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class PlaytestScenario
{
    static readonly Vector2 UpLeft = new Vector2(-0.70710678f, 0.70710678f);
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Still = Vector2.zero;

    static PlayerNetworkEntityComponent P;
    static Gamepad Pad;
    static readonly Dictionary<uint, Vector2> Directions = new Dictionary<uint, Vector2>();
    static readonly Dictionary<uint, PlayerFacingDirection> Facings = new Dictionary<uint, PlayerFacingDirection>();

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;

        var registry = pt.Resolve<NetworkEntityRegistry>();
        bool spawned = await pt.Until(() =>
            (P = registry.GetByType(PlayerNetworkEntityConstants.Player).OfType<PlayerNetworkEntityComponent>().FirstOrDefault()) != null,
            pt.TimeoutSeconds, Track);
        pt.Check("player.spawned", spawned, spawned ? P.name : "no player entity");
        if (!spawned) return;

        var reader = pt.Resolve<ILocalInputReader>();
        pt.Check("device.unknown_before_press",
            reader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice == LocalInputDeviceKind.Unknown,
            reader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice.ToString());

        Pad = InputSystem.AddDevice<Gamepad>("CASE-001 Pad");
        try
        {
            var a1 = await Strike(pt, "attack1", Right, UpLeft);
            pt.Check("device.gamepad_after_press",
                reader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice == LocalInputDeviceKind.Gamepad,
                reader.ReadButton(PlayerInputActionConstants.Attack).LastPressDevice.ToString());
            CheckAttack(pt, "attack1", a1, UpLeft, walkDx: a1.walkDx, walkSign: 1);

            var a2 = await Strike(pt, "attack2_released", Left, Still);
            CheckAttack(pt, "attack2_released", a2, UpLeft, walkDx: a2.walkDx, walkSign: -1);

            var a3 = await Strike(pt, "attack3_deflected_0.15", Right, new Vector2(0.10606602f, -0.10606602f));
            CheckAttack(pt, "attack3_deflected_0.15", a3, UpLeft, walkDx: a3.walkDx, walkSign: 1);

            pt.Check("attacks.count", Directions.Count == 3, $"recorded executions={Directions.Count}");
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
        pt.CaptureCamera("01-after-attacks");
    }

    static void CheckAttack(Playtest pt, string tag, Attack a, Vector2 expected, float walkDx, int walkSign)
    {
        pt.Check(tag + ".walked", walkSign * walkDx > 0.2f, $"walk dx={Playtest.F(walkDx)} (expected sign {walkSign})");
        pt.Check(tag + ".started", a.Started, $"execution {a.Exec}");
        bool hasDir = Directions.TryGetValue(a.Exec, out Vector2 dir);
        float angle = hasDir ? Vector2.Angle(dir, expected) : -1f;
        pt.Check(tag + ".direction", hasDir && angle <= 0.5f,
            hasDir ? $"dir=({Playtest.F(dir.x)}, {Playtest.F(dir.y)}) angle={Playtest.F(angle)} deg" : "not recorded");
        bool hasFacing = Facings.TryGetValue(a.Exec, out PlayerFacingDirection facing);
        pt.Check(tag + ".facing_nearest", hasFacing && facing == Nearest(expected), facing.ToString());
        pt.Check(tag + ".latest_aim_direction", P.LatestAim.Kind == PlayerAimKind.Direction,
            $"kind={P.LatestAim.Kind} value=({Playtest.F(P.LatestAim.Value.x)}, {Playtest.F(P.LatestAim.Value.y)})");
    }

    static PlayerFacingDirection Nearest(Vector2 d)
    {
        PlayerFacingDirection best = PlayerFacingDirection.SouthEast;
        float bestDot = float.NegativeInfinity;
        foreach (PlayerFacingDirection f in System.Enum.GetValues(typeof(PlayerFacingDirection)))
        {
            float dot = Vector2.Dot(d.normalized, PlayerFacingDirectionUtility.ToVector(f).normalized);
            if (dot > bestDot) { bestDot = dot; best = f; }
        }
        return best;
    }

    struct Attack
    {
        public uint Exec;
        public bool Started;
        public float walkDx;
    }

    // Walk with `walk` for 0.4 s, then tap buttonWest while the stick holds `stick`, then release and wait for Idle.
    static async Task<Attack> Strike(Playtest pt, string tag, Vector2 walk, Vector2 stick)
    {
        Send(walk, stick, false);
        float x0 = P.transform.position.x;
        await pt.Seconds(0.4f, _ => Track());
        float walkDx = P.transform.position.x - x0;

        uint before = P.CombatAction.ExecutionId;
        Send(walk, stick, true);
        await pt.Seconds(0.12f, _ => Track());
        Send(walk, stick, false);
        bool started = await pt.Until(() => P.CombatAction.ExecutionId != before, 1.5f, Track);
        await pt.Until(() => P.CurrentState != PlayerEntityState.Attack, 4f, Track);
        Send(Still, Still, false);
        await pt.Until(() => P.CurrentState == PlayerEntityState.Idle, 3f, Track);
        await pt.Seconds(0.3f, _ => Track());
        Track();
        return new Attack { Exec = P.CombatAction.ExecutionId, Started = started, walkDx = walkDx };
    }

    static void Send(Vector2 left, Vector2 right, bool west)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = right;
        state = state.WithButton(GamepadButton.West, west);
        InputSystem.QueueStateEvent(Pad, state);
    }

    // Records the direction and facing of every execution while its attack runs (both are cleared or change later).
    static void Track()
    {
        if (P == null) return;
        uint exec = P.CombatAction.ExecutionId;
        Vector2 dir = P.CombatAction.Direction;
        if (exec == 0 || dir.sqrMagnitude < 0.0001f) return;
        Directions[exec] = dir;
        Facings[exec] = P.FacingDirection;
    }
}
