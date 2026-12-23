// FEAT-009 CASE-027 (N2, two players with different attacks at the same time). Host + Client (-Network, ideal). Level I1 (virtual gamepad
// on each peer: RightShoulder = CycleAttack, West = Attack, stick right); I3 for the enemy setup (AI-disabled enemies placed in front).
// Expected: Host selects Spin (RB x1), client selects Thrust (RB x2) -> view 1|2 on both peers. Both attack at the same moment:
//  both peers see the Host player's ActionId 2 and the client player's ActionId 3 (and both players in Attack in the same frame at least once);
//  the Host player's enemy (0.7 in front) loses exactly 8 HP and the client player's enemy (1.3 in front) exactly 15 HP, each once,
//  the same values on both peers; each enemy's ReceivedHitId rose by exactly 1.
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
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => Convert.ToString(i, CultureInfo.InvariantCulture)));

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

    static string View() => HostP.SelectedAttackIndex + "|" + ClientP.SelectedAttackIndex;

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
        EnemyNetworkEntityComponent eh = null, ec = null;
        if (pt.IsHost)
        {
            if (!await Normalize(pt)) return;
            pt.Signal("norm");
        }
        else if (!await ClientSync(pt)) return;

        // Selection through the gamepad: Host RB x1 (Spin), client RB x2 (Thrust).
        pt.Pad.Neutral();
        int taps = pt.IsHost ? 1 : 2;
        pt.Signal("sel.ready." + pt.Role);
        await pt.WaitSignal("sel.ready." + (pt.IsHost ? "client" : "host"));
        for (int i = 0; i < taps; i++) { await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f); await pt.Seconds(0.3f); }
        pt.Check($"{pt.Role}.selection_view_1|2", await pt.Until(() => View() == "1|2", 4f), $"view={View()}");

        if (pt.IsHost)
        {
            eh = await Spawn(pt, false); ec = await Spawn(pt, false);
            if (eh == null || ec == null) return;
            eh.ChangeState(EnemyBehaviourStateType.Disabled); ec.ChangeState(EnemyBehaviourStateType.Disabled);
            Place(eh.transform, HostP.transform.position + new Vector3(0.7f, 0f, 0f));
            Place(ec.transform, ClientP.transform.position + new Vector3(1.3f, 0f, 0f));
            pt.Publish("enemies", eh.EntityId + "|" + ec.EntityId);
        }
        else
        {
            var ids = (await pt.WaitValue("enemies")).Split('|');
            pt.Check("client.sees_enemies", await pt.Until(() => (eh = Enemy(ids[0])) != null && (ec = Enemy(ids[1])) != null, 8f), string.Join(",", ids));
            if (eh == null || ec == null) return;
        }
        pt.Signal("ready." + pt.Role);
        await pt.WaitSignal("ready." + (pt.IsHost ? "client" : "host"));
        await pt.Seconds(0.6f);
        int hpH = eh.Health, hpC = ec.Health; uint evH = eh.CombatHitReaction.ReceivedHitId, evC = ec.CombatHitReaction.ReceivedHitId;

        var hostActs = new HashSet<int>(); var clientActs = new HashSet<int>(); bool together = false;
        void Rec()
        {
            bool h = HostP.CurrentState == PlayerEntityState.Attack, c = ClientP.CurrentState == PlayerEntityState.Attack;
            if (h) hostActs.Add(HostP.CombatAction.ActionId);
            if (c) clientActs.Add(ClientP.CombatAction.ActionId);
            together |= h && c;
        }
        var me = pt.IsHost ? HostP : ClientP;
        pt.Signal("go." + pt.Role);
        await pt.WaitSignal("go." + (pt.IsHost ? "client" : "host"));
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        await pt.Until(() => me.CurrentState == PlayerEntityState.Attack, 3f, Rec);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        pt.Publish("attacked." + pt.Role, "1");
        await pt.Until(() => pt.Read("attacked." + (pt.IsHost ? "client" : "host")) != null, 6f, Rec);
        await pt.Seconds(1.2f, _ => Rec());
        pt.Check($"{pt.Role}.host_player_action_id_2", hostActs.Count == 1 && hostActs.Contains(2), $"actionIds={Join(hostActs)}");
        pt.Check($"{pt.Role}.client_player_action_id_3", clientActs.Count == 1 && clientActs.Contains(3), $"actionIds={Join(clientActs)}");
        pt.Check($"{pt.Role}.both_in_attack_at_once", together);
        pt.Check($"{pt.Role}.host_enemy_lost_8", hpH - eh.Health == 8, $"hp {hpH}->{eh.Health}");
        pt.Check($"{pt.Role}.client_enemy_lost_15", hpC - ec.Health == 15, $"hp {hpC}->{ec.Health}");
        pt.Check($"{pt.Role}.each_enemy_got_one_received_hit", eh.CombatHitReaction.ReceivedHitId - evH == 1 && ec.CombatHitReaction.ReceivedHitId - evC == 1,
            $"{evH}->{eh.CombatHitReaction.ReceivedHitId} and {evC}->{ec.CombatHitReaction.ReceivedHitId}");
    }
}
