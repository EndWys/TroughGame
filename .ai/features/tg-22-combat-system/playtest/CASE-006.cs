// FEAT-002 CASE-006. Solo Dash Enemy, same flow as FEAT-002-BASELINE-DASH, plus entity state Locomotion -> Dash -> Locomotion. Level I3
// (stationary player teleported once by direct transform change, runtime only).
// Expected (baseline tolerances): teleport-to-first-dash 0.4-0.9 s; displacement 2.3-2.6; duration 0.5+/-0.1 s (30+/-3 ticks);
// IsDashCooldownFinished False after dash, True again 10.0+/-0.5 s after dash start; no second dash before that;
// behaviour Chasing; target Player:0; registry empty after DespawnEnemies; player not moved.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I3");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        Fusion.NetworkObject pobj = null;
        bool spawned = await pt.Until(() => (pobj = pt.PlayerObject(me)) != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        await pt.Seconds(1f);
        var registry = pt.Resolve<NetworkEntityRegistry>();
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        pt.Check("spawner_found", spawner != null);
        if (spawner == null) return;

        pt.Check("spawn_called", spawner.SpawnDashEnemy());
        var e = registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().FirstOrDefault();
        if (e == null) await pt.Until(() => (e = registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().FirstOrDefault()) != null, 5f);
        pt.Check("dash_enemy_in_registry", e != null);
        if (e == null) return;
        var states = new List<EnemyEntityState>();
        void Watch() { if (states.Count == 0 || states[states.Count - 1] != e.CurrentEntityState) { states.Add(e.CurrentEntityState); pt.Sample("entity_state", e.CurrentEntityState.ToString()); } }
        Watch();
        var runner = pt.Runner;
        bool Active() => e.DashActionTimer.IsRunning && !e.DashActionTimer.ExpiredOrNotRunning(runner);
        await pt.Seconds(1.5f, _ => Watch());
        Vector3 ep = e.transform.position;
        Vector2 tdir = Vector2.zero;
        const float Sep = 3.4f;
        for (int a = 0; a < 360; a += 15)
        {
            Vector2 d = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
            Vector2 cand = (Vector2)ep + d * Sep;
            bool blocked = false;
            foreach (var h in Physics2D.CircleCastAll(ep, 0.3f, d, Sep + 0.3f)) if (h.collider != null && !h.collider.isTrigger && !h.collider.transform.IsChildOf(pobj.transform) && !h.collider.transform.IsChildOf(e.transform)) blocked = true;
            foreach (var c in Physics2D.OverlapCircleAll(cand, 0.5f)) if (!c.isTrigger && !c.transform.IsChildOf(pobj.transform) && !c.transform.IsChildOf(e.transform)) blocked = true;
            if (!blocked) { tdir = d; pt.Note($"free angle {a} deg"); break; }
        }
        pt.Check("free_direction_found", tdir != Vector2.zero);
        if (tdir == Vector2.zero) return;
        pobj.transform.position = ep + (Vector3)(tdir * Sep);
        Physics2D.SyncTransforms();
        await Playtest.NextFrame();
        Watch();
        Vector3 playerPos = pobj.transform.position;
        pt.Sample("player_teleported_to", Playtest.F(playerPos));
        pt.Check("cooldown_finished_before_dash", e.IsDashCooldownFinished);
        Vector3 start = e.transform.position;
        float t0 = Time.realtimeSinceStartup; int tick0 = pt.Tick;
        Vector3 dashStartPos = Vector3.zero, dashEndPos = Vector3.zero, prevPos = start;
        float tDash = -1f, tDashEnd = -1f; int tkDash = -1, tkDashEnd = -1;
        var stateAtDash = EnemyEntityState.Idle; var previousAtDash = EnemyEntityState.Idle;
        bool dashed = await pt.Until(() =>
        {
            Watch();
            if (Active()) { tDash = Time.realtimeSinceStartup - t0; tkDash = pt.Tick - tick0; dashStartPos = prevPos; stateAtDash = e.CurrentEntityState; previousAtDash = e.PreviousEntityState; return true; }
            prevPos = e.transform.position;
            return false;
        }, 40f);
        pt.Check("first_dash_0.4_to_0.9s", dashed && tDash >= 0.4f && tDash <= 0.9f, $"time_to_first_dash={Playtest.F(tDash)}s ticks={tkDash} (baseline 0.577s/35)");
        if (!dashed) return;
        pt.Check("state_dash_while_timer_active", stateAtDash == EnemyEntityState.Dash, stateAtDash.ToString());
        pt.Check("previous_locomotion_at_dash", previousAtDash == EnemyEntityState.Locomotion, previousAtDash.ToString());
        pt.Check("behaviour_chasing_at_dash", e.CurrentBehaviourState == EnemyBehaviourStateType.Chasing, e.CurrentBehaviourState.ToString());
        pt.Check("target_player0_at_dash", e.TargetEntityId.ToString() == "Player:0", e.TargetEntityId.ToString());
        pt.Sample("distance_at_dash_start", Playtest.F(Vector3.Distance(dashStartPos, playerPos)));
        bool captured = false;
        dashEndPos = e.transform.position;
        var stateAtEnd = EnemyEntityState.Dash; var previousAtEnd = EnemyEntityState.Idle;
        int nonDashWhileActive = 0;
        bool ended = await pt.Until(() =>
        {
            Watch();
            dashEndPos = e.transform.position;
            if (!captured && Time.realtimeSinceStartup - t0 - tDash > 0.2f) { captured = true; pt.CaptureCamera("dash_mid"); }
            if (!Active()) { tDashEnd = Time.realtimeSinceStartup - t0; tkDashEnd = pt.Tick - tick0; stateAtEnd = e.CurrentEntityState; previousAtEnd = e.PreviousEntityState; return true; }
            if (e.CurrentEntityState != EnemyEntityState.Dash) nonDashWhileActive++;
            return false;
        }, 5f);
        pt.Check("dash_ended", ended);
        pt.Check("state_dash_whole_dash", nonDashWhileActive == 0, $"frames_not_dash={nonDashWhileActive}");
        float duration = tDashEnd - tDash; int ticks = tkDashEnd - tkDash;
        pt.Check("dash_duration_0.5s", Mathf.Abs(duration - 0.5f) <= 0.1f, $"duration={Playtest.F(duration)}s (baseline 0.499)");
        pt.Check("dash_duration_30_ticks", Mathf.Abs(ticks - 30) <= 3, $"ticks={ticks} (baseline 30)");
        float disp = Vector3.Distance(dashStartPos, dashEndPos);
        pt.Check("dash_displacement_2.3_2.6", disp >= 2.3f && disp <= 2.6f, $"disp={Playtest.F(disp)} (baseline 2.442) from {Playtest.F(dashStartPos)} to {Playtest.F(dashEndPos)}");
        await pt.Until(() => { Watch(); return e.CurrentEntityState != EnemyEntityState.Dash; }, 1f);
        pt.Sample("state_at_timer_end", $"{stateAtEnd} previous={previousAtEnd}");
        pt.Check("state_locomotion_after_dash", e.CurrentEntityState == EnemyEntityState.Locomotion, $"current={e.CurrentEntityState} previous={e.PreviousEntityState} at_timer_end={stateAtEnd}");
        pt.Check("cooldown_running_after_dash", !e.IsDashCooldownFinished, $"IsDashCooldownFinished={e.IsDashCooldownFinished}");
        pt.Check("behaviour_chasing_after_dash", e.CurrentBehaviourState == EnemyBehaviourStateType.Chasing, e.CurrentBehaviourState.ToString());

        float tCooldown = -1f; bool secondBeforeCooldown = false;
        await pt.Until(() =>
        {
            Watch();
            if (e.IsDashCooldownFinished) { tCooldown = Time.realtimeSinceStartup - t0; return true; }
            if (Active()) secondBeforeCooldown = true;
            return false;
        }, 14f);
        float sinceDash = tCooldown - tDash;
        pt.Check("cooldown_finished_10s_after_dash_start", tCooldown >= 0 && Mathf.Abs(sinceDash - 10f) <= 0.5f, $"after_dash_start={Playtest.F(sinceDash)}s (baseline 10.01)");
        pt.Check("no_second_dash_during_cooldown", !secondBeforeCooldown && states.Count(s => s == EnemyEntityState.Dash) == 1, string.Join(">", states));
        string seq = string.Join(">", states);
        int i = states.IndexOf(EnemyEntityState.Dash);
        pt.Check("sequence_locomotion_dash_locomotion", i > 0 && i + 1 < states.Count && states[i - 1] == EnemyEntityState.Locomotion && states[i + 1] == EnemyEntityState.Locomotion, seq);
        float playerMoved = Vector3.Distance(playerPos, pobj.transform.position);
        pt.Check("player_not_moved", playerMoved < 0.01f, Playtest.F(playerMoved));
        spawner.DespawnEnemies();
        bool gone = await pt.Until(() => registry.GetByType(EnemyNetworkEntityConstants.Enemy).Count == 0, 5f);
        pt.Check("registry_empty_after_despawn", gone);
    }
}
