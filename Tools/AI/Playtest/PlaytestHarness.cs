// Agent playtest harness. Not project code: lives outside Assets/ and is compiled in memory by
// `unity command script run` together with one scenario file (Invoke-Playtest.ps1 concatenates them).
// A scenario defines: public static class PlaytestScenario { public static async Task Run(Playtest pt) { ... } }
// Rules: no asset, scene or settings changes; wait on conditions, not on fixed time where possible;
// every claim goes through pt.Check(...) so the verdict is built from recorded facts.
// Network mode (Invoke-Playtest.ps1 -Network): the same scenario runs at once in the host (main Editor)
// and the client (MPPM virtual player); pt.Role tells them apart, pt.StartNetwork() connects them, and
// pt.Signal/WaitSignal and pt.Publish/WaitValue exchange steps and values through files in the run directory.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Fusion;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Zenject;
using Object = UnityEngine.Object;

public sealed class Playtest
{
    public readonly string EvidenceDirectory;
    public readonly string ExpectedScene;
    public readonly float TimeoutSeconds;
    public string InputLevel = "none";
    public string StartPath = "none";

    /// "solo" (single Editor), "host" (main Editor) or "client" (MPPM virtual player).
    public readonly string Role;
    public readonly string NetworkProfile;
    public bool IsHost => Role == "host";
    public bool IsClient => Role == "client";
    private readonly string _syncDirectory;
    private readonly string _room;
    // Fields of NetworkProjectConfig.Global.NetworkConditions before the run (the type is a class, so a copy).
    private static double[] _originalConditions;

    private readonly List<string> _checks = new List<string>();
    private readonly List<string> _trace = new List<string>();
    private readonly List<string> _notes = new List<string>();
    private readonly List<string> _frames = new List<string>();
    private int _failed;
    private int _expectedPlayers;
    private NetworkRunner _startRunner;
    private VirtualPad _pad;
    private string _setupProblem;
    private bool _peerFailed;
    private float _nextPeerCheck;
    private Action _restoreInput;
    private readonly List<MonoBehaviour> _hiddenOverlays = new List<MonoBehaviour>();
    private readonly Dictionary<string, bool> _toolOriginal = new Dictionary<string, bool>();

    public Playtest(string evidenceDirectory, string expectedScene, float timeoutSeconds)
        : this(evidenceDirectory, expectedScene, timeoutSeconds, "solo", "none", null, null) { }

    public Playtest(string evidenceDirectory, string expectedScene, float timeoutSeconds,
        string role, string networkProfile, string syncDirectory, string room)
    {
        EvidenceDirectory = evidenceDirectory;
        ExpectedScene = expectedScene;
        TimeoutSeconds = timeoutSeconds;
        Role = role;
        NetworkProfile = networkProfile;
        _syncDirectory = syncDirectory;
        _room = room;
        Directory.CreateDirectory(evidenceDirectory);
        if (syncDirectory != null) Directory.CreateDirectory(syncDirectory);
    }

    public int Failed => _failed;
    public int CheckCount => _checks.Count;

    // ---------- waiting ----------

    public static async Task NextFrame() => await Task.Yield();

