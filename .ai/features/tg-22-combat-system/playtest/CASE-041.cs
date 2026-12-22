// FEAT-013 CASE-041 (AC-009, RQ-006). Solo, Level I1 for the attack button (virtual gamepad), I3 for the AI-disabled enemy placed 1.3 in front.
// Expected:
//  - Attack 1 (no enemy, Sword): total attack ticks T0 (entry to exit).
//  - Attack 2 (Sword into the enemy): the hit lands; during the attacker's hitstop IsHeldByHitstop is true and the Visual sprite name does not
//    change for the whole hitstop (at least 2 ticks); after the hitstop IsHeldByHitstop is false and the sprite changes again;
//    total attack ticks T1 equal T0 (+-1 tick).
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

    struct Row { public int Tick; public bool Held; public bool Hitstop; public string Sprite; public PlayerEntityState State; public int Target; }
    // Attack length in simulation ticks: Runner.Tick when the player's state enters Attack, and Runner.Tick when it leaves Attack.
    // (Round 1 compared absolute TargetTick values, which are not durations.) Sampling is per render frame, so the same
    // error applies to the no-hit and the hit attack; the comparison is hit vs no-hit.
    static int TargetOf(PlayerNetworkEntityComponent p) => p.EntityStateTimer.TargetTick.HasValue ? p.EntityStateTimer.TargetTick.Value : -1;
    static int LastEntryTick = -1, LastExitTick = -1;
    static int Dur() => LastEntryTick < 0 || LastExitTick < 0 ? -1 : LastExitTick - LastEntryTick;
    static int FrameOf(string s) { if (string.IsNullOrEmpty(s) || s.Length < 3) return -1; int.TryParse(s.Substring(s.Length - 3), out int n); return n; }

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
        Reg = pt.Resolve<NetworkEntityRegistry>();
        var p = pobj.GetComponent<PlayerNetworkEntityComponent>();
        var clock = pobj.GetComponentInChildren<CombatAnimationClockComponent>();
        var feedback = pobj.GetComponentInChildren<CombatHitFeedbackComponent>();
        var visual = pobj.GetComponentInChildren<Animator>().transform.GetComponent<SpriteRenderer>();
        pt.Check("rig_found", clock != null && feedback != null && visual != null);
        if (clock == null || feedback == null || visual == null) return;
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 5f);
        await pt.Seconds(0.5f);
        p.SetSelectedAttackIndex(0);

        // Attack 1: nothing in front.
        var r0 = await Attack(pt, p, clock, feedback, visual, null);
        int t0 = Dur();
        pt.Check("attack1.completed", r0.Count > 0 && p.CurrentState == PlayerEntityState.Idle, $"ticks={t0} entry={LastEntryTick} exit={LastExitTick}");
        pt.Check("attack1.duration_is_sword_36_ticks", t0 >= 34 && t0 <= 38, $"ticks={t0} (Sword 12/6/18 = 36; +-2 for per-frame sampling)");
        await pt.Seconds(0.6f);

        // Attack 2: enemy 1.3 in front, AI disabled.
        spawner.SpawnEnemy();
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("enemy_spawned", false); return; }
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = pobj.transform.position + new Vector3(1.3f, 0f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.6f);
        var r1 = await Attack(pt, p, clock, feedback, visual, e);
        int t1 = Dur();
        var hs = r1.Where(r => r.Hitstop).ToList();
        pt.Check("attack2.hit_landed_hitstop", hs.Count > 0, $"hitstop samples={hs.Count} enemyHp={e.Health}");
        if (hs.Count == 0) { spawner.DespawnEnemies(); return; }
        pt.Check("attack2.held_by_hitstop_during_hitstop", hs.All(r => r.Held), string.Join(",", hs.Select(r => r.Held ? 1 : 0)));
        var sprites = hs.Select(r => r.Sprite).Distinct().ToList();
        pt.Check("attack2.visual_frozen_during_hitstop", sprites.Count == 1, string.Join(",", sprites));
        // Product change: the held frame during hitstop is the contact frame (Active, Sword frames 002-003), not the windup 001.
        var heldFrames = hs.Select(r => FrameOf(r.Sprite)).Distinct().ToList();
        pt.Check("attack2.hitstop_holds_contact_frame", heldFrames.Count == 1 && heldFrames[0] >= 2 && heldFrames[0] <= 3, $"held frames={string.Join(",", heldFrames)} sprite={string.Join(",", sprites)}");
        pt.Check("attack2.hitstop_at_least_2_ticks", hs.Count >= 2, $"hitstop ticks~{hs.Count}");
        int idx = r1.IndexOf(hs[hs.Count - 1]);
        bool resumed = idx + 1 < r1.Count && !r1[idx + 1].Held && r1.Skip(idx + 1).Any(r => r.Sprite != sprites[0]);
        pt.Check("attack2.continues_after_hitstop", resumed, $"after sprite changes");
        pt.Check("attack2.total_ticks_unchanged", t0 >= 0 && t1 >= 0 && System.Math.Abs(t1 - t0) <= 1, $"no-hit T0={t0} hit T1={t1} (state-timer extension, ticks)");
        pt.Note($"attack ticks: T0={t0} T1={t1}; hitstop ticks={hs.Count}; frozen sprite={string.Join(",", sprites)}");
        spawner.DespawnEnemies();
    }

    static async Task<List<Row>> Attack(Playtest pt, PlayerNetworkEntityComponent p, CombatAnimationClockComponent clock, CombatHitFeedbackComponent fb, SpriteRenderer visual, EnemyNetworkEntityComponent target)
    {
        var rows = new List<Row>();
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        LastEntryTick = -1; LastExitTick = -1;
        bool entered = await pt.Until(() => p.CurrentState == PlayerEntityState.Attack, 3f);
        if (entered) LastEntryTick = pt.Tick;
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        float t0 = Time();
        while (entered && p.CurrentState == PlayerEntityState.Attack && Time() - t0 < 4f)
        {
            rows.Add(new Row { Tick = pt.Tick, Held = clock.IsHeldByHitstop, Hitstop = fb.IsHitstopActive, Sprite = visual.sprite?.name ?? "", State = p.CurrentState, Target = TargetOf(p) });
            await Playtest.NextFrame();
        }
        // The loop ends on the first sample where the state is no longer Attack (exit tick); a timeout leaves it -1.
        if (entered && p.CurrentState != PlayerEntityState.Attack) LastExitTick = pt.Tick;
        if (rows.Count > 0) rows.Add(new Row { Tick = pt.Tick, Held = clock.IsHeldByHitstop, Hitstop = fb.IsHitstopActive, Sprite = visual.sprite?.name ?? "", State = p.CurrentState, Target = TargetOf(p) });
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f);
        pt.Check("attack_entered_" + (target == null ? "nohit" : "hit"), entered, $"state={p.CurrentState}");
        return rows;
    }

    static float Time() => UnityEngine.Time.realtimeSinceStartup;
}
