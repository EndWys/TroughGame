// FEAT-009 CASE-025 (N3, press during an attack is rejected). Host + Client (-Network, ideal). Level I1 (client virtual gamepad:
// RightShoulder = CycleAttack, West = Attack, stick right). No enemies.
// Expected: the client selects Spin (RB: 0|0 -> 0|1) and starts an Attack (ActionId 2). While the client player is in Attack
//  it presses RB repeatedly (while more than 6 ticks of the attack remain). During the whole Attack, on BOTH peers: SelectedAttackIndex stays 1,
//  CombatAction.ActionId stays 2 and CombatAction.ExecutionId does not change (one value each), and at least 3 presses were sent.
//  After the attack ended (Idle) a new RB press changes the slot to 2 on both peers (0|2).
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
        bool v = s && await pt.Until(() => ClientP.SelectedAttackIndex == 0 && HostP.SelectedAttackIndex == 0 && !ClientP.IsHitstunActive, 10f);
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
        if (pt.IsHost) { if (!await Normalize(pt)) return; pt.Signal("norm"); }
        else if (!await ClientSync(pt)) return;

        var idx = new HashSet<int>(); var act = new HashSet<int>(); var exec = new HashSet<uint>();
        bool sawAttack = false;
        void Rec()
        {
            if (ClientP.CurrentState != PlayerEntityState.Attack) return;
            sawAttack = true;
            idx.Add(ClientP.SelectedAttackIndex); act.Add(ClientP.CombatAction.ActionId); exec.Add(ClientP.CombatAction.ExecutionId);
        }

        if (pt.IsClient)
        {
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            pt.Check("client.selected_spin", await pt.Until(() => View() == "0|1", 4f), $"view={View()}");
            await pt.Seconds(0.3f);
            pt.Signal("selected");
            pt.Pad.Stick(Vector2.right);
            pt.Pad.Down(GamepadButton.West);
            bool entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f, Rec);
            pt.Pad.Up(GamepadButton.West);
            pt.Pad.Neutral();
            pt.Check("client.attack_started", entered, $"state={ClientP.CurrentState}");
            int presses = 0; float next = 0f, deadline = Time.realtimeSinceStartup + 4f;
            while (entered && ClientP.CurrentState == PlayerEntityState.Attack && Time.realtimeSinceStartup < deadline)
            {
                Rec();
                if (ClientP.StateTimerRemainingTicks > 6 && Time.realtimeSinceStartup >= next)
                {
                    await pt.Pad.Tap(GamepadButton.RightShoulder, 0.05f);
                    presses++;
                    next = Time.realtimeSinceStartup + 0.1f;
                }
                else await Playtest.NextFrame();
            }
            await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Idle || ClientP.CurrentState == PlayerEntityState.Locomotion, 3f, Rec);
            pt.Publish("presses", presses);
            await pt.Seconds(0.4f);
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            pt.Check("client.after_attack_press_changes_slot_0|2", await pt.Until(() => View() == "0|2", 4f), $"view={View()}");
            pt.Publish("final", "1");
        }
        else
        {
            if (!await pt.WaitSignal("selected")) { pt.Check("host.selected_signal", false); return; }
            pt.Check("host.sees_selected_spin", await pt.Until(() => View() == "0|1", 4f), $"view={View()}");
            await pt.Until(() => pt.Read("final") != null, 30f, Rec);
            pt.Check("host.after_attack_press_changes_slot_0|2", await pt.Until(() => View() == "0|2", 4f), $"view={View()}");
        }

        string presses2 = pt.Read("presses");
        pt.Check($"{pt.Role}.saw_the_attack", sawAttack);
        pt.Check($"{pt.Role}.selection_unchanged_during_attack", idx.Count == 1 && idx.Contains(1), $"indices={Join(idx)}");
        pt.Check($"{pt.Role}.action_id_constant_2", act.Count == 1 && act.Contains(2), $"actionIds={Join(act)}");
        pt.Check($"{pt.Role}.execution_id_constant", exec.Count == 1, $"executionIds={Join(exec)}");
        pt.Check($"{pt.Role}.presses_sent_at_least_3", int.TryParse(presses2, out int n) && n >= 3, $"presses={presses2}");
    }
}