    public async Task Seconds(float seconds, Action<float> everyFrame = null)
    {
        float start = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - start < seconds)
        {
            everyFrame?.Invoke(Time.realtimeSinceStartup - start);
            await Task.Yield();
        }
    }

    /// In a network run every wait ends early once the peer's scenario has failed: the case has its verdict, and the
    /// state this role waits for will not come.
    public Task<bool> Until(Func<bool> condition, float timeoutSeconds, Action everyFrame = null) =>
        Poll(condition, timeoutSeconds, everyFrame, endOnPeerFailure: true);

    private async Task<bool> Poll(Func<bool> condition, float timeoutSeconds, Action everyFrame, bool endOnPeerFailure)
    {
        float deadline = Time.realtimeSinceStartup + timeoutSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            everyFrame?.Invoke();
            if (condition()) return true;
            if (endOnPeerFailure && PeerFailed()) return condition();
            await Task.Yield();
        }
        return condition();
    }

    // ---------- startup ----------

    /// Waits until the expected gameplay scene is active and the loading screen is gone.
    public async Task<bool> WaitForScene()
    {
        bool ok = await Until(() =>
            SceneManager.GetActiveScene().name == ExpectedScene &&
            Object.FindFirstObjectByType<SceneContext>() != null &&
            !LoadingScreenBusy(), TimeoutSeconds);
        Check("scene.ready", ok, $"active={SceneManager.GetActiveScene().name} expected={ExpectedScene}");
        return ok;
    }

    /// Starts like the player does: the Fusion bootstrap's "Start Single Player" path.
    public async Task<bool> StartSinglePlayer()
    {
        StartPath = "FusionBootstrap.StartSinglePlayer";
        var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
        if (bootstrap == null) { Check("start.bootstrap", false, "FusionBootstrap not found"); return false; }
        bootstrap.StartSinglePlayer();
        bool ok = await Until(() => bootstrap.CurrentStage == FusionBootstrap.Stage.AllConnected &&
            Runner != null && Runner.IsRunning, TimeoutSeconds);
        Check("start.single_player", ok, $"stage={bootstrap.CurrentStage} running={Runner != null && Runner.IsRunning}");
        return ok;
    }

    /// The batch driver restarts the MPPM session before the next scenario when this is false: a peer left, or
    /// left and rejoined (a new runner).
    private bool SessionIntact() =>
        _startRunner != null && Runner == _startRunner && Runner.IsRunning && Runner.ActivePlayers.Count() >= _expectedPlayers;

    /// Network mode: applies the network profile, starts the host (main Editor) or, after the host
    /// signals, the client (virtual player) in the run's own room, and waits until both see 2 players.
    public async Task<bool> StartNetwork(int expectedPlayers = 2)
    {
        if (Role == "solo") { Check("start.network", false, "StartNetwork needs Invoke-Playtest.ps1 -Network"); return false; }
        var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
        if (bootstrap == null) { Check("start.network", false, "FusionBootstrap not found"); return false; }
        if (!ApplyNetworkProfile()) return false;
        _expectedPlayers = expectedPlayers;
        // Batch run (Invoke-Playtest.ps1 with several scenarios): an earlier scenario of the same MPPM session
        // already started Fusion. Never restart it; attach to the running session and only synchronize.
        if (Runner != null && Runner.IsRunning && Runner.ActivePlayers.Count() >= expectedPlayers)
        {
            StartPath = "reused session";
            int running = NetworkRunner.Instances.Count(r => r != null && r.IsRunning);
            Check("start.network", running == 1, $"role={Role} path={StartPath} runners={running} players={Runner.ActivePlayers.Count()} expected={expectedPlayers} profile={NetworkProfile}");
            if (running != 1) return false;
            _startRunner = Runner;
            return await SyncAndRequireBaseline();
        }
        bootstrap.DefaultRoomName = _room;
        if (IsHost)
        {
            // The clone compiles and starts its scenario later than the main Editor; start only when it runs.
            if (!await WaitSignal("entered.client", Math.Max(TimeoutSeconds, 300f))) { Check("start.network", false, "the client scenario did not start"); return false; }
            StartPath = "FusionBootstrap.StartHost";
            bootstrap.StartHost();
            // The client may join only after the host finished its own network scene load; an earlier join
            // makes the client load the gameplay scene a second time (duplicate entities, broken input).
            bool hostUp = await Until(() => bootstrap.CurrentStage == FusionBootstrap.Stage.AllConnected &&
                Runner != null && Runner.IsRunning && !SceneManagerBusy() && Object.FindFirstObjectByType<SceneContext>() != null, TimeoutSeconds);
            if (!hostUp) { Check("start.network", false, $"host did not start, stage={bootstrap.CurrentStage}"); return false; }
            await Seconds(1f);
            Signal("net.host_started");
        }
        else
        {
            if (!await WaitSignal("net.host_started")) { Check("start.network", false, "host did not signal net.host_started"); return false; }
            // With AutoConnectVirtualInstances the host's FusionBootstrap sends the room to the MPPM virtual
            // player, which joins by itself (the player's path); a second StartClient would add a second client.
            if (bootstrap.AutoConnectVirtualInstances && FusionMppm.Status == FusionMppmStatus.VirtualInstance)
                StartPath = "FusionBootstrap MPPM auto-connect";
            else
            {
                StartPath = "FusionBootstrap.StartClient";
                bootstrap.StartClient();
            }
        }
        bool ok = await Until(() => Runner != null && Runner.IsRunning && Runner.ActivePlayers.Count() >= expectedPlayers, TimeoutSeconds);
        int runners = NetworkRunner.Instances.Count(r => r != null && r.IsRunning);
        Check("start.network", ok && runners == 1, $"role={Role} path={StartPath} runners={runners} stage={bootstrap.CurrentStage} players={(Runner != null && Runner.IsRunning ? Runner.ActivePlayers.Count() : 0)} expected={expectedPlayers} profile={NetworkProfile}");
        ok = ok && runners == 1;
        if (ok) _startRunner = Runner;
        return ok && await SyncAndRequireBaseline();
    }

    // ---------- baseline (state a case may rely on) ----------

    /// Optional feature hook: a class `PlaytestBaseline` with `public static string Problem(Playtest pt)` in the
    /// feature's `_baseline.cs` (compiled with every scenario). It returns null when the shared game state is the
    /// one a fresh session starts with (players alive, full health, no leftover enemies), else a short reason.
    /// Without the class only the session itself is checked.
    public string BaselineProblem()
    {
        var type = typeof(Playtest).Assembly.GetType("PlaytestBaseline");
        var method = type?.GetMethod("Problem", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Playtest) }, null);
        if (method == null) return null;
        try { return (string)method.Invoke(null, new object[] { this }); }
        catch (Exception e) { return "baseline hook threw " + (e.InnerException ?? e).GetType().Name + ": " + (e.InnerException ?? e).Message; }
    }

    /// Last step of StartNetwork. Each role checks the baseline in its own view BEFORE the ready handshake, so no
    /// scenario action (a kill, a hit) can reach the peer while it is still checking, and publishes the result; after the
    /// handshake both roles read each other's result. A dirty baseline on either side is a setup problem, not a verdict
    /// about the case: both roles end inconclusive with setup_failed, and the batch driver restarts the session and
    /// retries the case once.
    private async Task<bool> SyncAndRequireBaseline()
    {
        string peerRole = IsHost ? "client" : "host";
        string problem = null;
        bool clean = await Until(() => (problem = BaselineProblem()) == null, Math.Min(TimeoutSeconds, 10f));
        string own = clean ? "ok" : (problem ?? "baseline not reached");
        Publish("baseline." + Role, own);
        Signal("net.ready." + Role);
        if (!await WaitSignal("net.ready." + peerRole))
        {
            // Without a failing check a scenario that returns here would end 'passed' on its earlier start.network check.
            Check("start.ready", false, $"the {peerRole} did not signal net.ready");
            return false;
        }
        string peer = Read("baseline." + peerRole);
        if (!clean) { _setupProblem = $"{Role}: {own}"; Check("setup.baseline", false, _setupProblem); return false; }
        if (peer != null && peer != "ok") { _setupProblem = $"{peerRole}: {peer}"; Check("setup.baseline", false, _setupProblem); return false; }
        return true;
    }

    private bool SceneManagerBusy() => Runner?.SceneManager is NetworkSceneManagerDefault manager && manager.IsBusy;

    /// Profiles: ideal (no simulation), good (40 ms, jitter 10 ms), typical (100 ms, jitter 20 ms,
    /// loss 1%), poor (200 ms, jitter 50 ms, loss 5%); "none" equals ideal. Standard (the verdict) = ideal and poor. Custom: lag<ms>[jit<ms>][loss<percent>],
    /// e.g. lag150jit20loss5. Set in memory only and restored in Finish(); the asset is never changed.
    public static readonly string[] StandardProfiles = { "ideal", "poor" };

    private bool ApplyNetworkProfile()
    {
        string spec = NetworkProfile ?? "none";
        switch (spec)
        {
            case "ideal": spec = "none"; break;
            case "good": spec = "lag40jit10"; break;
            case "typical": spec = "lag100jit20loss1"; break;
            case "poor": spec = "lag200jit50loss5"; break;
        }
        var match = Regex.Match(spec, @"^(none|lag(\d+)(?:jit(\d+))?(?:loss(\d+))?)$");
        if (!match.Success) { Check("network.profile", false, $"unknown profile '{NetworkProfile}'"); return false; }
        var conditions = NetworkProjectConfig.Global.NetworkConditions;
        if (_originalConditions == null)
            _originalConditions = new[] { conditions.Enabled ? 1 : 0, conditions.DelayMin, conditions.DelayMax,
                conditions.AdditionalJitter, conditions.LossChanceMin, conditions.LossChanceMax };
        if (spec == "none") conditions.Enabled = false;
        else
        {
            double Ms(Group g) => g.Success ? int.Parse(g.Value, CultureInfo.InvariantCulture) / 1000.0 : 0;
            double delay = Ms(match.Groups[2]);
            double loss = match.Groups[4].Success ? int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture) / 100.0 : 0;
            conditions.Enabled = true;
            conditions.DelayMin = delay;
            conditions.DelayMax = delay;
            conditions.AdditionalJitter = Ms(match.Groups[3]);
            conditions.LossChanceMin = loss;
            conditions.LossChanceMax = loss;
        }
        Note($"network profile {NetworkProfile} ({spec}): enabled={conditions.Enabled} delay={F((float)conditions.DelayMin)} jitter={F((float)conditions.AdditionalJitter)} loss={F((float)conditions.LossChanceMin)}");
        return true;
    }

    private static void RestoreNetworkConditions()
    {
        if (_originalConditions == null) return;
        var c = NetworkProjectConfig.Global.NetworkConditions;
        var o = _originalConditions;
        c.Enabled = o[0] != 0; c.DelayMin = o[1]; c.DelayMax = o[2]; c.AdditionalJitter = o[3]; c.LossChanceMin = o[4]; c.LossChanceMax = o[5];
        _originalConditions = null;
    }

    /// Round-trip time of this peer in seconds (0 on the host).
    public double Rtt => Runner != null && Runner.IsRunning ? Runner.GetPlayerRtt(Runner.LocalPlayer) : -1;

    // ---------- network sync (files in the run directory; both processes run on one machine) ----------

    public void Signal(string name) => File.WriteAllText(SyncPath("signal." + name), Role);

    /// False on a timeout or as soon as the peer's scenario ended without this signal.
    public async Task<bool> WaitSignal(string name, float timeoutSeconds = -1)
    {
        string path = SyncPath("signal." + name);
        await Until(() => File.Exists(path) || PeerSignaled("ended"), timeoutSeconds > 0 ? timeoutSeconds : TimeoutSeconds);
        return File.Exists(path);
    }

    /// Written by Finish() with the final status; the peer then stops waiting for this role.
    private void SignalEnd(bool failed)
    {
        if (failed) Signal("failed." + Role);
        Signal("ended." + Role);
    }

    private bool PeerSignaled(string state) =>
        _syncDirectory != null && File.Exists(SyncPath("signal." + state + (IsHost ? ".client" : ".host")));

    private bool PeerFailed()
    {
        if (_peerFailed || _syncDirectory == null) return _peerFailed;
        if (Time.realtimeSinceStartup < _nextPeerCheck) return false;
        _nextPeerCheck = Time.realtimeSinceStartup + 0.5f;
        _peerFailed = PeerSignaled("failed");
        if (_peerFailed) Note("the peer's scenario failed first: waits of this role were cut short, so its later failed checks may only follow from that");
        return _peerFailed;
    }

    public void Publish(string key, object value) =>
        File.WriteAllText(SyncPath("value." + key), Convert.ToString(value, CultureInfo.InvariantCulture));

    public string Read(string key)
    {
        string path = SyncPath("value." + key);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    public async Task<string> WaitValue(string key, float timeoutSeconds = -1)
    {
        await Until(() => Read(key) != null || PeerSignaled("ended"), timeoutSeconds > 0 ? timeoutSeconds : TimeoutSeconds);
        return Read(key);
    }

    private string SyncPath(string name)
    {
        if (_syncDirectory == null) throw new InvalidOperationException("Signals and values need Invoke-Playtest.ps1 -Network.");
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return Path.Combine(_syncDirectory, name);
    }

    /// The network object whose input authority is the given player id (P1 = host, P2 = first client).
    public NetworkObject PlayerObject(int playerId) =>
        Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None)
            .FirstOrDefault(o => o.InputAuthority.IsRealPlayer && o.InputAuthority.PlayerId == playerId);

    public NetworkRunner Runner => Object.FindFirstObjectByType<NetworkRunner>();
    public int Tick => Runner != null && Runner.IsRunning ? Runner.Tick.Raw : -1;

    public T Resolve<T>() => Object.FindFirstObjectByType<SceneContext>().Container.Resolve<T>();

    private static bool LoadingScreenBusy()
    {
        try
        {
            var container = ProjectContext.Instance.Container;
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("ProjectCore.Template.ILoadingScreenSystem", false)).FirstOrDefault(t => t != null);
            if (type == null) return false;
            object screen = container.TryResolve(type);
            if (screen == null) return false;
            bool visible = (bool)type.GetProperty("IsVisible").GetValue(screen);
            bool transitioning = (bool)type.GetProperty("IsTransitioning").GetValue(screen);
            return visible || transitioning;
        }
        catch { return false; }
    }

    // ---------- input ----------

    /// Device-level input (level I1): a virtual gamepad works without Editor focus.
    /// Keyboard and mouse need Game view focus and are not used unattended.
    public VirtualPad Pad
    {
        get
        {
            if (_pad == null)
            {
                _pad = new VirtualPad();
                // With a replaced reader the game does not read the pad: the level stays I2.
                if (_restoreInput == null) InputLevel = "I1-gamepad";
            }
            return _pad;
        }
    }

    public void MarkInputLevel(string level) => InputLevel = level;

    // ---------- setup (a problem here throws: the case ends inconclusive, it is no verdict about the product) ----------

    /// Ends the scenario when its own setup is wrong. For the product's behavior use Check.
    public static void Require(bool ok, string problem)
    {
        if (!ok) throw new PlaytestSetupException(problem);
    }

    /// The character controlled by this process.
    public PlayerNetworkEntityComponent LocalPlayer
    {
        get
        {
            var player = Runner == null ? null : Object.FindObjectsByType<PlayerNetworkEntityComponent>(FindObjectsSortMode.None)
                .FirstOrDefault(p => p.Object != null && p.Object.InputAuthority == Runner.LocalPlayer);
            Require(player != null, "no character of the local player");
            return player;
        }
    }

    /// The component that reads the local input. It is a scene object, not a part of the character.
    public static PlayerNetworkInputComponent InputComponent
    {
        get
        {
            var input = Object.FindFirstObjectByType<PlayerNetworkInputComponent>();
            Require(input != null, "no PlayerNetworkInputComponent in the scene");
            return input;
        }
    }

    /// The reader the game uses now: ReadValue shows what the game gets from the device.
    public static ILocalInputReader InputReader => (ILocalInputReader)InputReaderField.GetValue(InputComponent);

    private static FieldInfo InputReaderField =>
        typeof(PlayerNetworkInputComponent).GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new PlaytestSetupException("PlayerNetworkInputComponent has no field _localInputReader");

    /// Input level I2: the game reads this reader until the scenario ends (Finish puts the original back).
    public void ReplaceInputReader(ILocalInputReader reader)
    {
        var input = InputComponent;
        object original = InputReaderField.GetValue(input);
        if (_restoreInput == null) _restoreInput = () => { if (input != null) InputReaderField.SetValue(input, original); };
        InputReaderField.SetValue(input, reader);
        InputLevel = "I2-reader";
    }

    /// True when the character's collision body fits at the position and can go the distance in each direction.
    public static bool IsFree(PlayerNetworkEntityComponent player, Vector2 position, float distance = 0f, params Vector2[] directions)
    {
        var body = Body(player);
        Vector2 center = position + body.Offset;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(body.CollisionMask);
        Physics2D.SyncTransforms();
        if (Physics2D.OverlapCircle(center, body.CollisionRadius, filter, new Collider2D[1]) > 0) return false;
        return directions.All(d => Physics2D.CircleCast(center, body.CollisionRadius, d.normalized, filter, new RaycastHit2D[1], distance) == 0);
    }

    /// The free place nearest to `near`, inside the level walls, with free paths of the distance in each direction.
    /// The camera stops at the level edge: for a camera case choose `near` in the middle of the level.
    public static Vector2 FindFreeGround(PlayerNetworkEntityComponent player, Vector2 near, float distance = 0f, params Vector2[] directions)
    {
        const float Step = 0.2f;
        const int Range = 30;
        var candidates = from x in Enumerable.Range(-Range, 2 * Range + 1)
                         from y in Enumerable.Range(-Range, 2 * Range + 1)
                         orderby x * x + y * y
                         select near + new Vector2(x, y) * Step;
        // A place outside the level is free too, but from it at least one side has no wall.
        var sides = new[] { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
        foreach (Vector2 place in candidates)
            if (IsFree(player, place, distance, directions) && sides.All(side => !IsFree(player, place, 100f, side))) return place;
        throw new PlaytestSetupException($"no free ground within {F(Range * Step)} of {F(near)} for {F(distance)} in {directions.Length} direction(s)");
    }

    /// Puts a character (also the client's) on a free place inside a simulation tick and waits until it stands there.
    /// Host or solo only; release the sticks first.
    public async Task PlacePlayer(PlayerNetworkEntityComponent player, Vector2 position)
    {
        Require(Runner != null && Runner.IsServer, "only the host or a solo session places characters");
        Require(IsFree(player, position), $"the place {F(position)} is blocked");
        var driver = new GameObject("Playtest placement").AddComponent<PlaytestTickAction>();
        try
        {
            bool placed = false;
            driver.Work = () =>
            {
                player.transform.position = new Vector3(position.x, position.y, player.transform.position.z);
                Physics2D.SyncTransforms();
                placed = true;
            };
            Runner.AddGlobal(driver);
            Require(await Until(() => placed, 5f), "no simulation tick placed the character");
        }
        finally
        {
            if (Runner != null) Runner.RemoveGlobal(driver);
            Object.Destroy(driver.gameObject);
        }
        await WaitStill(() => player.transform.position, player.name);
        Require(Vector2.Distance(player.transform.position, position) < 0.05f,
            $"the character stands at {F(player.transform.position)} instead of {F(position)}");
    }

    /// Waits until the value has moved less than the tolerance for 0.3 s. Call it before a measurement starts.
    public async Task WaitStill(Func<Vector3> value, string name, float tolerance = 0.005f, float timeoutSeconds = 5f)
    {
        Vector3 reference = value();
        float since = Time.realtimeSinceStartup;
        bool still = await Until(() =>
        {
            Vector3 now = value();
            if (Vector3.Distance(now, reference) >= tolerance) { reference = now; since = Time.realtimeSinceStartup; }
            return Time.realtimeSinceStartup - since >= 0.3f;
        }, timeoutSeconds);
        Require(still, $"{name} did not come to rest in {F(timeoutSeconds)} s, last at {F(value())}");
    }

    /// Waits until the local character and the main camera (its follow and look shift) stand still.
    public async Task WaitSettled()
    {
        var player = LocalPlayer;
        var camera = Camera.main;
        Require(camera != null, "no main camera");
        await WaitStill(() => player.transform.position, "the character");
        await WaitStill(() => camera.transform.position, "the camera");
    }

    private static TransformMovementBodyComponent Body(PlayerNetworkEntityComponent player)
    {
        var body = player.GetComponentInChildren<TransformMovementBodyComponent>();
        Require(body != null, "the character has no TransformMovementBodyComponent");
        return body;
    }

    // ---------- evidence ----------

    public void Check(string id, bool ok, string detail = "")
    {
        if (!ok) _failed++;
        _checks.Add($"{{\"id\":{Json(id)},\"ok\":{(ok ? "true" : "false")},\"detail\":{Json(detail)}}}");
    }

    public void Note(string text) => _notes.Add(Json(text));

    public void Sample(string key, object value)
    {
        _trace.Add($"{{\"t\":{F(Time.realtimeSinceStartup)},\"tick\":{Tick},\"key\":{Json(key)},\"value\":{Json(Convert.ToString(value, CultureInfo.InvariantCulture))}}}");
    }

    /// Camera render to PNG inside the evidence directory (never under Assets/). No overlay UI.
    public string CaptureCamera(string name, int width = 960, int height = 540)
    {
        var camera = Camera.main;
        if (camera == null) { Note($"capture {name}: no main camera"); return null; }
        var rt = new RenderTexture(width, height, 24);
        var previous = camera.targetTexture;
        var active = RenderTexture.active;
        try
        {
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            string path = Path.Combine(EvidenceDirectory, name + ".png");
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.Destroy(texture);
            _frames.Add(Json(Path.GetFileName(path)));
            return path;
        }
        finally
        {
            camera.targetTexture = previous;
            RenderTexture.active = active;
            rt.Release();
            Object.Destroy(rt);
        }
    }

    /// Game view capture to PNG (UI included, so HUD and health bars are visible). Debug overlays are hidden for the
    /// frame unless hideOverlays is false. Level V evidence: the agent reads the PNG next to the checks that decided
    /// the same fact. Returns null when the Game view did not render within the timeout.
    public async Task<string> CaptureScreen(string name, bool hideOverlays = true)
    {
        if (hideOverlays) HideDebugOverlays();
        await NextFrame();
        string path = Path.Combine(EvidenceDirectory, name + ".png");
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        // The Game view writes the file asynchronously: done when its size is above 0 and has not changed for 0.3 s.
        long lastLength = -1;
        float changedAt = Time.realtimeSinceStartup;
        // This role's own work, not shared state: the peer's failure does not end it, the image is evidence of it.
        bool saved = await Poll(() =>
        {
            if (!File.Exists(path)) return false;
            long length = new FileInfo(path).Length;
            if (length != lastLength) { lastLength = length; changedAt = Time.realtimeSinceStartup; return false; }
            return length > 0 && Time.realtimeSinceStartup - changedAt > 0.3f;
        }, Math.Min(TimeoutSeconds, 10f), null, endOnPeerFailure: false);
        if (!saved) { Note($"capture {name}: the Game view did not render a frame"); return null; }
        _frames.Add(Json(Path.GetFileName(path)));
        InputLevelNoteScreen();
        return path;
    }

    private bool _screenNoted;
    private void InputLevelNoteScreen() { if (_screenNoted) return; _screenNoted = true; Note("evidence level V: Game view screenshot"); }

    /// Hides the runtime debug tools (Debug Console, cheats, visualization) and the Fusion start GUI so they do not
    /// cover the frame. Everything hidden is restored in Finish().
    public void HideDebugOverlays()
    {
        try
        {
            var toolsType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("ProjectCore.Template.IDebugToolsService", false)).FirstOrDefault(t => t != null);
            var kindsType = toolsType?.Assembly.GetType("ProjectCore.Template.DebugToolTypes");
            object tools = toolsType == null ? null : ProjectContext.Instance.Container.TryResolve(toolsType);
            if (tools != null && kindsType != null)
                foreach (string kind in new[] { "Console", "Cheats", "Visualization" })
                    SetDebugTool(tools, toolsType, kindsType, kind, false);
        }
        catch (Exception e) { Note("hide debug tools failed: " + e.GetType().Name); }
        foreach (var gui in Object.FindObjectsByType<FusionBootstrapDebugGUI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            if (gui.enabled) { gui.enabled = false; _hiddenOverlays.Add(gui); }
    }

    /// Enables or disables one runtime debug tool by name ("Console", "Cheats", "Visualization").
    public bool SetDebugTool(string kind, bool enabled)
    {
        var toolsType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("ProjectCore.Template.IDebugToolsService", false)).FirstOrDefault(t => t != null);
        var kindsType = toolsType?.Assembly.GetType("ProjectCore.Template.DebugToolTypes");
        object tools = toolsType == null ? null : ProjectContext.Instance.Container.TryResolve(toolsType);
        if (tools == null || kindsType == null) { Note($"debug tool {kind}: service not available"); return false; }
        return SetDebugTool(tools, toolsType, kindsType, kind, enabled);
    }

    private bool SetDebugTool(object tools, Type toolsType, Type kindsType, string kind, bool enabled)
    {
        object value = Enum.Parse(kindsType, kind);
        if (!(bool)toolsType.GetMethod("IsAllowed").Invoke(tools, new[] { value })) return false;
        bool current = (bool)toolsType.GetMethod("IsEnabled").Invoke(tools, new[] { value });
        // The state before the first change is what Finish() restores, however often the scenario toggles the tool.
        if (!_toolOriginal.ContainsKey(kind)) _toolOriginal[kind] = current;
        if (current == enabled) return true;
        toolsType.GetMethod(enabled ? "Enable" : "Disable").Invoke(tools, new[] { value });
        return true;
    }

    private void RestoreDebugOverlays()
    {
        foreach (var gui in _hiddenOverlays) if (gui != null) gui.enabled = true;
        _hiddenOverlays.Clear();
        if (_toolOriginal.Count == 0) return;
        try
        {
            var toolsType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("ProjectCore.Template.IDebugToolsService", false)).FirstOrDefault(t => t != null);
            var kindsType = toolsType?.Assembly.GetType("ProjectCore.Template.DebugToolTypes");
            object tools = toolsType == null ? null : ProjectContext.Instance.Container.TryResolve(toolsType);
            if (tools == null || kindsType == null) return;
            foreach (var original in _toolOriginal)
            {
                object value = Enum.Parse(kindsType, original.Key);
                bool current = (bool)toolsType.GetMethod("IsEnabled").Invoke(tools, new[] { value });
                if (current != original.Value) toolsType.GetMethod(original.Value ? "Enable" : "Disable").Invoke(tools, new[] { value });
            }
        }
        catch { }
        _toolOriginal.Clear();
    }

    // ---------- console ----------

    /// Error, exception and assert entries of the Editor console, without the Pipeline's own messages.
    public static List<string> ConsoleErrors()
    {
        var result = new List<string>();
        var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "UnityEditor.CoreModule")
            ?? AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "UnityEditor");
        var entries = asm?.GetType("UnityEditor.LogEntries");
        var entryType = asm?.GetType("UnityEditor.LogEntry");
        if (entries == null || entryType == null) { result.Add("console unavailable"); return result; }
        int count = (int)entries.GetMethod("StartGettingEntries").Invoke(null, null);
        try
        {
            object entry = Activator.CreateInstance(entryType);
            var get = entries.GetMethod("GetEntryInternal");
            for (int i = 0; i < count; i++)
            {
                get.Invoke(null, new[] { (object)i, entry });
                int mode = (int)entryType.GetField("mode").GetValue(entry);
                string message = ((string)entryType.GetField("message").GetValue(entry)).Split('\n')[0];
                // ConsoleWindow.Mode: Error, Assert, Fatal, ScriptingError, ScriptCompileError, ScriptingException, ScriptingAssertion.
                const int ErrorMask = 1 | 2 | 16 | 256 | 2048 | 131072 | 2097152;
                if ((mode & ErrorMask) == 0) continue;
                if (message.Contains("/api/exec") || message.Contains("[Pipeline]") || message.Contains("Unity.Pipeline")) continue;
                result.Add(message);
            }
        }
        finally { entries.GetMethod("EndGettingEntries").Invoke(null, null); }
        return result;
    }

    // ---------- result ----------

    public string Finish(string error)
    {
        _pad?.Dispose();
        _restoreInput?.Invoke();
        RestoreNetworkConditions();
        RestoreDebugOverlays();
        var console = ConsoleErrors();
        // Unity's read-only virtual player logs this from its own asset refresh when it starts; clearing its Library
        // cache does not stop it. Ignored in the client only, and recorded in the notes.
        const string CloneAssetNoise = "Asset Database is set to Read Only, but it has found out-of-date assets.";
        int ignored = IsClient ? console.RemoveAll(m => m.StartsWith(CloneAssetNoise, StringComparison.Ordinal)) : 0;
        if (ignored > 0) Note($"ignored {ignored} console message(s) of the virtual player: {CloneAssetNoise}");
        if (_setupProblem != null && error == null) error = "setup_failed: " + _setupProblem;
        string baselineProblem = _startRunner != null ? BaselineProblem() : null;
        // An exception after the peer's failure usually follows from the cut waits (a value that never came), so it does
        // not turn the peer's failed check into "no verdict". A peer that threw is itself inconclusive.
        bool followsPeer = error != null && _setupProblem == null && PeerSignaled("failed");
        if (followsPeer) Note("this role's exception came after the peer's scenario had failed; it is not a separate verdict");
        string status = followsPeer ? "failed"
            : error != null ? "inconclusive"
            : _failed > 0 || console.Count > 0 ? "failed"
            : _checks.Count == 0 ? "inconclusive" : "passed";
        if (_syncDirectory != null) try { SignalEnd(error != null || status == "failed"); } catch { }
        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append($"\"status\":{Json(status)},\"role\":{Json(Role)},\"network_profile\":{Json(NetworkProfile)},");
        sb.Append($"\"error\":{(error == null ? "null" : Json(error))},");
        sb.Append($"\"session_intact\":{(SessionIntact() ? "true" : "false")},");
        sb.Append($"\"state_clean\":{(baselineProblem == null ? "true" : "false")},\"baseline_problem\":{Json(baselineProblem)},");
        sb.Append($"\"setup_failed\":{(_setupProblem != null ? "true" : "false")},");
        sb.Append($"\"input_level\":{Json(InputLevel)},\"start_path\":{Json(StartPath)},");
        sb.Append($"\"checks\":[{string.Join(",", _checks)}],");
        sb.Append($"\"console_errors\":[{string.Join(",", console.Select(Json))}],");
        sb.Append($"\"frames\":[{string.Join(",", _frames)}],");
        sb.Append($"\"notes\":[{string.Join(",", _notes)}],");
        sb.Append($"\"trace_samples\":{_trace.Count}");
        sb.Append("}");
        File.WriteAllText(Path.Combine(EvidenceDirectory, "trace.json"), "[" + string.Join(",\n", _trace) + "]");
        File.WriteAllText(Path.Combine(EvidenceDirectory, "scenario-result.json"), sb.ToString());
        return sb.ToString();
    }

    public static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    public static string F(Vector3 v) => $"({F(v.x)}, {F(v.y)}, {F(v.z)})";

    public static string Json(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
            }
        }
        return sb.Append('"').ToString();
    }
}

