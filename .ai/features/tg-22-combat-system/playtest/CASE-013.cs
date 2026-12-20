// FEAT-006 CASE-013 (N5). Host + Client (-Network, ideal). I1 on the client (stick right + West = Attack), I3 on the host (spawn, transform pinning).
// Expected: the Host player stands inside the client's hitbox (pinned 0.5 right of the client, next to an enemy that is also pinned there).
//  Two client executions: the enemy loses exactly 10 each time (proves the hitbox was live and overlapping), the Host player's Health
//  stays unchanged on both peers and the Host player never leaves its state for Dead (no friendly fire). Consoles clean.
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
        pt.Publish("id", e.EntityId.ToString());
        int hostHp0 = HostP.Health;
        pt.Check("host.host_player_alive", !HostP.IsDead && hostHp0 > 0, $"hp={hostHp0} state={HostP.CurrentState}");
        await pt.Seconds(1f);
        for (int r = 1; r <= 2; r++)
        {
            string tag = "r" + r;
            int expected = 50 - 10 * r;
            void PinAll()
            {
                Pin(e.transform, ClientP.transform, new Vector2(0.5f, 0.1f));
                Pin(HostP.transform, ClientP.transform, new Vector2(0.5f, -0.1f));
            }
            // The Host player is the only other overlapping hurtbox besides the enemy; it is pinned inside the hitbox.
            bool done = false;
            pt.Signal(tag + ".go");
            PinAll();
            done = await pt.Until(() => pt.Read(tag + ".done") != null, 10f, PinAll);
            pt.Check(tag + ".host_saw_done", done);
            await pt.Seconds(0.6f);
            pt.Check($"host.{tag}.enemy_hit_exactly_{expected}", e.Health == expected, $"enemy hp={e.Health}");
            pt.Check($"host.{tag}.host_player_hp_unchanged", HostP.Health == hostHp0 && !HostP.IsDead, $"hp {hostHp0}->{HostP.Health}");
            pt.Check($"host.{tag}.host_player_state_not_dead", HostP.CurrentState != PlayerEntityState.Dead, HostP.CurrentState.ToString());
            pt.Publish(tag + ".host_player_hp", HostP.Health);
            pt.Check($"host.{tag}.client_agrees", await pt.WaitValue(tag + ".client_view") == $"{expected},{hostHp0}", pt.Read(tag + ".client_view"));
            await pt.Seconds(0.4f);
        }
        spawner.DespawnEnemies();
        pt.Check("host.cleanup", await pt.Until(() => Enemies().Count == 0, 5f));
    }

    static async Task Client(Playtest pt)
    {
        string id = await pt.WaitValue("id");
        if (id == null) { pt.Check("client.id", false); return; }
        EnemyNetworkEntityComponent e = null;
        bool seen = await pt.Until(() => (e = Enemy(id)) != null, 10f);
        pt.Check("client.sees_enemy", seen, id);
        if (!seen) return;
        int hostHp0 = HostP.Health;
        for (int r = 1; r <= 2; r++)
        {
            string tag = "r" + r;
            int expected = 50 - 10 * r;
            if (!await pt.WaitSignal(tag + ".go")) { pt.Check(tag + ".go", false); return; }
            pt.Pad.Stick(Vector2.right);
            pt.Pad.Down(GamepadButton.West);
            bool entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f);
            pt.Pad.Up(GamepadButton.West);
            bool left = entered && await pt.Until(() => ClientP.CurrentState != PlayerEntityState.Attack, 4f);
            pt.Pad.Neutral();
            pt.Check(tag + ".client_attack_cycle", entered && left, $"entered={entered} left={left}");
            pt.Publish(tag + ".done", "1");
            bool agree = await pt.Until(() => e.Health == expected, 4f);
            await pt.Seconds(0.6f);
            pt.Check($"client.{tag}.enemy_exactly_{expected}", agree && e.Health == expected, $"enemy hp={e.Health}");
            pt.Check($"client.{tag}.host_player_hp_unchanged", HostP.Health == hostHp0, $"hp {hostHp0}->{HostP.Health}");
            pt.Publish(tag + ".client_view", $"{e.Health},{HostP.Health}");
        }
        await pt.Until(() => Enemies().Count == 0, 6f);
    }
}
