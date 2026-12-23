// tg-22 rework round 1, CASE-061 (DEC-009 3; AC-010; RQ-014). Solo, Level I1 (virtual gamepad: West = attack, RightShoulder = attack change).
// Expected:
//  - a Sword attack (slot 0) starts with West; RightShoulder pressed during the attack is rejected: SelectedAttackIndex stays 0,
//    the running attack keeps its ExecutionId and runs to Idle (no change is buffered for after the attack);
//  - the hint is active (IsAttackChangeRejected) right after the press and during the Game view capture; the capture shows the
//    player's world label with "change is locked now" (judged on the screenshot, Visualization tool on);
//  - the hint ends about 1 s after the press (measured from the press, expected 0.8 to 1.4 s);
//  - a change after the attack (Idle) is accepted: SelectedAttackIndex becomes 1 and no hint is shown.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static float Now() => UnityEngine.Time.realtimeSinceStartup;

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        Fusion.NetworkObject pobj = null;
        bool spawned = await pt.Until(() => (pobj = pt.PlayerObject(me)) != null && pobj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        var p = pobj.GetComponent<PlayerNetworkEntityComponent>();

        bool vis = pt.SetDebugTool("Visualization", true);
        pt.Check("visualization_tool_enabled", vis && pt.SetDebugTool("Visualization", true));
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 5f);
        await pt.Seconds(0.5f);
        pt.Check("start.slot0", p.SelectedAttackIndex == 0, $"selected={p.SelectedAttackIndex}");
        if (p.SelectedAttackIndex != 0) return;

        // Start the Sword attack.
        pt.Pad.Down(GamepadButton.West);
        bool entered = await pt.Until(() => p.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        pt.Check("attack.entered", entered, $"state={p.CurrentState}");
        if (!entered) return;
        uint exec = p.CombatAction.ExecutionId;
        var execSeen = new HashSet<uint> { exec };
        var selSeen = new HashSet<int> { p.SelectedAttackIndex };
        void Sample() { execSeen.Add(p.CombatAction.ExecutionId); selSeen.Add(p.SelectedAttackIndex); }

        // Press the change during the attack.
        float pressAt = Now();
        pt.Pad.Down(GamepadButton.RightShoulder);
        await pt.Seconds(0.1f, _ => Sample());
        pt.Pad.Up(GamepadButton.RightShoulder);
        bool stateAtPress = p.CurrentState == PlayerEntityState.Attack;
        bool hintAtPress = p.IsAttackChangeRejected;
        pt.Check("change.pressed_during_attack", stateAtPress, $"state={p.CurrentState}");
        pt.Check("change.hint_active_after_press", hintAtPress, $"IsAttackChangeRejected={hintAtPress}");

        // Game view capture while the hint is up (the world label of the selected attack).
        bool hintBeforeCapture = p.IsAttackChangeRejected;
        string shot = await pt.CaptureScreen("CASE-061-hint-during-attack", hideOverlays: false);
        bool hintAfterCapture = p.IsAttackChangeRejected;
        float captureAt = Now() - pressAt;
        pt.Check("change.hint_active_during_capture", hintBeforeCapture && hintAfterCapture && shot != null,
            $"before={hintBeforeCapture} after={hintAfterCapture} captureEndedAt={Playtest.F(captureAt)}s shot={shot ?? "none"}");

        // The hint ends on its own, about 1 s after the press.
        bool hintGone = await pt.Until(() => !p.IsAttackChangeRejected, 3f, Sample);
        float hintSeconds = Now() - pressAt;
        pt.Check("change.hint_ends_about_1s", hintGone && hintSeconds >= 0.8f && hintSeconds <= 1.4f,
            $"gone={hintGone} after {Playtest.F(hintSeconds)}s from press");

        // The running attack finishes unchanged.
        bool idle = await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f, Sample);
        pt.Check("attack.ran_to_idle_same_execution", idle && execSeen.Count == 1, $"executions={string.Join(",", execSeen)} state={p.CurrentState}");
        pt.Check("change.selection_unchanged_during_attack", selSeen.Count == 1 && selSeen.Contains(0), $"selections={string.Join(",", selSeen)}");
        pt.Check("change.not_buffered_after_attack", p.SelectedAttackIndex == 0, $"selected={p.SelectedAttackIndex}");

        // Change after the attack is accepted.
        await pt.Seconds(0.3f);
        pt.Check("change.no_hint_when_idle", !p.IsAttackChangeRejected);
        await pt.Pad.Tap(GamepadButton.RightShoulder);
        bool changed = await pt.Until(() => p.SelectedAttackIndex == 1, 2f);
        pt.Check("change.after_attack_accepted", changed && !p.IsAttackChangeRejected, $"selected={p.SelectedAttackIndex} hint={p.IsAttackChangeRejected}");
        pt.Note($"hint lasted {Playtest.F(hintSeconds)}s from press; executions during attack={execSeen.Count}");
    }
}
