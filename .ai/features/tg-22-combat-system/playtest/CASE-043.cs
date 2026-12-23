// FEAT-015/FEAT-013 CASE-043 (hit feedback, RQ-010/011). Solo, Level I3 (damage through CombatHurtboxComponent.TryApplyDamage).
// Debug visualization is turned on for this scenario (pt.SetDebugTool("Visualization", true)); screenshots keep it visible (hideOverlays false).
// Expected:
//  - SetDebugTool("Visualization") returns true.
//  - Enemy hit (5): the enemy's CombatHitFeedbackComponent FlashAmount > 0 during the feedback, ShakeOffset non-zero during the shake.
//  - V screenshot at the hit moment: the enemy's hurtbox debug channel is shown in red (Combat/Hurtbox/Hit) and the enemy is flashed white.
//  - Visual of the enemy returns to rest after the feedback (ShakeOffset zero, FlashAmount zero).
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static NetworkEntityRegistry Reg;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static float Time() => UnityEngine.Time.realtimeSinceStartup;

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
        bool spawned = await pt.Until(() => (pobj = pt.PlayerObject(me)) != null && pobj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        await pt.Seconds(1f);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);

        bool vis = pt.SetDebugTool("Visualization", true);
        pt.Check("debug_visualization_on", vis);
        pt.Check("spawn_enemy", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("enemy_in_registry", false); return; }
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = pobj.transform.position + new Vector3(2.2f, 0f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.8f);
        var fb = e.GetComponentInChildren<CombatHitFeedbackComponent>();
        var hurt = e.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("feedback_found", fb != null && hurt != null);
        if (fb == null || hurt == null) return;

        pt.Check("enemy_hit_applied", hurt.TryApplyDamage(5), $"hp={e.Health}");
        float maxFlash = 0f, maxShake = 0f; bool shot = false; string shotPath = null; float t0 = Time(); int samples = 0;
        while (Time() - t0 < 0.6f)
        {
            samples++;
            maxFlash = Mathf.Max(maxFlash, fb.FlashAmount);
            maxShake = Mathf.Max(maxShake, fb.ShakeOffset.magnitude);
            if (!shot && fb.FlashAmount > 0f)
            {
                shot = true;
                shotPath = await pt.CaptureScreen("CASE-043_hit_moment_red_hurtbox_flash", false);
            }
            await Playtest.NextFrame();
        }
        pt.Check("flash_visible_on_target", maxFlash > 0f, $"maxFlash={maxFlash:0.###}");
        pt.Check("shake_offset_non_zero", maxShake > 0f, $"maxShake={maxShake:0.####}");
        pt.Check("hit_moment_screenshot_taken", shot, shotPath ?? "no flash sample");
        await pt.Seconds(1f);
        pt.Check("feedback_back_to_rest", fb.FlashAmount == 0f && fb.ShakeOffset.magnitude == 0f, $"flash={fb.FlashAmount} shake={fb.ShakeOffset}");
        pt.Note("debug visualization on for this scenario; the red hurtbox channel is checked in the screenshot only");
        spawner.DespawnEnemies();
    }
}
