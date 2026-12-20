// FEAT-011 CASE-032 (weak enemy can be stunned continuously). Host + Client (-Network, ideal). Level I3: the Host applies 5 damage to an
// AI-disabled Enemy with TryApplyDamage every 0.1 s, 5 times (hit interval below the enemy's 0.20 s protection and the 0.40 s stun).
// Expected on BOTH peers: after the first hit the enemy's state is Hitstun in every sampled frame until the last hit + 0.25 s
//  (no gap, "continuous stun"); the enemy leaves Hitstun within 0.8 s after the last hit; enemy HP 50 -> 25; ReceivedHitId +5 on both peers.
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
        pt.Check("host.normalized", clean, $"enemiesGone={clean}");
        return clean;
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
            pt.Publish("enemy", e.EntityId.ToString());
        }
        else
        {
            if (!await pt.WaitSignal("norm")) { pt.Check("client.norm", false); return; }
            string id = await pt.WaitValue("enemy");
            pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 8f), id);
            if (e == null) return;
        }
        await pt.Seconds(0.6f);
        uint r0 = e.CombatHitReaction.ReceivedHitId; int hp0 = e.Health;
        pt.Check($"{pt.Role}.enemy_calm_before", e.CurrentEntityState != EnemyEntityState.Hitstun && hp0 == 50, $"state={e.CurrentEntityState} hp={hp0}");
        var frames = new List<(double t, bool stun)>();
        void Rec() => frames.Add((DateTime.UtcNow.Ticks / 1e7, e.CurrentEntityState == EnemyEntityState.Hitstun));
        pt.Signal("ready." + pt.Role);
        await pt.WaitSignal("ready." + (pt.IsHost ? "client" : "host"));
        if (pt.IsHost)
        {
            var hurtbox = e.GetComponentInChildren<CombatHurtboxComponent>();
            int accepted = 0;
            for (int i = 0; i < 5; i++)
            {
                if (hurtbox.TryApplyDamage(5)) accepted++;
                pt.Publish("lastHitUtc", (DateTime.UtcNow.Ticks / 1e7).ToString("R", CultureInfo.InvariantCulture));
                await pt.Seconds(0.1f, _ => Rec());
            }
            pt.Check("host.all_5_hits_accepted", accepted == 5, $"accepted={accepted}");
            await pt.Seconds(1.0f, _ => Rec());
            pt.Publish("done", "1");
        }
        else await pt.Until(() => { Rec(); return pt.Read("done") != null; }, 20f);
        await pt.Seconds(0.3f, _ => Rec());
        double lastHit = double.Parse(pt.Read("lastHitUtc") ?? "0", CultureInfo.InvariantCulture);
        int firstStun = frames.FindIndex(f => f.stun);
        pt.Check($"{pt.Role}.entered_hitstun", firstStun >= 0);
        if (firstStun >= 0)
        {
            double t0 = frames[firstStun].t;
            var window = frames.Where(f => f.t >= t0 && f.t <= lastHit + 0.25).ToList();
            int gaps = window.Count(f => !f.stun);
            var after = frames.FirstOrDefault(f => f.t > lastHit + 0.25 && !f.stun);
            double leftAfter = after.t > 0 ? after.t - lastHit : -1;
            pt.Check($"{pt.Role}.no_gap_in_hitstun_during_the_hits", window.Count >= 5 && gaps == 0, $"windowFrames={window.Count} gapFrames={gaps} windowSeconds={Playtest.F((float)(lastHit + 0.25 - t0))}");
            pt.Check($"{pt.Role}.left_hitstun_within_0.8s_after_last_hit", leftAfter > 0 && leftAfter <= 0.8, $"leftAfter={Playtest.F((float)leftAfter)}");
        }
        pt.Check($"{pt.Role}.enemy_hp_25", e.Health == 25, $"hp={e.Health}");
        pt.Check($"{pt.Role}.received_hit_id_plus_5", e.CombatHitReaction.ReceivedHitId - r0 == 5, $"{r0}->{e.CombatHitReaction.ReceivedHitId}");
        pt.Signal("end." + pt.Role);
        await pt.WaitSignal("end." + (pt.IsHost ? "client" : "host"), 10f);
    }
}
