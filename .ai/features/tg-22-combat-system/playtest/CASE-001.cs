// CASE-001 Solo walk and Dodge (I1 virtual gamepad). Expected: Idle -> Locomotion on stick, Dodge on button with stick,
// then back to Locomotion; Dodge displacement (first to last Dodge frame) about 8*0.2=1.6, tolerance 1.0..3.2, measured
// from a fresh position in a direction with >= 2 units of free walk; Animator MovementState 0 -> 1 -> 2 -> 1 -> 0; clean console.
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        Fusion.NetworkObject obj = null;
        bool spawned = await pt.Until(() => (obj = pt.PlayerObject(me)) != null && obj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned, $"player id {me}");
        if (!spawned) return;
        var p = obj.GetComponent<PlayerNetworkEntityComponent>();
        var anim = obj.GetComponentInChildren<Animator>();
        pt.Check("animator_found", anim != null);
        if (anim == null) return;
        int Ms() => anim.GetInteger("MovementState");
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 5f);
        await pt.Seconds(0.5f);
        pt.Check("idle_initial", p.CurrentState == PlayerEntityState.Idle && Ms() == 0, $"state={p.CurrentState} anim={Ms()}");

        var states = new List<PlayerEntityState>(); var anims = new List<int>();
        void Rec() { if (states.Count == 0 || states[states.Count - 1] != p.CurrentState) states.Add(p.CurrentState); if (anims.Count == 0 || anims[anims.Count - 1] != Ms()) anims.Add(Ms()); }

        // Setup: find a direction with >= 2.0 units of free walk (probe 1.2 s; walk back the same way afterwards).
        Vector2 dir = Vector2.zero; float bestMoved = -1f;
        foreach (var d in new[] { Vector2.right, Vector2.left, Vector2.up, Vector2.down })
        {
            Vector3 s = obj.transform.position;
            pt.Pad.Stick(d);
            await pt.Seconds(1.2f);
            float moved = Vector3.Distance(s, obj.transform.position);
            pt.Pad.Stick(-d);
            await pt.Seconds(1.2f);
            pt.Pad.Neutral();
            await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f);
            await pt.Seconds(0.2f);
            pt.Note($"probe dir={d} free_walk={Playtest.F(moved)} back_at_dist={Playtest.F(Vector3.Distance(s, obj.transform.position))}");
            if (moved > bestMoved) bestMoved = moved;
            if (moved >= 2.0f) { dir = d; break; }
        }
        pt.Check("free_direction_found", dir != Vector2.zero, $"best free walk={Playtest.F(bestMoved)} (need >= 2.0)");
        if (dir == Vector2.zero) return;
        pt.Note($"chosen dir={dir}");

        // Short walk (0.25 s) from the fresh position, then Dodge.
        pt.Pad.Stick(dir);
        bool loco = await pt.Until(() => p.CurrentState == PlayerEntityState.Locomotion, 3f, Rec);
        pt.Check("locomotion_on_stick", loco, $"state={p.CurrentState}");
        await pt.Seconds(0.25f, _ => Rec());
        pt.Check("anim_locomotion", Ms() == 1, $"anim={Ms()}");

        pt.Pad.Down(GamepadButton.South);
        Vector3 first = Vector3.zero, last = Vector3.zero; int firstTick = -1, lastTick = -1; bool animDodge = false;
        bool dodge = await pt.Until(() => p.CurrentState == PlayerEntityState.Dodge, 2f, Rec);
        pt.Pad.Up(GamepadButton.South);
        pt.Check("dodge_entered", dodge, $"state={p.CurrentState}");
        first = obj.transform.position; firstTick = pt.Tick;
        await pt.Until(() =>
        {
            Rec();
            if (Ms() == 2) animDodge = true;
            if (p.CurrentState == PlayerEntityState.Dodge) { last = obj.transform.position; lastTick = pt.Tick; }
            pt.Sample("dodge.frame", $"state={p.CurrentState} pos={Playtest.F(obj.transform.position)}");
            return p.CurrentState != PlayerEntityState.Dodge;
        }, 2f);
        float dodgeDist = Vector3.Distance(first, last);
        pt.Check("dodge_exited_to_locomotion", p.CurrentState == PlayerEntityState.Locomotion, $"state={p.CurrentState} prev={p.PreviousState}");
        pt.Check("anim_dodge_seen", animDodge, $"anim list={string.Join(",", anims)}");
        pt.Sample("dodge_dist", Playtest.F(dodgeDist));
        pt.Check("dodge_displacement", dodgeDist > 1.0f && dodgeDist < 3.2f, $"dist={Playtest.F(dodgeDist)} first={Playtest.F(first)}@{firstTick} last={Playtest.F(last)}@{lastTick} expected~1.6");
        pt.Check("locked_released", !p.IsLocked, $"locked={p.IsLocked}");

        await pt.Seconds(0.3f, _ => Rec());
        pt.Pad.Neutral();
        bool idle = await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f, Rec);
        await pt.Seconds(0.3f, _ => Rec());
        pt.Check("idle_after_release", idle && Ms() == 0, $"state={p.CurrentState} anim={Ms()}");
        pt.Note("states: " + string.Join(",", states) + " anims: " + string.Join(",", anims));
        pt.Check("state_sequence", states.Contains(PlayerEntityState.Locomotion) && states.Contains(PlayerEntityState.Dodge) && states[states.Count - 1] == PlayerEntityState.Idle, string.Join(",", states));
        pt.Check("anim_sequence", anims.IndexOf(1) >= 0 && anims.IndexOf(2) > anims.IndexOf(1) && anims[anims.Count - 1] == 0, string.Join(",", anims));
    }
}
