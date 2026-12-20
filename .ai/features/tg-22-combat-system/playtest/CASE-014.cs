// FEAT-004 CASE-014 (network phases). Host + Client (-Network, ideal). Input level I1 (virtual gamepad on each peer: stick right, South = Dodge,
// West = Attack). No enemies.
// Part A: the client player does Dodge, then Attack. Part B: the Host player does Dodge, then Attack.
// Expected for each part, observed on BOTH peers (the actor's own player and the other peer's proxy of it):
//  - the sequence of non-locomotion states is exactly Dodge,Attack (CurrentState replicated), identical on host and client;
//  - the frame-sampled ActionPhase sequence inside each action contains Active before Recovery (Preparation is 2 ticks and may be
//    missed by frame sampling; it is recorded, not required), and the same action phases are seen on both peers;
//  - both actions end (state leaves Dodge / Attack). Consoles clean.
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
    static PlayerEntityStateMachine HostM, ClientM;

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
        HostM = ho.GetComponentInChildren<PlayerEntityStateMachine>(); ClientM = co.GetComponentInChildren<PlayerEntityStateMachine>();
        return true;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (!await Setup(pt)) return;
        pt.Pad.Neutral();
        bool hostActs;
        for (int part = 0; part < 2; part++)
        {
            hostActs = part == 1;
            string tag = hostActs ? "B" : "A";
            var actor = hostActs ? HostP : ClientP;
            var machine = hostActs ? HostM : ClientM;
            bool iAmActor = hostActs == pt.IsHost;
            await Part(pt, tag, actor, machine, iAmActor);
            // Wait for the other peer's record, then compare.
            string mine = pt.Read(tag + "." + pt.Role + ".record");
            string other = await pt.WaitValue(tag + "." + (pt.IsHost ? "client" : "host") + ".record", 20f);
            if (pt.IsHost)
            {
                pt.Check($"{tag}.states_equal_on_both_peers", mine != null && other != null && mine.Split('|')[0] == other.Split('|')[0], $"host={mine} client={other}");
                pt.Check($"{tag}.action_phases_equal_on_both_peers", mine != null && other != null && mine.Split('|')[1] == other.Split('|')[1], $"host={mine} client={other}");
            }
            await pt.Seconds(0.5f);
        }
    }

    static async Task Part(Playtest pt, string tag, PlayerNetworkEntityComponent actor, PlayerEntityStateMachine machine, bool iAmActor)
    {
        var states = new List<PlayerEntityState>();
        var phases = new List<string>(); // "Dodge:Active", ...
        void Rec()
        {
            var s = actor.CurrentState;
            if (states.Count == 0 || states[states.Count - 1] != s) states.Add(s);
            if (s == PlayerEntityState.Dodge || s == PlayerEntityState.Attack)
            {
                string p = s + ":" + machine.CurrentActionPhase;
                if (phases.Count == 0 || phases[phases.Count - 1] != p) phases.Add(p);
            }
        }
        await pt.Seconds(0.5f);
        Rec();
        pt.Signal(tag + ".start." + pt.Role);
        await pt.WaitSignal(tag + ".start." + (pt.IsHost ? "client" : "host"));
        if (iAmActor)
        {
            pt.Pad.Stick(Vector2.right);
            pt.Pad.Down(GamepadButton.South);
            bool d = await pt.Until(() => actor.CurrentState == PlayerEntityState.Dodge, 3f, Rec);
            pt.Pad.Up(GamepadButton.South);
            bool dEnd = d && await pt.Until(() => actor.CurrentState != PlayerEntityState.Dodge, 3f, Rec);
            pt.Pad.Neutral();
            pt.Check($"{tag}.actor_dodge_cycle", d && dEnd, $"entered={d} left={dEnd}");
            await pt.Until(() => actor.CurrentState == PlayerEntityState.Idle, 3f, Rec);
            await pt.Seconds(0.4f, _ => Rec());
            pt.Pad.Stick(Vector2.right);
            pt.Pad.Down(GamepadButton.West);
            bool a = await pt.Until(() => actor.CurrentState == PlayerEntityState.Attack, 3f, Rec);
            pt.Pad.Up(GamepadButton.West);
            bool aEnd = a && await pt.Until(() => actor.CurrentState != PlayerEntityState.Attack, 3f, Rec);
            pt.Pad.Neutral();
            pt.Check($"{tag}.actor_attack_cycle", a && aEnd, $"entered={a} left={aEnd}");
            await pt.Seconds(0.8f, _ => Rec());
            pt.Publish(tag + ".actor_done", "1");
        }
        else
        {
            // Observe the proxy of the actor until the actor is done and the state is stable.
            bool done = await pt.Until(() => { Rec(); return File_Exists(pt, tag + ".actor_done"); }, 20f, Rec);
            await pt.Seconds(1f, _ => Rec());
            pt.Check($"{tag}.observer_saw_actor_done", done);
        }
        var nonLoco = states.Where(s => s == PlayerEntityState.Dodge || s == PlayerEntityState.Attack).ToList();
        string seq = string.Join(",", nonLoco);
        pt.Check($"{pt.Role}.{tag}.state_sequence_dodge_then_attack", seq == "Dodge,Attack", $"all={string.Join(">", states)}");
        var dodgePhases = phases.Where(p => p.StartsWith("Dodge:")).Select(p => p.Substring(6)).ToList();
        var attackPhases = phases.Where(p => p.StartsWith("Attack:")).Select(p => p.Substring(7)).ToList();
        pt.Check($"{pt.Role}.{tag}.dodge_active_then_recovery", Ordered(dodgePhases), string.Join(">", dodgePhases));
        pt.Check($"{pt.Role}.{tag}.attack_active_then_recovery", Ordered(attackPhases), string.Join(">", attackPhases));
        // Compared between peers: the set of phases seen in each action must contain Active and Recovery (not only Preparation timing).
        pt.Publish(tag + "." + pt.Role + ".record", seq + "|" + (dodgePhases.Contains("Active") && dodgePhases.Contains("Recovery") ? "D" : "d") + (attackPhases.Contains("Active") && attackPhases.Contains("Recovery") ? "A" : "a"));
        pt.Note($"{pt.Role} {tag} phases: {string.Join(" ", phases)}");
    }

    static bool Ordered(List<string> p) { int a = p.IndexOf("Active"), r = p.LastIndexOf("Recovery"); return a >= 0 && r > a; }
    static bool File_Exists(Playtest pt, string name) => pt.Read(name) != null;
}
