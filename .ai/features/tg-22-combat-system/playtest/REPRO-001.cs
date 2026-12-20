// REPRO-001 (diagnostic, not a verification). Solo via pt.StartSinglePlayer(), I1 (gamepad West + stick) for the player, EnemySpawnComponent for spawns (as F7/F9).
// Enemies are NOT pinned: the player walks toward the chasing enemy and attacks when close. Watches every frame: Health, entity/behaviour state,
// DeathTimer, registry membership, activeInHierarchy, SpriteRenderers. After Health 0 waits >= 6 s and reports whether the enemy left the registry.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    static NetworkEntityRegistry Reg;
    static List<EnemyNetworkEntityComponent> Enemies() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().Where(e => e != null).ToList();

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1 (gamepad West + stick), spawn through EnemySpawnComponent");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        var r = pt.Runner;
        pt.Note($"runner: IsServer={r.IsServer} IsSinglePlayer={r.IsSinglePlayer} GameMode={r.GameMode} IsRunning={r.IsRunning}");
        pt.Check("runner.is_server", r.IsServer, $"IsServer={r.IsServer} mode={r.GameMode}");
        Reg = pt.Resolve<NetworkEntityRegistry>();
        PlayerNetworkEntityComponent player = null;
        await pt.Until(() => (player = Object.FindFirstObjectByType<PlayerNetworkEntityComponent>()) != null, 15f);
        if (player == null) { pt.Check("player.found", false); return; }
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.DespawnEnemies();
        await pt.Seconds(1f);

        await Kill(pt, player, spawner, false);
        await Kill(pt, player, spawner, true);
    }

    static async Task Kill(Playtest pt, PlayerNetworkEntityComponent player, EnemySpawnComponent spawner, bool dash)
    {
        string k = dash ? "dash" : "enemy";
        var before = Enemies().Select(e => e.EntityId.ToString()).ToHashSet();
        bool sp = dash ? spawner.SpawnDashEnemy() : spawner.SpawnEnemy();
        EnemyNetworkEntityComponent e = null;
        bool seen = await pt.Until(() => (e = Enemies().FirstOrDefault(x => !before.Contains(x.EntityId.ToString()))) != null, 5f);
        pt.Check(k + ".spawned", sp && seen, $"spawn={sp}");
        if (e == null) return;
        string id = e.EntityId.ToString();
        var go = e.gameObject;
        int sprites = go.GetComponentsInChildren<SpriteRenderer>(true).Length;
        var log = new StringBuilder();
        string last = "";
        int attacks = 0; bool prevAtk = false; bool pressed = false;
        int health = e.Health;
        float t0 = Time.time; float deadAt = -1; bool everDead = false;
        string deadEntity = "", deadBeh = "";
        // phase 1: fight until Health 0 (max 90 s)
        bool died = await pt.Until(() =>
        {
            if (e == null || go == null) return true;
            Vector2 d = e.transform.position - player.transform.position;
            bool atk = player.CurrentState == PlayerEntityState.Attack;
            if (atk && !prevAtk) attacks++;
            prevAtk = atk;
            if (atk && pressed) { pt.Pad.Up(GamepadButton.West); pressed = false; }
            pt.Pad.Stick(d.normalized);
            if (!atk && !pressed && d.magnitude < 1.3f && !e.IsDead) { pt.Pad.Down(GamepadButton.West); pressed = true; }
            else if (!atk && pressed && d.magnitude >= 1.6f) { pt.Pad.Up(GamepadButton.West); pressed = false; }
            string s = $"h={e.Health} es={e.CurrentEntityState} bs={e.CurrentBehaviourState} dist={d.magnitude:0.00} atks={attacks} pHP?={player.CurrentState}";
            if (s != last) { log.AppendLine($"t={Time.time - t0:0.00} {s}"); last = s; }
            if (e.Health != health) { health = e.Health; }
            if (e.IsDead) { deadEntity = e.CurrentEntityState.ToString(); deadBeh = e.CurrentBehaviourState.ToString(); return true; }
            return false;
        }, 90f);
        pt.Pad.Neutral();
        pt.Note($"{k} fight log:\n{log}");
        pt.Check(k + ".reached_health0", e != null && e.IsDead, $"attack executions={attacks} deadEntityState={deadEntity} deadBehaviour={deadBeh}");
        if (e == null || !e.IsDead) return;
        // phase 2: watch 7 s after death
        deadAt = Time.time;
        var wlog = new StringBuilder();
        string wl = "";
        bool left = await pt.Until(() =>
        {
            bool inReg = Enemies().Any(x => x.EntityId.ToString() == id);
            bool alive = go != null;
            bool active = alive && go.activeInHierarchy;
            string dt = "n/a";
            if (e != null) { var T = e.DeathTimer; dt = $"running={T.IsRunning} remaining={(T.RemainingTime(pt.Runner)?.ToString("0.00") ?? "null")} expired={T.Expired(pt.Runner)}"; }
            string s = $"inReg={inReg} goAlive={alive} active={active} obj={(e != null && e.Object != null && e.Object.IsValid)} hasSA={(e != null && e.HasStateAuthority)} es={(e != null ? e.CurrentEntityState.ToString() : "-")} bs={(e != null ? e.CurrentBehaviourState.ToString() : "-")} {dt}";
            if (s != wl) { wlog.AppendLine($"+{Time.time - deadAt:0.00}s {s}"); wl = s; }
            return !inReg && !alive;
        }, 7f);
        pt.Note($"{k} post-death log:\n{wlog}");
        bool stillReg = Enemies().Any(x => x.EntityId.ToString() == id);
        bool enabledSprites = go != null && go.GetComponentsInChildren<SpriteRenderer>(true).Any(sr => sr.enabled && sr.gameObject.activeInHierarchy);
        pt.Check(k + ".left_registry_within_7s", !stillReg, $"stillInRegistry={stillReg} goDestroyed={go == null} activeInHierarchy={(go != null && go.activeInHierarchy)} spriteRenderers={sprites} anyEnabledSprite={enabledSprites}");
    }
}
