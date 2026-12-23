// tg-22 rework round 1, CASE-062 (DEC-009 1-3; AC-009, AC-010, AC-015; RQ-006, RQ-014). Host + Client (-Network, standard).
// Level I1 for the buttons (each peer's virtual gamepad: West = attack, RightShoulder = attack change); the AI-disabled enemy is placed
// by the Host (I3) 0.7 in front of the client player. The client selects Thrust (slot 2) with RightShoulder presses while Idle.
// Expected:
//  - Host and client agree: enemy HitstunTicks 30, enemy ReceivedHitstopTicks 8, client player ConfirmedHitstopTicks 8;
//  - the enemy is hit once on both peers: ReceivedHitId +1 (enemy) and the client's ConfirmedHitId +1, read on each peer;
//  - on both peers the target's drawn sprite does not change while its hitstop is active (IsReceivedHitstopActive) and IsHeldByReceivedHit
//    is true there; the sprite changes again after the hitstop. The owning client's own drawn sprite is frozen during its own hitstop
//    (DEC-007: the frame itself is not checked);
//  - the client's RightShoulder press during its thrust is rejected: the owning client shows IsAttackChangeRejected (world label is
//    not captured on the client, see the report), and SelectedAttackIndex stays 2 on both peers (Host reads the replicated value);
//  - the attack's hit does not change the attack length on the client (forward ticks in Attack are not checked here; only CASE-060).
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    const int ThrustSlot = 2;
    const int HitstunExpected = 30;
    const int HitstopExpected = 8;

    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static EnemyNetworkEntityComponent _e;
    static CombatAnimationClockComponent _eClock, _aClock;
    static CombatHitFeedbackComponent _eFb, _aFb;
    static SpriteRenderer _eVisual, _aVisual;
    static PlayerNetworkEntityComponent _attacker;
    static bool _recording;
    static readonly List<Row> _rows = new List<Row>();

    struct Row { public string TgtSprite; public bool TgtStop; public bool TgtHeld; public bool TgtHitstun; public string AtkSprite; public bool AtkStop; public bool AtkHeld; public bool AtkAttacking; }

    // Per-frame trace for a failure note: target sprite, received hitstop, held flag and enemy hitstun.
    static string Trace() => string.Join(" ", _rows.Select(r => r.TgtSprite.Replace("Sprite_Enemy_", "") + "|" + (r.TgtStop ? 1 : 0) + (r.TgtHeld ? 1 : 0) + (r.TgtHitstun ? 1 : 0)));

    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }
    static string SpriteName(SpriteRenderer r) => r != null && r.sprite != null ? r.sprite.name : "";
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => System.Convert.ToString(i, CultureInfo.InvariantCulture)));
    static float Now() => UnityEngine.Time.realtimeSinceStartup;

    // Drawn sprites are sampled in Application.onBeforeRender (as CASE-031/044): the target and, on the client, the attacker.
    static void OnBeforeRender()
    {
        if (!_recording || _e == null || _eClock == null || _eFb == null || _eVisual == null) return;
        bool hasAttacker = _attacker != null && _aClock != null && _aFb != null && _aVisual != null;
        _rows.Add(new Row
        {
            TgtSprite = SpriteName(_eVisual), TgtStop = _eFb.IsReceivedHitstopActive, TgtHeld = _eClock.IsHeldByReceivedHit,
            TgtHitstun = _e.IsHitstunActive,
            AtkSprite = hasAttacker ? SpriteName(_aVisual) : "", AtkStop = hasAttacker && _aFb.IsHitstopActive,
            AtkHeld = hasAttacker && _aClock.IsHeldByHitstop,
            AtkAttacking = hasAttacker && _attacker.CurrentState == PlayerEntityState.Attack,
        });
    }

    static async Task<bool> Setup(Playtest pt)
    {
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return false;
        if (!await pt.StartNetwork()) return false;
        pt.Publish("pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        int hid = int.Parse(await pt.WaitValue("pid.host"), CultureInfo.InvariantCulture);
        int cid = int.Parse(await pt.WaitValue("pid.client"), CultureInfo.InvariantCulture);
        Fusion.NetworkObject ho = null, co = null;
        bool ok = await pt.Until(() => (ho = pt.PlayerObject(hid)) != null && (co = pt.PlayerObject(cid)) != null
            && ho.GetComponent<PlayerNetworkEntityComponent>() != null && co.GetComponent<PlayerNetworkEntityComponent>() != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok, $"host id {hid}, client id {cid}");
        if (!ok) return false;
        HostP = ho.GetComponent<PlayerNetworkEntityComponent>(); ClientP = co.GetComponent<PlayerNetworkEntityComponent>();
        Reg = pt.Resolve<NetworkEntityRegistry>();
        return true;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        try { await RunBody(pt); }
        finally
        {
            _recording = false;
            Application.onBeforeRender -= OnBeforeRender;
            try { if (pt.IsHost && pt.Runner != null && pt.Runner.IsRunning) Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies(); } catch { }
        }
    }

    static async Task RunBody(Playtest pt)
    {
        if (!await Setup(pt)) return;
        Application.onBeforeRender += OnBeforeRender;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        await pt.Until(() => HostP.CurrentState == PlayerEntityState.Idle || HostP.CurrentState == PlayerEntityState.Locomotion, 5f);
        await pt.Seconds(0.5f);
        pt.Signal("ready.host");
        pt.Check("client.ready", await pt.WaitSignal("ready.client", 60f));

        pt.Check("host.spawn_enemy", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("host.enemy", false); return; }
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        Place(e.transform, ClientP.transform.position + new Vector3(0.7f, 0f, 0f));
        _e = e;
        _eClock = e.GetComponentInChildren<CombatAnimationClockComponent>();
        _eFb = e.GetComponentInChildren<CombatHitFeedbackComponent>();
        var eAnim = e.GetComponentInChildren<Animator>();
        _eVisual = eAnim != null ? eAnim.transform.GetComponent<SpriteRenderer>() : null;
        pt.Check("host.enemy_rig_found", _eClock != null && _eFb != null && _eVisual != null);
        if (_eClock == null || _eFb == null || _eVisual == null) return;
        uint r0 = e.CombatHitReaction.ReceivedHitId;
        uint c0 = ClientP.CombatHitReaction.ConfirmedHitId;
        int hp0 = e.Health;
        _attacker = ClientP;
        _aClock = ClientP.GetComponentInChildren<CombatAnimationClockComponent>();
        _aFb = ClientP.GetComponentInChildren<CombatHitFeedbackComponent>();
        var cAnim = ClientP.GetComponentInChildren<Animator>();
        _aVisual = cAnim != null ? cAnim.transform.GetComponent<SpriteRenderer>() : null;
        pt.Publish("enemy", e.EntityId.ToString());
        _rows.Clear();
        _recording = true;

        string attacked = await pt.WaitValue("client.attacked", 90f);
        // Window fix (round 2): record until the hit shows on the Host, then 1 s more.
        bool hitShown = await pt.Until(() => e.CombatHitReaction.ReceivedHitId != r0, 8f);
        await pt.Seconds(1.0f);
        bool hitstunEnded = await pt.Until(() => !e.IsHitstunActive, 3f);
        _recording = false;
        pt.Note("host target trace (sprite|hitstop|held|hitstun): " + Trace());

        pt.Check("host.client_attacked", attacked == "1", $"attacked={attacked}");
        pt.Check("host.enemy_hit_once", e.CombatHitReaction.ReceivedHitId - r0 == 1 && e.Health < hp0, $"ReceivedHitId +{e.CombatHitReaction.ReceivedHitId - r0} hp {hp0}->{e.Health}");
        pt.Check("host.client_confirmed_hit_once", ClientP.CombatHitReaction.ConfirmedHitId - c0 == 1, $"ConfirmedHitId {c0}->{ClientP.CombatHitReaction.ConfirmedHitId}");
        pt.Check("host.hitstun_ticks_30", e.CombatHitReaction.HitstunTicks == HitstunExpected, $"enemy HitstunTicks={e.CombatHitReaction.HitstunTicks}");
        pt.Check("host.hitstop_received_8", e.CombatHitReaction.ReceivedHitstopTicks == HitstopExpected, $"enemy ReceivedHitstopTicks={e.CombatHitReaction.ReceivedHitstopTicks}");
        pt.Check("host.hitstop_confirmed_8", ClientP.CombatHitReaction.ConfirmedHitstopTicks == HitstopExpected, $"client ConfirmedHitstopTicks={ClientP.CombatHitReaction.ConfirmedHitstopTicks}");
        pt.Check("host.client_selection_thrust_unchanged", ClientP.SelectedAttackIndex == ThrustSlot && HostP.SelectedAttackIndex == 0,
            $"client selected={ClientP.SelectedAttackIndex} (want 2), host player selected={HostP.SelectedAttackIndex}");
        var tgt = _rows.Where(r => r.TgtStop).ToList();
        string tgtFrozen = tgt.Count > 0 ? tgt[0].TgtSprite : "";
        pt.Check("host.target_hitstop_seen", tgt.Count > 0, $"host target hitstop samples={tgt.Count}");
        pt.Check("host.target_sprite_frozen_in_hitstop", tgt.Count > 0 && tgt.All(r => r.TgtSprite == tgtFrozen) && tgt.All(r => r.TgtHeld),
            $"sprites={Join(tgt.Select(r => r.TgtSprite).Distinct())} held={Join(tgt.Select(r => r.TgtHeld ? 1 : 0))}");
        int lastTgt = _rows.FindLastIndex(r => r.TgtStop);
        pt.Check("host.target_continues_after_hitstop", lastTgt >= 0 && _rows.Skip(lastTgt + 1).Any(r => r.TgtSprite != tgtFrozen), $"frozen={tgtFrozen}");
        pt.Check("host.hitstun_ended", hitstunEnded);
        pt.Check("console_clean_host", Playtest.ConsoleErrors().Count == 0);
        pt.Signal("end.host");
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 60f));
    }

    static async Task Client(Playtest pt)
    {
        pt.Signal("ready.client");
        await pt.WaitSignal("ready.host", 60f);
        string id = await pt.WaitValue("enemy", 60f);
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 10f), id);
        if (e == null) { pt.Publish("client.attacked", "0"); return; }
        _e = e;
        _eClock = e.GetComponentInChildren<CombatAnimationClockComponent>();
        _eFb = e.GetComponentInChildren<CombatHitFeedbackComponent>();
        var eAnim = e.GetComponentInChildren<Animator>();
        _eVisual = eAnim != null ? eAnim.transform.GetComponent<SpriteRenderer>() : null;
        pt.Check("client.enemy_rig_found", _eClock != null && _eFb != null && _eVisual != null);
        if (_eClock == null || _eFb == null || _eVisual == null) { pt.Publish("client.attacked", "0"); return; }
        _attacker = ClientP;
        _aClock = ClientP.GetComponentInChildren<CombatAnimationClockComponent>();
        _aFb = ClientP.GetComponentInChildren<CombatHitFeedbackComponent>();
        var cAnim = ClientP.GetComponentInChildren<Animator>();
        _aVisual = cAnim != null ? cAnim.transform.GetComponent<SpriteRenderer>() : null;
        pt.Check("client.attacker_rig_found", _aClock != null && _aFb != null && _aVisual != null);

        uint r0 = e.CombatHitReaction.ReceivedHitId;
        uint c0 = ClientP.CombatHitReaction.ConfirmedHitId;
        int hp0 = e.Health;

        // Select Thrust (slot 2) with RightShoulder presses while Idle.
        // Each press is released for 0.25 s before the next one: buttons travel as held levels, so a release and a new
        // press inside one input poll are one long press. The trace shows what the client saw after each press.
        var selection = new List<string>();
        for (int tap = 0; ClientP.SelectedAttackIndex != ThrustSlot && tap < 3; tap++)
        {
            int before = ClientP.SelectedAttackIndex, last = before;
            float pressed = Now();
            selection.Add($"tap{tap}:{before}({ClientP.CurrentState})");
            pt.Pad.Down(GamepadButton.RightShoulder);
            bool released = false;
            while (Now() - pressed < 0.6f)
            {
                if (!released && Now() - pressed >= 0.1f) { pt.Pad.Up(GamepadButton.RightShoulder); released = true; }
                if (ClientP.SelectedAttackIndex != last) { last = ClientP.SelectedAttackIndex; selection.Add($"{last}@{(Now() - pressed) * 1000f:F0}ms"); }
                await Playtest.NextFrame();
            }
            if (!released) pt.Pad.Up(GamepadButton.RightShoulder);
            await pt.Seconds(0.25f);
        }
        pt.Note("client selection trace: " + string.Join(" ", selection));
        pt.Check("client.selected_thrust", ClientP.SelectedAttackIndex == ThrustSlot, $"selected={ClientP.SelectedAttackIndex}");
        await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Idle || ClientP.CurrentState == PlayerEntityState.Locomotion, 5f);
        await pt.Seconds(0.3f);

        // Thrust at the enemy; RightShoulder pressed during the attack must be rejected.
        _rows.Clear();
        _recording = true;
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        bool hintAtPress = false;
        bool inAttackAtPress = ClientP.CurrentState == PlayerEntityState.Attack;
        if (entered)
        {
            pt.Pad.Down(GamepadButton.RightShoulder);
            await pt.Seconds(0.1f);
            hintAtPress = ClientP.IsAttackChangeRejected;
            pt.Pad.Up(GamepadButton.RightShoulder);
        }
        float t0 = Now();
        while (entered && ClientP.CurrentState == PlayerEntityState.Attack && Now() - t0 < 4f)
            await Playtest.NextFrame();
        bool idle = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Idle, 3f);
        pt.Check("client.attack_entered", entered, $"state={ClientP.CurrentState}");
        pt.Check("client.change_rejected_during_attack", inAttackAtPress && hintAtPress, $"inAttack={inAttackAtPress} IsAttackChangeRejected={hintAtPress}");
        pt.Check("client.selection_unchanged_after_reject", ClientP.SelectedAttackIndex == ThrustSlot, $"selected={ClientP.SelectedAttackIndex}");
        pt.Publish("client.attacked", entered ? "1" : "0");

        // Window fix (round 2): record until the hit shows on this client (ReceivedHitId changed), then 1 s more, on both profiles.
        bool seenHit = await pt.Until(() => e.CombatHitReaction.ReceivedHitId != r0, 8f);
        await pt.Seconds(1.0f);
        bool hitstunEnded = await pt.Until(() => !e.IsHitstunActive, 3f);
        _recording = false;
        pt.Note("client target trace (sprite|hitstop|held|hitstun): " + Trace());

        // Replicated values on the client (agreement with the Host is checked there).
        pt.Check("client.enemy_hit_once", e.CombatHitReaction.ReceivedHitId - r0 == 1 && e.Health < hp0, $"ReceivedHitId +{e.CombatHitReaction.ReceivedHitId - r0} hp {hp0}->{e.Health}");
        pt.Check("client.confirmed_hit_once", ClientP.CombatHitReaction.ConfirmedHitId - c0 == 1, $"ConfirmedHitId {c0}->{ClientP.CombatHitReaction.ConfirmedHitId}");
        pt.Check("client.hitstun_ticks_30", e.CombatHitReaction.HitstunTicks == HitstunExpected, $"enemy HitstunTicks={e.CombatHitReaction.HitstunTicks}");
        pt.Check("client.hitstop_received_8", e.CombatHitReaction.ReceivedHitstopTicks == HitstopExpected, $"enemy ReceivedHitstopTicks={e.CombatHitReaction.ReceivedHitstopTicks}");
        pt.Check("client.hitstop_confirmed_8", ClientP.CombatHitReaction.ConfirmedHitstopTicks == HitstopExpected, $"client ConfirmedHitstopTicks={ClientP.CombatHitReaction.ConfirmedHitstopTicks}");

        var tgt = _rows.Where(r => r.TgtStop).ToList();
        string tgtFrozen = tgt.Count > 0 ? tgt[0].TgtSprite : "";
        pt.Check("client.target_hitstop_seen", tgt.Count > 0, $"client target hitstop samples={tgt.Count}");
        pt.Check("client.target_sprite_frozen_in_hitstop", tgt.Count > 0 && tgt.All(r => r.TgtSprite == tgtFrozen) && tgt.All(r => r.TgtHeld),
            $"sprites={Join(tgt.Select(r => r.TgtSprite).Distinct())} held={Join(tgt.Select(r => r.TgtHeld ? 1 : 0))}");
        int lastTgt = _rows.FindLastIndex(r => r.TgtStop);
        pt.Check("client.target_continues_after_hitstop", lastTgt >= 0 && _rows.Skip(lastTgt + 1).Any(r => r.TgtSprite != tgtFrozen), $"frozen={tgtFrozen}");
        // DEC-009 1: the hitstop never prolongs an action. On a delayed client the confirmation can arrive when its own attack is
        // already over; there is then no attack frame to hold, so only samples inside the attack are checked.
        var ownAll = _rows.Where(r => r.AtkStop).ToList();
        var own = ownAll.Where(r => r.AtkAttacking).ToList();
        string ownFrozen = own.Count > 0 ? own[0].AtkSprite : "";
        pt.Check("client.own_held_by_hitstop", ownAll.Count > 0 && own.All(r => r.AtkHeld) && own.All(r => r.AtkSprite == ownFrozen),
            $"own hitstop samples={ownAll.Count}, in attack={own.Count} sprites={Join(own.Select(r => r.AtkSprite).Distinct())} held={Join(own.Select(r => r.AtkHeld ? 1 : 0))}");
        pt.Check("client.hitstun_ended", hitstunEnded && seenHit);
        pt.Check("console_clean_client", Playtest.ConsoleErrors().Count == 0);
        pt.Signal("client.done");
        await pt.WaitSignal("end.host", 60f);
    }
}
