// tg-31 MS-01 CASE-008 (AC-08; границы объёма). Solo, Level I1: the scenario adds its own Gamepad device and sends full
// GamepadState frames (leftStick = move, rightStick = aim stick, buttonSouth = dodge, rightShoulder = cycle attack).
// Written before the first run. Expected:
//  - facing follows movement while walking: walking right gives a facing with x > 0, walking left x < 0;
//  - the right stick alone (pushed up, move stick neutral) does not move the character, does not turn it (facing unchanged);
//  - dodge while walking right with the right stick pushed left: the dodge is started and the character moves right
//    (along movement, not along the stick);
//  - attack cycling: each rightShoulder tap changes SelectedAttackIndex, at least two different slots are seen.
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
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Up = Vector2.up;
    static readonly Vector2 Still = Vector2.zero;

    static PlayerNetworkEntityComponent P;
    static Gamepad Pad;

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;

        var registry = pt.Resolve<NetworkEntityRegistry>();
        bool spawned = await pt.Until(() =>
            (P = registry.GetByType(PlayerNetworkEntityConstants.Player).OfType<PlayerNetworkEntityComponent>().FirstOrDefault()) != null,
            pt.TimeoutSeconds);
        pt.Check("player.spawned", spawned, spawned ? P.name : "no player entity");
        if (!spawned) return;

        Pad = InputSystem.AddDevice<Gamepad>("CASE-008 Pad");
        try
        {
            // 1-2: facing follows walking.
            Send(Right, Still);
            await pt.Seconds(0.6f);
            Send(Still, Still);
            await pt.Until(() => P.CurrentState == PlayerEntityState.Idle, 3f);
            Vector2 faceRight = PlayerFacingDirectionUtility.ToVector(P.FacingDirection);
            pt.Check("facing.follows_walk_right", faceRight.x > 0.5f, $"facing={P.FacingDirection}");

            Send(Left, Still);
            await pt.Seconds(0.6f);
            Send(Still, Still);
            await pt.Until(() => P.CurrentState == PlayerEntityState.Idle, 3f);
            Vector2 faceLeft = PlayerFacingDirectionUtility.ToVector(P.FacingDirection);
            pt.Check("facing.follows_walk_left", faceLeft.x < -0.5f, $"facing={P.FacingDirection}");

            // 3: the right stick alone neither moves nor turns the character.
            Vector3 p0 = P.transform.position;
            var f0 = P.FacingDirection;
            bool locomotion = false;
            Send(Still, Up);
            await pt.Seconds(0.8f, _ => { if (P.CurrentState == PlayerEntityState.Locomotion) locomotion = true; });
            Send(Still, Still);
            await pt.Seconds(0.3f);
            float moved = Vector3.Distance(P.transform.position, p0);
            pt.Check("stick_alone.no_move", moved < 0.05f && !locomotion, $"moved={Playtest.F(moved)} locomotion={locomotion}");
            pt.Check("stick_alone.no_turn", P.FacingDirection == f0, $"facing {f0} -> {P.FacingDirection}");

            // 4: dodge goes along movement while the right stick points left.
            Send(Right, Still);
            await pt.Seconds(0.25f);
            float x0 = P.transform.position.x;
            Send(Right, Left, GamepadButton.South);
            await pt.Seconds(0.1f);
            Send(Right, Left);
            bool dodged = await pt.Until(() => P.CurrentState == PlayerEntityState.Dodge, 1.5f);
            await pt.Until(() => P.CurrentState != PlayerEntityState.Dodge, 2.5f);
            float dodgeDx = P.transform.position.x - x0;
            Send(Still, Still);
            await pt.Until(() => P.CurrentState == PlayerEntityState.Idle, 3f);
            pt.Check("dodge.started", dodged, $"state={P.CurrentState}");
            pt.Check("dodge.along_movement", dodged && dodgeDx > 0.1f, $"dx={Playtest.F(dodgeDx)} (stick points left)");

            // 5: attack cycling with rightShoulder taps while idle.
            var indices = new List<int> { P.SelectedAttackIndex };
            for (int tap = 0; tap < 4; tap++)
            {
                int before = P.SelectedAttackIndex;
                Send(Still, Still, GamepadButton.RightShoulder);
                await pt.Seconds(0.1f);
                Send(Still, Still);
                await pt.Until(() => P.SelectedAttackIndex != before, 1f);
                await pt.Seconds(0.3f);
                indices.Add(P.SelectedAttackIndex);
            }
            bool everyTapChanged = true;
            for (int i = 1; i < indices.Count; i++) if (indices[i] == indices[i - 1]) everyTapChanged = false;
            pt.Check("cycle.every_tap_changes", everyTapChanged, string.Join(",", indices));
            pt.Check("cycle.two_or_more_slots", indices.Distinct().Count() >= 2, string.Join(",", indices));
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    static void Send(Vector2 left, Vector2 right, params GamepadButton[] pressed)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = right;
        foreach (GamepadButton button in pressed) state = state.WithButton(button, true);
        InputSystem.QueueStateEvent(Pad, state);
    }
}
