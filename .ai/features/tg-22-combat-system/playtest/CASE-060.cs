// tg-22 rework round 1, CASE-060 (DEC-009 1-2; AC-009, AC-010; RQ-006, RQ-014). Solo, Level I1 for the buttons (virtual gamepad:
// West = attack, RightShoulder = attack change), I3 only for the AI-disabled enemy placed 1.3 in front (fresh enemy per attack slot).
// Slots: 0 Sword, 1 Spin, 2 Thrust; each slot is selected by RightShoulder presses and checked against SelectedAttackIndex.
// Expected per slot (written before the first run):
//  - the hit lands once: enemy ReceivedHitId +1 and enemy Health below 50;
//  - enemy hitstun: CombatHitReaction.HitstunTicks = 24 / 18 / 30, and the measured ticks with enemy IsHitstunActive = the same;
//  - hitstop: enemy ReceivedHitstopTicks and attacker ConfirmedHitstopTicks = 5 / 3 / 8;
//  - during the attacker's hitstop (attacker CombatHitFeedback IsHitstopActive) the attacker's drawn sprite does not change and
//    IsHeldByHitstop is true; during the target's hitstop (enemy IsReceivedHitstopActive) the enemy's drawn sprite does not change
//    and IsHeldByReceivedHit is true;
//  - after the hitstop both drawn sprites change again (both continue);
//  - the attack length with a hit equals the attack length without a hit (forward ticks in the Attack state).
// Drawn sprites are sampled in Application.onBeforeRender (as CASE-041). Protection and hitstun end before the next attack.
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
    static readonly string[] Names = { "sword", "spin", "thrust" };
    static readonly int[] HitstunExpected = { 24, 18, 30 };
    static readonly int[] HitstopExpected = { 5, 3, 8 };

    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent _p;
    static EnemyNetworkEntityComponent _e;
    static CombatAnimationClockComponent _pClock, _eClock;
    static CombatHitFeedbackComponent _pFb, _eFb;
    static SpriteRenderer _pVisual, _eVisual;
    static TickCounter _attackCounter, _hitstunCounter;
    static bool _recording;
    static readonly List<Row> _rows = new List<Row>();

    struct Row
    {
        public string AtkSprite; public string TgtSprite;
        public bool AtkStop; public bool TgtStop;
        public bool AtkHeld; public bool TgtHeld;
    }

    public sealed class TickCounter : SimulationBehaviour, IAfterTick
    {
        public System.Func<bool> Condition;
        public bool Enabled;
        public int Count;
        public void AfterTick()
        {
            if (!Enabled || Condition == null || !Runner.IsForward) return;
            if (Condition()) Count++;
        }
    }

    static void OnBeforeRender()
    {
        if (!_recording || _p == null || _e == null || _pClock == null || _eClock == null || _pFb == null || _eFb == null
            || _pVisual == null || _eVisual == null) return;
        _rows.Add(new Row
        {
            AtkSprite = SpriteName(_pVisual), TgtSprite = SpriteName(_eVisual),
            AtkStop = _pFb.IsHitstopActive, TgtStop = _eFb.IsReceivedHitstopActive,
            AtkHeld = _pClock.IsHeldByHitstop, TgtHeld = _eClock.IsHeldByReceivedHit,
        });
    }

    static string SpriteName(SpriteRenderer r) => r != null && r.sprite != null ? r.sprite.name : "";
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }
    static float Now() => UnityEngine.Time.realtimeSinceStartup;
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => i.ToString()));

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
        _p = pobj.GetComponent<PlayerNetworkEntityComponent>();
        _pClock = pobj.GetComponentInChildren<CombatAnimationClockComponent>();
        _pFb = pobj.GetComponentInChildren<CombatHitFeedbackComponent>();
        var pAnim = pobj.GetComponentInChildren<Animator>();
        _pVisual = pAnim != null ? pAnim.transform.GetComponent<SpriteRenderer>() : null;
        pt.Check("player_rig_found", _pClock != null && _pFb != null && _pVisual != null);
        if (_pClock == null || _pFb == null || _pVisual == null) return;

        var go = new GameObject("CASE-060 tick counters");
        _attackCounter = go.AddComponent<TickCounter>();
        _attackCounter.Condition = () => _p != null && _p.CurrentState == PlayerEntityState.Attack;
        _hitstunCounter = go.AddComponent<TickCounter>();
        _hitstunCounter.Condition = () => _e != null && _e.IsHitstunActive;
        pt.Runner.AddGlobal(_attackCounter);
        pt.Runner.AddGlobal(_hitstunCounter);
        Application.onBeforeRender += OnBeforeRender;
        try
        {
            await Scenario(pt, pobj);
        }
        finally
        {
            Application.onBeforeRender -= OnBeforeRender;
            _recording = false;
            _attackCounter.Enabled = false;
            _hitstunCounter.Enabled = false;
            _e = null;
            try { Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies(); } catch { }
        }
    }

    static async Task Scenario(Playtest pt, Fusion.NetworkObject pobj)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        await pt.Until(() => _p.CurrentState == PlayerEntityState.Idle, 5f);
        await pt.Seconds(0.5f);

        for (int slot = 0; slot < 3; slot++)
        {
            string n = Names[slot];
            // Select the slot through the pad (RightShoulder presses while Idle).
            for (int tap = 0; _p.SelectedAttackIndex != slot && tap < 3; tap++)
            {
                int before = _p.SelectedAttackIndex;
                await pt.Pad.Tap(GamepadButton.RightShoulder);
                await pt.Until(() => _p.SelectedAttackIndex != before, 1f);
            }
            pt.Check($"{n}.selected", _p.SelectedAttackIndex == slot, $"selected={_p.SelectedAttackIndex}");
            if (_p.SelectedAttackIndex != slot) return;

            // 1) Attack without an enemy: the reference length.
            var noHit = await Attack(pt, null);
            pt.Check($"{n}.nohit_attack_entered", noHit.entered, $"state={_p.CurrentState}");
            await pt.Seconds(0.6f);

            // 2) Fresh AI-disabled enemy 1.3 in front of the player.
            spawner.SpawnEnemy();
            EnemyNetworkEntityComponent fresh = null;
            bool seen = await pt.Until(() => (fresh = Enemies().FirstOrDefault()) != null, 6f);
            pt.Check($"{n}.enemy_spawned", seen);
            if (!seen) return;
            fresh.ChangeState(EnemyBehaviourStateType.Disabled);
            // Setup (fixed after the first run): Spin is a circle of radius 0.9 around the player (Config_TechnicalPrototype_Player_SpinAttack),
            // so the enemy stands 0.6 away for it; Sword and Thrust keep 1.3 in front.
            float dist = slot == 1 ? 0.6f : 1.3f;
            Place(fresh.transform, pobj.transform.position + new Vector3(dist, 0f, 0f));
            await pt.Seconds(0.6f);
            _e = fresh;
            _eClock = fresh.GetComponentInChildren<CombatAnimationClockComponent>();
            _eFb = fresh.GetComponentInChildren<CombatHitFeedbackComponent>();
            var eAnim = fresh.GetComponentInChildren<Animator>();
            _eVisual = eAnim != null ? eAnim.transform.GetComponent<SpriteRenderer>() : null;
            pt.Check($"{n}.enemy_rig_found", _eClock != null && _eFb != null && _eVisual != null);
            if (_eClock == null || _eFb == null || _eVisual == null) return;

            uint r0 = _e.CombatHitReaction.ReceivedHitId;
            int hp0 = _e.Health;
            var hit = await Attack(pt, _e);
            var hitstopAtk = _rows.Where(r => r.AtkStop).ToList();
            var hitstopTgt = _rows.Where(r => r.TgtStop).ToList();
            uint hitDelta = _e.CombatHitReaction.ReceivedHitId - r0;

            pt.Check($"{n}.hit_landed_once", hitDelta == 1 && _e.Health < hp0, $"ReceivedHitId +{hitDelta} hp {hp0}->{_e.Health}");
            pt.Check($"{n}.hitstun_profile_ticks", _e.CombatHitReaction.HitstunTicks == HitstunExpected[slot], $"HitstunTicks={_e.CombatHitReaction.HitstunTicks} want {HitstunExpected[slot]}");
            pt.Check($"{n}.hitstun_measured_ticks", hit.hitstun == HitstunExpected[slot], $"measured enemy IsHitstunActive ticks={hit.hitstun} want {HitstunExpected[slot]}");
            pt.Check($"{n}.hitstop_received_ticks", _e.CombatHitReaction.ReceivedHitstopTicks == HitstopExpected[slot], $"ReceivedHitstopTicks={_e.CombatHitReaction.ReceivedHitstopTicks} want {HitstopExpected[slot]}");
            pt.Check($"{n}.hitstop_confirmed_ticks", _p.CombatHitReaction.ConfirmedHitstopTicks == HitstopExpected[slot], $"ConfirmedHitstopTicks={_p.CombatHitReaction.ConfirmedHitstopTicks} want {HitstopExpected[slot]}");
            pt.Check($"{n}.attacker_hitstop_seen", hitstopAtk.Count > 0, $"attacker hitstop samples={hitstopAtk.Count}");
            pt.Check($"{n}.target_hitstop_seen", hitstopTgt.Count > 0, $"target hitstop samples={hitstopTgt.Count}");

            string atkFrozen = hitstopAtk.Count > 0 ? hitstopAtk[0].AtkSprite : "";
            string tgtFrozen = hitstopTgt.Count > 0 ? hitstopTgt[0].TgtSprite : "";
            pt.Check($"{n}.attacker_sprite_frozen_in_hitstop", hitstopAtk.Count > 0 && hitstopAtk.All(r => r.AtkSprite == atkFrozen), Join(hitstopAtk.Select(r => r.AtkSprite).Distinct()));
            pt.Check($"{n}.target_sprite_frozen_in_hitstop", hitstopTgt.Count > 0 && hitstopTgt.All(r => r.TgtSprite == tgtFrozen), Join(hitstopTgt.Select(r => r.TgtSprite).Distinct()));
            pt.Check($"{n}.held_flags_in_hitstop", hitstopAtk.All(r => r.AtkHeld) && hitstopTgt.All(r => r.TgtHeld),
                $"attacker held={Join(hitstopAtk.Select(r => r.AtkHeld ? 1 : 0))} target held={Join(hitstopTgt.Select(r => r.TgtHeld ? 1 : 0))}");

            int lastAtk = _rows.FindLastIndex(r => r.AtkStop);
            bool atkResumes = lastAtk >= 0 && _rows.Skip(lastAtk + 1).Any(r => r.AtkSprite != atkFrozen);
            int lastTgt = _rows.FindLastIndex(r => r.TgtStop);
            bool tgtResumes = lastTgt >= 0 && _rows.Skip(lastTgt + 1).Any(r => r.TgtSprite != tgtFrozen);
            pt.Check($"{n}.attacker_continues_after_hitstop", atkResumes, $"frozen={atkFrozen}");
            pt.Check($"{n}.target_continues_after_hitstop", tgtResumes, $"frozen={tgtFrozen}");
            pt.Check($"{n}.attack_length_unchanged_by_hit", hit.ticks == noHit.ticks, $"no-hit={noHit.ticks} hit={hit.ticks} (ticks in Attack)");
            pt.Note($"{n}: no-hit ticks={noHit.ticks} hit ticks={hit.ticks} hitstun={hit.hitstun}; attacker samples={_rows.Count} hitstop atk={hitstopAtk.Count} tgt={hitstopTgt.Count}");
            // Diagnostic only (no check depends on it): target drawn sprite around its hitstop, S = hitstop sample.
            int firstTgt = _rows.FindIndex(r => r.TgtStop), lastTgtIdx = _rows.FindLastIndex(r => r.TgtStop);
            if (firstTgt >= 0)
            {
                var window = _rows.Skip(System.Math.Max(0, firstTgt - 3)).Take(lastTgtIdx - System.Math.Max(0, firstTgt - 3) + 4);
                pt.Note($"{n} target sprite sequence: " + string.Join(" ", window.Select(r => (r.TgtStop ? "S:" : "") + r.TgtSprite.Replace("Sprite_Enemy_", ""))));
            }

            // Let hitstun and the next protection end, then remove the enemy before the next slot.
            await pt.Until(() => !_e.IsHitstunActive, 3f);
            _e = null;
            spawner.DespawnEnemies();
            await pt.Until(() => Enemies().Count == 0, 6f);
            await pt.Until(() => _p.CurrentState == PlayerEntityState.Idle, 5f);
            await pt.Seconds(0.6f);
        }
    }

    static async Task<(bool entered, int ticks, int hitstun)> Attack(Playtest pt, EnemyNetworkEntityComponent target)
    {
        _rows.Clear();
        _attackCounter.Count = 0; _attackCounter.Enabled = true;
        _hitstunCounter.Count = 0; _hitstunCounter.Enabled = target != null;
        _recording = true;
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool entered = await pt.Until(() => _p.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        float t0 = Now();
        while (entered && _p.CurrentState == PlayerEntityState.Attack && Now() - t0 < 4f)
            await Playtest.NextFrame();
        await pt.Until(() => _p.CurrentState == PlayerEntityState.Idle, 3f);
        if (target != null) await pt.Until(() => !target.IsHitstunActive, 3f);
        _recording = false;
        _attackCounter.Enabled = false;
        _hitstunCounter.Enabled = false;
        return (entered, _attackCounter.Count, _hitstunCounter.Count);
    }
}
