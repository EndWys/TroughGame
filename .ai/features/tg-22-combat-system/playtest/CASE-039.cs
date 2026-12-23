// FEAT-013 CASE-039 (AC-013, RQ-008..009). Solo, Level I3 (enemies spawned and placed through the spawner / transform; the player stands still).
// Expected:
//  A) Enemy (short) walks right-down toward the player: facing SouthEast (x > 0, y < 0) while moving; Attack: sprites Sprite_Enemy_Attack_*
//     with non-decreasing frames starting at 000/001; Trail (claw) enabled on attack frames with a Trail sprite; sprite direction equals
//     EnemyAnimatorComponent.FacingDirection; attack direction SouthEast. V screenshot taken in the Attack state.
//  B) Dash Enemy: CurrentEntityState Dash, sprites Sprite_Enemy_AttackDash_<Dir>_NNN with non-decreasing frames covering 0..5,
//     Trail enabled on the dash's Active frames (002-003) only while the root moves (not the whole dash), root moves while Dash, sprite direction equals the sign of the movement. V screenshot taken in the Dash state.
//  C) Dash Enemy Visual SpriteRenderer.color differs from the short Enemy's color.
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

    static string Dir(Vector2 v) => (v.y > 0f ? "North" : "South") + (v.x > 0f ? "East" : "West");
    static int FrameOf(string s) { if (string.IsNullOrEmpty(s) || s.Length < 3) return -1; int.TryParse(s.Substring(s.Length - 3), out int n); return n; }
    static string DirOfSprite(string s, string kind)
    {
        string prefix = "Sprite_Enemy_" + kind + "_";
        if (string.IsNullOrEmpty(s) || !s.StartsWith(prefix)) return "?";
        var parts = s.Split('_');
        return parts.Length >= 5 ? parts[parts.Length - 2] : "?";
    }
    static bool ColorEq(Color a, Color b) => Mathf.Abs(a.r - b.r) < 0.001f && Mathf.Abs(a.g - b.g) < 0.001f && Mathf.Abs(a.b - b.b) < 0.001f && Mathf.Abs(a.a - b.a) < 0.001f;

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
        Reg = pt.Resolve<NetworkEntityRegistry>();
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        pt.Check("spawner_found", spawner != null);
        if (spawner == null) return;
        Vector3 pp = pobj.transform.position;

        // A) short Enemy walks right-down into the player, then attacks.
        pt.Check("A.spawn_enemy", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        pt.Check("A.enemy_in_registry", e != null);
        if (e == null) return;
        var eAnim = e.GetComponentInChildren<EnemyAnimatorComponent>();
        var eVisualT = e.transform.Find("Visual");
        var eVisual = eVisualT.GetComponent<SpriteRenderer>();
        var eTrail = eVisualT.Find("Trail").GetComponent<SpriteRenderer>();
        Color shortColor = eVisual.color;
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = pp + new Vector3(-2.6f, 2.6f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.6f);
        Vector3 aStart = e.transform.position;
        e.ChangeState(EnemyBehaviourStateType.TargetSelection);
        var locoFacing = new List<string>(); var locoSprites = new List<string>();
        var attackSprites = new List<string>(); var attackFacing = new List<string>(); var attackTrail = new List<bool>(); var trailNames = new List<string>();
        bool sawAttack = false, shotA = false; string shotAPath = null; float tEnd = Time() + 12f;
        while (Time() < tEnd)
        {
            if (e.CurrentEntityState == EnemyEntityState.Locomotion && e.transform.position.x > aStart.x + 0.05f)
            {
                locoSprites.Add(eVisual.sprite?.name ?? ""); locoFacing.Add(Dir(eAnim.FacingDirection));
            }
            if (e.CurrentEntityState == EnemyEntityState.Attack)
            {
                sawAttack = true;
                attackSprites.Add(eVisual.sprite?.name ?? ""); attackFacing.Add(Dir(eAnim.FacingDirection));
                attackTrail.Add(eTrail.enabled); if (eTrail.enabled) trailNames.Add(eTrail.sprite?.name ?? "");
            }
            else if (sawAttack) break;
            await Playtest.NextFrame();
        }
        // Pass 2 (screenshot only, samples not used): the enemy keeps chasing; capture at the next Attack state.
        float tShotA = Time() + 10f;
        while (!shotA && Time() < tShotA)
        {
            if (e.CurrentEntityState == EnemyEntityState.Attack) { shotA = true; shotAPath = await pt.CaptureScreen("CASE-039_enemy_attack"); }
            await Playtest.NextFrame();
        }
        // Setup: drop leading samples where the Visual still shows the previous clip (one render frame of transition lag).
        while (attackSprites.Count > 0 && !attackSprites[0].StartsWith("Sprite_Enemy_Attack_")) { attackSprites.RemoveAt(0); attackFacing.RemoveAt(0); attackTrail.RemoveAt(0); }
        pt.Check("A.locomotion_seen", locoSprites.Count > 0, $"samples={locoSprites.Count}");
        pt.Check("A.facing_southeast_while_moving_right_down", locoFacing.Count > 0 && locoFacing.All(f => f == "SouthEast"), string.Join(",", locoFacing.Distinct()));
        pt.Check("A.walk_sprites_are_enemy_locomotion", locoSprites.Count > 0 && locoSprites.All(s => s.StartsWith("Sprite_Enemy_") && !s.Contains("_Attack")), string.Join(",", locoSprites.Distinct().Take(3)));
        pt.Check("A.attack_entered", sawAttack, "attack samples " + attackSprites.Count);
        pt.Check("A.attack_clip_is_attack", attackSprites.Count > 0 && attackSprites.All(s => s.StartsWith("Sprite_Enemy_Attack_")), string.Join(",", attackSprites.Distinct().Take(3)));
        var aFrames = attackSprites.Select(FrameOf).ToList();
        bool mono = true; for (int i = 1; i < aFrames.Count; i++) if (aFrames[i] < aFrames[i - 1]) mono = false;
        pt.Check("A.attack_frames_non_decreasing", mono && aFrames.Count > 0 && aFrames[0] <= 1, string.Join(",", aFrames));
        pt.Check("A.claw_trail_on_attack", attackTrail.Any(t => t) && trailNames.Count > 0 && trailNames.All(n => n.Contains("Trail")), string.Join(",", trailNames.Distinct()));
        pt.Check("A.attack_facing_matches_sprite", attackSprites.Count > 0 && attackSprites.Select((s, i) => DirOfSprite(s, "Attack") == attackFacing[i]).All(x => x), string.Join(",", attackFacing.Distinct()));
        pt.Check("A.attack_facing_southeast", attackFacing.Count > 0 && attackFacing.All(f => f == "SouthEast"), string.Join(",", attackFacing.Distinct()));
        pt.Check("A.attack_screenshot_taken", shotA, shotAPath ?? "no attack sample");
        pt.Note("A attack frames: " + string.Join(",", aFrames) + " trail=" + string.Join(",", attackTrail.Select(t => t ? 1 : 0)));
        await pt.Until(() => e.CurrentEntityState != EnemyEntityState.Attack, 4f);
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);

        // B) Dash Enemy dashes at the player from a spot 3.4 away.
        pt.Check("B.spawn_dash_enemy", spawner.SpawnDashEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var d = Enemies().FirstOrDefault();
        pt.Check("B.dash_enemy_in_registry", d != null);
        if (d == null) return;
        var dVisualT = d.transform.Find("Visual");
        var dVisual = dVisualT.GetComponent<SpriteRenderer>();
        var dTrail = dVisualT.Find("Trail").GetComponent<SpriteRenderer>();
        var dAnim = d.GetComponentInChildren<EnemyAnimatorComponent>();
        Color dashColor = dVisual.color;
        // Setup (fixed after the 2 failed runs): the AI stays active, as in CASE-021 (a Dash Enemy placed on a free line dashes by itself);
        // the Disabled/TargetSelection toggle is gone. The spot is 3.4 from the player on a straight line with no geometry on the path
        // (CircleCast towards the player), so the dash is not blocked.
        Vector3 spot = pp + new Vector3(-2.4f, 2.4f, 0f);
        for (int a = 0; a < 360; a += 15)
        {
            Vector2 dv = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
            Vector2 cand = (Vector2)pp + dv * 3.4f;
            bool blocked = false;
            foreach (var c in Physics2D.OverlapCircleAll(cand, 0.5f)) if (!c.isTrigger && !c.transform.IsChildOf(pobj.transform) && !c.transform.IsChildOf(d.transform)) blocked = true;
            foreach (var h in Physics2D.CircleCastAll(cand, 0.3f, -dv, 3.4f)) if (h.collider != null && !h.collider.isTrigger && !h.collider.transform.IsChildOf(pobj.transform) && !h.collider.transform.IsChildOf(d.transform)) blocked = true;
            if (!blocked) { spot = (Vector3)cand; pt.Note($"dash spot angle {a}"); break; }
        }
        d.transform.position = spot;
        Physics2D.SyncTransforms();
        // Architecture (FEAT-013): AttackDash is P 0-1 (squat), A 2-3 (lunge, the only Trail frames), R 4-5 (recovery, Trail off).
        // The Trail is enabled on the Active frames only, while the root moves; it is not on during the whole dash.
        var dSprites = new List<string>(); var dFacing = new List<string>(); var dTrailOn = new List<bool>(); var dPos = new List<Vector3>();
        // Round 3 measurement fix: no capture inside the sampling loop. A render-frame stall from a capture lets the Animator skip a sprite
        // frame (run 1: 002 -> 004, frame 003 never sampled). The screenshot is taken in pass 2 below, after this loop.
        bool dSeen = false; float tEndB = Time() + 20f;
        while (Time() < tEndB)
        {
            if (d.CurrentEntityState == EnemyEntityState.Dash)
            {
                dSeen = true;
                string sNow = dVisual.sprite?.name ?? "";
                dSprites.Add(sNow); dFacing.Add(Dir(dAnim.FacingDirection)); dTrailOn.Add(dTrail.enabled); dPos.Add(d.transform.position);
            }
            else if (dSeen) break;
            await Playtest.NextFrame();
        }
        // Pass 2 (screenshot only, samples not used): once the first dash is over, the Dash Enemy goes back to the free spot and the
        // Game view is captured at its next dash's Trail frame (the AI stays active, as in pass 1).
        await pt.Until(() => d.CurrentEntityState != EnemyEntityState.Dash && d.CurrentEntityState != EnemyEntityState.Attack, 4f);
        d.transform.position = spot;
        Physics2D.SyncTransforms();
        bool shotB = await pt.Until(() => d.CurrentEntityState == EnemyEntityState.Dash && dTrail.enabled, 10f);
        string shotBPath = shotB ? await pt.CaptureScreen("CASE-039_dash_enemy_active") : null;
        shotB = shotBPath != null;
        while (dSprites.Count > 0 && !dSprites[0].StartsWith("Sprite_Enemy_AttackDash_")) { dSprites.RemoveAt(0); dFacing.RemoveAt(0); dTrailOn.RemoveAt(0); dPos.RemoveAt(0); }
        pt.Check("B.dash_seen", dSeen, $"samples={dSprites.Count}");
        var dFrames = dSprites.Select(FrameOf).ToList();
        pt.Check("B.dash_sprites_attackdash", dSprites.Count > 0 && dSprites.All(s => s.StartsWith("Sprite_Enemy_AttackDash_")), string.Join(",", dSprites.Distinct().Take(3)));
        bool dMono = true; for (int i = 1; i < dFrames.Count; i++) if (dFrames[i] < dFrames[i - 1]) dMono = false;
        pt.Check("B.dash_frames_non_decreasing", dMono && dFrames.Count > 0, string.Join(",", dFrames));
        pt.Check("B.dash_frames_cover_0_5", dFrames.Distinct().OrderBy(n => n).SequenceEqual(Enumerable.Range(0, 6)), string.Join(",", dFrames.Distinct().OrderBy(n => n)));
        // Trail on exactly the Active frames (002-003) of the dash: on for them, off for P (000-001) and R (004-005).
        bool trailMatchesActive = dFrames.Count > 0 && dFrames.Select((f, i) => dTrailOn[i] == (f == 2 || f == 3)).All(x => x);
        bool trailOnSeen = dTrailOn.Any(t => t);
        pt.Check("B.trail_on_only_on_dash_active_frames", trailMatchesActive && trailOnSeen, string.Join(",", dFrames.Select((f, i) => f + ":" + (dTrailOn[i] ? 1 : 0))));
        Vector3 moved = dPos.Count > 1 ? dPos[dPos.Count - 1] - dPos[0] : Vector3.zero;
        pt.Check("B.root_moves_during_dash", moved.magnitude > 1.5f, $"moved={Playtest.F(moved)}");
        string moveDir = Dir(new Vector2(moved.x, moved.y));
        pt.Check("B.facing_follows_dash_direction", dFacing.Count > 0 && dFacing.All(f => f == moveDir) && dSprites.All(s => s.Contains("_" + moveDir + "_")),
            $"move={moveDir} facing={string.Join(",", dFacing.Distinct())}");
        pt.Check("B.dash_screenshot_taken", shotB && shotBPath != null, shotBPath ?? "no dash sample with trail, or the file was not written");

        // C) Tint.
        pt.Check("C.dash_enemy_tint_differs_from_enemy", !ColorEq(dashColor, shortColor), $"enemy={shortColor} dash={dashColor}");
        pt.Note("B dash frames: " + string.Join(",", dFrames) + " facing=" + string.Join(",", dFacing.Distinct()) + " move=" + Playtest.F(moved));
        await pt.Until(() => d.CurrentEntityState != EnemyEntityState.Dash, 4f);
        spawner.DespawnEnemies();
    }

    static float Time() => UnityEngine.Time.realtimeSinceStartup;
}
