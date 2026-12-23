// MS-05 CASE-048 (FEAT-016 AC-014, RQ-012 start part; Solo; fresh session). Level I3 (cheat commands and direct gameplay API); the window
// is checked through MatchWindowComponent state and screenshots (level V).
// Expected:
//  - 3 s after the session starts: State Waiting, EnemyCount 0, SpawnedEnemyCount 0; MatchWindowComponent not drawn (closed in Waiting, no F6).
//  - match_start -> State Running; a second match_start in Running is rejected (cheat error).
//  - Spawn timing in forward ticks: first enemy 60 (+-1) ticks after Running, second 240 (+-1) ticks after the first, third 240 (+-1) after the second.
//    Of the three alive enemies, exactly one is a Dash Enemy (every 3rd spawn). The player is held at 100 HP while spawning.
//  - Screenshot CASE-048_running: state Running, match window not drawn.
//  - Player killed by damage: State Defeated no later than 1 tick after the death tick; window IsOpen and IsDrawn; screenshot
//    CASE-048_defeated shows the window with "Match: Defeated" and a Restart button.
//  - For 8 s after Defeated: SpawnedEnemyCount and EnemyCount do not grow.
//  - Console clean.
using System;
using System.Collections.Generic;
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
    public sealed class MatchProbe : SimulationBehaviour, IAfterTick
    {
        public bool Active;
        public bool KeepAlive;
        public Func<PlayerNetworkEntityComponent> Player;
        public Action<int> OnForward;

        public void AfterTick()
        {
            if (!Active || !Runner.IsForward) return;
            OnForward?.Invoke(Runner.Tick.Raw);
            var p = Player?.Invoke();
            if (KeepAlive && p != null && Runner.IsServer && !p.IsDead && p.Health < 100)
            {
                var h = p.CombatHealth;
                h.Health = 100;
                p.SetCombatHealth(h);
            }
        }
    }

    static NetworkEntityRegistry Reg;
    static IMatchController Match;
    static MatchComponent MatchC;
    static IEnemySpawner Spawner;

    static PlayerNetworkEntityComponent PlayerOf(Playtest pt, int id) =>
        pt.PlayerObject(id)?.GetComponent<PlayerNetworkEntityComponent>();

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

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I3");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        bool spawned = await pt.Until(() => PlayerOf(pt, me) != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        pt.Check("cheats.enabled", pt.SetDebugTool("Cheats", true), "Cheats debug tool");
        Reg = pt.Resolve<NetworkEntityRegistry>();
        Match = pt.Resolve<IMatchController>();
        MatchC = Object.FindFirstObjectByType<MatchComponent>();
        pt.Check("match.component_found", MatchC != null);
        Spawner = pt.Resolve<IEnemySpawner>();
        var window = Object.FindFirstObjectByType<MatchWindowComponent>();
        pt.Check("window.found", window != null);
        if (window == null) return;

        var probe = new GameObject("CASE-048 match probe").AddComponent<MatchProbe>();
        probe.Player = () => PlayerOf(pt, me);
        pt.Runner.AddGlobal(probe);
        try { await Body(pt, window, probe); }
        finally
        {
            probe.Active = false;
            probe.KeepAlive = false;
            Object.Destroy(probe.gameObject);
        }
        pt.Check("console_clean", Playtest.ConsoleErrors().Count == 0, string.Join(" | ", Playtest.ConsoleErrors().Take(3)));
    }

    static async Task Body(Playtest pt, MatchWindowComponent window, MatchProbe probe)
    {
        // Waiting: 3 s, nothing spawns, the window stays closed.
        pt.Check("waiting.state", Match.State == MatchState.Waiting, Match.State.ToString());
        await pt.Seconds(3f);
        pt.Check("waiting.no_enemies_3s", Match.State == MatchState.Waiting && Spawner.EnemyCount == 0 && MatchC.SpawnedEnemyCount == 0,
            $"state={Match.State} enemies={Spawner.EnemyCount} spawned={MatchC.SpawnedEnemyCount}");
        pt.Check("waiting.window_closed", !window.IsDrawn, $"open={window.IsOpen} drawn={window.IsDrawn}");

        // Start, then the spawn timing from the forward ticks.
        int startTick = -1, lastCount = 0;
        var spawnTicks = new List<int>();
        int deathTick = -1, defeatTick = -1;
        probe.OnForward = tick =>
        {
            if (startTick < 0 && Match.State == MatchState.Running) startTick = tick;
            int count = MatchC.SpawnedEnemyCount;
            if (count != lastCount) { spawnTicks.Add(tick); lastCount = count; }
            if (deathTick < 0 && PlayerOf(pt, pt.Runner.LocalPlayer.PlayerId) is PlayerNetworkEntityComponent p && p.IsDead) deathTick = tick;
            if (defeatTick < 0 && Match.State == MatchState.Defeated) defeatTick = tick;
        };
        probe.KeepAlive = true;
        probe.Active = true;

        pt.Check("start.cheat_ok", ExecuteCheat(pt, "match_start", out string startMsg), startMsg);
        bool running = await pt.Until(() => Match.State == MatchState.Running, 2f);
        pt.Check("start.running", running, Match.State.ToString());
        pt.Check("start.second_rejected", !ExecuteCheat(pt, "match_start", out string secondMsg), secondMsg);

        // Ten and a half seconds of spawning: spawns 1..3 at +60, +300, +540 ticks.
        await pt.Until(() => spawnTicks.Count >= 3, 12f);
        await pt.Seconds(0.5f);
        pt.Check("spawn.three_spawns", spawnTicks.Count >= 3, $"spawn ticks={string.Join(",", spawnTicks)} start={startTick}");
        if (spawnTicks.Count >= 1 && startTick >= 0)
            pt.Check("spawn.first_at_60_ticks", Math.Abs(spawnTicks[0] - startTick - 60) <= 1, $"delta={spawnTicks[0] - startTick}");
        if (spawnTicks.Count >= 2)
            pt.Check("spawn.second_after_240_ticks", Math.Abs(spawnTicks[1] - spawnTicks[0] - 240) <= 1, $"delta={spawnTicks[1] - spawnTicks[0]}");
        if (spawnTicks.Count >= 3)
            pt.Check("spawn.third_after_240_ticks", Math.Abs(spawnTicks[2] - spawnTicks[1] - 240) <= 1, $"delta={spawnTicks[2] - spawnTicks[1]}");
        int alive = Spawner.EnemyCount;
        int dash = Enemies().Count(e => e.GetComponentInChildren<EnemyDashAbilityComponent>(true) != null);
        pt.Check("spawn.one_dash_of_three", alive == 3 && dash == 1, $"alive={alive} dash={dash}");
        pt.Check("running.window_not_drawn", !window.IsDrawn && Match.State == MatchState.Running, $"open={window.IsOpen} drawn={window.IsDrawn}");
        string shotRunning = await pt.CaptureScreen("CASE-048_running");
        pt.Note("screenshot running: " + shotRunning);

        // Defeat: stop holding the player alive and damage it until it dies.
        probe.KeepAlive = false;
        var hurt = PlayerOf(pt, pt.Runner.LocalPlayer.PlayerId).GetComponentInChildren<CombatHurtboxComponent>();
        for (int i = 0; i < 40 && !PlayerOf(pt, pt.Runner.LocalPlayer.PlayerId).IsDead; i++)
        {
            hurt.TryApplyDamage(20);
            await pt.Seconds(0.25f);
        }
        bool defeated = await pt.Until(() => Match.State == MatchState.Defeated, 2f);
        pt.Check("defeat.state", defeated, Match.State.ToString());
        pt.Check("defeat.next_tick", defeatTick >= 0 && deathTick >= 0 && defeatTick - deathTick <= 1,
            $"death tick={deathTick} defeat tick={defeatTick}");
        bool drawn = await pt.Until(() => window.IsDrawn, 2f);
        pt.Check("defeat.window_open_and_drawn", drawn && window.IsOpen, $"open={window.IsOpen} drawn={window.IsDrawn}");
        string shotDefeated = await pt.CaptureScreen("CASE-048_defeated");
        pt.Note("screenshot defeated: " + shotDefeated);

        // Quiet after defeat: no growth for 8 s.
        int spawnedAtDefeat = MatchC.SpawnedEnemyCount, enemiesAtDefeat = Spawner.EnemyCount;
        await pt.Seconds(8f);
        pt.Check("defeat.no_growth_8s", MatchC.SpawnedEnemyCount == spawnedAtDefeat && Spawner.EnemyCount <= enemiesAtDefeat,
            $"spawned {spawnedAtDefeat}->{MatchC.SpawnedEnemyCount} enemies {enemiesAtDefeat}->{Spawner.EnemyCount}");
    }
}
