// FEAT-013 CASE-040 (AC-012, AC-013). Solo, Level I3 (damage applied through CombatHurtboxComponent.TryApplyDamage, the game's own damage path).
// Expected:
//  A) Enemy hit (5 damage): Visual shows Sprite_Enemy_Hit_<Dir>_NNN, then after the stun Sprite_Enemy_Idle_<Dir>_NNN again.
//  B) Enemy killed (remaining health): Sprite_Enemy_Death_<Dir>_000..004 in order (non-decreasing, all five visited), frame 004 visible for
//     at least 0.2 s before the object disappears; screenshot before (enemy present on 004) and after (enemy gone).
//  C) Player killed (100 damage): Sprite_Player_Death_<Dir>_000..004 in order; 1 s and 2 s after the last death frame the sprite is still
//     Sprite_Player_Death_<Dir>_004; attack button during death does not change the clip; screenshot of the dead player.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static NetworkEntityRegistry Reg;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static int FrameOf(string s) { if (string.IsNullOrEmpty(s) || s.Length < 3) return -1; int.TryParse(s.Substring(s.Length - 3), out int n); return n; }
    static bool Mono(List<int> f) { for (int i = 1; i < f.Count; i++) if (f[i] < f[i - 1]) return false; return true; }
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
        if (spawner == null) { pt.Check("spawner_found", false); return; }
        var p = pobj.GetComponent<PlayerNetworkEntityComponent>();
        Vector3 pp = pobj.transform.position;

        // A) Hit.
        pt.Check("A.spawn_enemy", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("A.enemy_in_registry", false); return; }
        var eVisual = e.transform.Find("Visual").GetComponent<SpriteRenderer>();
        var eHurt = e.GetComponentInChildren<CombatHurtboxComponent>();
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = pp + new Vector3(0f, -3.5f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.5f);
        int hp0 = e.Health;
        var hitNames = new List<string>();
        pt.Check("A.hit_applied", eHurt.TryApplyDamage(5), $"hp {hp0}");
        float tHit = Time();
        while (Time() - tHit < 3f)
        {
            string s = eVisual.sprite?.name ?? "";
            if (s.StartsWith("Sprite_Enemy_Hit_")) hitNames.Add(s);
            if (hitNames.Count > 0 && s.StartsWith("Sprite_Enemy_Idle_")) break;
            await Playtest.NextFrame();
        }
        pt.Check("A.hit_clip_shown", hitNames.Count > 0, $"hit frames={hitNames.Count}");
        pt.Check("A.back_to_idle_after_stun", eVisual.sprite != null && eVisual.sprite.name.StartsWith("Sprite_Enemy_Idle_"), eVisual.sprite?.name);
        pt.Check("A.hit_health_5_less", e.Health == hp0 - 5, $"hp={e.Health}");

        // B) Enemy death.
        var deathNames = new List<string>(); var death004Times = new List<float>();
        string shotBefore = null;
        int rem = e.Health;
        pt.Check("B.kill_applied", eHurt.TryApplyDamage((byte)rem), $"remaining {rem}");
        float tDeath = Time(); bool gone = false; float tGone = -1f; float first004 = -1f, last004 = -1f;
        while (Time() - tDeath < 6f)
        {
            if (Enemies().Count == 0) { gone = true; tGone = Time(); break; }
            string s = eVisual.sprite?.name ?? "";
            if (s.StartsWith("Sprite_Enemy_Death_"))
            {
                if (deathNames.Count == 0 || deathNames[deathNames.Count - 1] != s) deathNames.Add(s);
                if (s.EndsWith("_004")) { if (first004 < 0) first004 = Time(); last004 = Time(); }
            }
            await Playtest.NextFrame();
        }
        var dFrames = deathNames.Select(FrameOf).ToList();
        pt.Check("B.death_frames_in_order", dFrames.Count > 0 && Mono(dFrames) && dFrames.Distinct().OrderBy(n => n).SequenceEqual(Enumerable.Range(0, 5)), string.Join(",", dFrames));
        pt.Check("B.death_clip_is_enemy_death", deathNames.All(n => n.StartsWith("Sprite_Enemy_Death_")) && deathNames.Count > 0, string.Join(",", deathNames.Distinct()));
        float hold = first004 >= 0 ? (gone ? tGone : Time()) - first004 : -1f;
        pt.Check("B.frame004_visible_at_least_0.2s", first004 >= 0 && gone && hold >= 0.2f, $"first004 to despawn {Playtest.F(hold)}s (end of 004 visible {Playtest.F(last004 - first004)}s)");
        pt.Check("B.object_disappears_after_death", gone, $"gone={gone}");
        // Screenshot before the removal: a second enemy killed in its own pass (the timed loop above is not disturbed by the capture).
        pt.Check("B2.spawn_enemy_for_screenshot", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e2 = Enemies().FirstOrDefault();
        if (e2 != null)
        {
            var v2 = e2.transform.Find("Visual").GetComponent<SpriteRenderer>();
            e2.ChangeState(EnemyBehaviourStateType.Disabled);
            e2.transform.position = pp + new Vector3(0f, -3.5f, 0f);
            Physics2D.SyncTransforms();
            await pt.Seconds(0.5f);
            e2.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage((byte)e2.Health);
            float tb = Time();
            while (Time() - tb < 3f && shotBefore == null && Enemies().Count == 1)
            {
                if (v2.sprite != null && v2.sprite.name.EndsWith("_004")) shotBefore = await pt.CaptureScreen("CASE-040_enemy_death_004_present");
                await Playtest.NextFrame();
            }
        }
        pt.Check("B.death_screenshot_before", shotBefore != null, shotBefore ?? "no 004 sample");
        string shotAfter = await pt.CaptureScreen("CASE-040_enemy_after_despawn");
        pt.Check("B.enemy_absent_after_despawn", Enemies().Count == 0, $"count={Enemies().Count}");
        pt.Note("B death frames: " + string.Join(",", dFrames) + " 004 hold=" + Playtest.F(hold) + "s after-screenshot: " + shotAfter);

        // C) Player death.
        var pHurt = pobj.GetComponentInChildren<CombatHurtboxComponent>();
        var pVisualT = p.transform.Find("Visual") ?? p.GetComponentInChildren<Animator>().transform;
        var pVisual = pVisualT.GetComponent<SpriteRenderer>();
        var pNames = new List<string>();
        pt.Check("C.kill_player", pHurt != null && pHurt.TryApplyDamage(100), $"hp={p.Health}");
        float tPD = Time(); float t004 = -1f; string at1 = null, at2 = null; bool attackPressed = false, attackReleased = false;
        while (Time() - tPD < 8f)
        {
            string s = pVisual.sprite?.name ?? "";
            if (s.StartsWith("Sprite_Player_Death_") && (pNames.Count == 0 || pNames[pNames.Count - 1] != s)) pNames.Add(s);
            // Attack button during the death clip (0.1 s .. 0.3 s after the kill): must not change the clip.
            if (!attackPressed && Time() - tPD > 0.1f) { attackPressed = true; pt.Pad.Down(GamepadButton.West); }
            if (attackPressed && !attackReleased && Time() - tPD > 0.3f) { attackReleased = true; pt.Pad.Up(GamepadButton.West); pt.Pad.Neutral(); }
            // 1 s and 2 s are counted from the first render of frame 004.
            if (t004 < 0 && s.EndsWith("_004")) t004 = Time();
            if (t004 >= 0 && at1 == null && Time() - t004 >= 1f) at1 = s;
            if (t004 >= 0 && at2 == null && Time() - t004 >= 2f) { at2 = s; break; }
            await Playtest.NextFrame();
        }
        pt.Check("C.player_dead", p.IsDead, $"state={p.CurrentState}");
        var pFrames = pNames.Select(FrameOf).ToList();
        pt.Check("C.player_death_frames_in_order", pFrames.Count > 0 && Mono(pFrames) && pFrames.Distinct().OrderBy(n => n).SequenceEqual(Enumerable.Range(0, 5)), string.Join(",", pFrames));
        string dir = pNames.Count > 0 ? pNames[pNames.Count - 1].Split('_')[pNames[pNames.Count - 1].Split('_').Length - 2] : "?";
        pt.Check("C.attack_pressed_during_death", attackPressed && attackReleased, $"t004={(t004 >= 0 ? Playtest.F(t004 - tPD) : "none")}");
        pt.Check("C.still_004_after_1s", at1 == $"Sprite_Player_Death_{dir}_004", at1 ?? "no sample");
        pt.Check("C.still_004_after_2s", at2 == $"Sprite_Player_Death_{dir}_004", at2 ?? "no sample");
        string shotDead = await pt.CaptureScreen("CASE-040_player_dead");
        pt.Check("C.dead_screenshot_taken", shotDead != null, shotDead);
        pt.Check("C.attack_input_does_not_change_clip", !pNames.Any(n => n.StartsWith("Sprite_Player_Attack")) && p.CurrentState == PlayerEntityState.Dead, $"state={p.CurrentState} seen={string.Join(",", pNames.Distinct())}");
        pt.Note($"C player death frames: {string.Join(",", pFrames)} dir={dir}");
    }
}
