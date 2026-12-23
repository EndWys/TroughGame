// FEAT-011 CASE-031 (N4, hit ids and feedback once per event, both attackers). Host + Client (-Network, ideal). Level I1 (each peer's virtual
// gamepad: stick right + West), I3 for the AI-disabled enemy that the Host moves in front of the attacking player.
// Sequence: Host attack hits the enemy; the enemy is moved in front of the client player and the client attack hits it; the enemy is moved
// back in front of the Host player and a second Host attack hits it. Sword: 10 damage per hit.
// Expected on BOTH peers (deltas from before the sequence): enemy ReceivedHitId +3 and the enemy feedback component ReceivedFeedbackCount +3;
//  Host player ConfirmedHitId +2 and its HitstopFeedbackCount +2; client player ConfirmedHitId +1 and its HitstopFeedbackCount +1;
//  enemy HP 50 -> 20. IsHitstopActive / FlashAmount observations are recorded as notes (their windows are 0.08 / 0.12 s).
using System;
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
    const string Level = "I1";
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }

    static async Task<EnemyNetworkEntityComponent> Spawn(Playtest pt, bool dash)
    {
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        var known = Enemies().Select(x => x.EntityId.ToString()).ToList();
        bool ok = dash ? spawner.SpawnDashEnemy() : spawner.SpawnEnemy();
        EnemyNetworkEntityComponent fresh = null;
        bool seen = ok && await pt.Until(() => (fresh = Enemies().FirstOrDefault(x => !known.Contains(x.EntityId.ToString()))) != null, 6f);
        pt.Check("host.spawn_" + (dash ? "dash_enemy" : "enemy"), seen, $"spawned={ok} count={Enemies().Count}");
        return fresh;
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

    static bool IsActor(Transform t) => t.GetComponentInParent<PlayerNetworkEntityComponent>() != null || t.GetComponentInParent<EnemyNetworkEntityComponent>() != null;
    static bool FreeAt(Vector2 p, float r)
    {
        foreach (var c in Physics2D.OverlapCircleAll(p, r)) if (!c.isTrigger && !IsActor(c.transform)) return false;
        return true;
    }

    static async Task<bool> Normalize(Playtest pt)
    {
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        bool clean = await pt.Until(() => Enemies().Count == 0, 8f);
        foreach (var p in new[] { HostP, ClientP })
            if (!p.IsDead) { p.SetCombatHealth(new CombatHealthStateModel { Health = 100 }); p.ClearInvulnerability(); p.SetSelectedAttackIndex(0); }
        var runner = pt.Runner;
        bool calm = await pt.Until(() => new[] { HostP, ClientP }.All(p => !p.IsDead && !p.IsHitstunActive
            && (p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion)
            && p.CombatHitReaction.ProtectionTimer.ExpiredOrNotRunning(runner)), 8f);
        bool apart = await Separate(pt, 6f);
        pt.Check("host.normalized", clean && calm && apart, $"enemiesGone={clean} calm={calm} apart={apart} hp={HostP.Health}/{ClientP.Health} dist={Playtest.F(Vector2.Distance(HostP.transform.position, ClientP.transform.position))}");
        return clean && calm && apart;
    }

    static async Task<bool> Separate(Playtest pt, float minDistance)
    {
        if (Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= minDistance) return true;
        Vector2 c = ClientP.transform.position;
        foreach (float dist in new[] { 7f, 6.5f, 6f })
            for (int a = 0; a < 360; a += 20)
            {
                Vector2 d = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
                Vector2 spot = c + d * dist;
                if (!FreeAt(spot, 0.5f) || !FreeAt(spot + Vector2.right * 1.4f, 0.4f)) continue;
                HostP.transform.position = spot;
                Physics2D.SyncTransforms();
                await pt.Seconds(0.4f);
                return Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= minDistance;
            }
        return false;
    }

    static async Task<bool> ClientSync(Playtest pt)
    {
        bool s = await pt.WaitSignal("norm");
        bool v = s && await pt.Until(() => ClientP.SelectedAttackIndex == 0 && HostP.SelectedAttackIndex == 0 && !ClientP.IsHitstunActive
            && Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= 5.5f, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} sel={HostP.SelectedAttackIndex}/{ClientP.SelectedAttackIndex}");
        return v;
    }

    static async Task AttackOnce(Playtest pt, Action rec)
    {
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        await pt.Until(() => (pt.IsHost ? HostP : ClientP).CurrentState == PlayerEntityState.Attack, 3f, rec);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        await pt.Until(() => (pt.IsHost ? HostP : ClientP).CurrentState != PlayerEntityState.Attack, 3f, rec);
    }

    static void Cleanup(Playtest pt)
    {
        try { if (pt.IsHost && pt.Runner != null && pt.Runner.IsRunning) UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>().DespawnEnemies(); } catch { }
    }

    public static async Task Run(Playtest pt)
    {
        try { await RunBody(pt); } finally { Cleanup(pt); }
    }

    static async Task RunBody(Playtest pt)
    {
        pt.MarkInputLevel(Level);
        if (!await Setup(pt)) return;
        EnemyNetworkEntityComponent e = null;
        if (pt.IsHost)
        {
            if (!await Normalize(pt)) return;
            pt.Signal("norm");
            e = await Spawn(pt, false);
            if (e == null) return;
            e.ChangeState(EnemyBehaviourStateType.Disabled);
            Place(e.transform, HostP.transform.position + new Vector3(0.7f, 0f, 0f));
            pt.Publish("enemy", e.EntityId.ToString());
        }
        else
        {
            if (!await ClientSync(pt)) return;
            string id = await pt.WaitValue("enemy");
            pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
            if (e == null) return;
        }
        var efb = e.GetComponentInChildren<CombatHitFeedbackComponent>();
        var hfb = HostP.GetComponentInChildren<CombatHitFeedbackComponent>();
        var cfb = ClientP.GetComponentInChildren<CombatHitFeedbackComponent>();
        pt.Check($"{pt.Role}.feedback_components_found", efb != null && hfb != null && cfb != null);
        if (efb == null || hfb == null || cfb == null) return;
        await pt.Seconds(0.5f);
        uint r0 = e.CombatHitReaction.ReceivedHitId, hc0 = HostP.CombatHitReaction.ConfirmedHitId, cc0 = ClientP.CombatHitReaction.ConfirmedHitId;
        int ef0 = efb.ReceivedFeedbackCount, hf0 = hfb.HitstopFeedbackCount, cf0 = cfb.HitstopFeedbackCount, hp0 = e.Health;
        bool hitstopSeen = false, flashSeen = false;
        void Rec() { hitstopSeen |= hfb.IsHitstopActive || cfb.IsHitstopActive; flashSeen |= efb.FlashAmount > 0f; }
        pt.Signal("ready." + pt.Role);
        await pt.WaitSignal("ready." + (pt.IsHost ? "client" : "host"));

        // Step 1: Host attacks.
        if (pt.IsHost) await AttackOnce(pt, Rec); else await pt.Until(() => pt.Read("s1") != null, 10f, Rec);
        if (pt.IsHost) pt.Publish("s1", "1");
        await pt.Seconds(1.0f, _ => Rec());
        // Step 2: the enemy is moved in front of the client player; the client attacks.
        if (pt.IsHost) { Place(e.transform, ClientP.transform.position + new Vector3(0.7f, 0f, 0f)); pt.Publish("m2", "1"); }
        else await pt.WaitValue("m2", 10f);
        await pt.Seconds(1.0f, _ => Rec());
        if (pt.IsClient) await AttackOnce(pt, Rec); else await pt.Until(() => pt.Read("s2") != null, 10f, Rec);
        if (pt.IsClient) pt.Publish("s2", "1");
        await pt.Seconds(1.0f, _ => Rec());
        // Step 3: back in front of the Host player; the Host attacks again.
        if (pt.IsHost) { Place(e.transform, HostP.transform.position + new Vector3(0.7f, 0f, 0f)); pt.Publish("m3", "1"); }
        else await pt.WaitValue("m3", 10f);
        await pt.Seconds(1.0f, _ => Rec());
        if (pt.IsHost) await AttackOnce(pt, Rec); else await pt.Until(() => pt.Read("s3") != null, 10f, Rec);
        if (pt.IsHost) pt.Publish("s3", "1");
        await pt.Seconds(1.5f, _ => Rec());

        pt.Check($"{pt.Role}.enemy_hp_50_to_20", hp0 == 50 && e.Health == 20, $"hp {hp0}->{e.Health}");
        pt.Check($"{pt.Role}.enemy_received_hit_id_plus_3", e.CombatHitReaction.ReceivedHitId - r0 == 3, $"{r0}->{e.CombatHitReaction.ReceivedHitId}");
        pt.Check($"{pt.Role}.enemy_feedback_count_plus_3", efb.ReceivedFeedbackCount - ef0 == 3, $"{ef0}->{efb.ReceivedFeedbackCount}");
        pt.Check($"{pt.Role}.host_player_confirmed_plus_2", HostP.CombatHitReaction.ConfirmedHitId - hc0 == 2, $"{hc0}->{HostP.CombatHitReaction.ConfirmedHitId}");
        pt.Check($"{pt.Role}.host_player_hitstop_count_plus_2", hfb.HitstopFeedbackCount - hf0 == 2, $"{hf0}->{hfb.HitstopFeedbackCount}");
        pt.Check($"{pt.Role}.client_player_confirmed_plus_1", ClientP.CombatHitReaction.ConfirmedHitId - cc0 == 1, $"{cc0}->{ClientP.CombatHitReaction.ConfirmedHitId}");
        pt.Check($"{pt.Role}.client_player_hitstop_count_plus_1", cfb.HitstopFeedbackCount - cf0 == 1, $"{cf0}->{cfb.HitstopFeedbackCount}");
        pt.Note($"{pt.Role}: IsHitstopActive seen={hitstopSeen}, enemy FlashAmount>0 seen={flashSeen}");
        pt.Signal("end." + pt.Role);
        await pt.WaitSignal("end." + (pt.IsHost ? "client" : "host"), 10f);
    }
}
