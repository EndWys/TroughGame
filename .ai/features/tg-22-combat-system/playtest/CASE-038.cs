// FEAT-013 CASE-038 (AC-010, RQ-006). Solo. Attack button: virtual gamepad West (I1); slot chosen by the direct API
// (SetSelectedAttackIndex, I3). Verdict from recorded checks. V screenshots: Idle reference and one at Active per attack.
// Expected per slot 0/1/2 (AttackSword 6 frames, AttackSpin 8, AttackIce 6; Active sword 2..3, spin 2..5, ice 2..3; trail sword 2..4, spin 2..6, ice 2..4):
//  - the player enters Attack; the Animator state is AttackSword / AttackSpin / AttackIce for that slot.
//  - Visual sprites are Sprite_Player_<Action>_<Dir>_NNN with one direction per attack; frame numbers never decrease and visit every frame.
//  - Active frames are shown while clock ActionPhase == Active (each Active frame has an Active sample within +-1 sample; each Active sample is in the Active range +-1).
//  - Trail is enabled only on trail frames; its sprite name contains the attack name.
//  - Visual scale and root position stay at the Idle values during the attack.
//  - The attack returns to Idle and the clock reaches Recovery.
// Setup notes: pass 1 of each slot samples the attack only (no capture inside it). Pass 2 of the slot takes the V screenshot when ActionPhase
// first reads Active. The first attack sample can show the Idle Animator state for one render frame (transition lag); such leading samples are dropped.
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    struct Sample { public PlayerEntityState State; public string Anim; public string Sprite; public bool TrailOn; public string TrailSprite; public ActionPhase Phase; public bool Held; public Vector3 Scale; public Vector3 RootPos; public int Tick; }

    static readonly string[] Actions = { "AttackSword", "AttackSpin", "AttackIce" };
    // Frame count, Active first/last, trail first/last (planned FEAT-013 clip data).
    static readonly int[,] Ranges = { { 6, 2, 3, 2, 4 }, { 8, 2, 5, 2, 6 }, { 6, 2, 3, 2, 4 } };

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartSinglePlayer()) return;
        int me = pt.Runner.LocalPlayer.PlayerId;
        Fusion.NetworkObject obj = null;
        bool spawned = await pt.Until(() => (obj = pt.PlayerObject(me)) != null && obj.GetComponent<PlayerNetworkEntityComponent>() != null, pt.TimeoutSeconds);
        pt.Check("player_spawned", spawned);
        if (!spawned) return;
        var p = obj.GetComponent<PlayerNetworkEntityComponent>();
        var anim = obj.GetComponentInChildren<Animator>();
        var clock = obj.GetComponentInChildren<CombatAnimationClockComponent>();
        var visualT = anim.transform;
        var visual = visualT.GetComponent<SpriteRenderer>();
        var trail = visualT.Find("Trail")?.GetComponent<SpriteRenderer>();
        pt.Check("rig_found", clock != null && trail != null && visual != null);
        if (clock == null || trail == null || visual == null) return;
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 5f);
        await pt.Seconds(0.5f);
        pt.Check("idle_before", p.CurrentState == PlayerEntityState.Idle, p.CurrentState.ToString());
        Vector3 idleScale = visualT.localScale;
        pt.Check("idle_sprite", visual.sprite != null && visual.sprite.name.StartsWith("Sprite_Player_"), visual.sprite?.name);
        pt.Note("idle screenshot: " + await pt.CaptureScreen("CASE-038_idle_reference"));

        for (int slot = 0; slot < 3; slot++)
        {
            string action = Actions[slot];
            int count = Ranges[slot, 0], actFirst = Ranges[slot, 1], actLast = Ranges[slot, 2], trFirst = Ranges[slot, 3], trLast = Ranges[slot, 4];

            // Pass 1: sample the attack only.
            var all = await RunAttack(pt, p, anim, clock, visualT, visual, trail, obj, slot, null);
            var samples = all.Samples;
            bool entered = all.Entered;
            var attack = samples.Where(s => s.State == PlayerEntityState.Attack).ToList();
            // Drop leading transition samples (Animator still on Idle for one render frame).
            while (attack.Count > 0 && attack[0].Anim != action) attack.RemoveAt(0);
            pt.Check($"slot{slot}.entered_attack", entered, $"selected={p.SelectedAttackIndex}");
            pt.Check($"slot{slot}.attack_ended_idle", p.CurrentState == PlayerEntityState.Idle && attack.Count > 0, $"state={p.CurrentState} samples={attack.Count}");
            pt.Check($"slot{slot}.animator_state", attack.Count > 0 && attack.All(s => s.Anim == action), string.Join(",", attack.Select(s => s.Anim).Distinct()));

            var dirs = attack.Select(s => DirOf(s.Sprite, action)).Distinct().ToList();
            pt.Check($"slot{slot}.sprite_prefix_and_one_direction", attack.Count > 0 && attack.All(s => s.Sprite.StartsWith($"Sprite_Player_{action}_")) && dirs.Count == 1, string.Join(",", dirs));
            var frameNums = attack.Select(s => FrameOf(s.Sprite)).ToList();
            bool monotonic = true; for (int i = 1; i < frameNums.Count; i++) if (frameNums[i] < frameNums[i - 1]) monotonic = false;
            var visited = frameNums.Distinct().OrderBy(n => n).ToList();
            bool allFrames = visited.Count == count && visited.First() == 0 && visited.Last() == count - 1;
            pt.Check($"slot{slot}.frames_non_decreasing", monotonic, string.Join(",", frameNums));
            pt.Check($"slot{slot}.all_frames_visited", allFrames, "visited=" + string.Join(",", visited));

            // Active frames and Active phase agree within +-1 sample.
            bool InActive(int f) => f >= actFirst && f <= actLast;
            var phaseIdx = Enumerable.Range(0, attack.Count).Where(i => attack[i].Phase == ActionPhase.Active).ToList();
            var frameIdx = Enumerable.Range(0, attack.Count).Where(i => InActive(frameNums[i])).ToList();
            bool near(int i, System.Func<int, bool> ok) => Enumerable.Range(i - 1, 3).Any(j => j >= 0 && j < attack.Count && ok(j));
            bool match = frameIdx.All(i => near(i, j => attack[j].Phase == ActionPhase.Active)) && phaseIdx.All(i => near(i, j => InActive(frameNums[j])));
            pt.Check($"slot{slot}.active_frames_match_phase", phaseIdx.Count > 0 && frameIdx.Count > 0 && match, $"activePhase={phaseIdx.Count} activeFrames={frameIdx.Count}");
            pt.Check($"slot{slot}.recovery_reached", attack.Any(s => s.Phase == ActionPhase.Recovery));

            // Trail only on trail frames, with the attack's trail sprite.
            bool trailOk = attack.All(s => s.TrailOn == (FrameOf(s.Sprite) >= trFirst && FrameOf(s.Sprite) <= trLast));
            var trailSprites = attack.Where(s => s.TrailOn).Select(s => s.TrailSprite).Distinct().ToList();
            pt.Check($"slot{slot}.trail_only_on_trail_frames", trailOk, string.Join(",", attack.Select(s => $"{FrameOf(s.Sprite)}:{(s.TrailOn ? 1 : 0)}")));
            pt.Check($"slot{slot}.trail_sprite_matches_attack", trailSprites.Count > 0 && trailSprites.All(n => n.Contains(action)), string.Join(",", trailSprites));

            // Same scale and position as Idle during the attack.
            bool scaleOk = attack.All(s => Vector3.Distance(s.Scale, idleScale) < 0.001f);
            bool rootOk = attack.All(s => Vector3.Distance(s.RootPos, attack[0].RootPos) < 0.001f);
            pt.Check($"slot{slot}.scale_and_root_as_idle", attack.Count > 0 && scaleOk && rootOk, $"idleScale={Playtest.F(idleScale)} attackScale={(attack.Count > 0 ? Playtest.F(attack[0].Scale) : "-")} rootFixed={rootOk}");
            pt.Note($"slot{slot} {action}: samples={attack.Count} ticks {(attack.Count > 0 ? attack[0].Tick : -1)}..{(attack.Count > 0 ? attack[attack.Count - 1].Tick : -1)} frames={string.Join(",", frameNums)} phases={string.Join(",", attack.Select(s => s.Phase))} trail={string.Join(",", attack.Select(s => s.TrailOn ? 1 : 0))} held={attack.Count(s => s.Held)}");
            await pt.Seconds(0.4f);

            // Pass 2: V screenshot at Active (samples of this pass are not used).
            var shotPass = await RunAttack(pt, p, anim, clock, visualT, visual, trail, obj, slot, $"CASE-038_slot{slot}_{action}_active");
            pt.Check($"slot{slot}.active_screenshot_taken", shotPass.ShotPath != null, $"phaseAtCapture={shotPass.PhaseAtShot} path={shotPass.ShotPath}");
            await pt.Seconds(0.4f);
        }
    }

    struct PassResult { public List<Sample> Samples; public bool Entered; public string ShotPath; public string PhaseAtShot; }

    // One attack with the slot selected; optional screenshot name taken when ActionPhase first reads Active.
    static async Task<PassResult> RunAttack(Playtest pt, PlayerNetworkEntityComponent p, Animator anim, CombatAnimationClockComponent clock, Transform visualT,
        SpriteRenderer visual, SpriteRenderer trail, Fusion.NetworkObject obj, int slot, string shotName)
    {
        var res = new PassResult { Samples = new List<Sample>() };
        p.SetSelectedAttackIndex(slot);
        await pt.Seconds(0.2f);
        pt.Pad.Neutral();
        pt.Pad.Down(GamepadButton.West);
        res.Entered = await pt.Until(() => p.CurrentState == PlayerEntityState.Attack, 3f);
        pt.Pad.Up(GamepadButton.West);
        pt.Pad.Neutral();
        float t0 = Time();
        while (res.Entered && p.CurrentState == PlayerEntityState.Attack && Time() - t0 < 4f)
        {
            res.Samples.Add(Take(p, anim, clock, visualT, visual, trail, obj.transform.position, pt.Tick));
            if (shotName != null && res.ShotPath == null && clock.ActionPhase == ActionPhase.Active)
            {
                res.PhaseAtShot = clock.ActionPhase.ToString();
                res.ShotPath = await pt.CaptureScreen(shotName);
                if (res.ShotPath == null) res.ShotPath = "";
                break;
            }
            await Playtest.NextFrame();
        }
        await pt.Until(() => p.CurrentState == PlayerEntityState.Idle, 3f);
        return res;
    }

    static float Time() => UnityEngine.Time.realtimeSinceStartup;

    static Sample Take(PlayerNetworkEntityComponent p, Animator anim, CombatAnimationClockComponent clock, Transform visualT, SpriteRenderer visual, SpriteRenderer trail, Vector3 root, int tick) => new Sample
    {
        State = p.CurrentState, Anim = AnimName(anim), Sprite = visual.sprite != null ? visual.sprite.name : "",
        TrailOn = trail.enabled, TrailSprite = trail.sprite != null ? trail.sprite.name : "", Phase = clock.ActionPhase,
        Held = clock.IsHeldByHitstop, Scale = visualT.localScale, RootPos = root, Tick = tick
    };

    static string AnimName(Animator a)
    {
        foreach (var n in new[] { "AttackSword", "AttackSpin", "AttackIce", "Idle", "Locomotion", "Dodge", "Hit", "Death" })
            if (a.GetCurrentAnimatorStateInfo(0).IsName(n)) return n;
        return "other";
    }

    static string DirOf(string sprite, string action)
    {
        if (string.IsNullOrEmpty(sprite) || !sprite.StartsWith($"Sprite_Player_{action}_")) return "?";
        var parts = sprite.Split('_');
        return parts.Length >= 5 ? parts[parts.Length - 2] : "?";
    }

    static int FrameOf(string sprite)
    {
        if (string.IsNullOrEmpty(sprite) || sprite.Length < 3) return -1;
        int.TryParse(sprite.Substring(sprite.Length - 3), out int n);
        return n;
    }
}
