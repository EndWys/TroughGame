// FEAT-002 BASELINE (HEAD 4181d1e). Dash Enemy, player stationary, Solo, input level I3.
// Records: time to first dash (DashActionTimer active), dash displacement and duration, cooldown flag after dash,
// behaviour state during/after dash. Observables common to old/new code only.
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
        Vector3 playerPos = pobj.transform.position;
        pt.Note($"player_pos={Playtest.F(playerPos)}");

        pt.Check("spawn_called", spawner.SpawnDashEnemy());
        EnemyNetworkEntityComponent e = null;
        bool found = await pt.Until(() => (e = registry.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().FirstOrDefault()) != null, 5f);
        pt.Check("dash_enemy_in_registry", found);
        if (!found) return;
        var runner = pt.Runner;
        bool Active() => e.DashActionTimer.IsRunning && !e.DashActionTimer.ExpiredOrNotRunning(runner);
        // The spawn points are next to the player, so the enemy never reaches dash range (~2.5). Move the stationary player
        // (I3 direct state change, runtime only) to a free spot 4.5 units from the settled enemy and start timing there.
        await pt.Seconds(1.5f);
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
        playerPos = pobj.transform.position;
        pt.Sample("player_teleported_to", Playtest.F(playerPos));
        Vector3 start = e.transform.position;
        pt.Sample("spawn_pos", Playtest.F(start));
        pt.Sample("start_distance_3d", Playtest.F(Vector3.Distance(start, playerPos)));
        pt.Sample("initial_cooldown_finished", e.IsDashCooldownFinished);
        float t0 = Time.realtimeSinceStartup; int tick0 = pt.Tick;
        Vector3 dashStartPos = Vector3.zero, dashEndPos = Vector3.zero; float tDash = -1f, tDashEnd = -1f; int tkDash = -1, tkDashEnd = -1;
        float tFirstMove = -1f; Vector3 prevPos = start; float lastSample = 0f;
        bool dashed = await pt.Until(() =>
        {
            if (tFirstMove < 0 && Vector3.Distance(e.transform.position, start) > 0.01f) tFirstMove = Time.realtimeSinceStartup - t0;
            if (Active()) { tDash = Time.realtimeSinceStartup - t0; tkDash = pt.Tick - tick0; dashStartPos = prevPos; return true; }
            prevPos = e.transform.position;
            if (Time.realtimeSinceStartup - lastSample >= 0.5f)
            {
                lastSample = Time.realtimeSinceStartup;
                pt.Sample("approach.frame", $"t={Playtest.F(lastSample - t0)} pos={Playtest.F(prevPos)} dist={Playtest.F(Vector3.Distance(prevPos, playerPos))} beh={e.CurrentBehaviourState} cd={e.IsDashCooldownFinished}");
            }
            return false;
        }, 40f);
        pt.Check("first_dash_seen", dashed, $"time_to_first_dash={Playtest.F(tDash)}s ticks={tkDash}");
        pt.Sample("time_to_first_move_s", Playtest.F(tFirstMove));
        pt.Sample("time_to_first_dash_s", Playtest.F(tDash));
        pt.Sample("ticks_to_first_dash", tkDash);
        pt.Sample("behaviour_at_dash_start", e.CurrentBehaviourState.ToString());
        pt.Sample("target_at_dash_start", e.TargetEntityId.ToString());
        pt.Sample("distance_to_player_at_dash_start", Playtest.F(Vector3.Distance(dashStartPos, playerPos)));
        if (!dashed) return;
        dashEndPos = e.transform.position;
        bool ended = await pt.Until(() =>
        {
            dashEndPos = e.transform.position;
            pt.Sample("dash.frame", $"t={Playtest.F(Time.realtimeSinceStartup - t0)} pos={Playtest.F(dashEndPos)} beh={e.CurrentBehaviourState}");
            if (!Active()) { tDashEnd = Time.realtimeSinceStartup - t0; tkDashEnd = pt.Tick - tick0; return true; }
            return false;
        }, 5f);
        pt.Check("dash_ended", ended);
        await Playtest.NextFrame();
        Vector3 afterPos = e.transform.position;
        float disp = Vector3.Distance(dashStartPos, dashEndPos);
        float dispAfter = Vector3.Distance(dashStartPos, afterPos);
        pt.Sample("dash_duration_s", Playtest.F(tDashEnd - tDash));
        pt.Sample("dash_duration_ticks", tkDashEnd - tkDash);
        pt.Sample("dash_displacement_to_timer_end", Playtest.F(disp));
        pt.Sample("dash_displacement_plus_one_frame", Playtest.F(dispAfter));
        pt.Sample("dash_start_pos", Playtest.F(dashStartPos));
        pt.Sample("dash_end_pos", Playtest.F(afterPos));
        pt.Sample("cooldown_finished_after_dash", e.IsDashCooldownFinished);
        pt.Sample("behaviour_after_dash", e.CurrentBehaviourState.ToString());
        pt.Check("cooldown_running_after_dash", !e.IsDashCooldownFinished, $"IsDashCooldownFinished={e.IsDashCooldownFinished}");
        pt.Check("dash_displacement_nonzero", dispAfter > 0.5f, $"disp={Playtest.F(dispAfter)}");

        float tSecond = -1f;
        bool second = await pt.Until(() =>
        {
            if (e.IsDashCooldownFinished && tSecond < 0) tSecond = Time.realtimeSinceStartup - t0;
            return Active();
        }, 14f);
        float t2 = Time.realtimeSinceStartup - t0;
        pt.Sample("second_dash_seen", second);
        pt.Sample("second_dash_at_s", second ? Playtest.F(t2) : "none");
        pt.Sample("gap_first_to_second_dash_s", second ? Playtest.F(t2 - tDash) : "none");
        pt.Sample("cooldown_finished_at_s", tSecond >= 0 ? Playtest.F(tSecond) : "none");
        pt.Sample("player_moved_by", Playtest.F(Vector3.Distance(playerPos, pobj.transform.position)));
    }
}
