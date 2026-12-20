// FEAT-006 CASE-009 (N1). Host + Client (-Network, ideal). Input level I1 on the client (virtual gamepad: stick right + West = Attack),
// I3 on the host (spawns enemies and pins them in front of the client player with transform writes, runtime only).
// Expected: the client attacks two enemies standing in its hitbox. Per execution each enemy loses exactly 10 HP (50 -> 40 -> 30):
//  no repeat damage although the enemies stay inside the hitbox for the whole attack (pinned every frame), and both peers read the
//  same CombatHealth (Enemy.Health) after settling. Host probe HitCount == 2 after each execution. Consoles clean.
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
    static PlayerEntityStateMachine HostM, ClientM;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static void Pin(Transform t, Transform to, Vector2 off) { t.position = to.position + (Vector3)off; Physics2D.SyncTransforms(); }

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
        Reg = pt.Resolve<NetworkEntityRegistry>();
        return true;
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
        bool entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        bool left = entered && await pt.Until(() => ClientP.CurrentState != PlayerEntityState.Attack, 4f);
        pt.Pad.Neutral();
        pt.Check(tag + ".client_attack_cycle", entered && left, $"entered={entered} left={left} state={ClientP.CurrentState}");
        pt.Publish(tag + ".done", "1");
        return entered && left;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1 (client attack) + I3 (host setup)");
        if (!await Setup(pt)) return;
        pt.Pad.Neutral();
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 5f);
        pt.Check("host.two_enemies_spawned", spawner.SpawnEnemy() && spawner.SpawnEnemy() && await pt.Until(() => Enemies().Count == 2, 5f), $"count={Enemies().Count}");
        var es = Enemies();
        if (es.Count != 2) return;
        string id1 = es[0].EntityId.ToString(), id2 = es[1].EntityId.ToString();
        pt.Publish("ids", id1 + "," + id2);
        var probe = ClientP.GetComponentInChildren<CombatHitProbeComponent>();
        pt.Check("host.initial_health_50_50", es[0].Health == 50 && es[1].Health == 50, $"{es[0].Health}/{es[1].Health}");
        await pt.Seconds(1f);
        for (int r = 1; r <= 2; r++)
        {
            string tag = "r" + r;
            int expected = 50 - 10 * r;
            void PinAll()
            {
                Pin(es[0].transform, ClientP.transform, new Vector2(0.5f, 0.1f));
                Pin(es[1].transform, ClientP.transform, new Vector2(0.5f, -0.1f));
            }
            if (!await HostRound(pt, tag, PinAll)) return;
            await pt.Seconds(0.6f);
            pt.Check($"host.{tag}.each_enemy_exactly_{expected}", es[0].Health == expected && es[1].Health == expected, $"{es[0].Health}/{es[1].Health}");
            pt.Check($"host.{tag}.hitcount_2", probe.HitCount == 2, $"HitCount={probe.HitCount}");
            pt.Publish(tag + ".host_health", es[0].Health + "," + es[1].Health);
            pt.Check($"host.{tag}.client_agrees", await pt.WaitValue(tag + ".client_health") == $"{expected},{expected}", pt.Read(tag + ".client_health"));
            await pt.Seconds(0.5f);
        }
        pt.Check("host.final_30_30", es[0].Health == 30 && es[1].Health == 30, $"{es[0].Health}/{es[1].Health}");
        spawner.DespawnEnemies();
        pt.Check("host.cleanup", await pt.Until(() => Enemies().Count == 0, 5f));
    }

    static async Task Client(Playtest pt)
    {
        string ids = await pt.WaitValue("ids");
        if (ids == null) { pt.Check("client.ids", false, "no ids"); return; }
        var id = ids.Split(',');
        EnemyNetworkEntityComponent a = null, b = null;
        bool seen = await pt.Until(() => (a = Enemy(id[0])) != null && (b = Enemy(id[1])) != null, 10f);
        pt.Check("client.sees_both_enemies", seen, ids);
        if (!seen) return;
        for (int r = 1; r <= 2; r++)
        {
            string tag = "r" + r;
            int expected = 50 - 10 * r;
            if (!await ClientRound(pt, tag)) return;
            bool agree = await pt.Until(() => a.Health == expected && b.Health == expected, 4f);
            await pt.Seconds(0.6f);
            pt.Check($"client.{tag}.each_enemy_exactly_{expected}", agree && a.Health == expected && b.Health == expected, $"{a.Health}/{b.Health}");
            pt.Publish(tag + ".client_health", a.Health + "," + b.Health);
        }
        await pt.Until(() => Enemies().Count == 0, 6f);
    }
}
