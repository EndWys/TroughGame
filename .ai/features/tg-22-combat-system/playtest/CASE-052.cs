// MS-05 CASE-052 (FEAT-016 N1 without the F6 key, N2, N3; DEC-006). Host + Client (-Network, standard: ideal and poor). Fresh session.
// Level I3 (cheat commands on the Host, direct hurtbox damage on the Host; the client reads replicated state). The F6 key is not
// pressed here (keyboard stays with the developer): the Host window is checked in the states where it opens by itself.
// Expected:
//  - N1 (Waiting): Host MatchWindowComponent not drawn; client: CanControl false and not drawn.
//  - N2: Host match_start -> Running; the client's MatchState becomes Running; after 9 s of periodic spawns (1, 5, 9 s) both peers
//    count the same enemies (registry, equal) and the client's SpawnedEnemyCount equals the Host's.
//  - N3: Host kills both players -> Defeated on both within 2 s; the Host window IsOpen and IsDrawn (screenshot CASE-052_host_defeated:
//    "Match: Defeated" with Restart); the client window not drawn. For 8 s: spawn count and enemy count do not grow on either peer.
//  - Cleanup: Host match_restart; no enemies, both players alive (the next case starts from the baseline).
//  - Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using ProjectCore.GameCore;
using ProjectCore.Template;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static PlayerNetworkEntityComponent HostP, ClientP;
    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static IEnemySpawner Spawner;
    static MatchWindowComponent Window;
    static int HostId, ClientId;

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    static List<EnemyNetworkEntityComponent> Enemies() =>
        Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    static bool ExecuteCheat(Playtest pt, string command, out string output)
    {
        var result = pt.Resolve<ICheatService>().ExecuteAsync(command, CancellationToken.None).GetAwaiter().GetResult();
        output = result.IsSuccess
            ? result.Value.Value?.ToString()
            : string.Join("; ", result.Errors.Select(error => error.ToString()));
        return result.IsSuccess;
    }

    static void KeepBoth()
    {
        foreach (var p in new[] { HostP, ClientP })
        {
            if (p == null || p.IsDead || p.Health >= 100) continue;
            var h = p.CombatHealth;
            h.Health = 100;
            p.SetCombatHealth(h);
        }
    }

    static async Task<bool> Setup(Playtest pt)
    {
        if (!await pt.StartNetwork()) return false;
        pt.Publish("pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        HostId = int.Parse(await pt.WaitValue("pid.host"), CultureInfo.InvariantCulture);
        ClientId = int.Parse(await pt.WaitValue("pid.client"), CultureInfo.InvariantCulture);
        Fusion.NetworkObject ho = null, co = null;
        bool ok = await pt.Until(() => (ho = pt.PlayerObject(HostId)) != null && (co = pt.PlayerObject(ClientId)) != null
            && ho.GetComponent<PlayerNetworkEntityComponent>() != null && co.GetComponent<PlayerNetworkEntityComponent>() != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok, $"host {HostId} client {ClientId}");
        if (!ok) return false;
        HostP = ho.GetComponent<PlayerNetworkEntityComponent>();
        ClientP = co.GetComponent<PlayerNetworkEntityComponent>();
        Reg = pt.Resolve<NetworkEntityRegistry>();
        Match = pt.Resolve<IMatchController>();
        MatchC = Object.FindFirstObjectByType<MatchComponent>();
        Spawner = pt.Resolve<IEnemySpawner>();
        Window = Object.FindFirstObjectByType<MatchWindowComponent>();
        pt.SetDebugTool("Cheats", true);
        return MatchC != null && Window != null;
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
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static async Task Host(Playtest pt)
    {
        // N1 (Waiting, no F6): the window is closed on the Host; the client has no control and no window.
        pt.Check("n1.host_window_closed_waiting", !Window.IsDrawn && Match.State == MatchState.Waiting, $"drawn={Window.IsDrawn} state={Match.State}");
        string cw = await pt.WaitValue("client.waiting", 60f);
        pt.Check("n1.client_cannot_control_not_drawn", cw == "False|False", $"client drawn|canControl = {cw}");

        // N2: start and periodic spawns.
        pt.Check("n2.start", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("n2.host_running", await pt.Until(() => Match.State == MatchState.Running, 2f), Match.State.ToString());
        pt.Signal("host.running");
        await pt.Seconds(9.5f, _ => KeepBoth());
        int hostEnemies = Enemies().Count, hostSpawned = MatchC.SpawnedEnemyCount;
        pt.Publish("host.enemies", hostEnemies);
        pt.Publish("host.spawned", hostSpawned);
        pt.Check("n2.host_three_spawns", hostSpawned == 3 && hostEnemies == 3, $"enemies={hostEnemies} spawned={hostSpawned}");
        pt.Check("n2.client_agrees", await pt.WaitSignal("client.n2.done", 60f), "client did not report");
        pt.Check("n2.client_matches_host", (await pt.WaitValue("client.n2.result", 30f)) == "ok", await pt.WaitValue("client.n2.result", 1f));

        // N3: both players are killed on the Host; Defeated must reach both peers.
        KeepBoth();
        for (int i = 0; i < 40 && !(HostP.IsDead && ClientP.IsDead); i++)
        {
            if (!HostP.IsDead) HostP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            if (!ClientP.IsDead) ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 2f);
        pt.Check("n3.host_defeated", defeated && HostP.IsDead && ClientP.IsDead, $"state={Match.State} hostDead={HostP.IsDead} clientDead={ClientP.IsDead}");
        bool drawn = await pt.Until(() => Window.IsDrawn, 2f);
        pt.Check("n3.host_window_open_drawn", drawn && Window.IsOpen, $"open={Window.IsOpen} drawn={Window.IsDrawn}");
        pt.Note("screenshot host defeated: " + await pt.CaptureScreen("CASE-052_host_defeated"));
        pt.SetDebugTool("Cheats", true);
        pt.Signal("host.defeated");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        pt.Check("n3.host_no_growth_8s", MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Check("n3.client_result", (await pt.WaitValue("client.n3.result", 30f)) == "ok", await pt.WaitValue("client.n3.result", 1f));

        // Cleanup for the next case: Restart (DEC-006), no enemies, both players alive.
        pt.Check("cleanup.restart", ExecuteCheat(pt, "match_restart", out string r), r);
        // Restart re-creates the players (DEC-006): re-acquire the Host's player object and wait for a living one.
        bool clean = await pt.Until(() =>
        {
            var h = PlayerOf(pt, HostId);
            if (h == null || h.IsDead) return false;
            HostP = h;
            return Enemies().Count == 0 && Match.State == MatchState.Waiting;
        }, 5f);
        pt.Check("cleanup.waiting_no_enemies", clean, $"state={Match.State} enemies={Enemies().Count}");
        pt.Signal("host.cleanup");
        await pt.WaitSignal("client.done", 60f);
    }

    static async Task Client(Playtest pt)
    {
        // N1 (Waiting): no control, no window drawn on the client.
        pt.Publish("client.waiting", $"{Window.IsDrawn}|{Match.CanControl}");
        pt.Check("n1.client_no_control", !Match.CanControl && !Window.IsDrawn, $"canControl={Match.CanControl} drawn={Window.IsDrawn}");

        // N2: the client's state and enemies agree with the Host after the periodic spawns.
        await pt.WaitSignal("host.running", 60f);
        bool running = await pt.Until(() => Match.State == MatchState.Running, 3f);
        pt.Check("n2.client_running", running, Match.State.ToString());
        await pt.Seconds(9.5f);
        string hostEnemies = await pt.WaitValue("host.enemies", 60f), hostSpawned = await pt.WaitValue("host.spawned", 60f);
        int myEnemies = Enemies().Count, mySpawned = MatchC.SpawnedEnemyCount;
        bool agree = await pt.Until(() => Enemies().Count.ToString() == hostEnemies && MatchC.SpawnedEnemyCount.ToString() == hostSpawned, 3f);
        pt.Check("n2.enemies_and_spawned_equal_host", agree, $"client enemies={myEnemies} spawned={mySpawned} | host enemies={hostEnemies} spawned={hostSpawned}");
        pt.Publish("client.n2.result", agree ? "ok" : "mismatch");
        pt.Signal("client.n2.done");

        // N3: Defeated on the client, window not drawn, no growth for 8 s.
        await pt.WaitSignal("host.defeated", 60f);
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 3f);
        pt.Check("n3.client_defeated", defeated && HostP.IsDead && ClientP.IsDead, $"state={Match.State}");
        pt.Check("n3.client_window_not_drawn", !Window.IsDrawn, $"drawn={Window.IsDrawn} canControl={Match.CanControl}");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        bool noGrowth = MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0;
        pt.Check("n3.client_no_growth_8s", noGrowth, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Publish("client.n3.result", defeated && noGrowth ? "ok" : "fail");

        await pt.WaitSignal("host.cleanup", 60f);
        bool clean = await pt.Until(() => Enemies().Count == 0 && Match.State == MatchState.Waiting, 3f);
        pt.Check("cleanup.client_waiting_no_enemies", clean, $"state={Match.State} enemies={Enemies().Count}");
        pt.Signal("client.done");
    }
}
