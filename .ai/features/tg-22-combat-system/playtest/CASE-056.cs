// MS-05 CASE-056 (FEAT-018 N5: two-peer mass combat, Host + Client, standard: ideal and poor; DEC-008 P-2, P-4..P-7). Fresh session.
// Level I1 on both peers (virtual gamepads: RightShoulder -> Spin, West = Attack, South = Dodge, stick) and I3 on the Host (wave, HP
// support of both players from the wave on, direct damage to kill both, Restart). Each peer writes <evidence>/<role>/perf.json.
// Ticks are read from the Runner tick number per rendered frame (no per-tick observer: in the network sessions it did not run).
// Expected:
//  - enemy_spawn_wave 24 3 on the Host: 24 enemies on both peers (8 Dash); both players select Spin (index 1) and see each other's index.
//  - 30 s fight: both players attack every ~0.7 s and probe Dodge every 3 s (Dodge starts within 1.0 s + RTT of the press).
//    F1: no rendered frame > 250 ms on either peer during the fight. F2: Host tick count >= 54 in every 1 s window (ticks 60/s).
//    H3: at the end of the fight each enemy's HP = max(0, 50 - 8 * hits since the wave) (Host; Spin = 8 damage).
//  - Rest (Host disables the AI, 3 s): the per-entity table and the match_digest are equal on both peers.
//  - Defeat of both players on the Host: Defeated on both; the Host window IsOpen and IsDrawn; the client window not drawn; no growth
//    of spawned or enemy counts for 8 s on either peer.
//  - Host match_restart under load: enemies 0 on both; digest "players 2 (alive 2, dead 0)" and "enemies 0 (alive 0, dead 0)" on both.
//  - Not verified by this case: per-tick hitstun run/gap (C1, C2) and per-tick hit uniqueness (H1); they need a tick observer that
//    did not run in the network session (see the case notes). Perf numbers are recorded; P-7 thresholds are attention-only.
//  - Console clean on both peers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
    static readonly List<float> FrameDt = new List<float>(), FrameAt = new List<float>(), FrameTick = new List<float>();
    static NetworkRunner _runnerForTicks;
    static PlayerNetworkEntityComponent HostP, ClientP;
    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static IEnemySpawner Spawner;
    static MatchWindowComponent Window;
    static int HostId, ClientId;

    static void OnFrame()
    {
        FrameDt.Add(Time.unscaledDeltaTime);
        FrameAt.Add(Time.realtimeSinceStartup);
        FrameTick.Add(_runnerForTicks != null && _runnerForTicks.IsRunning ? _runnerForTicks.Tick.Raw : 0);
    }

    static List<EnemyNetworkEntityComponent> Enemies() =>
        Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) => pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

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

    static async Task Settle(PlayerNetworkEntityComponent p, float timeout)
    {
        float deadline = Time.realtimeSinceStartup + timeout;
        while (Time.realtimeSinceStartup < deadline &&
               !((p.CurrentState == PlayerEntityState.Idle || p.CurrentState == PlayerEntityState.Locomotion) && !p.IsInvulnerable && !p.IsHitstunActive))
            await Playtest.NextFrame();
    }

    static float TickAt(float t)
    {
        for (int i = 0; i < FrameAt.Count; i++) if (FrameAt[i] >= t) return FrameTick[i];
        return FrameTick.Count > 0 ? FrameTick[FrameTick.Count - 1] : 0f;
    }

    static string Table()
    {
        var lines = new List<string>();
        foreach (var p in new[] { HostP, ClientP })
            lines.Add($"{p.EntityId}|{p.Health}|{p.IsDead}|{p.CombatHitReaction.ReceivedHitId}|{p.CombatHitReaction.ConfirmedHitId}|{p.SelectedAttackIndex}|{p.IsInvulnerable}|{p.IsHitstunActive}");
        foreach (var e in Enemies())
            lines.Add($"{e.EntityId}|{e.Health}|{e.IsDead}|{e.CombatHitReaction.ReceivedHitId}|{e.CombatHitReaction.ConfirmedHitId}|-|false|{e.IsHitstunActive}");
        lines.Sort(StringComparer.Ordinal);
        return string.Join(";", lines);
    }

    static void WritePerf(Playtest pt, float fightStart, float fightEnd)
    {
        var idx = Enumerable.Range(0, FrameDt.Count).Where(i => FrameAt[i] >= fightStart && FrameAt[i] <= fightEnd).ToList();
        var dts = idx.Select(i => FrameDt[i]).OrderBy(d => d).ToList();
        float P(double q) => dts.Count == 0 ? -1f : dts[Math.Max(0, Math.Min(dts.Count - 1, (int)Math.Ceiling(q * dts.Count) - 1))];
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"case\": \"CASE-056\", \"role\": \"{pt.Role}\", \"network_profile\": \"{pt.NetworkProfile}\",\n");
        sb.Append($"  \"frame_ms\": {{ \"p50\": {P(0.5) * 1000:0.###}, \"p95\": {P(0.95) * 1000:0.###}, \"p99\": {P(0.99) * 1000:0.###}, \"max\": {(dts.Count > 0 ? dts.Last() * 1000 : -1):0.###} }},\n");
        sb.Append($"  \"frames_over_50ms\": {dts.Count(d => d > 0.05f)}, \"frames_over_100ms\": {dts.Count(d => d > 0.1f)}, \"frames_over_250ms\": {dts.Count(d => d > 0.25f)},\n");
        sb.Append("  \"gc\": \"not sampled in this case (CASE-051 records GC)\",\n");
        sb.Append("  \"fusion_statistics\": \"not sampled in this case\"\n");
        sb.Append("}\n");
        string dir = Path.Combine(pt.EvidenceDirectory, pt.Role);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "perf.json"), sb.ToString(), Encoding.UTF8);
        pt.Note("perf.json " + Path.Combine(dir, "perf.json") + " frames=" + dts.Count);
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
        Window = Object.FindFirstObjectByType<MatchWindowComponent>();
        pt.SetDebugTool("Cheats", true);
        return MatchC != null && Window != null;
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
        _runnerForTicks = pt.Runner;
        Application.onBeforeRender += OnFrame;
        float fightStart = -1f, fightEnd = -1f;
        try
        {
            if (pt.IsHost) await Host(pt, (s, e) => { fightStart = s; fightEnd = e; });
            else await Client(pt, (s, e) => { fightStart = s; fightEnd = e; });
        }
        finally
        {
            Application.onBeforeRender -= OnFrame;
            if (fightEnd > fightStart && fightStart > 0f) WritePerf(pt, fightStart, fightEnd);
            pt.Pad.Neutral();
        }
        pt.Check(pt.Role + ".console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static async Task Host(Playtest pt, Action<float, float> fight)
    {
        pt.Check("start.host", ExecuteCheat(pt, "match_start", out string s), s);
        pt.Check("wave24.cheat_ok", ExecuteCheat(pt, "enemy_spawn_wave 24 3", out string w), w);
        pt.Signal("wave");
        bool twentyFour = await pt.Until(() => { KeepBoth(); return Enemies().Count == 24; }, 3f);
        pt.Check("wave24.host_24", twentyFour, $"enemies={Enemies().Count}");
        foreach (var e in Enemies()) hpAtWave[e.EntityId.ToString()] = (e.Health, e.CombatHitReaction.ReceivedHitId);
        pt.Check("spin.client_done", await pt.WaitSignal("client.spin", 60f), "client did not select Spin");
        bool spin = false;
        for (int i = 0; i < 2 && !spin; i++)
        {
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            spin = await pt.Until(() => HostP.SelectedAttackIndex == 1 && ClientP.SelectedAttackIndex == 1, 2f);
        }
        pt.Check("spin.both_selected_replica", spin, $"host={HostP.SelectedAttackIndex} client(replica)={ClientP.SelectedAttackIndex}");

        // Fight 30 s: both attack and probe Dodge on their own pads; HP support on the Host from the wave on.
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 3f;
        pt.Signal("fight.go");
        int probes = 0, ok = 0; float worst = 0f;
        while (Time.realtimeSinceStartup - t0 < 30f)
        {
            KeepBoth();
            await pt.Pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f, _ => KeepBoth());
            if (Time.realtimeSinceStartup >= nextProbe && !HostP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 3f;
                await Settle(HostP, 3f);
                probes++;
                float a = Time.realtimeSinceStartup;
                pt.Pad.Stick(Vector2.right);
                await pt.Pad.Tap(GamepadButton.South, 0.1f);
                pt.Pad.Stick(Vector2.zero);
                bool d = await pt.Until(() => HostP.CurrentState == PlayerEntityState.Dodge, 1.0f + (float)Math.Max(0, pt.Rtt));
                worst = Math.Max(worst, Time.realtimeSinceStartup - a);
                if (d) ok++;
                await Settle(HostP, 3f);
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        fight(t0, fightEnd);
        pt.Signal("host.fight.done");
        pt.Pad.Neutral();

        float hostMax = FrameDt.Where((d, i) => FrameAt[i] >= t0 && FrameAt[i] <= fightEnd).DefaultIfEmpty(0f).Max();
        pt.Check("fight.host_max_frame_250ms", hostMax <= 0.25f, $"max={hostMax * 1000:0.0} ms");
        pt.Check("fight.dodge_probes_host", probes >= 5 && ok == probes, $"probes={probes} ok={ok} worst={worst:0.00}s rtt={pt.Rtt:0.000}");
        var clientFight = (await pt.WaitValue("client.fight", 60f) ?? "").Split('|');
        pt.Check("fight.client_summary", clientFight.Length == 3 && clientFight[1] == "ok" && float.TryParse(clientFight[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float cMax) && cMax <= 0.25f,
            string.Join("|", clientFight));
        var secTicks = new List<float>();
        for (float a = t0 + 1f; a + 1f <= fightEnd; a += 1f) secTicks.Add(TickAt(a + 1f) - TickAt(a));
        pt.Check("fight.host_ticks_ge_54_per_s", secTicks.Count > 0 && secTicks.All(v => v >= 54f), "per second: " + string.Join(",", secTicks));

        // H3: enemy HP against the hits received since the wave (Spin = 8 damage, 50 HP at spawn).
        int hit = 0; var bad = new List<string>();
        foreach (var e in Enemies())
        {
            if (!hpAtWave.TryGetValue(e.EntityId.ToString(), out var b)) continue;
            int n = (int)(e.CombatHitReaction.ReceivedHitId - b.rx);
            if (n > 0) hit++;
            if (e.Health != Math.Max(0, b.hp - 8 * n)) bad.Add($"{e.EntityId}:{e.Health}");
        }
        pt.Check("fight.enemy_hp_formula_H3", hit > 0 && bad.Count == 0, $"hit enemies={hit} mismatches={string.Join(",", bad.Take(5))}");

        // Rest: AI off, compare tables.
        foreach (var e in Enemies()) e.ChangeState(EnemyBehaviourStateType.Disabled);
        await pt.Seconds(3f, _ => KeepBoth());
        string mine = Table(); ExecuteCheat(pt, "match_digest", out string digest);
        pt.Publish("table.host", mine); pt.Publish("digest.host", digest);
        string theirs = await pt.WaitValue("table.client", 60f), theirsDigest = await pt.WaitValue("digest.client", 30f);
        pt.Check("rest.tables_equal", theirs == mine, $"host={mine.Length} client={theirs?.Length}");
        pt.Check("rest.digest_equal", digest != null && digest == theirsDigest, $"host={digest} | client={theirsDigest}");

        // Defeat both on the Host.
        for (int i = 0; i < 40 && !(HostP.IsDead && ClientP.IsDead); i++)
        {
            if (!HostP.IsDead) HostP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            if (!ClientP.IsDead) ClientP.GetComponentInChildren<CombatHurtboxComponent>().TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 2f);
        bool drawn = await pt.Until(() => Window.IsDrawn, 2f);
        pt.Check("defeat.host_state_window", defeated && drawn && Window.IsOpen, $"state={Match.State} open={Window.IsOpen} drawn={Window.IsDrawn}");
        pt.Signal("host.defeated");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        pt.Check("defeat.host_no_growth_8s", MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Check("defeat.client_no_growth_8s", (await pt.WaitValue("client.noGrowth", 30f)) == "ok", "client report");

        // Restart under load; the players are re-created (DEC-006).
        pt.Check("restart.cheat_ok", ExecuteCheat(pt, "match_restart", out string r), r);
        bool clean = await pt.Until(() =>
        {
            var h = PlayerOf(pt, HostId); var c = PlayerOf(pt, ClientId);
            if (h == null || c == null || h.IsDead || c.IsDead) return false;
            HostP = h; ClientP = c;
            return Enemies().Count == 0 && Match.State == MatchState.Waiting;
        }, 5f);
        pt.Check("restart.enemies_0_players_alive", clean, $"enemies={Enemies().Count} state={Match.State}");
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        pt.Publish("digest2.host", d2);
        pt.Signal("host.restart.digest");
        await pt.WaitSignal("client.digest2", 60f);
        string d2c = await pt.WaitValue("digest2.client", 30f);
        pt.Check("restart.digest_clean_both", d2 != null && d2 == d2c && d2.Contains("players 2 (alive 2, dead 0)") && d2.Contains("enemies 0 (alive 0, dead 0)"),
            $"host={d2} | client={d2c}");
        pt.Signal("host.done");
        await pt.WaitSignal("client.done", 60f);
    }

    static readonly Dictionary<string, (int hp, uint rx)> hpAtWave = new Dictionary<string, (int hp, uint rx)>();

    static async Task Client(Playtest pt, Action<float, float> fight)
    {
        await pt.WaitSignal("wave", 60f);
        bool count = await pt.Until(() => Enemies().Count == 24, 5f);
        pt.Check("wave24.client_24", count, $"enemies={Enemies().Count}");
        await pt.Until(() => Match.State == MatchState.Running, 3f);
        await pt.Seconds(0.5f);
        bool spin = false;
        for (int i = 0; i < 2 && !spin; i++)
        {
            await pt.Pad.Tap(GamepadButton.RightShoulder, 0.1f);
            spin = await pt.Until(() => ClientP.SelectedAttackIndex == 1, 2f);
        }
        pt.Check("spin.client_selected", spin, $"index={ClientP.SelectedAttackIndex}");
        pt.Signal("client.spin");

        await pt.WaitSignal("fight.go", 60f);
        float t0 = Time.realtimeSinceStartup, nextProbe = t0 + 3f;
        int probes = 0, ok = 0; float worst = 0f;
        var pad = pt.Pad;
        while (Time.realtimeSinceStartup - t0 < 30f)
        {
            await pad.Tap(GamepadButton.West, 0.1f);
            await pt.Seconds(0.6f);
            if (Time.realtimeSinceStartup >= nextProbe && !ClientP.IsDead)
            {
                nextProbe = Time.realtimeSinceStartup + 3f;
                await Settle(ClientP, 3f);
                probes++;
                float a = Time.realtimeSinceStartup;
                pad.Stick(Vector2.right);
                await pad.Tap(GamepadButton.South, 0.1f);
                pad.Stick(Vector2.zero);
                bool d = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Dodge, 1.0f + (float)Math.Max(0, pt.Rtt));
                worst = Math.Max(worst, Time.realtimeSinceStartup - a);
                if (d) ok++;
                await Settle(ClientP, 3f);
            }
        }
        float fightEnd = Time.realtimeSinceStartup;
        fight(t0, fightEnd);
        float cMax = FrameDt.Where((d, i) => FrameAt[i] >= t0 && FrameAt[i] <= fightEnd).DefaultIfEmpty(0f).Max();
        bool okProbes = probes >= 5 && ok == probes;
        pt.Publish("client.fight", $"{cMax.ToString("0.####", CultureInfo.InvariantCulture)}|{(okProbes ? "ok" : "fail")}|{worst.ToString("0.00", CultureInfo.InvariantCulture)}");
        pt.Check("fight.client_max_frame_250ms", cMax <= 0.25f, $"max={cMax * 1000:0.0} ms");
        pt.Check("fight.client_dodge_probes", okProbes, $"probes={probes} ok={ok} worst={worst:0.00}s");
        pad.Neutral();

        await pt.WaitSignal("host.fight.done", 60f);
        await pt.Seconds(3f);
        pt.Publish("table.client", Table());
        ExecuteCheat(pt, "match_digest", out string digest);
        pt.Publish("digest.client", digest);

        await pt.WaitSignal("host.defeated", 60f);
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 3f);
        pt.Check("defeat.client_state_window", defeated && !Window.IsDrawn, $"state={Match.State} window drawn={Window.IsDrawn}");
        int sp0 = MatchC.SpawnedEnemyCount, en0 = Enemies().Count;
        await pt.Seconds(8f);
        bool noGrowth = MatchC.SpawnedEnemyCount == sp0 && Enemies().Count <= en0;
        pt.Check("defeat.client_no_growth_8s", noGrowth, $"spawned {sp0}->{MatchC.SpawnedEnemyCount} enemies {en0}->{Enemies().Count}");
        pt.Publish("client.noGrowth", noGrowth ? "ok" : "fail");

        await pt.WaitSignal("host.restart.digest", 60f);
        await pt.Seconds(1f);
        ExecuteCheat(pt, "match_digest", out string d2);
        pt.Publish("digest2.client", d2);
        pt.Signal("client.digest2");
        await pt.WaitSignal("host.done", 60f);
        pt.Signal("client.done");
    }
}
