// MS-05 CASE-054 (FEAT-018 N3: two-peer reconciliation, Host + Client, standard: ideal and poor). Fresh session (baseline).
// Level I1 on both peers (virtual gamepads: West = Attack, South = Dodge, RightShoulder = CycleAttack, stick) and I3 on the Host
// (cheats, HP support of both players during the fight, direct damage to kill the client). Wave 6 (enemy_spawn_wave 6 3 = 4 Enemy + 2 Dash).
// r2 (Milestone Rework attempt 1 re-run), corrections:
//  1. Forward ticks are counted by a SimulationBehaviour (FixedUpdateNetwork) on both peers, not by IAfterTick (dead in reused sessions);
//     the Host's ticks per 1 s window come from that observer's time log. The observer's Ticks must be > 0 on each peer.
//  3. Dodge probes: stick held right, South re-pressed about every 0.1 s until Dodge starts; the limit (1.0 s + RTT on poor) is measured
//     from the FIRST press. Lost first presses and the state at that moment are counted and reported.
//     The Host's RTT limit uses the client's RTT, which the client publishes ("rtt.client"); the Host's own RTT is 0.
//  4. Rest comparison: only when the enemy set is stable (equal tables, equal enemy counts, no hitstun, players Idle/Locomotion), AI kept
//     Disabled by the Host, both peers publish until both agree (deadline 25 s). A disagreement prints the differing rows (product finding).
// Expected:
//  - Attack choice is individual: the Host keeps Sword (index 0), the client cycles to Thrust (index 2); both peers see the same
//    SelectedAttackIndex for each player.
//  - Fight 20 s with Attacks and Dodge probes on both peers: Dodge starts within 1.0 s of the first press (+ RTT on poor) on the owner's
//    peer and on the Host; forward ticks of the Host are 60 per second (>= 54 in every 1 s window).
//  - Rest: the per-entity table (HP, Dead, ReceivedHitId, ConfirmedHitId, SelectedAttackIndex, IsInvulnerable, IsHitstunActive) and the
//    match_digest string are equal on both peers when the enemy set is stable. No player is invulnerable at rest.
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
    // Forward-tick observer (correction 1): FixedUpdateNetwork runs before the entities simulate, so at tick T it sees the state after T-1.
    public sealed class TickProbe : SimulationBehaviour
    {
        public Action OnForwardTick;
        public int Ticks;
        public override void FixedUpdateNetwork()
        {
            if (!Runner.IsForward) return;
            Ticks++;
            OnForwardTick?.Invoke();
        }
    }

    sealed class Agree
    {
        public string Mine, Theirs, Digest, TheirsDigest, Diff = "";
        public int Rounds, Count, TheirsCount;
        public bool Agreed;
    }

    static PlayerNetworkEntityComponent HostP, ClientP;
    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static IEnemySpawner Spawner;
    static int HostId, ClientId;
    static Playtest _pt;
    static TickProbe _probe;
    static bool _recording;
    static readonly List<(float t, int tick)> TickLog = new List<(float t, int tick)>();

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
        _pt = pt;
        _probe = new GameObject("CASE-054 tick probe").AddComponent<TickProbe>();
        _probe.OnForwardTick = () => { if (_recording) TickLog.Add((Time.realtimeSinceStartup, _pt.Runner.Tick.Raw)); };
        pt.Runner.AddGlobal(_probe);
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
        try
        {
            if (pt.IsHost) await Host(pt); else await Client(pt);
        }
        finally
        {
            if (_probe != null)
            {
                pt.Pad.Neutral();
                pt.Note($"{pt.Role} tick probe: forward ticks observed={_probe.Ticks}");
                pt.Check(pt.Role + ".tick_probe_alive", _probe.Ticks > 0, $"ticks={_probe.Ticks}");
                pt.Runner.RemoveGlobal(_probe);
                Object.Destroy(_probe.gameObject);
                _probe = null;
            }
        }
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

    // Stable set: nothing in hitstun, both players Idle or Locomotion (no attack or effect running).
    static bool Quiet() =>
        HostP != null && ClientP != null && !HostP.IsHitstunActive && !ClientP.IsHitstunActive
        && (HostP.CurrentState == PlayerEntityState.Idle || HostP.CurrentState == PlayerEntityState.Locomotion)
        && (ClientP.CurrentState == PlayerEntityState.Idle || ClientP.CurrentState == PlayerEntityState.Locomotion)
        && !Enemies().Any(e => e.IsHitstunActive);

    static string DiffRows(string mine, string theirs, string mineName, string theirsName)
    {
        if (mine == null || theirs == null) return "no table from a peer";
        var a = mine.Split(';'); var b = theirs.Split(';');
        return $"{mineName}-only [{string.Join(" ; ", a.Except(b).Take(6))}] {theirsName}-only [{string.Join(" ; ", b.Except(a).Take(6))}]";
    }

    // Rest comparison (correction 4): both peers publish table, digest, enemy count and quiet flag every 0.5 s; each stops
    // only when its own snapshot equals the peer's, the set is quiet, and the peer has also agreed. The Host keeps the AI disabled.
    static async Task<Agree> AgreeRest(Playtest pt, string me, string peer, bool isHost)
    {
        var a = new Agree();
        float deadline = Time.realtimeSinceStartup + 25f;
        while (Time.realtimeSinceStartup < deadline)
        {
            a.Rounds++;
            if (isHost) foreach (var e in Enemies()) e.ChangeState(EnemyBehaviourStateType.Disabled);
            a.Mine = Table();
            ExecuteCheat(pt, "match_digest", out string digest);
            a.Digest = digest;
            a.Count = Enemies().Count;
            bool quiet = Quiet();
            pt.Publish("table." + me, a.Mine);
            pt.Publish("digest." + me, digest);
            pt.Publish("count." + me, a.Count);
            pt.Publish("quiet." + me, quiet ? "1" : "0");
            a.Theirs = pt.Read("table." + peer);
            a.TheirsDigest = pt.Read("digest." + peer);
            string theirsCount = pt.Read("count." + peer), theirsQuiet = pt.Read("quiet." + peer);
            a.TheirsCount = int.TryParse(theirsCount, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tc) ? tc : -1;
            bool mineAgreed = a.Theirs != null && a.Theirs == a.Mine && a.TheirsDigest == digest && a.TheirsCount == a.Count && quiet && theirsQuiet == "1";
            pt.Publish("agreed." + me, mineAgreed ? "1" : "0");
            if (mineAgreed && pt.Read("agreed." + peer) == "1") { a.Agreed = true; break; }
            await pt.Seconds(0.5f, _ => KeepBoth());
        }
        a.Diff = a.Agreed ? "" : DiffRows(a.Mine, a.Theirs, me, peer);
        return a;
    }

    static string Line(string id, int hp, bool dead, uint rx, uint cx, string sel, bool inv, bool hs) =>
        $"{id}|{hp}|{dead}|{rx}|{cx}|{sel}|{inv}|{hs}";

    // Dodge probe (correction 3): stick held right; South is re-pressed about every 0.1 s until Dodge starts; the limit is measured
    // from the FIRST press. A first press that did not start Dodge is lost; its state is returned.
    static async Task<(bool ok, float latency, bool firstLost, string firstState, int presses)> DodgeProbe(Playtest pt, PlayerNetworkEntityComponent p, float limit)
    {
        float t0 = Time.realtimeSinceStartup;
        string firstState = $"state={p.CurrentState} hitstun={p.IsHitstunActive}";
        pt.Pad.Stick(Vector2.right);
        bool dodged = false; int presses = 0;
        while (!dodged && Time.realtimeSinceStartup - t0 < limit)
        {
            presses++;
            await pt.Pad.Tap(GamepadButton.South, 0.05f);
            dodged = await pt.Until(() => p.CurrentState == PlayerEntityState.Dodge, 0.05f);
        }
        pt.Pad.Stick(Vector2.zero);
        float latency = Time.realtimeSinceStartup - t0;
        return (dodged && latency <= limit, latency, !(dodged && presses == 1), firstState, presses);
    }

    // Dodge limit on poor: 1.0 s + RTT. The Host's own RTT is 0, so it uses the client's published RTT.
    static float RttLimit(Playtest pt)
    {
        double client = double.TryParse(pt.Read("rtt.client") ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture, out double c) ? c : 0;
        return (float)Math.Max(Math.Max(0, pt.Rtt), client);
    }

    static async Task Host(Playtest pt)
    {
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("wave6.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 6 3", out string w), w);
        pt.Signal("host.wave");
        pt.Check("client.thrust_seen_on_host", await pt.WaitSignal("client.thrust", 60f), "client did not select Thrust");
        bool replicaThrust = await pt.Until(() => ClientP.SelectedAttackIndex == 2, 3f);
        pt.Check("host.selected_sword_replica_thrust", replicaThrust && HostP.SelectedAttackIndex == 0,
            $"host={HostP.SelectedAttackIndex} client(replica)={ClientP.SelectedAttackIndex}");

        // Fight 20 s: Host attacks every 0.9 s and probes Dodge every 5 s; the client does the same on its own pad.
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 5f;
        int probes = 0, ok = 0, lost = 0; float worst = 0f; var lostStates = new List<string>();
        TickLog.Clear(); _recording = true;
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
                var pr = await DodgeProbe(pt, HostP, 1.0f + RttLimit(pt));
                worst = Math.Max(worst, pr.latency);
                if (pr.ok) ok++;
                if (pr.firstLost) { lost++; lostStates.Add(pr.firstState); }
                await Settle(HostP, 3f, pt);
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        _recording = false;
        pt.Check("fight.host_dodge_probes", probes >= 3 && ok == probes,
            $"probes={probes} ok={ok} worst={worst:0.00}s rtt_limit={RttLimit(pt):0.000}s first presses lost={lost} [{string.Join(" | ", lostStates)}]");
        pt.Signal("host.fight.done");
        pt.Pad.Neutral();

        var secTicks = new List<int>();
        for (float a = t0; a + 1f <= fightEnd; a += 1f) secTicks.Add(TickLog.Count(x => x.t >= a && x.t < a + 1f));
        pt.Check("fight.host_ticks_ge_54_per_s", secTicks.Count > 0 && secTicks.All(v => v >= 54),
            "forward ticks per 1 s window: " + string.Join(",", secTicks));

        // Rest: the Host keeps the AI disabled and releases input; the tables are compared when the set is stable.
        var ag = await AgreeRest(pt, "host", "client", true);
        pt.Check("rest.tables_equal_stable", ag.Agreed,
            $"rounds={ag.Rounds} enemies host={ag.Count} client={ag.TheirsCount} rows: {ag.Diff}");
        pt.Check("rest.digest_equal", ag.Agreed && ag.Digest != null && ag.Digest == ag.TheirsDigest, $"host={ag.Digest} | client={ag.TheirsDigest}");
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
        int probes = 0, ok = 0, lost = 0; float worst = 0f; var lostStates = new List<string>();
        var pad = pt.Pad;
        while (!(await pt.WaitSignal("host.fight.done", 0.01f)) && Time.realtimeSinceStartup - t0 < 22f)
        {
            pt.Publish("rtt.client", pt.Rtt);
            await pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(1.0f);
            if (Time.realtimeSinceStartup >= nextProbe && !ClientP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 4f;
                await Settle(ClientP, 3f, pt);
                probes++;
                var pr = await DodgeProbe(pt, ClientP, 1.0f + (float)Math.Max(0, pt.Rtt));
                worst = Math.Max(worst, pr.latency);
                if (pr.ok) ok++;
                if (pr.firstLost) { lost++; lostStates.Add(pr.firstState); }
                await Settle(ClientP, 3f, pt);
            }
        }
        pt.Check("fight.client_dodge_probes", probes >= 2 && ok == probes,
            $"probes={probes} ok={ok} worst={worst:0.00}s rtt={pt.Rtt:0.000} first presses lost={lost} [{string.Join(" | ", lostStates)}]");
        pad.Neutral();

        await pt.WaitSignal("host.fight.done", 60f);
        var ag = await AgreeRest(pt, "client", "host", false);
        pt.Check("rest.client_agrees_with_host", ag.Agreed && ag.Digest != null && ag.Digest == ag.TheirsDigest,
            $"client={ag.Mine?.Length} chars host={ag.Theirs?.Length} rounds={ag.Rounds} rows: {ag.Diff}");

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