public sealed class VirtualPad : IDisposable
{
    private readonly Gamepad _device;
    private GamepadState _state;

    private readonly List<InputDevice> _muted;

    /// While the pad exists the real mouse and keyboard are off: a nudged mouse would take the aim and the camera over.
    public VirtualPad()
    {
        _device = InputSystem.AddDevice<Gamepad>("AgentPlaytestPad");
        // Also those the Input System itself turned off because the Editor has no focus: it would turn them on again
        // when the focus returns.
        _muted = InputSystem.devices.Where(d => d is Mouse || d is Keyboard).ToList();
        foreach (var device in _muted) InputSystem.DisableDevice(device);
        // Also when Play Mode ends without Finish (a stalled run).
        Application.quitting += RestoreDevices;
    }

    private void RestoreDevices()
    {
        Application.quitting -= RestoreDevices;
        foreach (var device in _muted) if (device.added) InputSystem.EnableDevice(device);
        _muted.Clear();
    }

    /// Raw left stick. The game reads less than a partial deflection, see AfterDeadZone.
    public void Stick(Vector2 value) { _state.leftStick = value; Push(); }
    /// Raw right stick (aim).
    public void RightStick(Vector2 value) { _state.rightStick = value; Push(); }

    /// Raw deflection for which the game reads `wanted` (length up to 1). The dead zone applies twice, in the gamepad's
    /// stick control and in the action binding, so a raw 0.5 is read as 0.43.
    public static Vector2 AfterDeadZone(Vector2 wanted)
    {
        float min = InputSystem.settings.defaultDeadzoneMin;
        float max = InputSystem.settings.defaultDeadzoneMax;
        float length = Mathf.Min(wanted.magnitude, 1f);
        if (length <= 0f) return Vector2.zero;
        for (int pass = 0; pass < 2; pass++) length = min + length * (max - min);
        return wanted.normalized * length;
    }

