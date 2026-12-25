// tg-34 MS-01 CASE-001 (AC-02, AC-03; RQ-01, RQ-02, RQ-03). Solo, Level I1: the scenario adds its own Gamepad device and
// sends full GamepadState frames (leftStick = walk, rightStick = look stick, buttonNorth = gamepad activity that is not a
// game command). Start: Scene_TechnicalPrototype, Fusion single player. Written before the first run.
// Order is fixed by the device rule: keyboard and mouse is the device at start, so the 0.2 stick deflection runs first.
// Expected:
//  A  keyboard and mouse active at start; right stick 0.2 (down-right, inside the dead zone of the stick) for 0.6 s:
//     ActiveDevice stays KeyboardMouse, no device change, facing unchanged.
//  B  buttonNorth tap (no stick): ActiveDevice changes once to Gamepad; LatestLookAim is Direction, unit length and
//     constant over 0.6 s; facing = nearest of that direction.
//  C  left stick walks left 0.4 s, right stick released: LatestLookAim unchanged, facing unchanged (walk does not aim).
//  D  right stick up-left (-0.707, 0.707) standing 0.5 s: LatestLookAim within 0.5 degree of up-left, facing NorthWest.
//  E  walk right 0.4 s with the right stick still up-left: facing NorthWest, aim unchanged.
//  F  right stick released, walk left 0.4 s: LatestLookAim keeps up-left (last direction), facing NorthWest.
//  Device: exactly one device change in the whole run (KeyboardMouse -> Gamepad, caused by the B press). A change without a
//  command makes the run invalid (reported as device.only_command_changes).
// Note: phase A is a 0.2 deflection; if the stick memory takes it as the first deflection, the random direction of B equals
// it. That is recorded as a note (random.equals_0.2_deflection), not as a pass or fail of AC-02.
using System;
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
    static readonly Vector2 Stick02 = new Vector2(0.14142136f, -0.14142136f); // magnitude 0.2, down-right
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Still = Vector2.zero;

    sealed class Sample
    {
        public string Phase;
        public LocalInputDeviceKind Device;
        public PlayerAimKind Kind;
        public Vector2 Look;
        public PlayerFacingDirection Facing;
        public Vector2 Pos;
    }

    static PlayerNetworkEntityComponent P;
    static ILocalInputReader Reader;
    static Gamepad Pad;
    static string Phase = "start";
    static LocalInputDeviceKind LastDevice = LocalInputDeviceKind.Unknown;
    static readonly List<string> DeviceChanges = new List<string>();
    static readonly List<Sample> Samples = new List<Sample>();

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

        Reader = pt.Resolve<ILocalInputReader>();
        LastDevice = Reader.ActiveDevice;
        pt.Check("device.keyboard_mouse_at_start", LastDevice == LocalInputDeviceKind.KeyboardMouse, LastDevice.ToString());
        Pad = InputSystem.AddDevice<Gamepad>("CASE-001 Pad");
        try
        {
            // A: 0.2 deflection while keyboard and mouse are active.
            Phase = "A";
            Send(Still, Still);
            await Hold(pt, 0.3f);
            PlayerFacingDirection facingA = P.FacingDirection;
            Send(Still, Stick02);
            await Hold(pt, 0.6f);
            pt.Check("A.device_stays_keyboard_mouse", Reader.ActiveDevice == LocalInputDeviceKind.KeyboardMouse && DeviceChanges.Count == 0,
                $"active={Reader.ActiveDevice} changes={DeviceChanges.Count}");
            pt.Check("A.facing_unchanged_by_0.2", Of("A").All(s => s.Facing == facingA), $"facing before={facingA}");
            Send(Still, Still);
            await Hold(pt, 0.2f);

            // B: gamepad activity (a button that is not a game command), no stick.
            Phase = "B";
            await Tap(pt, north: true, 0.1f);
            await Hold(pt, 0.6f);
            // The window starts 10 rendered frames after the device switch: the look of the first frames still belongs to the
            // keyboard and mouse (phase B begins before the press), and the simulation takes a tick to read the new device.
            var b = Of("B");
            int firstGamepad = b.FindIndex(s => s.Device == LocalInputDeviceKind.Gamepad);
            var bg = firstGamepad < 0 ? new List<Sample>() : b.Skip(firstGamepad + 10).ToList();
            pt.Check("B.device_gamepad", Reader.ActiveDevice == LocalInputDeviceKind.Gamepad, Reader.ActiveDevice.ToString());
            pt.Check("B.device_changed_once", DeviceChanges.Count == 1, string.Join("; ", DeviceChanges));
            Vector2 r0 = bg.Count > 0 ? bg[bg.Count - 1].Look : Vector2.zero;
            pt.Check("B.look_is_direction", bg.Count > 0 && bg.All(s => s.Kind == PlayerAimKind.Direction), $"samples after switch={bg.Count}");
            pt.Check("B.look_unit_length", bg.Count > 0 && bg.All(s => Math.Abs(s.Look.magnitude - 1f) < 0.01f),
                $"R0=({F(r0.x)}, {F(r0.y)})");
            pt.Check("B.look_constant", bg.Count > 0 && bg.All(s => Vector2.Angle(s.Look, r0) <= 0.5f), "max angle to R0 checked over window");
            pt.Check("B.facing_nearest_of_R0", bg.Count > 0 && bg.All(s => s.Facing == Nearest(r0)), $"R0 nearest={Nearest(r0)}");
            if (b.Count > 0 && Vector2.Angle(r0, Stick02) <= 0.5f)
                pt.Note("random.equals_0.2_deflection: the 0.2 deflection of phase A set the stick memory; AC-02 random part not isolated in this run");

            // C: walk left, stick released (still the random direction).
            Phase = "C";
            float x0 = P.transform.position.x;
            Send(Left, Still);
            await Hold(pt, 0.4f);
            float dxC = P.transform.position.x - x0;
            var c = Of("C");
            pt.Check("C.walked_left", dxC < -0.1f, $"dx={F(dxC)}");
            pt.Check("C.look_stays_R0_while_walking", c.Count > 0 && c.All(s => Vector2.Angle(s.Look, r0) <= 0.5f), "");
            pt.Check("C.facing_stays_R0_nearest_while_walking", c.Count > 0 && c.All(s => s.Facing == Nearest(r0)), "");

            // D: right stick deflected up-left, standing.
            Phase = "D";
            Send(Still, UpLeft);
            await Hold(pt, 0.5f);
            var d = Of("D");
            pt.Check("D.look_is_stick_direction", d.Count > 0 && d.Last().Look is var lk && Vector2.Angle(lk, UpLeft) <= 0.5f,
                d.Count > 0 ? $"look=({F(d.Last().Look.x)}, {F(d.Last().Look.y)})" : "no samples");
            pt.Check("D.facing_NorthWest_standing", d.Count > 0 && d.Last().Facing == PlayerFacingDirection.NorthWest, d.Count > 0 ? d.Last().Facing.ToString() : "");

            // E: walk right while the stick still points up-left.
            Phase = "E";
            x0 = P.transform.position.x;
            Send(Right, UpLeft);
            await Hold(pt, 0.4f);
            float dxE = P.transform.position.x - x0;
            var e = Of("E");
            pt.Check("E.walked_right", dxE > 0.1f, $"dx={F(dxE)}");
            pt.Check("E.facing_NorthWest_while_walking_right", e.Count > 0 && e.All(s => s.Facing == PlayerFacingDirection.NorthWest), "");
            pt.Check("E.look_is_stick_direction", e.Count > 0 && e.All(s => Vector2.Angle(s.Look, UpLeft) <= 0.5f), "");

            // F: stick released, walk left.
            Phase = "F";
            x0 = P.transform.position.x;
            Send(Left, Still);
            await Hold(pt, 0.4f);
            float dxF = P.transform.position.x - x0;
            var f = Of("F");
            pt.Check("F.walked_left", dxF < -0.1f, $"dx={F(dxF)}");
            pt.Check("F.look_keeps_last_stick_direction", f.Count > 0 && f.All(s => Vector2.Angle(s.Look, UpLeft) <= 0.5f), "");
            pt.Check("F.facing_NorthWest_after_release", f.Count > 0 && f.All(s => s.Facing == PlayerFacingDirection.NorthWest), "");

            Send(Still, Still);
            await Hold(pt, 0.2f);
            pt.Check("device.only_command_changes", DeviceChanges.Count == 1, $"changes={DeviceChanges.Count}: {string.Join("; ", DeviceChanges)}");
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    static List<Sample> Of(string phase) => Samples.Where(s => s.Phase == phase).ToList();

    static void Send(Vector2 left, Vector2 right, bool north = false)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = right;
        state = state.WithButton(GamepadButton.North, north);
        InputSystem.QueueStateEvent(Pad, state);
    }

    static async Task Tap(Playtest pt, bool north, float seconds)
    {
        Send(Still, Still, north);
        await Hold(pt, seconds);
        Send(Still, Still, false);
    }

    static async Task Hold(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());

    // Every rendered frame: device changes (each one must come from a command) and the look and facing samples.
    static void Track()
    {
        if (P == null || Reader == null) return;
        LocalInputDeviceKind device = Reader.ActiveDevice;
        if (device != LastDevice)
        {
            DeviceChanges.Add($"{Phase}: {LastDevice}->{device}");
            LastDevice = device;
        }
        Samples.Add(new Sample
        {
            Phase = Phase,
            Device = device,
            Kind = P.LatestLookAim.Kind,
            Look = P.LatestLookAim.Value,
            Facing = P.FacingDirection,
            Pos = P.transform.position,
        });
    }

    static PlayerFacingDirection Nearest(Vector2 d)
    {
        PlayerFacingDirection best = PlayerFacingDirection.SouthEast;
        float bestDot = float.NegativeInfinity;
        foreach (PlayerFacingDirection f in Enum.GetValues(typeof(PlayerFacingDirection)))
        {
            float dot = Vector2.Dot(d.normalized, PlayerFacingDirectionUtility.ToVector(f).normalized);
            if (dot > bestDot) { bestDot = dot; best = f; }
        }
        return best;
    }

    static string F(float v) => Playtest.F(v);
}
