// FEAT-015 CASE-046 (N3 of FEAT-015; FEAT-013 N4 late join). Host + Client (-Network, ideal). Late-join pattern as CASE-033: the Host raises
// FusionBootstrap.VirtualInstanceConnectDelay so the client joins late. Level I3 (direct API damage, no input).
// Before the join (Host alone): Host spawns an enemy 1.3 in front of the Host player (AI disabled), damages it by 5 (45 HP), and kills the Host
// player with 100 damage through its hurtbox (the client is not in the session yet; the client player does not exist before the join).
// Expected for the joining client:
//  - the Host player is dead and its Visual is already on Sprite_Player_Death_<Dir>_004 at the first rendered sample: no frames 000..003 are seen
//    during the first 1.5 s (no replayed fall);
//  - the enemy's bar shows the current value at the first render: DisplayedHealth 45, DisplayedFraction 0.9 (not 1);
//  - the Host player's bar shows fraction 0 (not full).
// NOTE: StartNetwork's baseline check runs after the join, so the dead Host player and the damaged enemy make this session's baseline dirty
// (setup_failed by design of the current baseline file). The scenario is written as the case specifies; the run result is reported as it comes.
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
    static float Time() => UnityEngine.Time.realtimeSinceStartup;

    static async Task<bool> Bind(Playtest pt)
    {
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
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static async Task Host(Playtest pt)
    {
        var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
        pt.Check("host.bootstrap", bootstrap != null);
        if (bootstrap == null) return;
        bootstrap.VirtualInstanceConnectDelay = 40f;
        var net = pt.StartNetwork();
        bool up = await pt.Until(() => net.IsCompleted || (bootstrap.CurrentStage == FusionBootstrap.Stage.AllConnected && pt.Runner != null && pt.Runner.IsRunning), 360f);
        if (net.IsCompleted || !up) { pt.Check("host.up_before_client", false, $"completed={net.IsCompleted} stage={bootstrap.CurrentStage}"); await net; return; }
        await pt.Seconds(2f);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        int players = pt.Runner.ActivePlayers.Count();
        pt.Check("host.alone_before_client", players == 1, $"players={players}");
        var hostObj = pt.PlayerObject(pt.Runner.LocalPlayer.PlayerId);
        HostP = hostObj != null ? hostObj.GetComponent<PlayerNetworkEntityComponent>() : null;
        pt.Check("host.own_player_found", HostP != null);
        if (HostP == null) return;
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Until(() => Enemies().Count == 0, 6f);
        spawner.SpawnEnemy();
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        pt.Check("host.enemy", e != null);
        if (e == null) return;
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = HostP.transform.position + new Vector3(1.3f, 0f, 0f);
        Physics2D.SyncTransforms();
        await pt.Seconds(0.6f);
        var hurt = e.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("host.pre_join_enemy_hit", hurt.TryApplyDamage(5) && e.Health == 45, $"hp={e.Health}");
        await pt.Seconds(0.6f);
        var pHurt = HostP.GetComponentInChildren<CombatHurtboxComponent>();
        pt.Check("host.pre_join_kill_host_player", pHurt.TryApplyDamage(100) && HostP.IsDead, $"hp={HostP.Health}");
        await pt.Seconds(1.5f);
        pt.Publish("pre", $"{e.EntityId}|{e.Health}");
        pt.Note("pre-join host view: enemy hp=" + e.Health + " host dead=" + HostP.IsDead);

        if (!await net) return;
        if (!await Bind(pt)) return;
        if (!await pt.WaitSignal("client.baseline", 60f)) { pt.Check("host.client_baseline", false); return; }
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 60f));
        spawner.DespawnEnemies();
    }

    static async Task Client(Playtest pt)
    {
        if (!await pt.StartNetwork()) return;
        if (!await Bind(pt)) return;
        string pre = await pt.WaitValue("pre", 90f);
        if (pre == null) { pt.Check("client.pre_received", false); return; }
        var p = pre.Split('|');
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy_after_join", await pt.Until(() => (e = Enemy(p[0])) != null, 10f), p[0]);
        if (e == null) return;
        var eBar = e.GetComponentInChildren<CombatHealthBarComponent>();
        var hBar = HostP.GetComponentInChildren<CombatHealthBarComponent>();
        var hVisual = HostP.GetComponentInChildren<Animator>().transform.GetComponent<SpriteRenderer>();
        // First render after the join: the enemy's bar is at the current value, the dead Host player is on its last death frame.
        float firstFrac = eBar.DisplayedFraction; int firstShown = eBar.DisplayedHealth;
        pt.Check("client.enemy_bar_current_at_first_render", firstShown == 45 && Mathf.Abs(firstFrac - 0.9f) < 0.01f, $"shown={firstShown} frac={firstFrac} hp={e.Health}");
        var seen = new List<string>(); float t0 = Time();
        while (Time() - t0 < 1.5f)
        {
            string s = hVisual.sprite?.name ?? "";
            if (s.Length > 0 && (seen.Count == 0 || seen[seen.Count - 1] != s)) seen.Add(s);
            await Playtest.NextFrame();
        }
        pt.Check("client.host_player_dead_on_004_no_replay", HostP.IsDead && seen.Count > 0 && seen.All(s => s.StartsWith("Sprite_Player_Death_") && FrameOf(s) == 4), string.Join(",", seen));
        pt.Check("client.host_player_bar_zero", hBar.DisplayedFraction == 0f, $"frac={hBar.DisplayedFraction}");
        pt.Check("client.enemy_bar_still_45", eBar.DisplayedHealth == 45, $"shown={eBar.DisplayedHealth}");
        pt.Signal("client.baseline");
        pt.Check("console_clean_client", Playtest.ConsoleErrors().Count == 0);
        pt.Signal("client.done");
    }
}
