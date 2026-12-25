// tg-34 MS-02 CASE-010 (AC-04, AC-05, AC-10, AC-12, AC-13; RQ-04, RQ-08, RQ-10, RQ-11). Solo, Level I1: the scenario adds its own
// Gamepad (leftStick = walk, rightStick = AimStick, South = dodge, North = gamepad activity that is not a command). Start:
// Scene_TechnicalPrototype, Fusion single player. Written before the first run.
// Expected:
//  Stick   character at (-1.18, 0), standing; right stick (0.5, 0), then (1, 0), then released, each settled for 1 s:
//          camera offset from the character = (value x 0.6, 0), value = what the AimStick action reports (tolerance 0.02);
//          released: offset 0. Half < full.
//  Corner  character at (2, -1), right stick (0.707, -0.707) full: the visible frame (half height = orthographic size, half width =
//          size x aspect) stays inside the level bounds of the level-bounds renderer (tolerance 0.01).
//  Dodge   walking right 0.6 s from (-0.6, -1.4) gives the walking follow lag. Then at (-0.6, -1.4) standing, right stick (1, 0)
//          with South: path 1.6 +- 0.05 along +x, DodgeDirection within 0.5 degree of +x; the largest follow lag during the dodge
//          is more than the walking lag + 0.1; the flag _isDodgeFollow is true during the dodge and false after it; the camera
//          never moves more than the character in one frame + 0.1 (no jump).
// Follow lag = (character x - camera x) + the camera's stick shift (private _lookShift), so the shift does not hide the lag.
// The dodge path is checked with Physics2D.CircleCast (radius 0.2, body offset (0, 0.2), layer 9) before the press; a blocked
// path stops the scenario with a setup error (inconclusive), not a product result.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class PlaytestScenario
{
    static readonly Vector2 StickGround = new Vector2(-1.18f, 0f);
    static readonly Vector2 CornerGround = new Vector2(2f, -1f);
    static readonly Vector2 DodgeGround = new Vector2(-0.6f, -1.4f);
    static readonly Vector2 Still = Vector2.zero;
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 WalkRight = Vector2.right;

    static readonly FieldInfo LookShiftField = typeof(LocalCameraComponent).GetField("_lookShift", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo DodgeFollowField = typeof(LocalCameraComponent).GetField("_isDodgeFollow", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly FieldInfo BoundsField = typeof(LocalCameraComponent).GetField("_levelBoundsRenderer", BindingFlags.Instance | BindingFlags.NonPublic);

    sealed class Frame
    {
        public string Phase;
        public float Time;
        public Vector2 Player, Cam, Shift, Dodge;
        public PlayerEntityState State;
        public bool FollowFlag;
        public float Lag => (Player.x - Cam.x) + Shift.x;
    }

    static PlayerNetworkEntityComponent P;
    static LocalCameraComponent Lc;
    static Camera Cam;
    static ILocalInputReader Reader;
    static Gamepad Pad;
    static string Phase = "start";
    static LocalInputDeviceKind LastDevice = LocalInputDeviceKind.Unknown;
    static readonly List<string> DeviceChanges = new List<string>();
    static readonly List<Frame> Frames = new List<Frame>();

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

        Lc = UnityEngine.Object.FindFirstObjectByType<LocalCameraComponent>();
        Cam = Lc != null ? Lc.GetComponent<Camera>() : null;
        Reader = pt.Resolve<ILocalInputReader>();
        pt.Check("camera.found", Lc != null && Cam != null && LookShiftField != null && DodgeFollowField != null && BoundsField != null,
            $"camera={(Lc != null)} lookShift={(LookShiftField != null)} dodgeFollow={(DodgeFollowField != null)} bounds={(BoundsField != null)}");
        if (Lc == null || Cam == null || LookShiftField == null || DodgeFollowField == null || BoundsField == null) return;

        LastDevice = Reader.ActiveDevice;
        Pad = InputSystem.AddDevice<Gamepad>("CASE-010 Pad");
        try
        {
            // Gamepad activity (a button that is not a game command) makes the gamepad the active device.
            Phase = "device";
            Send(Still, Still, north: true);
            await Hold(pt, 0.1f);
            Send(Still, Still, north: false);
            await Hold(pt, 0.5f);
            pt.Check("device.gamepad_active", Reader.ActiveDevice == LocalInputDeviceKind.Gamepad, Reader.ActiveDevice.ToString());

            // Stick: half, full, released, each settled for 1 s, at a place where the full shift fits.
            Phase = "reset";
            await Place(pt, StickGround);
            Phase = "stick.half";
            Send(Still, new Vector2(0.5f, 0f), false);
            await Hold(pt, 1f);
            Vector2 halfValue = Reader.ReadValue<Vector2>(PlayerInputActionConstants.AimStick);
            Vector2 halfOffset = Offset();
            // The action value is the deflection after the stick's dead zone (a 0.5 deflection reads about 0.43), so the rule is
            // offset = action value x 0.6, not 0.5 x 0.6. Run 1 failed on a literal 0.3 that ignored the dead zone (a scenario error).
            pt.Check("stick.half_shift", Vector2.Distance(halfOffset, new Vector2(halfValue.x * 0.6f, 0f)) <= 0.02f,
                $"offset=({Playtest.F(halfOffset.x)}, {Playtest.F(halfOffset.y)}) action=({Playtest.F(halfValue.x)}, {Playtest.F(halfValue.y)})");

            Phase = "stick.full";
            Send(Still, Right, false);
            await Hold(pt, 1f);
            Vector2 fullValue = Reader.ReadValue<Vector2>(PlayerInputActionConstants.AimStick);
            Vector2 fullOffset = Offset();
            pt.Check("stick.full_shift", Vector2.Distance(fullOffset, new Vector2(fullValue.x * 0.6f, 0f)) <= 0.02f
                && Vector2.Distance(fullOffset, new Vector2(0.6f, 0f)) <= 0.02f,
                $"offset=({Playtest.F(fullOffset.x)}, {Playtest.F(fullOffset.y)}) action=({Playtest.F(fullValue.x)}, {Playtest.F(fullValue.y)})");
            pt.Check("stick.half_less_than_full", halfOffset.x < fullOffset.x - 0.1f, $"half={Playtest.F(halfOffset.x)} full={Playtest.F(fullOffset.x)}");

            Phase = "stick.released";
            Send(Still, Still, false);
            await Hold(pt, 1f);
            Vector2 relOffset = Offset();
            pt.Check("stick.released_centre", relOffset.magnitude <= 0.02f, $"offset=({Playtest.F(relOffset.x)}, {Playtest.F(relOffset.y)})");

            // Corner: the visible frame must stay inside the level bounds.
            Phase = "reset";
            await Place(pt, CornerGround);
            Phase = "corner";
            Send(new Vector2(0.7071f, -0.7071f), new Vector2(0.7071f, -0.7071f), false);
            await Hold(pt, 1.2f);
            Send(Still, Still, false);
            await Hold(pt, 0.3f);
            Bounds bounds = ((SpriteRenderer)BoundsField.GetValue(Lc)).bounds;
            float hh = Cam.orthographicSize, hw = hh * Cam.aspect;
            Vector2 c = Cam.transform.position;
            bool inside = c.x - hw >= bounds.min.x - 0.01f && c.x + hw <= bounds.max.x + 0.01f
                && c.y - hh >= bounds.min.y - 0.01f && c.y + hh <= bounds.max.y + 0.01f;
            pt.Check("corner.frame_inside_bounds", inside,
                $"camera=({Playtest.F(c.x)}, {Playtest.F(c.y)}) half=({Playtest.F(hw)}, {Playtest.F(hh)}) bounds min=({Playtest.F(bounds.min.x)}, {Playtest.F(bounds.min.y)}) max=({Playtest.F(bounds.max.x)}, {Playtest.F(bounds.max.y)})");

            // Walking reference for the follow lag.
            Phase = "reset";
            await Place(pt, DodgeGround);
            Phase = "walk";
            float walkX0 = P.transform.position.x;
            Send(WalkRight, Still, false);
            await Hold(pt, 0.6f);
            Send(Still, Still, false);
            await Hold(pt, 0.4f);
            float walkDx = P.transform.position.x - walkX0;
            pt.Check("walk.moved_right", walkDx > 0.3f, $"dx={Playtest.F(walkDx)}");
            float walkLag = MaxLag("walk");

            // Standing dodge to the right along the stick, from the same place.
            Phase = "reset";
            await Place(pt, DodgeGround);
            if (!PathFree(DodgeGround, Vector2.right, 1.6f))
                throw new InvalidOperationException("setup: the dodge path (1.6 to the right from (-0.6, -1.4)) is blocked; scenario placement is wrong");
            Phase = "dodge";
            Send(Still, Right, south: true);
            await Hold(pt, 0.1f);
            Send(Still, Right, south: false);
            Send(Still, Still, false);
            bool began = await pt.Until(() => P.CurrentState == PlayerEntityState.Dodge, 1f, Track);
            pt.Check("dodge.started", began, P.CurrentState.ToString());
            await pt.Until(() => P.CurrentState != PlayerEntityState.Dodge, 3f, Track);
            await Hold(pt, 0.8f);

            List<Frame> dodge = Frames.Where(f => f.Phase == "dodge").ToList();
            List<Frame> during = dodge.Where(f => f.State == PlayerEntityState.Dodge).ToList();
            Frame first = during.FirstOrDefault();
            Frame last = during.LastOrDefault();
            if (first == null || last == null)
            {
                pt.Check("dodge.frames", false, "no frame in the Dodge state");
                return;
            }
            Frame atEnd = dodge.FirstOrDefault(f => f.Time >= last.Time + 0.3f);
            Vector2 path = (atEnd != null ? atEnd.Player : P.transform.position) - first.Player;
            Vector2 dir = first.Dodge.normalized;
            pt.Check("dodge.path_1.6", Math.Abs(path.magnitude - 1.6f) <= 0.05f, $"length={Playtest.F(path.magnitude)}");
            pt.Check("dodge.direction_right", first.Dodge.sqrMagnitude > 0.0001f && Vector2.Angle(dir, Vector2.right) <= 0.5f,
                $"DodgeDirection=({Playtest.F(first.Dodge.x)}, {Playtest.F(first.Dodge.y)})");

            float dodgeLag = dodge.Where(f => f.State == PlayerEntityState.Dodge).Select(f => f.Lag).DefaultIfEmpty(0f).Max();
            pt.Sample("lag.dodge_max", Playtest.F(dodgeLag));
            pt.Sample("lag.walk_max", Playtest.F(walkLag));
            pt.Check("dodge.lag_larger_than_walk", dodgeLag > walkLag + 0.1f,
                $"dodge={Playtest.F(dodgeLag)} walk={Playtest.F(walkLag)}");
            pt.Check("dodge.flag_true_during_dodge", during.Any(f => f.FollowFlag), "");
            pt.Check("dodge.flag_clear_after", dodge.Count > 0 && !dodge.Last().FollowFlag, "");

            bool jump = false;
            float worstJump = 0f;
            for (int i = 1; i < dodge.Count; i++)
            {
                float camStep = Vector2.Distance(dodge[i].Cam, dodge[i - 1].Cam);
                float playerStep = Vector2.Distance(dodge[i].Player, dodge[i - 1].Player);
                worstJump = Mathf.Max(worstJump, camStep - playerStep);
                if (camStep > playerStep + 0.1f) jump = true;
            }
            pt.Check("dodge.camera_no_jump", !jump, $"worst camera step over character step={Playtest.F(worstJump)}");

            Send(Still, Still, false);
            await Hold(pt, 0.3f);
            pt.Check("device.only_command_changes", DeviceChanges.Count == 1, $"changes={DeviceChanges.Count}: {string.Join("; ", DeviceChanges)}");
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    static Vector2 Offset() => (Vector2)Cam.transform.position - (Vector2)P.transform.position;

    static float MaxLag(string phase) => Frames.Where(f => f.Phase == phase).Select(f => f.Lag).DefaultIfEmpty(0f).Max();

    static bool PathFree(Vector2 origin, Vector2 dir, float distance)
    {
        Physics2D.SyncTransforms();
        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin + new Vector2(0f, 0.2f), 0.2f, dir.normalized, distance, 1 << 9);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider != null && !hit.collider.transform.IsChildOf(P.transform)) return false;
        }
        return true;
    }

    static async Task Place(Playtest pt, Vector2 position)
    {
        P.transform.position = new Vector3(position.x, position.y, P.transform.position.z);
        Physics2D.SyncTransforms();
        await Hold(pt, 0.6f);
    }

    static void Send(Vector2 left, Vector2 rightStick, bool south = false, bool north = false)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = rightStick;
        state = state.WithButton(GamepadButton.South, south);
        state = state.WithButton(GamepadButton.North, north);
        InputSystem.QueueStateEvent(Pad, state);
    }

    static async Task Hold(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());

    // Every rendered frame: device changes (each must come from a command) and the camera, character and dodge state.
    static void Track()
    {
        if (P == null || Reader == null || Cam == null) return;
        LocalInputDeviceKind device = Reader.ActiveDevice;
        if (device != LastDevice)
        {
            DeviceChanges.Add($"{Phase}: {LastDevice}->{device}");
            LastDevice = device;
        }
        Frames.Add(new Frame
        {
            Phase = Phase,
            Time = Time.realtimeSinceStartup,
            Player = P.transform.position,
            Cam = Cam.transform.position,
            Shift = (Vector2)LookShiftField.GetValue(Lc),
            Dodge = P.DodgeDirection,
            State = P.CurrentState,
            FollowFlag = (bool)DodgeFollowField.GetValue(Lc),
        });
    }
}
