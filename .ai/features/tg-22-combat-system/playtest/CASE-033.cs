// FEAT-009 N5 + FEAT-011 N5 (late join). Host + Client (-Network, ideal). Own command (fresh session): the Host raises
// FusionBootstrap.VirtualInstanceConnectDelay (Play Mode field of the scene object) so the MPPM client joins late; the session is not restarted.
// Level I1 on the Host (virtual gamepad: RightShoulder x2 selects Thrust, West attacks), I3 for the enemy setup and two scripted hits.
// Before the join (Host alone): Host player selects Thrust (index 2) and attacks an AI-disabled enemy standing 1.3 in front (Thrust, 15 damage),
//  then two Host-side TryApplyDamage(5) hits: enemy ReceivedHitId 3, Host player ConfirmedHitId 1, enemy HP 25.
// Expected for the joining client:
//  - FEAT-009 N5: it sees the Host player's SelectedAttackIndex 2.
//  - FEAT-011 N5: it sees enemy ReceivedHitId 3 and the Host player ConfirmedHitId 1, but the old events are NOT replayed: the enemy's
//    ReceivedFeedbackCount is 0 and the Host player's HitstopFeedbackCount is 0 after 1.5 s.
//  - The next Host attack (Thrust again) gives exactly +1: enemy ReceivedHitId 4 and ReceivedFeedbackCount 1, Host player ConfirmedHitId 2 and
//    HitstopFeedbackCount 1, enemy HP 10. Consoles clean.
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
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }

    static async Task<bool> Bind(Playtest pt)
    {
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
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var bootstrap = UnityEngine.Object.FindFirstObjectByType<FusionBootstrap>();
        pt.Check("host.bootstrap", bootstrap != null);
        if (bootstrap == null) return;
        bootstrap.VirtualInstanceConnectDelay = 40f;
        var net = pt.StartNetwork();
        bool up = await pt.Until(() => net.IsCompleted || (bootstrap.CurrentStage == FusionBootstrap.Stage.AllConnected && pt.Runner != null && pt.Runner.IsRunning), 360f);
        if (net.IsCompleted || !up) { pt.Check("host.up_before_client", false, $"completed={net.IsCompleted} stage={bootstrap.CurrentStage}"); await net; return; }
        await pt.Seconds(2f);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        int players = pt.Runner.ActivePlayers.Count();
        pt.Check("host.alone_before_client", players == 1, $"players={players}");
        var hostObj = pt.PlayerObject(pt.Runner.LocalPlayer.PlayerId);
        HostP = hostObj != null ? hostObj.GetComponent<PlayerNetworkEntityComponent>() : null;
        pt.Check("host.own_player_found", HostP != null);
        if (HostP == null) return;
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        HostP.SetSelectedAttackIndex(0);

        // Select Thrust with the gamepad, spawn the enemy and attack.
        pt.Pad.Neutral();
        await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f); await pt.Seconds(0.3f);
        await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f); await pt.Seconds(0.3f);
        pt.Check("host.selected_thrust", HostP.SelectedAttackIndex == 2, $"index={HostP.SelectedAttackIndex}");
        spawner.SpawnEnemy();
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("host.enemy", false); return; }
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        Place(e.transform, HostP.transform.position + new Vector3(1.3f, 0f, 0f));
        await pt.Seconds(0.6f);
        uint r0 = e.CombatHitReaction.ReceivedHitId, c0 = HostP.CombatHitReaction.ConfirmedHitId;
        await Attack(pt);
        await pt.Seconds(0.8f);
        var hurtbox = e.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("host.scripted_hit_1", hurtbox.TryApplyDamage(5));
        await pt.Seconds(0.6f);
        pt.Check("host.scripted_hit_2", hurtbox.TryApplyDamage(5));
        await pt.Seconds(0.6f);
        pt.Check("host.pre_join_enemy_received_3", e.CombatHitReaction.ReceivedHitId - r0 == 3 && e.Health == 25, $"received {r0}->{e.CombatHitReaction.ReceivedHitId} hp={e.Health}");
        pt.Check("host.pre_join_confirmed_1", HostP.CombatHitReaction.ConfirmedHitId - c0 == 1, $"confirmed {c0}->{HostP.CombatHitReaction.ConfirmedHitId}");
        pt.Publish("pre", $"{e.EntityId}|{e.CombatHitReaction.ReceivedHitId}|{HostP.CombatHitReaction.ConfirmedHitId}|{HostP.SelectedAttackIndex}");

        if (!await net) return;
        if (!await Bind(pt)) return;
        if (!await pt.WaitSignal("client.baseline", 60f)) { pt.Check("host.client_baseline", false); return; }
        uint rBefore = e.CombatHitReaction.ReceivedHitId, cBefore = HostP.CombatHitReaction.ConfirmedHitId;
        await Attack(pt);
        await pt.Seconds(1.2f);
        pt.Check("host.post_join_enemy_received_plus_1", e.CombatHitReaction.ReceivedHitId - rBefore == 1 && e.Health == 10, $"received {rBefore}->{e.CombatHitReaction.ReceivedHitId} hp={e.Health}");
        pt.Check("host.post_join_confirmed_plus_1", HostP.CombatHitReaction.ConfirmedHitId - cBefore == 1, $"confirmed {cBefore}->{HostP.CombatHitReaction.ConfirmedHitId}");
        pt.Publish("post", "1");
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 30f));
        spawner.DespawnEnemies();
    }

    static async Task Attack(Playtest pt)
    {
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool entered = await pt.Until(() => HostP.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        pt.Check("host.attack_started", entered);
        await pt.Until(() => HostP.CurrentState != PlayerEntityState.Attack, 3f);
    }

    static async Task Client(Playtest pt)
    {
        if (!await pt.StartNetwork()) return;
        if (!await Bind(pt)) return;
        string pre = await pt.WaitValue("pre", 90f);
        if (pre == null) { pt.Check("client.pre_received", false); return; }
        var p = pre.Split('|');
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy_after_join", await pt.Until(() => (e = Enemy(p[0])) != null, 10f), p[0]);
        if (e == null) return;
        var efb = e.GetComponentInChildren<CombatHitFeedbackComponent>();
        var hfb = HostP.GetComponentInChildren<CombatHitFeedbackComponent>();
        pt.Check("client.feedback_components_found", efb != null && hfb != null);
        if (efb == null || hfb == null) return;
        bool converged = await pt.Until(() => e.CombatHitReaction.ReceivedHitId.ToString() == p[1] && HostP.CombatHitReaction.ConfirmedHitId.ToString() == p[2] && HostP.SelectedAttackIndex.ToString() == p[3], 8f);
        pt.Check("client.late_join_sees_selection_thrust", HostP.SelectedAttackIndex == 2, $"index={HostP.SelectedAttackIndex}");
        pt.Check("client.late_join_sees_hit_ids", converged, $"received={e.CombatHitReaction.ReceivedHitId} want {p[1]}, confirmed={HostP.CombatHitReaction.ConfirmedHitId} want {p[2]}");
        await pt.Seconds(1.5f);
        pt.Check("client.old_received_effects_not_replayed", efb.ReceivedFeedbackCount == 0, $"receivedFeedback={efb.ReceivedFeedbackCount}");
        pt.Check("client.old_hitstop_not_replayed", hfb.HitstopFeedbackCount == 0, $"hitstopFeedback={hfb.HitstopFeedbackCount}");
        pt.Signal("client.baseline");
        if (await pt.WaitValue("post", 60f) == null) { pt.Check("client.post_received", false); return; }
        await pt.Seconds(1.0f);
        pt.Check("client.next_hit_exactly_plus_1_received", e.CombatHitReaction.ReceivedHitId.ToString() == (uint.Parse(p[1]) + 1).ToString() && efb.ReceivedFeedbackCount == 1,
            $"received={e.CombatHitReaction.ReceivedHitId} feedback={efb.ReceivedFeedbackCount}");
        pt.Check("client.next_hit_exactly_plus_1_hitstop", HostP.CombatHitReaction.ConfirmedHitId.ToString() == (uint.Parse(p[2]) + 1).ToString() && hfb.HitstopFeedbackCount == 1,
            $"confirmed={HostP.CombatHitReaction.ConfirmedHitId} hitstopFeedback={hfb.HitstopFeedbackCount}");
        pt.Check("client.enemy_hp_10", e.Health == 10, $"hp={e.Health}");
        pt.Signal("client.done");
    }
}
