// tg-34 MS-02 CASE-011 (AC-01, AC-09, AC-11; RQ-07, RQ-09, RQ-01). Solo, Level I2: the Player's PlayerNetworkInputComponent
// ILocalInputReader is replaced in memory by a reader that reports keyboard and mouse as the active device and a screen point as
// AimPoint (the real ILocalCamera converts it back). The original reader is put back at the end. Written before the first run.
// A screen point is fixed in screen space. Its distance from the character before the shift is the base distance b (the screen
// point is set with the camera on the character); the camera shift moves the frame, so the visible distance is b + shift.
// The bases follow the existing LocalCameraPlayModeTests cases: visible 1, 2, 3, 4 = b 1, 1.7, 2.4, 3.4 (shift 0, 0.3, 0.6, 0.6).
// Run 1 used b = visible and failed (shift 0.428 at visible 2 = the fixed point of 0.3 x (1 + s)): a scenario setup error.
// Expected:
//  Rest     screen centre (distance 0): camera on the character (offset 0, tolerance 0.02).
//  Distance screen-fixed cursor at visible 1, 2, 3, 4 units above the character: shift 0; 0.3; 0.6; 0.6 (tolerance 0.02), settled
//           after 1 s; with the cursor and the character still, the camera does not move (0.5 s, tolerance 0.005).
//  Walk     cursor at visible 4 (b 3.4), settled; walking 0.5 s sideways (free side): the shift stays upward (angle <= 10 degrees
//           while the shift is above 0.1) and ends at 0.6 (tolerance 0.02).
//  Facing   cursor at visible 1 exactly above the character (b 1), settled (facing stable over the last 0.5 s before the window);
//           walking 1 s sideways (free side): the facing changes at most once.
// The walk side is chosen per walk with Physics2D.CircleCast (radius 0.2, body offset (0, 0.2), layer 9); if neither side is free
// the scenario stops with a setup error (inconclusive), not a product result.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;

public static class PlaytestScenario
{
    static readonly Vector2 Ground = new Vector2(-1.6f, 0f);
    static readonly FieldInfo LookShiftField = typeof(LocalCameraComponent).GetField("_lookShift", BindingFlags.Instance | BindingFlags.NonPublic);

    // Mouse aim as a reader with keyboard and mouse active. Only the reader surface used by the Player is implemented.
    sealed class MouseAimReader : ILocalInputReader
    {
        public Vector2 AimScreen;
        public Vector2 Move;

        public LocalInputDeviceKind ActiveDevice => LocalInputDeviceKind.KeyboardMouse;

        public void Capture() { }

        public T ReadValue<T>(string actionPath) where T : struct
        {
            object value;
            if (actionPath == PlayerInputActionConstants.Move) value = Move;
            else if (actionPath == PlayerInputActionConstants.AimPoint) value = AimScreen;
            else value = Vector2.zero;
            return (T)value;
        }

        public LocalButtonStateData ReadButton(string actionPath) => new LocalButtonStateData(false, false, false, false, LocalInputDeviceKind.Unknown);
    }

    sealed class Frame
    {
        public string Phase;
        public Vector2 Player, Cam, Shift;
        public PlayerFacingDirection Facing;
    }

    static PlayerNetworkEntityComponent P;
    static Camera Cam;
    static LocalCameraComponent Lc;
    static MouseAimReader Reader;
    static string Phase = "start";
    static readonly List<Frame> Frames = new List<Frame>();

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I2");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;

        var registry = pt.Resolve<NetworkEntityRegistry>();
        bool spawned = await pt.Until(() =>
            (P = registry.GetByType(PlayerNetworkEntityConstants.Player).OfType<PlayerNetworkEntityComponent>().FirstOrDefault()) != null,
            pt.TimeoutSeconds, Track);
        pt.Check("player.spawned", spawned, spawned ? P.name : "no player entity");
        if (!spawned) return;

