// tg-34 MS-01 CASE-002 (AC-04, AC-05, AC-06; RQ-04, RQ-05). Solo, Level I1: the scenario adds its own Gamepad device and
// sends full GamepadState frames (leftStick = walk, rightStick = look stick, buttonSouth = dodge). Start:
// Scene_TechnicalPrototype, Fusion single player. Written before the first run.
// Expected:
//  D1 dodge standing, right stick aim A = (0.8, 0.6) held:
//     direction recorded during the dodge (DodgeDirection) within 0.5 degree of A, unit length; facing NorthEast in every
//     dodge frame; path (final position minus start) length 1.6 +- 0.05 and within 0.5 degree of A; DodgeDirection zero
//     after the dodge. Animator (PlayerAnimatorComponent.CurrentAnimationState) frames after the dodge: the number of frames
//     showing Locomotion is reported and must be at most 2.
//  D2 dodge while walking left (left stick -1, 0), right stick aim B = (0.8, -0.6); 0.05 s after the dodge starts both sticks
//     change (right stick (-0.8, 0.6), left stick right). Expected: DodgeDirection and path follow B (not the new sticks),
//     facing stays SouthEast during the dodge, path length 1.6 +- 0.05; after the dodge the facing follows the stick
//     (NorthWest) and the look direction is the new stick.
// Dodge start and end come from the entity's CurrentState; the path is measured from the position at the dodge start.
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
    static readonly Vector2 A = new Vector2(0.8f, 0.6f);
    static readonly Vector2 B = new Vector2(0.8f, -0.6f);
    static readonly Vector2 MidAim = new Vector2(-0.8f, 0.6f);
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Still = Vector2.zero;

    sealed class Frame
    {
        public string Tag;
        public PlayerEntityState State;
        public PlayerEntityState Animator;
        public PlayerFacingDirection Facing;
        public Vector2 Dodge;
        public Vector2 Pos;
    }

    static PlayerNetworkEntityComponent P;
    static PlayerAnimatorComponent Anim;
    static Gamepad Pad;
    static string Tag = "idle";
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
        Anim = P.GetComponentInChildren<PlayerAnimatorComponent>();
        pt.Check("animator.found", Anim != null, Anim != null ? Anim.name : "no PlayerAnimatorComponent under the player");
        var tower = GameObject.Find("Obstacle_CentralTower");
        if (tower != null) pt.Note($"start position {Playtest.F(P.transform.position)}, Obstacle_CentralTower at {Playtest.F(tower.transform.position)}");

        Pad = InputSystem.AddDevice<Gamepad>("CASE-002 Pad");
        try
        {
            // Setup: walk to the open ground the coordinator named, (-1.3, -1.4). The spawn is about 1 unit from a wall.
            Vector2 open = new Vector2(-1.3f, -1.4f);
            float walked = 0f;
            while (walked < 4f && ((Vector2)P.transform.position - open).magnitude > 0.15f)
            {
                Send(((Vector2)(open - (Vector2)P.transform.position)).normalized, A);
                await Hold(pt, 0.02f);
                walked += 0.02f;
            }
            Send(Still, A);
            await Hold(pt, 0.2f);
            pt.Note($"setup: reached {Playtest.F(P.transform.position)} for the open-ground target {Playtest.F(open.x)}, {Playtest.F(open.y)} "
                + $"in {Playtest.F(walked)} s (target distance {Playtest.F(((Vector2)P.transform.position - open).magnitude)})");

            // D1: standing dodge along the stick. Start and end are taken from the dodge's own frames (state Dodge).
            Send(Still, A);
            await Hold(pt, 0.3f);
            await WaitIdle(pt);
            PlayerFacingDirection facing1 = P.FacingDirection;
            Tag = "D1";
            Frames.Clear();
            await Press(pt, 0.1f);
            bool began1 = await pt.Until(() => P.CurrentState == PlayerEntityState.Dodge, 1f, Track);
            pt.Check("D1.dodge_started", began1, P.CurrentState.ToString());
            await Until(pt, () => P.CurrentState != PlayerEntityState.Dodge, 3f);
            Tag = "D1-after";
            await Hold(pt, 0.6f);
            Send(Still, Still);
            await Hold(pt, 0.2f);
            Tag = "idle";
            var d1 = Frames.Where(f => f.Tag == "D1").ToList();
            var after1 = Frames.Where(f => f.Tag == "D1-after").ToList();
            Vector2 start1 = DodgeStart(d1);
            Vector2 end1 = DodgeEnd(d1);
            float len1 = Vector2.Distance(start1, end1);
            pt.Check("D1.path_length_1.6", Math.Abs(len1 - 1.6f) <= 0.05f, $"length={Playtest.F(len1)}");
            pt.Check("D1.path_direction_A", Vector2.Angle(end1 - start1, A) <= 0.5f,
                $"path=({Playtest.F(end1.x - start1.x)}, {Playtest.F(end1.y - start1.y)}) angle={Playtest.F(Vector2.Angle(end1 - start1, A))}");
            var dirs1 = d1.Where(f => f.Dodge.sqrMagnitude > 0.0001f).Select(f => f.Dodge).ToList();
            pt.Check("D1.dodge_direction_recorded", dirs1.Count > 0, $"frames with direction={dirs1.Count} of {d1.Count}");
            pt.Check("D1.dodge_direction_A", dirs1.Count > 0 && dirs1.All(v => Math.Abs(v.magnitude - 1f) < 0.01f && Vector2.Angle(v, A) <= 0.5f),
                dirs1.Count > 0 ? $"first=({Playtest.F(dirs1[0].x)}, {Playtest.F(dirs1[0].y)})" : "none");
            pt.Check("D1.facing_NorthEast_during_dodge", d1.Count > 0 && d1.All(f => f.Facing == PlayerFacingDirection.NorthEast),
                $"facing before={facing1}");
            pt.Check("D1.dodge_direction_zero_after", after1.Count > 0 && after1.All(f => f.Dodge == Vector2.zero), "");
            int locomotionFrames = after1.Count(f => f.Animator == PlayerEntityState.Locomotion);
            int locomotionStateFrames = after1.Count(f => f.State == PlayerEntityState.Locomotion);
            pt.Check("D1.animator_locomotion_frames_at_most_2", locomotionFrames <= 2,
                $"rendered frames after dodge={after1.Count}; animator Locomotion frames={locomotionFrames}; entity Locomotion frames={locomotionStateFrames}");
            pt.Check("D1.facing_NorthEast_after", P.FacingDirection == PlayerFacingDirection.NorthEast, P.FacingDirection.ToString());
            await CaptureOnce(pt);

            // D2: dodge while walking left, both sticks changed during the dodge.
            Send(Left, Still);
            await Hold(pt, 0.2f);
            Send(Left, B);
            await Hold(pt, 0.2f);
            Tag = "D2";
            Frames.Clear();
            await Press(pt, 0.1f, walkLeft: true, aim: B);
            bool began2 = await pt.Until(() => P.CurrentState == PlayerEntityState.Dodge, 1f, Track);
            pt.Check("D2.dodge_started", began2, P.CurrentState.ToString());
            await Hold(pt, 0.05f);
            Send(Right, MidAim);
            await Until(pt, () => P.CurrentState != PlayerEntityState.Dodge, 3f);
            // The walk stops with the dodge: the left stick is released, the right stick keeps the new aim.
            Tag = "D2-after";
            Send(Still, MidAim);
            await Hold(pt, 0.6f);
            Send(Still, Still);
            await Hold(pt, 0.2f);
            Tag = "idle";
            var d2 = Frames.Where(f => f.Tag == "D2").ToList();
            Vector2 start2 = DodgeStart(d2);
            Vector2 end2 = DodgeEnd(d2);
            float len2 = Vector2.Distance(start2, end2);
            pt.Check("D2.path_length_1.6", Math.Abs(len2 - 1.6f) <= 0.05f, $"length={Playtest.F(len2)}");
            pt.Check("D2.path_follows_B_not_the_new_sticks", Vector2.Angle(end2 - start2, B) <= 0.5f,
                $"path=({Playtest.F(end2.x - start2.x)}, {Playtest.F(end2.y - start2.y)}) angle to B={Playtest.F(Vector2.Angle(end2 - start2, B))}");
            var dirs2 = d2.Where(f => f.Dodge.sqrMagnitude > 0.0001f).Select(f => f.Dodge).ToList();
            pt.Check("D2.dodge_direction_stays_B", dirs2.Count > 0 && dirs2.All(v => Vector2.Angle(v, B) <= 0.5f),
                $"frames={dirs2.Count}");
            pt.Check("D2.facing_SouthEast_during_dodge", d2.Count > 0 && d2.All(f => f.Facing == PlayerFacingDirection.SouthEast),
                $"frames={d2.Count}");
            pt.Check("D2.facing_follows_stick_after", P.FacingDirection == PlayerFacingDirection.NorthWest, P.FacingDirection.ToString());
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    static void Send(Vector2 left, Vector2 right, bool south = false)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = right;
        state = state.WithButton(GamepadButton.South, south);
        InputSystem.QueueStateEvent(Pad, state);
    }

    // Dodge button held 0.1 s; while walking, the walk and aim are kept.
    static async Task Press(Playtest pt, float seconds, bool walkLeft = false, Vector2 aim = default)
    {
        Vector2 walk = walkLeft ? Left : Still;
        Vector2 stick = walkLeft ? aim : A;
        Send(walk, stick, true);
        await Hold(pt, seconds);
        Send(walk, stick, false);
    }

    // Start and end of the dodge: the first and the last rendered frame in the Dodge state (no movement before Active).
    static Vector2 DodgeStart(List<Frame> frames) => frames.FirstOrDefault(f => f.State == PlayerEntityState.Dodge)?.Pos ?? Vector2.zero;
    static Vector2 DodgeEnd(List<Frame> frames) => frames.LastOrDefault(f => f.State == PlayerEntityState.Dodge)?.Pos ?? Vector2.zero;

    static async Task WaitIdle(Playtest pt)
    {
        await Until(pt, () => P.CurrentState == PlayerEntityState.Idle || P.CurrentState == PlayerEntityState.Locomotion, 3f);
        await Hold(pt, 0.2f);
    }

    static async Task<bool> Until(Playtest pt, Func<bool> condition, float timeout) => await pt.Until(condition, timeout, Track);
    static async Task Hold(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());

    static async Task CaptureOnce(Playtest pt)
    {
        string path = await pt.CaptureScreen("CASE-002-D1-after-standing-dodge");
        pt.Note("screenshot " + (path ?? "none"));
    }

    // Every rendered frame: the entity state, the animator state, the facing, the recorded dodge direction and position.
    static void Track()
    {
        if (P == null) return;
        Frames.Add(new Frame
        {
            Tag = Tag,
            State = P.CurrentState,
            Animator = Anim != null ? Anim.CurrentAnimationState : PlayerEntityState.Idle,
            Facing = P.FacingDirection,
            Dodge = P.DodgeDirection,
            Pos = P.transform.position,
        });
    }
}
