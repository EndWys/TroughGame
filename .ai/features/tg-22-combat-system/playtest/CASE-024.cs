// FEAT-009 CASE-024 (N1, per-player selection visible on both peers). Host + Client (-Network, ideal). Level I1 (virtual gamepad on each
// peer: RightShoulder = CycleAttack). No enemies.
// Expected, SelectedAttackIndex of (Host player | client player) read on BOTH peers after each step (slots Sword 0, Spin 1, Thrust 2, cyclic):
//  start 0|0; client RB x2 -> 0|2 (Host unchanged); Host RB x1 -> 1|2 (client unchanged); client RB x1 -> 1|0 (wraps); Host RB x2 -> 0|0.
//  The same value is seen on both peers (the actor's own player and the other peer's proxy of it).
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
        bool v = s && await pt.Until(() => ClientP.SelectedAttackIndex == 0 && HostP.SelectedAttackIndex == 0, 10f);
        pt.Check("client.normalized_view", v, $"signal={s} sel={HostP.SelectedAttackIndex}/{ClientP.SelectedAttackIndex}");
        return v;
    }

    static string View() => HostP.SelectedAttackIndex + "|" + ClientP.SelectedAttackIndex;

    static async Task Step(Playtest pt, int k, string actor, int taps, string expected)
    {
        pt.Signal($"s{k}.ready.{pt.Role}");
        await pt.WaitSignal($"s{k}.ready.{(pt.IsHost ? "client" : "host")}");
        if (pt.Role == actor)
            for (int i = 0; i < taps; i++) { await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f); await pt.Seconds(0.3f); }
        bool ok = await pt.Until(() => View() == expected, 4f);
        await pt.Seconds(0.4f);
        pt.Check($"{pt.Role}.step{k}.{actor}_pressed_{taps}x_view_{expected}", ok && View() == expected, $"view={View()}");
        pt.Signal($"s{k}.done.{pt.Role}");
        await pt.WaitSignal($"s{k}.done.{(pt.IsHost ? "client" : "host")}");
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
        if (pt.IsHost) { if (!await Normalize(pt)) return; pt.Signal("norm"); }
        else if (!await ClientSync(pt)) return;
        pt.Pad.Neutral();
        await Step(pt, 0, "none", 0, "0|0");
        await Step(pt, 1, "client", 2, "0|2");
        await Step(pt, 2, "host", 1, "1|2");
        await Step(pt, 3, "client", 1, "1|0");
        await Step(pt, 4, "host", 2, "0|0");
    }
}
