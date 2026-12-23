// FEAT-011 CASE-030 (N3, protection interval). Host + Client (-Network, ideal). Level I3: the Host applies 5 damage to the client player
// with TryApplyDamage at scripted times (the hit path the enemy probe uses). No enemies.
// Hits: H1 at t0 (stun starts, protection 1.0 s starts); H2 at t0+0.1 s (inside stun and protection); H3 at t0+0.6 s (stun over, protection runs);
//  H4 once the protection has expired.
// Expected on BOTH peers: client HP -20 in total (every hit damages); exactly 2 Hitstun entries (H1 and H4); ReceivedHitId +4;
//  the client player's feedback component counted 4 received-hit events; on the Host: H2 does not change HitstunTimer.TargetTick (no extension),
//  H3 leaves the state out of Hitstun, H4 starts a new stun.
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
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => Convert.ToString(i, CultureInfo.InvariantCulture)));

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
        bool v = s && await pt.Until(() => ClientP.Health == 100 && !ClientP.IsHitstunActive, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} hp={ClientP.Health}");
        return v;
    }

    // The client peer predicts ahead of the Host (Fusion lead), so it receives the hit late and may see only the tail of the stun (or none) as a
    // state. The replicated HitstunTimer target is the peer-independent proof: one new target per started stun.
    static int Entries, Targets; static bool InStun; static int LastTarget = -1;
    static void Rec()
    {
        var timer = ClientP.CombatHitReaction.HitstunTimer;
        if (timer.IsRunning && timer.TargetTick.HasValue && timer.TargetTick.Value != LastTarget) { LastTarget = timer.TargetTick.Value; Targets++; }
        bool s = ClientP.CurrentState == PlayerEntityState.Hitstun;
        if (s && !InStun) Entries++;
        InStun = s;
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
        if (!pt.IsHost) { if (!await ClientSync(pt)) return; }
        else { if (!await Normalize(pt)) return; pt.Signal("norm"); }
        var fb = ClientP.GetComponentInChildren<CombatHitFeedbackComponent>();
        pt.Check($"{pt.Role}.feedback_component_found", fb != null);
        if (fb == null) return;
        int fb0 = fb.ReceivedFeedbackCount; uint ev0 = ClientP.CombatHitReaction.ReceivedHitId; int hp0 = ClientP.Health;
        pt.Signal("ready." + pt.Role);
        await pt.WaitSignal("ready." + (pt.IsHost ? "client" : "host"));
        await pt.Seconds(0.3f, _ => Rec());

        if (pt.IsHost)
        {
            var runner = pt.Runner;
            bool Hit() => ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(5);
            pt.Check("host.h1_accepted", Hit());
            int? target1 = ClientP.CombatHitReaction.HitstunTimer.TargetTick;
            await pt.Seconds(0.1f, _ => Rec());
            pt.Check("host.h2_accepted", Hit());
            int? target2 = ClientP.CombatHitReaction.HitstunTimer.TargetTick;
            pt.Check("host.h2_did_not_extend_hitstun", target1.HasValue && target1 == target2, $"target {target1}->{target2}");
            await pt.Seconds(0.5f, _ => Rec());
            pt.Check("host.stun_over_before_h3", ClientP.CurrentState != PlayerEntityState.Hitstun, $"state={ClientP.CurrentState}");
            pt.Check("host.protection_still_running_at_h3", !ClientP.CombatHitReaction.ProtectionTimer.ExpiredOrNotRunning(runner));
            int entriesBefore = Entries;
            pt.Check("host.h3_accepted", Hit());
            await pt.Seconds(0.25f, _ => Rec());
            pt.Check("host.h3_no_new_stun", Entries == entriesBefore && ClientP.CurrentState != PlayerEntityState.Hitstun, $"entries={Entries} state={ClientP.CurrentState}");
            await pt.Until(() => ClientP.CombatHitReaction.ProtectionTimer.ExpiredOrNotRunning(runner), 3f, Rec);
            await pt.Seconds(0.1f, _ => Rec());
            pt.Check("host.h4_accepted", Hit());
            await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Hitstun, 2f, Rec);
            pt.Check("host.h4_new_stun", Entries == entriesBefore + 1, $"entries={Entries}");
            pt.Publish("done", "1");
        }
        else await pt.Until(() => pt.Read("done") != null, 20f, Rec);

        await pt.Seconds(1.0f, _ => Rec());
        pt.Check($"{pt.Role}.hp_minus_20", hp0 - ClientP.Health == 20, $"hp {hp0}->{ClientP.Health}");
        pt.Check($"{pt.Role}.two_hitstun_timers_started", Targets == 2, $"targets={Targets} stateEntries={Entries}");
        if (pt.IsHost) pt.Check("host.two_hitstun_entries", Entries == 2, $"entries={Entries}");
        else pt.Note($"client observed {Entries} Hitstun state entries (prediction lead hides part of the stun on the owning peer)");
        pt.Check($"{pt.Role}.received_hit_id_plus_4", ClientP.CombatHitReaction.ReceivedHitId - ev0 == 4, $"{ev0}->{ClientP.CombatHitReaction.ReceivedHitId}");
        pt.Check($"{pt.Role}.feedback_count_plus_4", fb.ReceivedFeedbackCount - fb0 == 4, $"{fb0}->{fb.ReceivedFeedbackCount}");
        pt.Signal("end." + pt.Role);
        await pt.WaitSignal("end." + (pt.IsHost ? "client" : "host"), 10f);
    }
}
