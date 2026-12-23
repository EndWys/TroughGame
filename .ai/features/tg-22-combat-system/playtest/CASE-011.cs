// FEAT-006 CASE-011 (N3). Host + Client (-Network, ideal). I1 on the client (stick right + South = Dodge), I3 on the host
// (CombatHurtboxComponent.TryApplyDamage(1) on the client player, Host direct API).
// Expected: while the client player is in Dodge, damage applied by the Host in the Active phase is rejected (TryApplyDamage false,
//  Health unchanged, IsInvulnerable true); in Preparation and Recovery it is accepted (true, Health -1, IsInvulnerable false).
//  Dodge is repeated (up to 8 times) until each phase was sampled once (frame sampling of a 2-tick Preparation can miss it).
//  Afterwards the client's replicated Health equals the Host's. Damage taken is relative (the session may be shared); consoles clean.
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
    static PlayerNetworkEntityComponent HostP, ClientP;
    static PlayerEntityStateMachine ClientM;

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
        ClientM = co.GetComponentInChildren<PlayerEntityStateMachine>();
        return true;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1 (client dodge) + I3 (host TryApplyDamage)");
        if (!await Setup(pt)) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    const int Attempts = 8;

    static async Task Host(Playtest pt)
    {
        var hurtbox = ClientP.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("host.client_player_alive", !ClientP.IsDead, $"hp={ClientP.Health}");
        int hp0 = ClientP.Health;
        var sampled = new HashSet<ActionPhase>();
        int accepted = 0;
        for (int i = 0; i < Attempts && sampled.Count < 3; i++)
        {
            string tag = "d" + i;
            pt.Publish(tag + ".go", "1");
            await pt.Until(() => pt.Read(tag + ".done") != null, 8f, () =>
            {
                if (ClientP.CurrentState != PlayerEntityState.Dodge || ClientP.IsDead) return;
                ActionPhase phase = ClientM.CurrentActionPhase;
                if (phase == ActionPhase.None || sampled.Contains(phase)) return;
                bool inv = ClientP.IsInvulnerable;
                int before = ClientP.Health;
                bool ok = hurtbox.TryApplyDamage(1);
                int after = ClientP.Health;
                sampled.Add(phase);
                if (ok) accepted++;
                bool expectRejected = phase == ActionPhase.Active;
                pt.Check($"host.{tag}.{phase}.damage_{(expectRejected ? "rejected" : "accepted")}",
                    ok == !expectRejected && after == (ok ? before - 1 : before) && inv == expectRejected,
                    $"phase={phase} tick={pt.Tick} IsInvulnerable={inv} TryApplyDamage={ok} hp {before}->{after}");
            });
            pt.Check(tag + ".host_saw_done", pt.Read(tag + ".done") != null);
            await pt.Seconds(0.6f);
        }
        pt.Check("host.all_three_phases_sampled", sampled.Count == 3, string.Join(",", sampled));
        pt.Check("host.active_sampled", sampled.Contains(ActionPhase.Active));
        pt.Check("host.recovery_sampled", sampled.Contains(ActionPhase.Recovery));
        pt.Check("host.hp_matches_accepted_hits", ClientP.Health == hp0 - accepted, $"hp0={hp0} accepted={accepted} now={ClientP.Health}");
        pt.Signal("host.finished");
        pt.Publish("host.hp", ClientP.Health);
        pt.Check("host.client_agrees_hp", await pt.WaitValue("client.hp") == ClientP.Health.ToString(), $"client={pt.Read("client.hp")} host={ClientP.Health}");
    }

    static async Task Client(Playtest pt)
    {
        for (int i = 0; i < Attempts; i++)
        {
            string tag = "d" + i;
            // Wait for the host's go for this attempt, or the end of the run.
            bool go = await pt.Until(() => pt.Read("host.hp") != null || pt.Read(tag + ".done") != null || pt.Read(tag + ".go") != null, 20f);
            if (pt.Read("host.hp") != null) break;
            pt.Pad.Stick(Vector2.right);
            pt.Pad.Down(GamepadButton.South);
            bool entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Dodge, 3f);
            pt.Pad.Up(GamepadButton.South);
            bool left = entered && await pt.Until(() => ClientP.CurrentState != PlayerEntityState.Dodge, 3f);
            pt.Pad.Neutral();
            pt.Check($"client.{tag}.dodge_cycle", entered && left, $"entered={entered} left={left} state={ClientP.CurrentState}");
            pt.Publish(tag + ".done", "1");
            await pt.Seconds(0.3f);
        }
        string hostHp = await pt.WaitValue("host.hp");
        bool agree = await pt.Until(() => ClientP.Health.ToString() == pt.Read("host.hp"), 4f);
        pt.Check("client.health_equals_host", agree, $"client={ClientP.Health} host={hostHp}");
        pt.Publish("client.hp", ClientP.Health);
    }
}
