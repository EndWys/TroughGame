// FEAT-015 CASE-042 (AC-013). Solo, Level I3 (damage through CombatHurtboxComponent.TryApplyDamage; enemy AI disabled; player stands still).
// Expected:
//  - Player and an enemy: DisplayedFraction 1 and DisplayedHealth == CombatHealth.Health at the start. V screenshot: bars full above the characters.
//  - Enemy hit (5): DisplayedHealth == enemy CombatHealth.Health (45), DisplayedFraction ~0.9, Fill localScale.x ~0.9 of full, left edge kept.
//  - Player hit (5): player DisplayedFraction ~0.95 (95/100). V screenshot: bars shorter.
//  - Enemy killed: DisplayedFraction reaches 0 before the object disappears; the enemy bar is gone with the object (no enemy left).
//  - Player killed: DisplayedFraction 0 at 1 s and 2 s after death.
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
    static float Left(Transform fill) => fill.localPosition.x - fill.localScale.x / 2f;
    // The component's own fill reference (the object it writes), read by reflection; Find("Fill") is the fallback and both are logged.
    static Transform OwnFill(CombatHealthBarComponent bar, Transform found, Playtest pt)
    {
        var f = typeof(CombatHealthBarComponent).GetField("_fill", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var own = f != null ? f.GetValue(bar) as Transform : null;
        pt.Note($"fill: own={(own != null ? own.name + " scale=" + Playtest.F(own.localScale) + " parent=" + own.parent.name : "null")} found={(found != null ? found.name + " scale=" + Playtest.F(found.localScale) + " parent=" + found.parent.name : "null")} same={own == found}");
        return own != null ? own : found;
    }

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
        var p = pobj.GetComponent<PlayerNetworkEntityComponent>();
        var pBar = pobj.GetComponentInChildren<CombatHealthBarComponent>();
        var pFill = pBar != null ? OwnFill(pBar, pBar.transform.Find("Fill"), pt) : null;
        pt.Check("player_bar_found", pBar != null && pFill != null);
        if (pBar == null || pFill == null) return;
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);

        pt.Check("player_bar_full_start", pBar.DisplayedFraction == 1f && pBar.DisplayedHealth == p.Health, $"frac={pBar.DisplayedFraction} shown={pBar.DisplayedHealth} hp={p.Health}");
        float pFullScale = pFill.localScale.x, pFullLeft = Left(pFill);

        spawner.SpawnEnemy();
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("enemy_spawned", false); return; }
        var eBar = e.GetComponentInChildren<CombatHealthBarComponent>();
        var eFill = eBar != null ? OwnFill(eBar, eBar.transform.Find("Fill"), pt) : null;
        pt.Check("enemy_bar_found", eBar != null && eFill != null);
        if (eBar == null || eFill == null) return;
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = pobj.transform.position + new Vector3(2.2f, 0f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.8f);
        pt.Check("enemy_bar_full_start", eBar.DisplayedFraction == 1f && eBar.DisplayedHealth == e.Health && e.Health == 50, $"frac={eBar.DisplayedFraction} shown={eBar.DisplayedHealth} hp={e.Health}");
        float eFullScale = eFill.localScale.x, eFullLeft = Left(eFill);
        pt.Note("full screenshot: " + await pt.CaptureScreen("CASE-042_full_bars"));

        // Enemy hit.
        var eHurt = e.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("enemy_hit_applied", eHurt.TryApplyDamage(5), $"hp={e.Health}");
        await pt.Seconds(0.6f);
        pt.Check("enemy_displayed_health_matches", eBar.DisplayedHealth == e.Health && e.Health == 45, $"shown={eBar.DisplayedHealth} hp={e.Health}");
        pt.Check("enemy_fraction_0.9", Mathf.Abs(eBar.DisplayedFraction - 0.9f) < 0.01f, $"frac={eBar.DisplayedFraction}");
        pt.Check("enemy_fill_shorter_left_edge_kept", Mathf.Abs(eFill.localScale.x - 0.9f * eFullScale) < 0.01f * eFullScale && Mathf.Abs(Left(eFill) - eFullLeft) < 0.01f,
            $"scale={eFill.localScale.x} full={eFullScale} left={Left(eFill)} fullLeft={eFullLeft}");

        // Player hit.
        var pHurt = pobj.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("player_hit_applied", pHurt.TryApplyDamage(5), $"hp={p.Health}");
        await pt.Seconds(0.6f);
        pt.Check("player_fraction_0.95", Mathf.Abs(pBar.DisplayedFraction - 0.95f) < 0.01f && pBar.DisplayedHealth == p.Health, $"frac={pBar.DisplayedFraction} shown={pBar.DisplayedHealth} hp={p.Health}");
        pt.Check("player_fill_shorter_left_edge_kept", Mathf.Abs(pFill.localScale.x - 0.95f * pFullScale) < 0.01f * pFullScale && Mathf.Abs(Left(pFill) - pFullLeft) < 0.01f,
            $"scale={pFill.localScale.x} full={pFullScale}");
        pt.Note("shorter screenshot: " + await pt.CaptureScreen("CASE-042_hit_bars_shorter"));

        // Enemy killed: fraction goes to 0 before the object is gone.
        int rem = e.Health;
        pt.Check("enemy_kill_applied", eHurt.TryApplyDamage((byte)rem), $"remaining {rem}");
        bool sawZero = false; float t0 = Time(); bool gone = false; float frac0Time = -1f, goneTime = -1f;
        while (Time() - t0 < 4f)
        {
            if (Enemies().Count == 0) { gone = true; goneTime = Time(); break; }
            if (eBar.DisplayedFraction == 0f && !sawZero) { sawZero = true; frac0Time = Time(); }
            await Playtest.NextFrame();
        }
        pt.Check("enemy_fraction_0_before_despawn", sawZero && gone, $"zeroAt={Playtest.F(frac0Time - t0)} goneAt={Playtest.F(goneTime - t0)}");
        pt.Check("enemy_bar_gone_with_object", gone && Enemies().Count == 0, $"enemies={Enemies().Count}");

        // Player killed.
        pt.Check("player_kill_applied", pHurt.TryApplyDamage((byte)p.Health), $"hp={p.Health}");
        await pt.Seconds(0.5f);
        float tD = Time(); await pt.Until(() => p.IsDead, 3f);
        await pt.Seconds(0.5f);
        float f1 = pBar.DisplayedFraction;
        pt.Check("player_bar_zero_1s", f1 == 0f, $"frac={f1} dead={p.IsDead}");
        pt.Note("dead player screenshot: " + await pt.CaptureScreen("CASE-042_player_dead_bar"));
        await pt.Seconds(1f);
        float f2 = pBar.DisplayedFraction;
        pt.Check("player_bar_zero_2s", f2 == 0f, $"frac={f2}");
    }
}