    public void Down(GamepadButton button) { _state = _state.WithButton(button, true); Push(); }
    public void Up(GamepadButton button) { _state = _state.WithButton(button, false); Push(); }
    public void Neutral() { _state = new GamepadState(); Push(); }

    public async Task Tap(GamepadButton button, float holdSeconds = 0.1f)
    {
        Down(button);
        float until = Time.realtimeSinceStartup + holdSeconds;
        while (Time.realtimeSinceStartup < until) await Task.Yield();
        Up(button);
    }

    private void Push() => InputSystem.QueueStateEvent(_device, _state);

    public void Dispose()
    {
        RestoreDevices();
        if (_device != null && _device.added) InputSystem.RemoveDevice(_device);
    }
}

/// A mistake or a missing condition in the scenario's own setup.
public sealed class PlaytestSetupException : Exception
{
    public PlaytestSetupException(string message) : base(message) { }
}

/// Runs its work once, after a forward simulation tick of the server.
public sealed class PlaytestTickAction : SimulationBehaviour, IAfterTick
{
    public Action Work;

    public void AfterTick()
    {
        if (Work == null || !Runner.IsForward || !Runner.IsServer) return;
        Action work = Work;
        Work = null;
        work();
    }
}

public static class PlaytestEntry
{
    public static async Task<string> Run(string evidenceDirectory, string expectedScene, float timeoutSeconds)
    {
        var pt = new Playtest(evidenceDirectory, expectedScene, timeoutSeconds);
        string error = null;
        try
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is not running.");
            await PlaytestScenario.Run(pt);
        }
        catch (Exception e)
        {
            error = e.GetType().Name + ": " + e.Message;
        }
        return pt.Finish(error);
    }

    /// Network mode entry: one call per process (role "host" in the main Editor, "client" in the clone).
    /// Returns at once; the scenario keeps running in Play Mode and writes <role>/scenario-result.json.
    /// (Two long `script run` calls in parallel are serialized by the CLI, so the driver polls files.)
    public static string StartNetwork(string runDirectory, string expectedScene, float timeoutSeconds,
        string role, string networkProfile, string room)
    {
        _ = RunNetwork(runDirectory, expectedScene, timeoutSeconds, role, networkProfile, room);
        return "started " + role;
    }

    public static async Task<string> RunNetwork(string runDirectory, string expectedScene, float timeoutSeconds,
        string role, string networkProfile, string room)
    {
        var pt = new Playtest(Path.Combine(runDirectory, role), expectedScene, timeoutSeconds,
            role, networkProfile, Path.Combine(runDirectory, "sync"), room);
        string error = null;
        try
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Play Mode is not running.");
            pt.Signal("entered." + role);
            await PlaytestScenario.Run(pt);
        }
        catch (Exception e)
        {
            error = e.GetType().Name + ": " + e.Message;
        }
        return pt.Finish(error);
    }
}
