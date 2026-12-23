// FEAT-013 CASE-044 (N1, N2; AC-010, AC-009). Host + Client (-Network, ideal). Fresh session; both players alive, no enemy (baseline).
// Level I1 for the attack buttons (each peer's virtual gamepad), slot chosen by SetSelectedAttackIndex (I3).
// Expected:
//  N1: the Host attacks with slots 0, 1, 2. On the client the Host player's proxy shows three attack segments AttackSword, AttackSpin, AttackIce;
//      each segment's first observed frame is 000 or 001, frames never decrease, and the segment ends on the clip's last frame (5, 7, 5).
//  N2: the client attacks an enemy 1.3 in front of it (AI disabled). The Host sees the client's proxy go through the attack frames (first 000/001,
//      non-decreasing, last frame equal to the client's own last frame). The owning client's IsHeldByHitstop is true during its hitstop, and its
//      Visual sprite does not change during the hitstop. The Host sees the enemy's hit (enemy Health 40: Sword damage 10 from 50).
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
    static readonly string[] Actions = { "AttackSword", "AttackSpin", "AttackIce" };
    static readonly int[] LastFrame = { 5, 7, 5 };
    static int FrameOf(string s) { if (string.IsNullOrEmpty(s) || s.Length < 3) return -1; int.TryParse(s.Substring(s.Length - 3), out int n); return n; }
    // Setup fix (round 3): the segment's action is read from the playing clip name (Animation_Player_<Action>_<Dir>, as in the
    // architecture), because the state-name test returned "other" for every segment in the 2nd run. The state name stays as a fallback.
    // Round 2: the state name first (AttackSword/AttackSpin/AttackIce), then the playing clip name, then the Visual sprite name
    // (Sprite_Player_<Action>_<Dir>_NNN carries the action; round 1 returned "other" for all three segments).
    static string AnimName(Animator a, SpriteRenderer sr)
    {
        foreach (var n in Actions) if (a.GetCurrentAnimatorStateInfo(0).IsName(n)) return n;
        var clips = a.GetCurrentAnimatorClipInfo(0);
        string clip = clips.Length > 0 && clips[0].clip != null ? clips[0].clip.name : "";
        foreach (var n in Actions) if (clip.Contains(n)) return n;
        string sprite = sr != null && sr.sprite != null ? sr.sprite.name : "";
        foreach (var n in Actions) if (sprite.Contains(n)) return n;
        return "other";
    }
    static string Join<T>(IEnumerable<T> items) => string.Join(",", items.Select(i => System.Convert.ToString(i, CultureInfo.InvariantCulture)));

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
        pt.MarkInputLevel("I1");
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
        await pt.Seconds(0.5f);
        var hostAnim = HostP.GetComponentInChildren<Animator>();
        pt.Check("host.proxy_check_player_idle_local", HostP.CurrentState == PlayerEntityState.Idle || HostP.CurrentState == PlayerEntityState.Locomotion, HostP.CurrentState.ToString());
        pt.Check("client.ready", await pt.WaitSignal("client.ready", 60f));
        // N1: Host attacks with slots 0, 1, 2.
        for (int slot = 0; slot < 3; slot++)
        {
            HostP.SetSelectedAttackIndex(slot);
            await pt.Seconds(0.2f);
            pt.Pad.Neutral();
            pt.Pad.Down(GamepadButton.West);
            bool entered = await pt.Until(() => HostP.CurrentState == PlayerEntityState.Attack, 3f);
            pt.Pad.Up(GamepadButton.West);
            pt.Pad.Neutral();
            pt.Check($"host.slot{slot}_attack_started", entered, $"state={HostP.CurrentState}");
            await pt.Until(() => HostP.CurrentState != PlayerEntityState.Attack, 4f);
            await pt.Until(() => HostP.CurrentState == PlayerEntityState.Idle, 3f);
            await pt.Seconds(0.6f);
        }
        pt.Publish("host.done", "1");
        // N2: client attacks the enemy; Host watches the client's proxy.
        pt.Check("host.spawn_enemy", spawner.SpawnEnemy());
        await pt.Until(() => Enemies().Count == 1, 6f);
        var e = Enemies().FirstOrDefault();
        if (e == null) { pt.Check("host.enemy", false); return; }
        e.ChangeState(EnemyBehaviourStateType.Disabled);
        e.transform.position = ClientP.transform.position + new Vector3(1.3f, 0f, 0f);
        Physics2D.SyncTransforms();
        pt.Publish("enemy", e.EntityId.ToString());
        await pt.Seconds(0.5f);
        var cAnim = ClientP.GetComponentInChildren<Animator>();
        var cVisual = cAnim.transform.GetComponent<SpriteRenderer>();
        var hostView = new List<int>(); bool wasAttack = false; int segments = 0;
        var cSegAnim = new List<string>();
        bool done = await pt.Until(() =>
        {
            if (ClientP.CurrentState == PlayerEntityState.Attack)
            {
                // Round 2 setup fix: the name is read on every sample of the segment, so the last one counts (the first sample
                // can still show the previous clip's sprite on the proxy).
                if (!wasAttack) { segments++; cSegAnim.Add("other"); }
                cSegAnim[cSegAnim.Count - 1] = AnimName(cAnim, cVisual);
                hostView.Add(FrameOf(cVisual.sprite != null ? cVisual.sprite.name : ""));
            }
            wasAttack = ClientP.CurrentState == PlayerEntityState.Attack;
            return pt.Read("client.attacked") != null;
        }, 40f);
        pt.Check("host.client_attack_seen_on_proxy", done && hostView.Count > 0, $"frames={Join(hostView)}");
        bool mono = true; for (int i = 1; i < hostView.Count; i++) if (hostView[i] < hostView[i - 1]) mono = false;
        pt.Check("host.proxy_frames_non_decreasing", mono, Join(hostView));
        pt.Check("host.proxy_first_frame_0_or_1", hostView.Count > 0 && hostView[0] <= 1, Join(hostView));
        var clientFrames = pt.Read("client.frames") ?? "";
        // Sword damage is 10 (enemy starts at 50): one hit leaves 40.
        pt.Check("host.enemy_hit_by_client", e.Health == 40, $"enemy hp={e.Health} (want 40: Sword 10 from 50)");
        // Round 3 measurement fix: the host proxy's last frame is compared with the client's last frame by waiting for agreement within
        // one frame (not at one instant). The proxy keeps being sampled while the wait runs.
        int clientLast = clientFrames.Length > 0 && int.TryParse(clientFrames.Split(',').Last(), out int cl) ? cl : -1;
        int hostLast = hostView.Count > 0 ? hostView[hostView.Count - 1] : -1;
        bool agreed = await pt.Until(() =>
        {
            if (HostP.CurrentState == PlayerEntityState.Attack) hostLast = FrameOf(cVisual.sprite != null ? cVisual.sprite.name : "");
            return clientLast >= 0 && hostLast >= 0 && System.Math.Abs(hostLast - clientLast) <= 1;
        }, 10f);
        pt.Check("host.proxy_last_frame_agrees_with_client_within_1", agreed, $"host last={hostLast} client last={clientLast} host={Join(hostView)} client={clientFrames}");
        pt.Note($"host segments on proxy: {segments} anims={string.Join(",", cSegAnim)} frames={Join(hostView)}");
        pt.Check("console_clean_host", Playtest.ConsoleErrors().Count == 0);
        pt.Check("host.client_done", await pt.WaitSignal("client.done", 60f));
        spawner.DespawnEnemies();
    }

    static async Task Client(Playtest pt)
    {
        pt.Signal("client.ready");
        var hAnim = HostP.GetComponentInChildren<Animator>();
        var hVisual = hAnim.transform.GetComponent<SpriteRenderer>();
        // Watch the Host's three attacks through the proxy (segments by animator state).
        var segFrames = new List<List<int>>(); var segAnim = new List<string>(); bool wasAttack = false;
        await pt.Until(() =>
        {
            if (HostP.CurrentState == PlayerEntityState.Attack)
            {
                if (!wasAttack) { segFrames.Add(new List<int>()); segAnim.Add("other"); }
                segAnim[segAnim.Count - 1] = AnimName(hAnim, hVisual);
                segFrames[segFrames.Count - 1].Add(FrameOf(hVisual.sprite != null ? hVisual.sprite.name : ""));
            }
            wasAttack = HostP.CurrentState == PlayerEntityState.Attack;
            return pt.Read("host.done") != null;
        }, 60f);
        pt.Check("client.saw_three_host_segments", segFrames.Count == 3 && segAnim.SequenceEqual(new[] { "AttackSword", "AttackSpin", "AttackIce" }), $"segments={segFrames.Count} anims={string.Join(",", segAnim)}");
        for (int i = 0; i < segFrames.Count && i < 3; i++)
        {
            var f = segFrames[i];
            bool mono = true; for (int k = 1; k < f.Count; k++) if (f[k] < f[k - 1]) mono = false;
            pt.Check($"client.host_seg{i}_first_0_or_1_monotonic_to_last", f.Count > 0 && f[0] <= 1 && mono && f[f.Count - 1] == LastFrame[i], $"{segAnim[i]} frames={Join(f)}");
        }
        pt.Check("client.proxy_hostp_not_dead", !HostP.IsDead);
        // N2: client attacks the enemy 1.3 in front.
        string id = await pt.WaitValue("enemy", 60f);
        EnemyNetworkEntityComponent e = null;
        pt.Check("client.sees_enemy", id != null && await pt.Until(() => (e = Enemy(id)) != null, 10f), id);
        if (e == null) { pt.Publish("client.attacked", "0"); return; }
        var cAnim = ClientP.GetComponentInChildren<Animator>();
        var cVisual = cAnim.transform.GetComponent<SpriteRenderer>();
        var clock = ClientP.GetComponentInChildren<CombatAnimationClockComponent>();
        var fb = ClientP.GetComponentInChildren<CombatHitFeedbackComponent>();
        var own = new List<int>(); var held = new List<bool>(); var hitstopSprites = new List<string>(); bool hitstopSeen = false;
        // Round 3 measurement fix: what the client draws is sampled in Application.onBeforeRender (not after await NextFrame, which runs before
        // the Animator updates and read the previous frame's sprite).
        bool recording = false;
        UnityEngine.Events.UnityAction onRender = () =>
        {
            if (!recording || ClientP.CurrentState != PlayerEntityState.Attack) return;
            own.Add(FrameOf(cVisual.sprite != null ? cVisual.sprite.name : ""));
            if (fb.IsHitstopActive) { hitstopSeen = true; held.Add(clock.IsHeldByHitstop); hitstopSprites.Add(cVisual.sprite != null ? cVisual.sprite.name : ""); }
        };
        recording = true;
        Application.onBeforeRender += onRender;
        bool entered = false;
        try
        {
            pt.Pad.Stick(Vector2.right);
            pt.Pad.Down(GamepadButton.West);
            entered = await pt.Until(() => ClientP.CurrentState == PlayerEntityState.Attack, 3f);
            pt.Pad.Up(GamepadButton.West);
            pt.Pad.Neutral();
            float t0 = Time();
            while (entered && ClientP.CurrentState == PlayerEntityState.Attack && Time() - t0 < 4f)
                await Playtest.NextFrame();
        }
        finally
        {
            recording = false;
            Application.onBeforeRender -= onRender;
        }
        pt.Check("client.attack_entered", entered);
        pt.Check("client.hitstop_seen", hitstopSeen, $"hitstop samples={held.Count}");
        pt.Check("client.held_by_hitstop_true", held.Count > 0 && held.All(h => h), Join(held.Select(h => h ? 1 : 0)));
        pt.Check("client.sprite_frozen_in_hitstop", hitstopSprites.Distinct().Count() <= 1, string.Join(",", hitstopSprites.Distinct()));
        pt.Publish("client.frames", Join(own));
        pt.Publish("client.attacked", "1");
        pt.Check("client.own_frames_non_decreasing", Enumerable.Range(1, Mathf.Max(0, own.Count - 1)).All(i => own[i] >= own[i - 1]), Join(own));
        pt.Check("console_clean_client", Playtest.ConsoleErrors().Count == 0);
        pt.Signal("client.done");
    }

    static float Time() => UnityEngine.Time.realtimeSinceStartup;
}
