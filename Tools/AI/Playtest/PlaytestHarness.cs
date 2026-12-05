// Agent playtest harness. Not project code: lives outside Assets/ and is compiled in memory by
// `unity command script run` together with one scenario file (Invoke-Playtest.ps1 concatenates them).
// A scenario defines: public static class PlaytestScenario { public static async Task Run(Playtest pt) { ... } }
// Rules: no asset, scene or settings changes; wait on conditions, not on fixed time where possible;
// every claim goes through pt.Check(...) so the verdict is built from recorded facts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Fusion;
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

    private readonly List<string> _checks = new List<string>();
    private readonly List<string> _trace = new List<string>();
    private readonly List<string> _notes = new List<string>();
    private readonly List<string> _frames = new List<string>();
    private int _failed;
    private VirtualPad _pad;

    public Playtest(string evidenceDirectory, string expectedScene, float timeoutSeconds)
    {
        EvidenceDirectory = evidenceDirectory;
        ExpectedScene = expectedScene;
        TimeoutSeconds = timeoutSeconds;
        Directory.CreateDirectory(evidenceDirectory);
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

    public async Task<bool> Until(Func<bool> condition, float timeoutSeconds, Action everyFrame = null)
    {
        float deadline = Time.realtimeSinceStartup + timeoutSeconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            everyFrame?.Invoke();
            if (condition()) return true;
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
            if (_pad == null) { _pad = new VirtualPad(); InputLevel = "I1-gamepad"; }
            return _pad;
        }
    }

    public void MarkInputLevel(string level) => InputLevel = level;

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
        var console = ConsoleErrors();
        string status = error != null ? "inconclusive"
            : _failed > 0 || console.Count > 0 ? "failed"
            : _checks.Count == 0 ? "inconclusive" : "passed";
        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append($"\"status\":{Json(status)},");
        sb.Append($"\"error\":{(error == null ? "null" : Json(error))},");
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

    public VirtualPad() { _device = InputSystem.AddDevice<Gamepad>("AgentPlaytestPad"); }

    public void Stick(Vector2 value) { _state.leftStick = value; Push(); }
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

    public void Dispose() { if (_device != null && _device.added) InputSystem.RemoveDevice(_device); }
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
}
