// FEAT-006 CASE-010 (N2). Host + Client (-Network, ideal). I1 on the client (stick right + West = Attack), I3 on the host (enemy spawn and pinning).
// Expected: the client hits one enemy in 5 separate executions: Health 50 -> 40 -> 30 -> 20 -> 10 -> 0 (exact steps on both peers).
//  After the 5th hit: Health 0 and EnemyEntityState.Dead are observed on BOTH peers, the AI is disabled (behaviour Disabled), and
//  the enemy then disappears (registry entry gone) on both peers. Consoles clean.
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
    static void Pin(Transform t, Transform to, Vector2 off) { t.position = to.position + (Vector3)off; Physics2D.SyncTransforms(); }

    // Flags watched every frame on each peer (the dead enemy is despawned 1 s after death).
    static bool SawHealth0, SawDeadState, SawDisabled;
    static string Id;
    static void Watch()
    {
        var e = Enemy(Id);
        if (e == null) return;
        if (e.Health == 0) SawHealth0 = true;
        if (e.CurrentEntityState == EnemyEntityState.Dead) SawDeadState = true;
        if (e.CurrentBehaviourState == EnemyBehaviourStateType.Disabled) SawDisabled = true;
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

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1 (client attack) + I3 (host setup)");
        if (!await Setup(pt)) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 5f);
        pt.Check("host.enemy_spawned", spawner.SpawnEnemy() && await pt.Until(() => Enemies().Count == 1, 5f));
        var e = Enemies().FirstOrDefault();
        if (e == null) return;
        Id = e.EntityId.ToString();
        pt.Publish("id", Id);
        await pt.Seconds(1f);
        for (int r = 1; r <= 5; r++)
        {
            string tag = "r" + r;
            int expected = 50 - 10 * r;
            void PinAll() { if (e != null && !e.IsDead) Pin(e.transform, ClientP.transform, new Vector2(0.5f, 0f)); Watch(); }
            if (!await HostRound(pt, tag, PinAll)) return;
            if (r < 5)
            {
                await pt.Seconds(0.6f);
                pt.Check($"host.{tag}.health_{expected}", e.Health == expected, $"health={e.Health}");
                pt.Check($"host.{tag}.client_agrees", await pt.WaitValue(tag + ".client_health") == expected.ToString(), pt.Read(tag + ".client_health"));
                await pt.Seconds(0.4f);
            }
        }
        // After the 5th hit: watch until the enemy is gone.
        bool gone = await pt.Until(() => Enemy(Id) == null, 6f, Watch);
        pt.Check("host.health0_seen", SawHealth0);
        pt.Check("host.dead_state_seen", SawDeadState);
        pt.Check("host.behaviour_disabled_seen", SawDisabled);
        pt.Check("host.enemy_disappears", gone, $"registry enemies={Enemies().Count}");
        pt.Check("host.client_saw_death_and_removal", await pt.WaitValue("client.result", 15f) == "1,1,1", pt.Read("client.result"));
    }

    static async Task<bool> HostRound(Playtest pt, string tag, Action pinAll)
    {
        pinAll();
        pt.Signal(tag + ".go");
        bool done = await pt.Until(() => pt.Read(tag + ".done") != null, 10f, pinAll);
        pt.Check(tag + ".host_saw_done", done);
        return done;
    }

    static async Task<bool> ClientRound(Playtest pt, string tag)
    {
        if (!await pt.WaitSignal(tag + ".go")) { pt.Check(tag + ".go", false, "no go signal"); return false; }
        pt.Pad.Stick(Vector2.right);
        pt.Pad.Down(GamepadButton.West);
        bool entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f, Watch);
        pt.Pad.Up(GamepadButton.West);
        bool left = entered && await pt.Until(() => ClientP.CurrentState != PlayerEntityState.Attack, 4f, Watch);
        pt.Pad.Neutral();
        pt.Check(tag + ".client_attack_cycle", entered && left, $"entered={entered} left={left} state={ClientP.CurrentState}");
        pt.Publish(tag + ".done", "1");
        return entered && left;
    }

    static async Task Client(Playtest pt)
    {
        Id = await pt.WaitValue("id");
        if (Id == null) { pt.Check("client.id", false); return; }
        EnemyNetworkEntityComponent e = null;
        bool seen = await pt.Until(() => (e = Enemy(Id)) != null, 10f, Watch);
        pt.Check("client.sees_enemy", seen, Id);
        if (!seen) return;
        for (int r = 1; r <= 5; r++)
        {
            string tag = "r" + r;
            int expected = 50 - 10 * r;
            if (!await ClientRound(pt, tag)) return;
            if (r < 5)
            {
                bool agree = await pt.Until(() => e.Health == expected, 4f, Watch);
                await pt.Seconds(0.3f);
                pt.Check($"client.{tag}.health_{expected}", agree && e.Health == expected, $"health={e.Health}");
                pt.Publish(tag + ".client_health", e.Health);
            }
        }
        bool gone = await pt.Until(() => Enemy(Id) == null, 6f, Watch);
        pt.Check("client.health0_seen", SawHealth0);
        pt.Check("client.dead_state_seen", SawDeadState);
        pt.Check("client.enemy_disappears", gone, $"registry enemies={Enemies().Count}");
        pt.Publish("client.result", $"{(SawHealth0 ? 1 : 0)},{(SawDeadState ? 1 : 0)},{(gone ? 1 : 0)}");
    }
}
