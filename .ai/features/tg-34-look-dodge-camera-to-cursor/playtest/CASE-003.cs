// tg-34 MS-01 CASE-003 (AC-01; RQ-01). Solo, Level I2: the Player's PlayerNetworkInputComponent ILocalInputReader is replaced in
// memory by a reader that reports keyboard and mouse as the active device and a mouse point (AimPoint = screen position of a
// world point; the real ILocalCamera converts it back). The original reader is put back at the end. Written before the first run.
// Expected:
//  Q1..Q4  point aim at origin + (+-1.2, +-1.2) (one per quadrant), walking sideways (away from the aim's x side) for 0.5 s;
//          the aim point follows the character each frame. Facing = nearest of the four of the aim offset in the last 0.2 s, and
//          LatestLookAim is a Point. Walking does not set the facing.
//  Boundary a fixed screen point exactly above the character start (world offset (0, 1)), walking right for 1 s: the facing
//          changes at most once (the threshold keeps the half at the border; AC-01 'changes after the cursor').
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
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Right = Vector2.right;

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

    sealed class Sample
    {
        public string Phase;
        public PlayerFacingDirection Facing;
        public PlayerAimKind Kind;
        public Vector2 Pos;
    }

    static PlayerNetworkEntityComponent P;
    static Camera Cam;
    static MouseAimReader Reader;
    static string Phase = "start";
    static readonly List<Sample> Samples = new List<Sample>();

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
        var localCamera = UnityEngine.Object.FindFirstObjectByType<LocalCameraComponent>();
        Cam = localCamera != null ? localCamera.GetComponent<Camera>() : Camera.main;
        pt.Check("reader.replaceable", input != null && field != null && Cam != null,
            $"input={(input != null)} field={(field != null)} camera={(Cam != null)}");
        if (input == null || field == null || Cam == null) return;

        object original = field.GetValue(input);
        Reader = new MouseAimReader();
        field.SetValue(input, Reader);
        try
        {
            var quadrants = new[]
            {
                (name: "Q1-NorthEast", offset: new Vector2(1.2f, 1.2f), walk: Left, expected: PlayerFacingDirection.NorthEast),
                (name: "Q2-NorthWest", offset: new Vector2(-1.2f, 1.2f), walk: Right, expected: PlayerFacingDirection.NorthWest),
                (name: "Q3-SouthWest", offset: new Vector2(-1.2f, -1.2f), walk: Right, expected: PlayerFacingDirection.SouthWest),
                (name: "Q4-SouthEast", offset: new Vector2(1.2f, -1.2f), walk: Left, expected: PlayerFacingDirection.SouthEast),
            };
            foreach (var q in quadrants)
            {
                Phase = q.name;
                Reader.Move = q.walk;
                float x0 = P.transform.position.x;
                for (int step = 0; step < 10; step++)   // 10 x 0.05 s = 0.5 s of walking with the aim point kept at the offset
                {
                    Reader.AimScreen = Cam.WorldToScreenPoint(P.transform.position + (Vector3)q.offset);
                    await pt.Seconds(0.05f, _ => Track());
                }
                float dx = P.transform.position.x - x0;
                var window = Samples.Where(s => s.Phase == q.name).ToList();
                var last = window.Skip(Math.Max(0, window.Count - 4)).ToList();
                pt.Check(q.name + ".walked", Math.Abs(dx) > 0.1f && Math.Sign(dx) == Math.Sign(q.walk.x), $"dx={Playtest.F(dx)}");
                pt.Check(q.name + ".aim_is_point", window.All(s => s.Kind == PlayerAimKind.Point), $"samples={window.Count}");
                pt.Check(q.name + ".facing_nearest", last.Count > 0 && last.All(s => s.Facing == q.expected),
                    $"expected={q.expected} last={(last.Count > 0 ? last[last.Count - 1].Facing.ToString() : "none")}");
            }

            // Boundary: fixed screen point exactly above the start position, walking right for 1 s.
            Phase = "Boundary";
            Vector3 start = P.transform.position;
            Reader.AimScreen = Cam.WorldToScreenPoint(start + new Vector3(0f, 1f, 0f));
            Reader.Move = Right;
            float bx0 = P.transform.position.x;
            await pt.Seconds(1f, _ => Track());
            Reader.Move = Vector2.zero;
            await pt.Seconds(0.2f, _ => Track());
            var bsamples = Samples.Where(s => s.Phase == "Boundary").ToList();
            int changes = 0;
            for (int i = 1; i < bsamples.Count; i++)
                if (bsamples[i].Facing != bsamples[i - 1].Facing) changes++;
            float bdx = P.transform.position.x - bx0;
            pt.Check("boundary.walked", bdx > 0.5f, $"dx={Playtest.F(bdx)}");
            pt.Check("boundary.facing_changes_at_most_once", changes <= 1,
                $"changes={changes}; facings=" + string.Join(">", bsamples.Select(s => s.Facing.ToString()).Distinct()));
        }
        finally
        {
            field.SetValue(input, original);
        }
    }

    static void Track()
    {
        if (P == null) return;
        Samples.Add(new Sample
        {
            Phase = Phase,
            Facing = P.FacingDirection,
            Kind = P.LatestLookAim.Kind,
            Pos = P.transform.position,
        });
    }
}