        // Solo: one player; the input component is not under the entity root, so it is found in the scene.
        var input = UnityEngine.Object.FindFirstObjectByType<PlayerNetworkInputComponent>();
        FieldInfo field = typeof(PlayerNetworkInputComponent).GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic);
        Lc = UnityEngine.Object.FindFirstObjectByType<LocalCameraComponent>();
        Cam = Lc != null ? Lc.GetComponent<Camera>() : null;
        pt.Check("reader.replaceable", input != null && field != null && Cam != null && LookShiftField != null,
            $"input={(input != null)} field={(field != null)} camera={(Cam != null)} lookShift={(LookShiftField != null)}");
        if (input == null || field == null || Cam == null || LookShiftField == null) return;

        object original = field.GetValue(input);
        Reader = new MouseAimReader();
        field.SetValue(input, Reader);
        try
        {
            // Rest: the screen centre is distance zero, so the camera stands on the character.
            Phase = "reset";
            P.transform.position = new Vector3(Ground.x, Ground.y, P.transform.position.z);
            Physics2D.SyncTransforms();
            Reader.AimScreen = Cam.WorldToScreenPoint(Cam.transform.position);
            Phase = "rest";
            await Hold(pt, 1f);
            Vector2 rest = Offset();
            pt.Check("rest.camera_on_character", rest.magnitude <= 0.02f, $"offset=({Playtest.F(rest.x)}, {Playtest.F(rest.y)})");

            // Visible distances 1, 2, 3, 4 units above the character, each settled, then still.
            var cases = new[] { (d: 1f, b: 1f, shift: 0f), (d: 2f, b: 1.7f, shift: 0.3f), (d: 3f, b: 2.4f, shift: 0.6f), (d: 4f, b: 3.4f, shift: 0.6f) };
            foreach (var c in cases)
            {
                Phase = "d" + c.d;
                Reader.AimScreen = Cam.WorldToScreenPoint(Cam.transform.position + new Vector3(0f, c.b, 0f));
                await Hold(pt, 1f);
                Vector2 settled = Cam.transform.position;
                Vector2 off = Offset();
                pt.Check($"distance{c.d}.shift", Math.Abs(off.y - c.shift) <= 0.02f && Math.Abs(off.x) <= 0.02f,
                    $"expected={c.shift} offset=({Playtest.F(off.x)}, {Playtest.F(off.y)})");
                await Hold(pt, 0.5f);
                float drift = Vector2.Distance(Cam.transform.position, settled);
                pt.Check($"distance{c.d}.still_under_still_cursor", drift < 0.005f, $"drift={Playtest.F(drift)}");
            }

            // Walk: the shift keeps its direction (upward) while the character walks sideways.
            Phase = "walk.settle";
            Reader.AimScreen = Cam.WorldToScreenPoint(Cam.transform.position + new Vector3(0f, 3.4f, 0f));
            await Hold(pt, 1f);
            Vector2 walkSide = FreeSide(2.2f);
            Phase = "walk.dir";
            float x0 = P.transform.position.x;
            Reader.Move = walkSide;
            await Hold(pt, 0.5f);
            Reader.Move = Vector2.zero;
            await Hold(pt, 0.5f);
            float walkDx = P.transform.position.x - x0;
            pt.Check("walk.walked", Math.Sign(walkDx) == Math.Sign(walkSide.x) && Math.Abs(walkDx) > 0.3f, $"dx={Playtest.F(walkDx)}");
            var walking = Frames.Where(f => f.Phase == "walk.dir" && f.Shift.magnitude > 0.1f).ToList();
            float worstAngle = walking.Count == 0 ? 180f : walking.Max(f => Vector2.Angle(f.Shift, Vector2.up));
            pt.Check("walk.shift_direction_kept", walking.Count > 0 && worstAngle <= 10f,
                $"frames={walking.Count} worst angle={Playtest.F(worstAngle)}");
            Vector2 walkEnd = Frames.Last().Shift;
            pt.Check("walk.shift_magnitude_after", Math.Abs(walkEnd.magnitude - 0.6f) <= 0.02f, $"shift={Playtest.F(walkEnd.magnitude)}");

            // Facing: the cursor exactly above the character; settle first, then walk sideways for 1 s.
            Phase = "face.settle";
            Reader.AimScreen = Cam.WorldToScreenPoint(Cam.transform.position + new Vector3(0f, 1f, 0f));
            await Hold(pt, 1f);
            Phase = "face.settle.tail";
            await Hold(pt, 0.5f);
            var tail = Frames.Where(f => f.Phase == "face.settle.tail").Select(f => f.Facing).Distinct().ToList();
            pt.Check("face.settled_before_walk", tail.Count == 1, string.Join(",", tail));

            Vector2 faceSide = FreeSide(2.6f);
            Phase = "face.walk";
            float fx0 = P.transform.position.x;
            Reader.Move = faceSide;
            await Hold(pt, 1f);
            Reader.Move = Vector2.zero;
            await Hold(pt, 0.2f);
            var walkFrames = Frames.Where(f => f.Phase == "face.walk").ToList();
            int changes = 0;
            for (int i = 1; i < walkFrames.Count; i++)
                if (walkFrames[i].Facing != walkFrames[i - 1].Facing) changes++;
            pt.Check("face.changes_at_most_once", changes <= 1,
                $"changes={changes}; facings=" + string.Join(">", walkFrames.Select(f => f.Facing.ToString()).Distinct()));
            float faceDx = P.transform.position.x - fx0;
            pt.Check("face.walked", Math.Sign(faceDx) == Math.Sign(faceSide.x) && Math.Abs(faceDx) > 0.5f, $"dx={Playtest.F(faceDx)}");
        }
        finally
        {
            field.SetValue(input, original);
        }
    }

    // A side (right or left) whose path of the given length is free; otherwise a setup error.
    static Vector2 FreeSide(float length)
    {
        if (PathFree(Vector2.right, length)) return Vector2.right;
        if (PathFree(Vector2.left, length)) return Vector2.left;
        throw new InvalidOperationException("setup: both sides of the character are blocked for a walk of " + length + " units");
    }

    static bool PathFree(Vector2 dir, float distance)
    {
        Physics2D.SyncTransforms();
        Vector2 origin = P.transform.position;
        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin + new Vector2(0f, 0.2f), 0.2f, dir.normalized, distance, 1 << 9);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider != null && !hit.collider.transform.IsChildOf(P.transform)) return false;
        }
        return true;
    }

    static Vector2 Offset() => (Vector2)Cam.transform.position - (Vector2)P.transform.position;

    static async Task Hold(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());

    static void Track()
    {
        if (P == null || Cam == null || Lc == null) return;
        Frames.Add(new Frame
        {
            Phase = Phase,
            Player = P.transform.position,
            Cam = Cam.transform.position,
            Shift = (Vector2)LookShiftField.GetValue(Lc),
            Facing = P.FacingDirection,
        });
    }
}
