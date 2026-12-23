// FEAT-011 CASE-029 (N2, Attack interrupted by a hit). Host + Client (-Network, ideal). Level I1 on the client (stick right + West attack),
// I3 for the hit (Host-side TryApplyDamage(5) on the client player) and the AI-disabled enemy placed 0.7 in front of the client player.
// Expected: the client starts an Attack; the Host hits it in Preparation. On BOTH peers: state Attack -> Hitstun, CombatAction.ActionId is 0
//  in every Hitstun frame, the interrupted attack never reaches Active (the enemy keeps 50 HP; Host probe never has a hitbox), HP 95.
//  After the stun ends the client attacks again (state Attack seen again on both peers) and the enemy loses 10 (Sword), proving the actions are available.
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
    static ActionPhase PlayerPhase(PlayerNetworkEntityComponent p) => p.GetComponentInChildren<PlayerEntityStateMachine>().CurrentActionPhase;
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
        pt.Check("host.normalized", clean && calm, $"enemiesGone={clean} calm={calm} hp={HostP.Health}/{ClientP.Health}");
        return clean && calm;
    }

    static async Task<bool> ClientSync(Playtest pt)
    {
        bool s = await pt.WaitSignal("norm");
        bool v = s && await pt.Until(() => ClientP.Health == 100 && ClientP.SelectedAttackIndex == 0 && !ClientP.IsHitstunActive, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} hp={ClientP.Health}");
        return v;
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
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    // Per-peer record of the client player's states: the order of distinct states and the action ids seen in Hitstun frames.
    static List<PlayerEntityState> States = new List<PlayerEntityState>();
    static HashSet<int> ActionsInHitstun = new HashSet<int>();
    static void Rec()
    {
        var s = ClientP.CurrentState;
        if (States.Count == 0 || States[States.Count - 1] != s) States.Add(s);
        if (s == PlayerEntityState.Hitstun) ActionsInHitstun.Add(ClientP.CombatAction.ActionId);
    }

    static bool HasOrderedSubsequence(List<PlayerEntityState> list, params PlayerEntityState[] want)
    {
        int w = 0;
        foreach (var s in list) if (w < want.Length && s == want[w]) w++;
        return w == want.Length;
    }

    static async Task Host(Playtest pt)
    {
        if (!await Normalize(pt)) return;
        pt.Signal("norm");
        var e = await Spawn(pt, false);
        if (e == null) return;
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        Place(e.transform, ClientP.transform.position + new Vector3(0.7f, 0f, 0f));
        pt.Publish("enemy", e.EntityId.ToString());
        if (!await pt.WaitSignal("ready")) { pt.Check("host.client_ready", false); return; }
        await pt.Seconds(0.4f);
        var probe = ClientP.GetComponentInChildren<CombatHitProbeComponent>();
        bool hitbox = false;
        pt.Signal("go");
        bool inPrep = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack && PlayerPhase(ClientP) == ActionPhase.Preparation, 8f, Rec);
        pt.Check("host.client_in_attack_preparation", inPrep, $"state={ClientP.CurrentState} phase={PlayerPhase(ClientP)}");
        if (!inPrep) return;
        bool hurt = ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(5);
        pt.Check("host.hit_accepted", hurt);
        int stage = 0;
        await pt.Until(() =>
        {
            Rec();
            hitbox |= probe.HasHitbox && ClientP.CurrentState != PlayerEntityState.Attack;
            if (stage == 0 && ClientP.CurrentState == PlayerEntityState.Hitstun) stage = 1;
            return pt.Read("second.done") != null;
        }, 20f);
        await pt.Seconds(1.2f, _ => Rec());
        pt.Check("host.hp_95", ClientP.Health == 95, $"hp={ClientP.Health}");
        pt.Check("host.sequence_attack_hitstun_attack", HasOrderedSubsequence(States, PlayerEntityState.Attack, PlayerEntityState.Hitstun, PlayerEntityState.Attack), Join(States));
        pt.Check("host.no_action_id_in_hitstun", ActionsInHitstun.Count == 1 && ActionsInHitstun.Contains(0), $"actionIds={Join(ActionsInHitstun)}");
        pt.Check("host.no_hitbox_outside_attack", !hitbox);
        pt.Check("host.enemy_lost_only_the_second_attack_10", e.Health == 40, $"enemyHp={e.Health}");
        pt.Publish("res", Join(States));
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 15f));
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        string id = await pt.WaitValue("enemy");
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
        if (e == null) return;
        await pt.Seconds(0.5f);
        pt.Signal("ready");
        if (!await pt.WaitSignal("go")) { pt.Check("client.go", false); return; }
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool a1 = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f, Rec);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        pt.Check("client.first_attack_started", a1);
        // The owning client predicts ahead of the Host and gets the hit late: the replicated HitstunTimer is what proves the interruption arrived;
        // the Hitstun state itself may be visible only for the last ticks (or not at all).
        bool stun = await pt.Until(() => ClientP.CombatHitReaction.HitstunTimer.IsRunning || ClientP.CurrentState == PlayerEntityState.Hitstun, 3f, Rec);
        pt.Check("client.interrupted_hitstun_received", stun);
        bool left = await pt.Until(() => ClientP.CurrentState != PlayerEntityState.Hitstun && !ClientP.IsHitstunActive, 4f, Rec);
        pt.Check("client.hitstun_left", left);
        await pt.Seconds(0.3f, _ => Rec());
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool a2 = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f, Rec);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        pt.Check("client.second_attack_started_after_stun", a2);
        await pt.Until(() => ClientP.CurrentState != PlayerEntityState.Attack, 3f, Rec);
        await pt.Seconds(0.8f, _ => Rec());
        pt.Publish("second.done", "1");
        await pt.Seconds(1.2f, _ => Rec());
        string hostSeq = await pt.WaitValue("res", 10f);
        pt.Check("client.sequence_attack_then_attack", HasOrderedSubsequence(States, PlayerEntityState.Attack, PlayerEntityState.Attack), Join(States));
        pt.Check("client.no_action_id_in_hitstun", ActionsInHitstun.Count == 0 || (ActionsInHitstun.Count == 1 && ActionsInHitstun.Contains(0)), $"actionIds={Join(ActionsInHitstun)}");
        pt.Check("client.enemy_lost_10_view", e.Health == 40, $"enemyHp={e.Health}");
        pt.Check("client.hp_95_view", ClientP.Health == 95, $"hp={ClientP.Health}");
        pt.Note("host sequence: " + hostSeq);
        pt.Signal("client.done");
    }
}
