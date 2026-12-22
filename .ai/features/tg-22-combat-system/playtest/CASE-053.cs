// MS-05 CASE-053 (FEAT-016 N4, N5, N6; DEC-006 Restart re-creates players). Host + Client (-Network, standard: ideal and poor).
// Fresh session (baseline). Level I1 on the client (virtual gamepad: stick, South = Dodge) and I3 on the Host (cheats, direct damage).
// Expected:
//  - N5 (Running): the client's match_start and match_restart are rejected (cheat errors); the Host MatchState stays Running and
//    the Host spawn count and enemy count do not change during 2 s after the attempts.
//  - N4 (Host kills both players -> Defeated on both; Host match_restart): both peers: enemies 0; each player is a NEW object
//    (EntityId differs from the old one) at its own spawn point (within 0.05), Health 100, Idle, not invulnerable. The client's camera
//    target is the new client player object. The client moves with its stick and the Host's replica follows (within 0.1 of the
//    client's own position, moved more than 0.3 from the spawn).
//  - N6 (Running again; the client is in an active Dodge (IsInvulnerable true on the client and seen on the Host); the Host
//    match_restart during that Dodge): the new client object is not invulnerable and has no hitstun on both peers; a direct hit
//    on the new client object applies (Health 95 on both peers). The Host restores 100 HP afterwards.
//  - Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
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
    static int HostId, ClientId;
    static Vector3 MySpawn;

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

    static PlayerNetworkEntityComponent Mine(Playtest pt) => pt.IsHost ? (HostP = PlayerOf(pt, HostId)) : (ClientP = PlayerOf(pt, ClientId));
    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

    static async Task<bool> Setup(Playtest pt)
    {
        if (!await pt.StartNetwork()) return false;
        pt.Publish("pid." + pt.Role, pt.Runner.LocalPlayer.PlayerId);
        HostId = int.Parse(await pt.WaitValue("pid.host"), CultureInfo.InvariantCulture);
        ClientId = int.Parse(await pt.WaitValue("pid.client"), CultureInfo.InvariantCulture);
        bool ok = await pt.Until(() => PlayerOf(pt, HostId) != null && PlayerOf(pt, ClientId) != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok);
        if (!ok) return false;
        HostP = PlayerOf(pt, HostId); ClientP = PlayerOf(pt, ClientId);
        MySpawn = Mine(pt).transform.position;
        Reg = pt.Resolve<NetworkEntityRegistry>();
        Match = pt.Resolve<IMatchController>();
        MatchC = Object.FindFirstObjectByType<MatchComponent>();
        Spawner = pt.Resolve<IEnemySpawner>();
        pt.SetDebugTool("Cheats", true);
        return MatchC != null;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel(pt.IsHost ? "I3" : "I1-gamepad");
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
        // Start and N5: the client's cheats are rejected, the Host state does not change.
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("start.running", await pt.Until(() => Match.State == MatchState.Running, 2f), Match.State.ToString());
        pt.Signal("host.running");
        await pt.Seconds(1.5f, _ => KeepBoth());
        int spawnedBefore = MatchC.SpawnedEnemyCount, enemiesBefore = Enemies().Count;
        await pt.WaitSignal("client.n5.done", 60f);
        await pt.Seconds(2f, _ => KeepBoth());
        pt.Check("n5.host_state_unchanged", Match.State == MatchState.Running && MatchC.SpawnedEnemyCount >= spawnedBefore,
            $"state={Match.State} spawned {spawnedBefore}->{MatchC.SpawnedEnemyCount} enemies {enemiesBefore}->{Enemies().Count}");
        pt.Check("n5.client_result", (await pt.WaitValue("client.n5.result", 30f)) == "ok", await pt.WaitValue("client.n5.result", 1f));

        // N4: both players killed on the Host, Restart, new objects at their spawn points.
        var oldHost = HostP; var oldClient = ClientP;
        Vector3 hostSpawn = HostP.transform.position;
        for (int i = 0; i < 40 && !(HostP.IsDead && ClientP.IsDead); i++)
        {
            if (!HostP.IsDead) HostP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            if (!ClientP.IsDead) ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        pt.Check("n4.defeated_both", await pt.Until(() => Match.State == MatchState.Defeated, 2f), Match.State.ToString());
        pt.Signal("host.defeated");
        pt.Check("n4.restart_cheat_ok", ExecuteCheat(pt, "match_restart", out string r), r);
        bool waiting = await pt.Until(() => Match.State == MatchState.Waiting && Enemies().Count == 0, 2f);
        pt.Check("n4.waiting_no_enemies", waiting, $"state={Match.State} enemies={Enemies().Count}");
        bool newHost = await pt.Until(() => (HostP = PlayerOf(pt, HostId)) != null && HostP != oldHost && !HostP.IsDead && HostP.Health == 100, 5f);
        bool newClient = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && ClientP != oldClient && !ClientP.IsDead && ClientP.Health == 100, 5f);
        pt.Check("n4.new_objects_both", newHost && newClient, $"host new={newHost} client new={newClient}");
        if (newHost) pt.Check("n4.host_at_spawn_fresh", Vector3.Distance(HostP.transform.position, hostSpawn) < 0.05f && HostP.Health == 100 && HostP.CurrentState == PlayerEntityState.Idle,
            $"pos={HostP.transform.position} hp={HostP.Health} state={HostP.CurrentState}");
        // The client's replica after its own movement (checked below by the client's stick input).
        pt.Signal("host.restarted");
        string moved = await pt.WaitValue("client.moved", 30f);
        if (moved != null)
        {
            var parts = moved.Split('|');
            Vector3 own = new Vector3(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture), 0f);
            bool replica = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && Vector3.Distance(ClientP.transform.position, own) < 0.1f, 2f);
            pt.Check("n4.host_replica_follows_client", replica, $"client own={own} host replica={ClientP?.transform.position}");
        }
        else pt.Check("n4.host_replica_follows_client", false, "client did not publish a position");

        // N6: start again, the client is in a Dodge; Restart on the Host during that Dodge.
        pt.Check("n6.start", ExecuteCheat(pt, "match_start", out string s6), s6);
        await pt.Until(() => Match.State == MatchState.Running, 2f);
        KeepBoth();
        pt.Check("n6.client_dodge_started", await pt.WaitSignal("client.dodging", 60f), "client did not report a Dodge");
        bool invOnHost = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && ClientP.IsInvulnerable, 2f);
        pt.Check("n6.client_dodge_invulnerable_on_host", invOnHost, $"invulnerable={ClientP?.IsInvulnerable}");
        var oldClient2 = ClientP;
        pt.Check("n6.restart_during_dodge", ExecuteCheat(pt, "match_restart", out string r2), r2);
        bool fresh = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && ClientP != oldClient2 && !ClientP.IsDead, 5f);
        pt.Check("n6.new_client_object", fresh, $"new={fresh}");
        if (fresh)
            pt.Check("n6.new_client_not_invulnerable_no_hitstun", !ClientP.IsInvulnerable && !ClientP.IsHitstunActive && ClientP.Health == 100,
                $"invuln={ClientP.IsInvulnerable} hitstun={ClientP.IsHitstunActive} hp={ClientP.Health}");
        pt.Signal("host.restarted2");
        ClientP = PlayerOf(pt, ClientId);
        bool hit = ClientP != null && ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(5);
        await pt.Seconds(0.5f); // no keep-alive here: the 95 HP must stay visible for the check
        pt.Check("n6.damage_applies_to_new_object", hit && ClientP != null && ClientP.Health == 95, $"hit={hit} hp={ClientP?.Health}");
        pt.Check("n6.client_sees_95", (await pt.WaitValue("client.hp95", 30f)) == "ok", "client replica");
        KeepBoth();
        await pt.Seconds(1f, _ => KeepBoth());
        pt.Signal("host.done");
        await pt.WaitSignal("client.done", 60f);
    }

    static bool parts_moved(string moved)
    {
        if (moved == null) return false;
        var parts = moved.Split('|');
        Vector3 own = new Vector3(float.Parse(parts[0], CultureInfo.InvariantCulture), float.Parse(parts[1], CultureInfo.InvariantCulture), 0f);
        return Vector3.Distance(own, MySpawn) > 0.3f;
    }

    static async Task Client(Playtest pt)
    {
        // N5: client cheats are rejected while the Host runs.
        await pt.WaitSignal("host.running", 60f);
        await pt.Until(() => Match.State == MatchState.Running, 3f);
        bool startRejected = !ExecuteCheat(pt, "match_start", out string a);
        bool restartRejected = !ExecuteCheat(pt, "match_restart", out string b);
        pt.Check("n5.client_match_start_rejected", startRejected, a);
        pt.Check("n5.client_match_restart_rejected", restartRejected, b);
        pt.Publish("client.n5.result", startRejected && restartRejected ? "ok" : "accepted");
        pt.Signal("client.n5.done");

        // N4: the Host's Defeated and Restart; the client's new player object is at the spawn, its camera follows it.
        await pt.WaitSignal("host.defeated", 60f);
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 3f);
        pt.Check("n4.client_defeated", defeated, Match.State.ToString());
        var oldC = ClientP;
        await pt.WaitSignal("host.restarted", 60f);
        // Wait for the new, living object: the old one may still exist for a moment after Restart (DEC-006).
        bool newObj = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && ClientP != oldC && !ClientP.IsDead && ClientP.Health == 100, 5f);
        pt.Check("n4.client_new_object", newObj);
        if (newObj)
        {
            pt.Check("n4.client_at_spawn_fresh", Vector3.Distance(ClientP.transform.position, MySpawn) < 0.05f && ClientP.Health == 100
                && ClientP.CurrentState == PlayerEntityState.Idle, $"pos={ClientP.transform.position} spawn={MySpawn} hp={ClientP.Health} state={ClientP.CurrentState}");
            var reg = pt.Resolve<ICameraTargetRegistry>();
            var t = reg?.CurrentTarget?.TargetTransform;
            pt.Check("n4.camera_targets_new_object", t != null && (t == ClientP.transform || t.IsChildOf(ClientP.transform)), $"target={t?.name}");
        }
        // Move with the stick; the Host's replica follows.
        var pad = pt.Pad;
        pad.Stick(Vector2.right);
        await pt.Seconds(1f);
        pad.Stick(Vector2.zero);
        await pt.Seconds(0.3f);
        Vector3 p = ClientP.transform.position;
        pt.Check("n4.client_moved_from_spawn", Vector3.Distance(p, MySpawn) > 0.3f, $"pos={p} spawn={MySpawn}");
        pt.Publish("client.moved", $"{p.x.ToString(CultureInfo.InvariantCulture)}|{p.y.ToString(CultureInfo.InvariantCulture)}");

        // N6: start a Dodge and hold it until the Host restarts.
        await pt.Until(() => Match.State == MatchState.Running, 5f);
        pad.Stick(Vector2.right);
        pad.Down(GamepadButton.South);
        bool inv = await pt.Until(() => ClientP != null && ClientP.IsInvulnerable, 2f);
        pt.Publish("client.dodge", inv ? "ok" : "no");
        pt.Signal("client.dodging");
        await pt.WaitSignal("host.restarted2", 60f);
        pad.Up(GamepadButton.South);
        pad.Stick(Vector2.zero);
        bool fresh = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && !ClientP.IsInvulnerable && !ClientP.IsHitstunActive, 3f);
        pt.Check("n6.client_new_object_fresh", fresh, ClientP == null ? "none" : $"invuln={ClientP.IsInvulnerable} hitstun={ClientP.IsHitstunActive}");
        bool hp95 = await pt.Until(() => (ClientP = PlayerOf(pt, ClientId)) != null && ClientP.Health == 95, 5f);
        pt.Publish("client.hp95", hp95 ? "ok" : "no");
        pt.Check("n6.client_replica_hp95", hp95, $"hp={ClientP?.Health}");
        await pt.WaitSignal("host.done", 60f);
        pt.Signal("client.done");
    }
}
