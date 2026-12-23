// FEAT-008 CASE-023 (N5). Host + Client (-Network, ideal). Level I3 (Host places the enemy and kills it with the Host-side TryApplyDamage).
// Expected: an Enemy next to the client player starts its short attack; the Host kills it in Preparation. On both peers: enemy
//  Attack -> Dead, CombatAction.ActionId 0 after death, the client player's HP stays 100 for 2 s (the interrupted attack never hits),
//  the enemy probe never held a hitbox or a hit, and the dead enemy disappears from both registries.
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
    const string Level = "I3";
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Place(Transform t, Vector3 p) { t.position = p; Physics2D.SyncTransforms(); }
    static bool Alive(UnityEngine.Object o) { var b = o as NetworkBehaviour; return b != null && b.Object != null && b.Object.IsValid; }
    static ActionPhase EnemyPhase(EnemyNetworkEntityComponent e) => e.GetComponentInChildren<EnemyEntityStateMachine>().CurrentActionPhase;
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
        bool v = s && await pt.Until(() => ClientP.Health == 100 && HostP.Health == 100
            && ClientP.SelectedAttackIndex == 0 && HostP.SelectedAttackIndex == 0 && !ClientP.IsHitstunActive
            && Vector2.Distance(HostP.transform.position, ClientP.transform.position) >= 5.5f, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} enemies={Enemies().Count} hp={HostP.Health}/{ClientP.Health} sel={HostP.SelectedAttackIndex}/{ClientP.SelectedAttackIndex} dist={Playtest.F(Vector2.Distance(HostP.transform.position, ClientP.transform.position))}");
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

    static async Task Host(Playtest pt)
    {
        if (!await Normalize(pt)) return;
        pt.Signal("norm");
        var e = await Spawn(pt, false);
        if (e == null) return;
        string cid = ClientP.EntityId.ToString();
        pt.Publish("enemy", e.EntityId.ToString());
        if (!await pt.WaitSignal("watching")) { pt.Check("host.client_watching", false); return; }
        Vector3 away = ClientP.transform.position - HostP.transform.position;
        away = away.sqrMagnitude < 0.01f ? Vector3.right : away.normalized;
        Place(e.transform, ClientP.transform.position + away * 0.5f);
        var probe = e.GetComponentInChildren<CombatHitProbeComponent>();
        bool hitbox = false; int maxHit = 0;
        bool inPrep = await pt.Until(() => e.CurrentEntityState == EnemyEntityState.Attack && EnemyPhase(e) == ActionPhase.Preparation, 15f);
        pt.Check("host.enemy_in_attack_preparation", inPrep, $"state={e.CurrentEntityState} phase={EnemyPhase(e)} target={e.TargetEntityId} client={cid}");
        if (!inPrep) return;
        bool killed = e.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(255);
        pt.Check("host.kill_applied", killed);
        await pt.Seconds(2.0f, _ =>
        {
            if (Alive(e)) { hitbox |= probe.HasHitbox; maxHit = Math.Max(maxHit, probe.HitCount); }
        });
        pt.Check("host.client_hp_unchanged_100", ClientP.Health == 100, $"hp={ClientP.Health}");
        pt.Check("host.probe_never_had_hitbox_or_hit", !hitbox && maxHit == 0, $"hasHitbox={hitbox} maxHit={maxHit}");
        bool gone = await pt.Until(() => Enemies().Count == 0, 6f);
        pt.Check("host.dead_enemy_removed", gone, $"count={Enemies().Count}");
        pt.Publish("res", "1");
        pt.Check("host.client_done", await pt.WaitSignal("client.done"));
    }

    static async Task Client(Playtest pt)
    {
        if (!await ClientSync(pt)) return;
        string id = await pt.WaitValue("enemy");
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
        if (e == null) return;
        var states = new List<EnemyEntityState>();
        int minHp = ClientP.Health; ushort actionAfterDead = 999;
        void Rec()
        {
            minHp = Math.Min(minHp, ClientP.Health);
            if (!Alive(e)) return;
            if (states.Count == 0 || states[states.Count - 1] != e.CurrentEntityState) states.Add(e.CurrentEntityState);
            if (e.CurrentEntityState == EnemyEntityState.Dead) actionAfterDead = e.CombatAction.ActionId;
        }
        pt.Signal("watching");
        await pt.Until(() => { Rec(); return pt.Read("res") != null; }, 40f);
        await pt.Seconds(0.3f, _ => Rec());
        string s = Join(states);
        pt.Check("client.enemy_attack_then_dead", states.Contains(EnemyEntityState.Attack) && states.Contains(EnemyEntityState.Dead) && states.IndexOf(EnemyEntityState.Attack) < states.IndexOf(EnemyEntityState.Dead), s);
        pt.Check("client.dead_enemy_has_no_action", actionAfterDead == 0, $"actionId={actionAfterDead}");
        pt.Check("client.own_hp_never_dropped", minHp == 100, $"minHp={minHp}");
        pt.Check("client.enemy_removed", await pt.Until(() => Enemies().Count == 0, 5f));
        pt.Signal("client.done");
    }
}
