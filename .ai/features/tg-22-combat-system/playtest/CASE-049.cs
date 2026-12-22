// MS-05 CASE-049 (FEAT-016 AC-006, AC-014 Restart part, RQ-012 retry; DEC-006 re-creates the player). Solo, fresh session.
// Level I1 (virtual gamepad: RightShoulder = CycleAttack, South = Dodge, stick) and I3 (cheat commands, direct API).
// Expected:
//  - Start: the player is at its spawn point, RightShoulder selects Spin (SelectedAttackIndex 1).
//  - match_start -> Running; the first enemy spawns (SpawnedEnemyCount 1 within 2 s).
//  - Dodge held with the stick: IsInvulnerable true (Active Dodge). match_restart during that Dodge is accepted (cheat ok).
//  - After Restart: State Waiting; EnemyCount 0 (enemies removed); the player object is NEW (EntityId differs from the old one);
//    its position equals the spawn point (within 0.05); Health 100; CurrentState Idle; IsInvulnerable false; IsHitstunActive false;
//    CombatAction.ActionId 0; SelectedAttackIndex still 1 (kept through the payload).
//  - match_restart in Waiting is rejected (cheat error); match_start in Waiting is accepted.
//  - 8 s in Waiting after Restart: no enemies spawn (EnemyCount 0, SpawnedEnemyCount 0).
//  - Damage on the new player object is applied: Health 100 -> 95 (hurtbox TryApplyDamage 5).
//  - Second attempt (RQ-012): match_start -> Running again, first enemy spawns within 2 s; match_start in Running is rejected.
//  - Console clean.
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectCore.GameCore;
using ProjectCore.Template;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static IMatchController Match;
    static MatchComponent MatchC;
    static IEnemySpawner Spawner;

    static bool ExecuteCheat(Playtest pt, string command, out string output)
    {
        var result = pt.Resolve<ICheatService>().ExecuteAsync(command, CancellationToken.None).GetAwaiter().GetResult();
        output = result.IsSuccess
            ? result.Value.Value?.ToString()
            : string.Join("; ", result.Errors.Select(error => error.ToString()));
        return result.IsSuccess;
    }

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) =>
        pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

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
        bool spawned = await pt.Until(() => PlayerOf(pt, me) != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        pt.Check("cheats.enabled", pt.SetDebugTool("Cheats", true));
        Match = pt.Resolve<IMatchController>();
        MatchC = Object.FindFirstObjectByType<MatchComponent>();
        Spawner = pt.Resolve<IEnemySpawner>();
        if (MatchC == null) { pt.Check("match.component_found", false); return; }

        var p0 = PlayerOf(pt, me);
        Vector3 spawnPos = p0.transform.position;
        int oldId = p0.EntityId.ToString().GetHashCode();
        string oldEntity = p0.EntityId.ToString();

        // Select Spin (index 1) with RightShoulder, the value must survive the Restart.
        await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
        bool spin = await pt.Until(() => PlayerOf(pt, me)?.SelectedAttackIndex == 1, 3f);
        pt.Check("select.spin", spin, $"index={PlayerOf(pt, me)?.SelectedAttackIndex}");

        // Start and wait for the first enemy.
        pt.Check("start.cheat_ok", ExecuteCheat(pt, "match_start", out string m1), m1);
        pt.Check("start.running", await pt.Until(() => Match.State == MatchState.Running, 2f), Match.State.ToString());
        bool first = await pt.Until(() => MatchC.SpawnedEnemyCount >= 1, 3f);
        pt.Check("start.first_enemy", first, $"spawned={MatchC.SpawnedEnemyCount}");

        // Dodge with the stick held, then Restart while the Dodge is active.
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.South);
        bool invuln = await pt.Until(() => PlayerOf(pt, me)?.IsInvulnerable == true, 1.5f);
        pt.Check("dodge.active_invulnerable", invuln, $"state={PlayerOf(pt, me)?.CurrentState}");
        int enemiesBeforeRestart = Spawner.EnemyCount;
        bool restartOk = ExecuteCheat(pt, "match_restart", out string r1);
        pt.Pad.Up(GamepadButton.South);
        pt.Pad.Stick(Vector2.zero);
        pt.Check("restart.during_dodge_accepted", restartOk, r1);
        pt.Check("restart.enemies_before", enemiesBeforeRestart >= 1, $"enemies before={enemiesBeforeRestart}");

        // After Restart: Waiting, no enemies, a new player object at the spawn point with the fresh state.
        bool waiting = await pt.Until(() => Match.State == MatchState.Waiting && Spawner.EnemyCount == 0, 2f);
        pt.Check("restart.waiting_no_enemies", waiting, $"state={Match.State} enemies={Spawner.EnemyCount}");
        PlayerNetworkEntityComponent p1 = null;
        bool newObj = await pt.Until(() => (p1 = PlayerOf(pt, me)) != null && p1.EntityId.ToString() != oldEntity, 5f);
        pt.Check("restart.new_player_object", newObj, $"old={oldEntity} new={p1?.EntityId}");
        if (p1 == null) return;
        float dist = Vector3.Distance(p1.transform.position, spawnPos);
        pt.Check("restart.spawn_point", dist < 0.05f, $"pos={p1.transform.position} spawn={spawnPos} dist={dist:0.###}");
        pt.Check("restart.fresh_state", p1.Health == 100 && p1.CurrentState == PlayerEntityState.Idle && !p1.IsInvulnerable
            && !p1.IsHitstunActive && p1.CombatAction.ActionId == 0,
            $"hp={p1.Health} state={p1.CurrentState} invuln={p1.IsInvulnerable} hitstun={p1.IsHitstunActive} action={p1.CombatAction.ActionId}");
        pt.Check("restart.selected_attack_kept", p1.SelectedAttackIndex == 1, $"index={p1.SelectedAttackIndex}");
        pt.Check("restart.match_restart_in_waiting_rejected", !ExecuteCheat(pt, "match_restart", out string r2), r2);

        // 8 s in Waiting: nothing spawns.
        await pt.Seconds(8f);
        pt.Check("waiting.no_spawn_8s", Match.State == MatchState.Waiting && Spawner.EnemyCount == 0 && MatchC.SpawnedEnemyCount == 0,
            $"state={Match.State} enemies={Spawner.EnemyCount} spawned={MatchC.SpawnedEnemyCount}");

        // Damage applies to the new object.
        var hurt = p1.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("damage.applied", hurt != null && hurt.TryApplyDamage(5), $"hp={p1.Health}");
        await pt.Seconds(0.3f);
        pt.Check("damage.health_95", PlayerOf(pt, me)?.Health == 95, $"hp={PlayerOf(pt, me)?.Health}");

        // RQ-012: a second attempt starts the cycle again.
        pt.Check("start2.cheat_ok", ExecuteCheat(pt, "match_start", out string m2), m2);
        pt.Check("start2.running", await pt.Until(() => Match.State == MatchState.Running, 2f), Match.State.ToString());
        pt.Check("start2.second_start_rejected", !ExecuteCheat(pt, "match_start", out string m3), m3);
        bool again = await pt.Until(() => MatchC.SpawnedEnemyCount >= 1, 3f);
        pt.Check("start2.first_enemy_again", again, $"spawned={MatchC.SpawnedEnemyCount}");
        pt.Check("console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }
}
