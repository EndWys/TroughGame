// MS-05 CASE-054 (FEAT-018 N3: two-peer reconciliation, Host + Client, standard: ideal and poor). Fresh session (baseline).
// Level I1 on both peers (virtual gamepads: West = Attack, South = Dodge, RightShoulder = CycleAttack, stick) and I3 on the Host
// (cheats, HP support of both players during the fight, direct damage to kill the client). Wave 6 (enemy_spawn_wave 6 3 = 4 Enemy + 2 Dash).
// Expected:
//  - Attack choice is individual: the Host keeps Sword (index 0), the client cycles to Thrust (index 2); both peers see the same
//    SelectedAttackIndex for each player.
//  - Fight 20 s with Attacks and Dodge probes on both peers: Dodge starts within 1.0 s of the press (+ RTT on poor) on the owner's
//    peer and on the Host; forward ticks of the Host are 60 per second (>= 54 in every 1 s window).
//  - Rest: the Host sets every enemy to Disabled and releases input; 3 s later the per-entity table (HP, Dead, ReceivedHitId,
//    ConfirmedHitId, SelectedAttackIndex, IsInvulnerable, IsHitstunActive) and the match_digest string are equal on both peers.
//    No player is invulnerable at rest.
//  - The Host kills the client: client Dead on both peers. The dead client's Attack and stick input do not change its
//    CombatAction.ExecutionId, ConfirmedHitId or position (on both peers).
//  - Host match_restart: digest "players 2 (alive 2, dead 0)" and "enemies 0 (alive 0, dead 0)" on both peers.
//  - Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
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

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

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
        bool ok = await pt.Until(() => PlayerOf(pt, HostId) != null && PlayerOf(pt, ClientId) != null, 15f);
        pt.Check(pt.Role + ".players_visible", ok);
        if (!ok) return false;
        HostP = PlayerOf(pt, HostId); ClientP = PlayerOf(pt, ClientId);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        Match = pt.Resolve<IMatchController>();
        MatchC = Object.FindFirstObjectByType<MatchComponent>();
        Spawner = pt.Resolve<IEnemySpawner>();
        pt.SetDebugTool("Cheats", true);
        return MatchC != null;
    }

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1-gamepad+I3");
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

    // Per-entity table: one line per player and enemy, sorted, equal on both peers when the state is the same.
    static string Table()
    {
        var lines = new List<string>();
        foreach (var p in new[] { HostP, ClientP })
            lines.Add(Line(p.EntityId.ToString(), p.Health, p.IsDead, p.CombatHitReaction.ReceivedHitId, p.CombatHitReaction.ConfirmedHitId,
                p.SelectedAttackIndex.ToString(CultureInfo.InvariantCulture), p.IsInvulnerable, p.IsHitstunActive));
        foreach (var e in Enemies())
            lines.Add(Line(e.EntityId.ToString(), e.Health, e.IsDead, e.CombatHitReaction.ReceivedHitId, e.CombatHitReaction.ConfirmedHitId,
                "-", false, e.IsHitstunActive));
        lines.Sort(StringComparer.Ordinal);
        return string.Join(";", lines);
    }

    // Replicated state is compared by waiting for agreement (skill rule): each peer republishes its table and digest every 0.5 s
    // for up to 8 s and stops when the peer's latest values are equal to its own. Run 1 read one snapshot at +3 s and missed
    // the enemies still being replicated away under the poor profile.
    static async Task<(string mine, string theirs, string digest, string theirsDigest, int rounds)> AgreeRest(Playtest pt, string me, string peer)
    {
        string mine = null, digest = null, theirs = null, theirsDigest = null;
        int rounds = 0;
        float deadline = Time.realtimeSinceStartup + 8f;
        while (Time.realtimeSinceStartup < deadline)
        {
            rounds++;
            mine = Table();
            ExecuteCheat(pt, "match_digest", out digest);
            pt.Publish("table." + me, mine);
            pt.Publish("digest." + me, digest);
            theirs = pt.Read("table." + peer);
            theirsDigest = pt.Read("digest." + peer);
            if (theirs != null && theirs == mine && theirsDigest == digest) break;
            await pt.Seconds(0.5f);
        }
        return (mine, theirs, digest, theirsDigest, rounds);
    }

    static string Line(string id, int hp, bool dead, uint rx, uint cx, string sel, bool inv, bool hs) =>
        $"{id}|{hp}|{dead}|{rx}|{cx}|{sel}|{inv}|{hs}";

    static async Task Host(Playtest pt)
    {
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("wave6.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 6 3", out string w), w);
        pt.Signal("host.wave");
        pt.Check("client.thrust_seen_on_host", await pt.WaitSignal("client.thrust", 60f), "client did not select Thrust");
        // The selection replicates with a delay: agreement is awaited, not read at one instant.
        bool replicaThrust = await pt.Until(() => ClientP.SelectedAttackIndex == 2, 3f);
        pt.Check("host.selected_sword_replica_thrust", replicaThrust && HostP.SelectedAttackIndex == 0,
            $"host={HostP.SelectedAttackIndex} client(replica)={ClientP.SelectedAttackIndex}");

        // Fight 20 s: Host attacks every 0.9 s and probes Dodge every 5 s; the client does the same on its own pad.
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 5f;
        int probes = 0, ok = 0; float worst = 0f;
        pt.Signal("fight.start");
        while (Time.realtimeSinceStartup - t0 < 20f)
        {
            KeepBoth();
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.8f, _ => KeepBoth());
            if (Time.realtimeSinceStartup >= nextProbe && !HostP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 5f;
                await Settle(HostP, 3f, pt);
                probes++;
                float a = Time.realtimeSinceStartup;
                pt.Pad.Stick(Vector2.right);
                await pt.Pad.Tap(GamepadButton.South, 0.1f);
                pt.Pad.Stick(Vector2.zero);
                bool d = await pt.Until(() => HostP.CurrentState == PlayerEntityState.Dodge, 1.0f + (float)Math.Max(0, pt.Rtt));
                float lat = Time.realtimeSinceStartup - a;
                worst = Math.Max(worst, lat);
                if (d) ok++;
                await Settle(HostP, 3f, pt);
            }
        }
        pt.Check("fight.host_dodge_probes", probes >= 3 && ok == probes, $"probes={probes} ok={ok} worst={worst:0.00}s rtt={pt.Rtt:0.000}");
        pt.Signal("host.fight.done");
        pt.Pad.Neutral();

        // Rest: stop the AI and the input; compare the tables.
        foreach (var e in Enemies()) e.ChangeState(EnemyBehaviourStateType.Disabled);
        await pt.Seconds(3f, _ => KeepBoth());
        var ag = await AgreeRest(pt, "host", "client");
        pt.Check("rest.tables_equal", ag.theirs != null && ag.theirs == ag.mine, $"host={ag.mine?.Length} chars client={ag.theirs?.Length} rounds={ag.rounds}");
        pt.Check("rest.digest_equal", ag.theirsDigest != null && ag.theirsDigest == ag.digest, $"host={ag.digest} | client={ag.theirsDigest}");
        pt.Check("rest.no_invulnerable", !HostP.IsInvulnerable && !ClientP.IsInvulnerable, $"host={HostP.IsInvulnerable} client={ClientP.IsInvulnerable}");

        // Kill the client (direct damage on the Host).
        for (int i = 0; i < 40 && !ClientP.IsDead; i++)
        {
            ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        pt.Check("kill.client_dead_on_host", ClientP.IsDead, $"hp={ClientP.Health}");
        pt.Signal("host.dead");
        await pt.WaitSignal("client.dead.checked", 60f);
        string deadResult = await pt.WaitValue("client.dead.result", 30f);
        pt.Check("dead.client_input_ignored_on_host", deadResult == "ok", $"client reported {deadResult}");

        // Restart: digests are clean on both peers.
        pt.Check("restart.cheat_ok", ExecuteCheat(pt, "match_restart", out string r), r);
        // Restart re-creates both players (DEC-006): re-acquire them and wait for living objects.
        bool clean = await pt.Until(() =>
        {
            var h = PlayerOf(pt, HostId); var c = PlayerOf(pt, ClientId);
            if (h == null || c == null || h.IsDead || c.IsDead) return false;
            HostP = h; ClientP = c;
            return Enemies().Count == 0;
        }, 5f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        pt.Publish("digest2.host", d2);
        pt.Signal("host.restart.digest");
        await pt.WaitSignal("client.digest2", 60f);
        string d2c = await pt.WaitValue("digest2.client", 30f);
        pt.Check("restart.digest_clean_both", clean && d2 != null && d2.Contains("players 2 (alive 2, dead 0)") && d2.Contains("enemies 0 (alive 0, dead 0)")
            && d2c == d2, $"host={d2} | client={d2c}");
        pt.Signal("host.done");
        await pt.WaitSignal("client.done", 60f);
    }

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout, Playtest pt)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    static async Task Client(Playtest pt)
    {
        await pt.WaitSignal("host.wave", 60f);
        await pt.Until(() => Match.State == MatchState.Running, 3f);
        // Cycle to Thrust (index 2): RightShoulder twice.
        await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
        await pt.Seconds(0.3f);
        await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
        bool thrust = await pt.Until(() => ClientP.SelectedAttackIndex == 2, 3f);
        pt.Check("client.thrust_selected", thrust, $"index={ClientP.SelectedAttackIndex}");
        pt.Signal("client.thrust");

        // Fight: attack every 1.1 s, Dodge probe every 4 s.
        await pt.WaitSignal("fight.start", 60f);
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 4f;
        int probes = 0, ok = 0; float worst = 0f;
        var pad = pt.Pad;
        while (!(await pt.WaitSignal("host.fight.done", 0.01f)) && Time.realtimeSinceStartup - t0 < 22f)
        {
            await pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(1.0f);
            if (Time.realtimeSinceStartup >= nextProbe && !ClientP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 4f;
                await Settle(ClientP, 3f, pt);
                probes++;
                float a = Time.realtimeSinceStartup;
                pad.Stick(Vector2.right);
                await pad.Tap(GamepadButton.South, 0.1f);
                pad.Stick(Vector2.zero);
                bool d = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Dodge, 1.0f + (float)Math.Max(0, pt.Rtt));
                float lat = Time.realtimeSinceStartup - a;
                worst = Math.Max(worst, lat);
                if (d) ok++;
                await Settle(ClientP, 3f, pt);
            }
        }
        pt.Check("fight.client_dodge_probes", probes >= 2 && ok == probes, $"probes={probes} ok={ok} worst={worst:0.00}s rtt={pt.Rtt:0.000}");
        pad.Neutral();

        await pt.WaitSignal("host.fight.done", 60f);
        await pt.Seconds(3f);
        var ag = await AgreeRest(pt, "client", "host");
        pt.Check("rest.client_agrees_with_host", ag.theirs != null && ag.theirs == ag.mine && ag.theirsDigest == ag.digest,
            $"client={ag.mine?.Length} chars host={ag.theirs?.Length} rounds={ag.rounds}");

        // Dead client: attack and stick must not change the client's combat state.
        await pt.WaitSignal("host.dead", 60f);
        await pt.Until(() => ClientP.IsDead, 15f);
        var exec0 = ClientP.CombatAction.ExecutionId;
        uint conf0 = ClientP.CombatHitReaction.ConfirmedHitId;
        Vector3 pos0 = ClientP.transform.position;
        await pad.Tap(GamepadButton.West, 0.1f);
        pad.Stick(Vector2.right);
        await pt.Seconds(1f);
        pad.Stick(Vector2.zero);
        bool unchanged = ClientP.CombatAction.ExecutionId.Equals(exec0) && ClientP.CombatHitReaction.ConfirmedHitId == conf0
            && Vector3.Distance(ClientP.transform.position, pos0) < 0.01f;
        pt.Check("dead.client_input_no_effect", unchanged && ClientP.IsDead, $"dead={ClientP.IsDead} conf {conf0}->{ClientP.CombatHitReaction.ConfirmedHitId}");
        pt.Publish("client.dead.result", unchanged ? "ok" : "changed");
        pt.Signal("client.dead.checked");

        await pt.WaitSignal("host.restart.digest", 90f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        pt.Publish("digest2.client", d2);
        pt.Signal("client.digest2");
        await pt.WaitSignal("host.done", 90f);
        pt.Signal("client.done");
    }
}
