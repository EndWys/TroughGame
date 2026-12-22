// FEAT-013 CASE-041 (AC-009, RQ-006). Solo, Level I1 for the attack button (virtual gamepad), I3 for the AI-disabled enemy placed 1.3 in front.
// Expected:
//  - Attack 1 (no enemy, Sword): the attack lasts 36 simulation ticks (counted in AfterTick while the player's state is Attack and Runner.IsForward).
//  - Attack 2 (Sword into the enemy): the hit lands; during the attacker's hitstop IsHeldByHitstop is true and the drawn sprite does not
//    change for the whole hitstop (at least 2 ticks); every held sample, including the first, shows the contact frame (002/003) of the Active phase;
//    after the hitstop IsHeldByHitstop is false and the sprite changes again; the attack lasts 36 ticks too (with a hit, the same as without).
// Measurement (round 3): what is drawn is sampled in Application.onBeforeRender (not after await NextFrame, which runs before the Animator
// updates and read the previous frame's sprite). The tick count comes from a SimulationBehaviour (IAfterTick), not from frame sampling.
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
    static NetworkEntityRegistry Reg;
    static Playtest _pt;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    struct Row { public int Tick; public bool Held; public bool Hitstop; public string Sprite; public PlayerEntityState State; }

    // Drawn-frame sampling (Application.onBeforeRender, main thread, before the frame is rendered).
    static bool _recording;
    static readonly List<Row> _drawn = new List<Row>();
    static PlayerNetworkEntityComponent _p;
    static CombatAnimationClockComponent _clock;
    static CombatHitFeedbackComponent _fb;
    static SpriteRenderer _visual;
    static void OnBeforeRender()
    {
        if (!_recording || _p == null || _clock == null || _fb == null || _visual == null) return;
        _drawn.Add(new Row { Tick = _pt.Tick, Held = _clock.IsHeldByHitstop, Hitstop = _fb.IsHitstopActive, Sprite = _visual.sprite != null ? _visual.sprite.name : "", State = _p.CurrentState });
    }

    // Tick counter: counts the forward ticks in which the player's state is Attack.
    public sealed class AttackTickCounter : SimulationBehaviour, IAfterTick
    {
        public PlayerNetworkEntityComponent Player;
        public bool Enabled;
        public int Count;
        public void AfterTick()
        {
            if (!Enabled || Player == null || !Runner.IsForward) return;
            if (Player.CurrentState == PlayerEntityState.Attack) Count++;
        }
    }
    static AttackTickCounter _counter;

    static int FrameOf(string s) { if (string.IsNullOrEmpty(s) || s.Length < 3) return -1; int.TryParse(s.Substring(s.Length - 3), out int n); return n; }
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => i.ToString()));

    public static async Task Run(Playtest pt)
    {
        _pt = pt;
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
        _p = p; _clock = clock; _fb = feedback; _visual = visual;
        var go = new GameObject("CASE-041 attack tick counter");
        _counter = go.AddComponent<AttackTickCounter>();
        _counter.Player = p;
        pt.Runner.AddGlobal(_counter);
        Application.onBeforeRender += OnBeforeRender;
        try
        {
            await Scenario(pt, p, pobj);
        }
        finally
        {
            Application.onBeforeRender -= OnBeforeRender;
            _recording = false;
            if (_counter != null) _counter.Enabled = false;
        }
    }

    static async Task Scenario(Playtest pt, PlayerNetworkEntityComponent p, Fusion.NetworkObject pobj)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 5f);
        await pt.Seconds(0.5f);
        p.SetSelectedAttackIndex(0);

        // Attack 1: nothing in front.
        var a1 = await Attack(pt, p, null);
        pt.Check("attack1.completed", a1.entered && p.CurrentState == PlayerEntityState.Idle, $"entered={a1.entered} state={p.CurrentState}");
        pt.Check("attack1.ticks_36", a1.ticks == 36, $"ticks={a1.ticks} (Sword 12/6/18 = 36 forward ticks in Attack)");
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
        var a2 = await Attack(pt, p, e);
        var attackRows = a2.drawn;
        var hs = attackRows.Where(r => r.Hitstop).ToList();
        pt.Check("attack2.hit_landed_hitstop", hs.Count > 0, $"hitstop drawn samples={hs.Count} enemyHp={e.Health}");
        if (hs.Count == 0) { spawner.DespawnEnemies(); return; }
        pt.Check("attack2.held_by_hitstop_during_hitstop", hs.All(r => r.Held), Join(hs.Select(r => r.Held ? 1 : 0)));
        var sprites = hs.Select(r => r.Sprite).Distinct().ToList();
        pt.Check("attack2.visual_frozen_during_hitstop", sprites.Count == 1, Join(sprites));
        // Product expectation: the held frame during hitstop is the contact frame (Active, Sword frames 002-003), including the first held sample.
        var heldFrames = hs.Select(r => FrameOf(r.Sprite)).ToList();
        pt.Check("attack2.hitstop_holds_contact_frame", heldFrames.All(f => f == 2 || f == 3), $"held frames per sample={Join(heldFrames)} sprite={Join(sprites)}");
        pt.Check("attack2.hitstop_at_least_2_ticks", hs.Count >= 2, $"hitstop drawn samples={hs.Count}");
        int idx = attackRows.FindLastIndex(r => r.Held);
        bool resumed = idx + 1 < attackRows.Count && !attackRows[idx + 1].Held && attackRows.Skip(idx + 1).Any(r => r.Sprite != sprites[0]);
        pt.Check("attack2.continues_after_hitstop", resumed, "sprite changes after the hitstop, IsHeldByHitstop false");
        pt.Check("attack2.ticks_36", a2.ticks == 36, $"ticks={a2.ticks} (Sword 36 with a hit)");
        pt.Check("attack2.total_ticks_unchanged", a1.ticks == a2.ticks, $"no-hit={a1.ticks} hit={a2.ticks}");
        pt.Note($"attack ticks: no-hit={a1.ticks} hit={a2.ticks}; hitstop drawn samples={hs.Count}; frozen sprite={Join(sprites)}; drawn held sequence={Join(attackRows.Select(r => FrameOf(r.Sprite) + (r.Held ? "H" : "")))}");
        spawner.DespawnEnemies();
    }

    static async Task<(bool entered, int ticks, List<Row> drawn)> Attack(Playtest pt, PlayerNetworkEntityComponent p, EnemyNetworkEntityComponent target)
    {
        _drawn.Clear();
        _counter.Count = 0;
        _counter.Enabled = true;
        _recording = true;
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool entered = await pt.Until(() => p.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        float t0 = Time();
        while (entered && p.CurrentState == PlayerEntityState.Attack && Time() - t0 < 4f)
            await Playtest.NextFrame();
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f);
        _recording = false;
        _counter.Enabled = false;
        int ticks = _counter.Count;
        var rows = _drawn.Where(r => r.State == PlayerEntityState.Attack).ToList();
        pt.Check("attack_entered_" + (target == null ? "nohit" : "hit"), entered, $"state={p.CurrentState} drawn attack samples={rows.Count}");
        return (entered, ticks, rows);
    }

    static float Time() => UnityEngine.Time.realtimeSinceStartup;
}
