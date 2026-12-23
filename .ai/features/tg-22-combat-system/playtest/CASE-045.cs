// FEAT-015 CASE-045 (N1-N4 of FEAT-015, N3 of FEAT-013). Host + Client (-Network, ideal). Fresh session (baseline); no enemy at start. Level I3.
// Expected:
//  - Host hits an enemy twice (50 -> 45 -> 40) and kills it. On the client the enemy bar's DisplayedHealth equals CombatHealth.Health after each
//    change (checked 0.5 s after the change); the pairs include 45:45 and 40:40; the fraction is 0.8 at 40.
//  - Host damages the client's player by 5. The client player's bar shows 95 (fraction 0.95) on the client and on the Host (same value); the Host
//    player's bar is full (fraction 1) on the client.
//  - Enemy death on the client: death frames Sprite_Enemy_Death_*_000..004 in order, 004 seen before the object disappears, and the enemy is gone.
//  - Console clean on both peers.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent Enemy(string id) => Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
    static int FrameOf(string s) { if (string.IsNullOrEmpty(s) || s.Length < 3) return -1; int.TryParse(s.Substring(s.Length - 3), out int n); return n; }
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => System.Convert.ToString(i, CultureInfo.InvariantCulture)));
    static float Time() => UnityEngine.Time.realtimeSinceStartup;

    static async Task<bool> Setup(Playtest pt)
    {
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
        pt.MarkInputLevel("I3");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await Setup(pt)) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        pt.Check("client.ready", await pt.WaitSignal("client.ready", 60f));
        pt.Check("host.spawn_enemy", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("host.enemy", false); return; }
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = HostP.transform.position + new Vector3(2.0f, 0f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.5f);
        var eBar = e.GetComponentInChildren<CombatHealthBarComponent>();
        var eHurt = e.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Publish("enemy", e.EntityId.ToString());
        await pt.Seconds(0.6f);
        pt.Check("host.enemy_bar_full", eBar.DisplayedFraction == 1f, $"shown={eBar.DisplayedHealth} hp={e.Health}");
        pt.Check("host.hit_1", eHurt.TryApplyDamage(5), $"hp={e.Health}");
        await pt.Seconds(0.8f);
        pt.Check("host.hit_2", eHurt.TryApplyDamage(5), $"hp={e.Health}");
        await pt.Seconds(0.8f);
        pt.Check("host.enemy_hp_40", e.Health == 40 && eBar.DisplayedHealth == 40, $"hp={e.Health} shown={eBar.DisplayedHealth}");
        // Damage to the client's player, shown on both peers.
        var cHurt = ClientP.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("host.hit_client_player", cHurt.TryApplyDamage(5), $"client hp={ClientP.Health}");
        await pt.Seconds(0.8f);
        var cBar = ClientP.GetComponentInChildren<CombatHealthBarComponent>();
        var hBar = HostP.GetComponentInChildren<CombatHealthBarComponent>();
        pt.Check("host.client_player_bar_95", cBar.DisplayedHealth == 95 && Mathf.Abs(cBar.DisplayedFraction - 0.95f) < 0.01f, $"shown={cBar.DisplayedHealth} frac={cBar.DisplayedFraction}");
        pt.Check("host.host_player_bar_full", hBar.DisplayedFraction == 1f && HostP.Health == 100, $"frac={hBar.DisplayedFraction} hp={HostP.Health}");
        pt.Publish("host.clientbar", cBar.DisplayedHealth.ToString(CultureInfo.InvariantCulture));
        // Kill the enemy.
        pt.Check("host.kill_enemy", eHurt.TryApplyDamage((byte)e.Health), $"hp={e.Health}");
        await pt.Until(() => Enemies().Count == 0, 8f);
        pt.Check("host.enemy_gone", Enemies().Count == 0);
        pt.Check("console_clean_host", Playtest.ConsoleErrors().Count == 0);
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 60f));
    }

    static async Task Client(Playtest pt)
    {
        pt.Signal("client.ready");
        string id = await pt.WaitValue("enemy", 60f);
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 10f), id);
        if (e == null) return;
        var eBar = e.GetComponentInChildren<CombatHealthBarComponent>();
        var eVisual = e.transform.Find("Visual").GetComponent<SpriteRenderer>();
        var pBar = ClientP.GetComponentInChildren<CombatHealthBarComponent>();
        var hBar = HostP.GetComponentInChildren<CombatHealthBarComponent>();

        // Enemy: after each change of CombatHealth.Health the bar must agree 0.5 s later; death frames are recorded in the same loop.
        var pairs = new List<string>(); int lastH = e.Health; float lastT = Time(); string lastRecorded = null;
        var names = new List<string>(); bool saw004 = false; bool gone = false; float t0 = Time(); float fracAt40 = -1f;
        while (Time() - t0 < 20f)
        {
            if (Enemies().Count == 0 || Enemy(id) == null) { gone = true; break; }
            int h = e.Health;
            if (h != lastH) { lastH = h; lastT = Time(); }
            if (Time() - lastT >= 0.5f && (lastRecorded == null || !lastRecorded.StartsWith(h + ":")))
            {
                lastRecorded = h + ":" + eBar.DisplayedHealth;
                pairs.Add(lastRecorded);
                if (h == 40) fracAt40 = eBar.DisplayedFraction;
            }
            string s = eVisual.sprite?.name ?? "";
            if (s.StartsWith("Sprite_Enemy_Death_"))
            {
                if (names.Count == 0 || names[names.Count - 1] != s) names.Add(s);
                if (s.EndsWith("_004")) saw004 = true;
            }
            await Playtest.NextFrame();
        }
        pt.Note("enemy bar pairs health:shown " + string.Join(" ", pairs));
        pt.Check("client.enemy_bar_agrees_after_each_change", pairs.Count > 0 && pairs.All(p => { var q = p.Split(':'); return q[0] == q[1]; }), string.Join(" ", pairs));
        pt.Check("client.enemy_bar_pairs_45_and_40", pairs.Contains("45:45") && pairs.Contains("40:40"), string.Join(" ", pairs));
        pt.Check("client.enemy_fraction_0.8_at_40", Mathf.Abs(fracAt40 - 0.8f) < 0.01f, $"frac={fracAt40}");
        var frames = names.Select(FrameOf).ToList();
        bool mono = true; for (int i = 1; i < frames.Count; i++) if (frames[i] < frames[i - 1]) mono = false;
        pt.Check("client.enemy_death_frames_in_order_to_004", frames.Count > 0 && mono && frames[frames.Count - 1] == 4 && frames.Distinct().OrderBy(n => n).SequenceEqual(Enumerable.Range(0, 5)), Join(frames));
        pt.Check("client.enemy_004_seen_then_removed", saw004 && gone, $"saw004={saw004} removed={gone}");

        // Player: the client's player bar shows 95, same as the Host's view; the Host player's bar is full here.
        bool p95 = await pt.Until(() => ClientP.Health == 95 && pBar.DisplayedHealth == 95, 8f);
        string hostShown = await pt.WaitValue("host.clientbar", 30f);
        pt.Check("client.player_bar_95_matches_host", p95 && hostShown == "95" && Mathf.Abs(pBar.DisplayedFraction - 0.95f) < 0.01f, $"shown={pBar.DisplayedHealth} host={hostShown} frac={pBar.DisplayedFraction}");
        pt.Check("client.host_player_bar_full", hBar.DisplayedFraction == 1f, $"frac={hBar.DisplayedFraction} hp={HostP.Health}");
        pt.Check("console_clean_client", Playtest.ConsoleErrors().Count == 0);
        pt.Signal("client.done");
    }
}
