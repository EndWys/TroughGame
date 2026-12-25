// tg-34 MS-01 CASE-004 (AC-08; RQ-06). Host + Client (-Network, profile standard run by the driver), Level I2: on each peer the
// own PlayerNetworkInputComponent ILocalInputReader is replaced in memory by a mouse-point reader (keyboard and mouse active;
// AimPoint = screen position of origin + offset, recomputed every frame so the aim stays at the same offset while walking).
// The original reader is put back at the end. Written before the first run. Baseline: both players alive, not dead.
// Steps (both peers at once, after a signal):
//   1. Aim at the initial offset (Host SouthEast (1.2, -1.2), Client NorthWest (-1.2, 1.2)), standing 0.6 s:
//      own facing = nearest of the initial offset.
//   2. Aim changes to the target and the owner walks against it (Host NorthEast (1.2, 1.2) while walking left; Client
//      SouthWest (-1.2, -1.2) while walking right), 0.8 s, then stands 1.0 s with the aim kept.
// Expected:
//   - the owner's own FacingDirection changes to the target within 0.12 s of the aim change (the owner predicts it; it does not
//     wait for the Host; the peer's round trip is recorded in the note);
//   - after the settle, each peer reads the same facing for both characters: Host NorthEast, Client SouthWest (its replicated copy
//     on the other peer and its own value agree).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;

public static class PlaytestScenario
{
    sealed class MouseAimReader : ILocalInputReader
    {
        public Vector2 AimScreen;
        public Vector2 Move;

        public LocalInputDeviceKind ActiveDevice => LocalInputDeviceKind.KeyboardMouse;

        public void Capture() { }

        public T ReadValue<T>(string actionPath) where T : struct
        {
            object value;
            if (actionPath == PlayerInputActionConstants.Move) value = Move;
            else if (actionPath == PlayerInputActionConstants.AimPoint) value = AimScreen;
            else value = Vector2.zero;
            return (T)value;
        }

        public LocalButtonStateData ReadButton(string actionPath) => new LocalButtonStateData(false, false, false, false, LocalInputDeviceKind.Unknown);
    }

    static readonly Vector2 HostInitial = new Vector2(1.2f, -1.2f);
    static readonly Vector2 HostTarget = new Vector2(1.2f, 1.2f);
    static readonly Vector2 ClientInitial = new Vector2(-1.2f, 1.2f);
    static readonly Vector2 ClientTarget = new Vector2(-1.2f, -1.2f);

    static PlayerNetworkEntityComponent HostP, ClientP, Own, Remote;
    static NetworkEntityRegistry Reg;
    static Camera Cam;
    static MouseAimReader Reader;
    static Vector2 Offset;

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I2");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;
        Reg = pt.Resolve<NetworkEntityRegistry>();

        int myId = pt.Runner.LocalPlayer.PlayerId;
        pt.Publish("c4.pid." + pt.Role, myId);
        string hostText = await pt.WaitValue("c4.pid.host");
        string clientText = await pt.WaitValue("c4.pid.client");
        if (hostText == null || clientText == null) { pt.Check(pt.Role + ".ids", false, "player ids not published"); return; }
        int hostId = int.Parse(hostText), clientId = int.Parse(clientText);
        bool visible = await pt.Until(() => PlayersReady(pt, hostId, clientId), 15f);
        pt.Check(pt.Role + ".players_visible", visible, $"host id {hostId}, client id {clientId}");
        if (!visible) return;

        Own = pt.IsHost ? HostP : ClientP;
        Remote = pt.IsHost ? ClientP : HostP;
        // The input component is not under the entity root: the one with this peer's input authority is taken.
        var input = UnityEngine.Object.FindObjectsByType<PlayerNetworkInputComponent>(FindObjectsSortMode.None)
            .FirstOrDefault(i => i.Object == Own.Object || i.transform.root == Own.transform.root);
        FieldInfo field = typeof(PlayerNetworkInputComponent).GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic);
        var localCamera = UnityEngine.Object.FindFirstObjectByType<LocalCameraComponent>();
        Cam = localCamera != null ? localCamera.GetComponent<Camera>() : Camera.main;
        pt.Check(pt.Role + ".reader_replaceable", input != null && field != null && Cam != null,
            $"input={(input != null)} field={(field != null)} camera={(Cam != null)}");
        if (input == null || field == null || Cam == null) return;

        Vector2 initial = pt.IsHost ? HostInitial : ClientInitial;
        Vector2 target = pt.IsHost ? HostTarget : ClientTarget;
        PlayerFacingDirection expectedOwn = Nearest(target);
        PlayerFacingDirection expectedRemote = Nearest(pt.IsHost ? ClientTarget : HostTarget);
        object original = field.GetValue(input);
        Reader = new MouseAimReader { Move = Vector2.zero };
        field.SetValue(input, Reader);
        try
        {
            // 1. Initial aim, standing.
            Offset = initial;
            await Hold(pt, 0.6f);
            pt.Check(pt.Role + ".initial_facing_nearest", Own.FacingDirection == Nearest(initial),
                $"own={Own.FacingDirection} expected={Nearest(initial)}");

            pt.Signal("c4.p1." + pt.Role);
            await pt.WaitSignal("c4.p1." + (pt.IsHost ? "client" : "host"), 60f);

            // 2. Aim changes and the owner walks against it; the owner's own facing change is timed.
            Offset = target;
            Reader.Move = pt.IsHost ? Vector2.left : Vector2.right;
            float t0 = Time.realtimeSinceStartup;
            float changedAt = -1f;
            PlayerFacingDirection seen = Own.FacingDirection;
            while (Time.realtimeSinceStartup - t0 < 1.5f)
            {
                Reader.AimScreen = Cam.WorldToScreenPoint(Own.transform.position + (Vector3)Offset);
                if (changedAt < 0f && Own.FacingDirection == expectedOwn) changedAt = Time.realtimeSinceStartup - t0;
                if (changedAt >= 0f && Time.realtimeSinceStartup - t0 > 0.8f) break;
                await Task.Yield();
            }
            Reader.Move = Vector2.zero;
            await Hold(pt, 1.0f);
            pt.Check(pt.Role + ".own_facing_changed_without_host", changedAt >= 0f && changedAt <= 0.12f,
                changedAt >= 0f ? $"changed after {Playtest.F(changedAt)} s; round trip {Playtest.F((float)pt.Rtt)} s" : $"no change; facing={seen}");
            pt.Check(pt.Role + ".own_facing_expected", Own.FacingDirection == expectedOwn, $"own={Own.FacingDirection} expected={expectedOwn}");
            pt.Check(pt.Role + ".remote_facing_expected", Remote.FacingDirection == expectedRemote,
                $"remote={Remote.FacingDirection} expected={expectedRemote}");

            // Both peers compare their view: own and remote facing, and the other peer's view of the same two characters.
            pt.Publish("c4.view." + pt.Role, Own.FacingDirection + "|" + Remote.FacingDirection);
            pt.Signal("c4.view." + pt.Role);
            string peerRole = pt.IsHost ? "client" : "host";
            bool got = await pt.WaitSignal("c4.view." + peerRole, 60f);
            string peer = got ? pt.Read("c4.view." + peerRole) : null;
            if (peer == null) { pt.Check(pt.Role + ".peer_view", false, "peer view not received"); return; }
            string[] parts = peer.Split('|');
            pt.Check(pt.Role + ".peer_agrees_on_both_characters",
                parts[0] == Remote.FacingDirection.ToString() && parts[1] == Own.FacingDirection.ToString(),
                $"mine own={Own.FacingDirection} remote={Remote.FacingDirection}; peer own={parts[0]} remote={parts[1]}");
        }
        finally
        {
            field.SetValue(input, original);
        }
    }

    static async Task Hold(Playtest pt, float seconds)
    {
        await pt.Seconds(seconds, _ =>
        {
            if (Reader != null && Own != null) Reader.AimScreen = Cam.WorldToScreenPoint(Own.transform.position + (Vector3)Offset);
        });
    }

    static bool PlayersReady(Playtest pt, int hostId, int clientId)
    {
        var h = pt.PlayerObject(hostId);
        var c = pt.PlayerObject(clientId);
        HostP = h == null ? null : h.GetComponent<PlayerNetworkEntityComponent>();
        ClientP = c == null ? null : c.GetComponent<PlayerNetworkEntityComponent>();
        return HostP != null && ClientP != null;
    }

    static PlayerFacingDirection Nearest(Vector2 d)
    {
        PlayerFacingDirection best = PlayerFacingDirection.SouthEast;
        float bestDot = float.NegativeInfinity;
        foreach (PlayerFacingDirection f in Enum.GetValues(typeof(PlayerFacingDirection)))
        {
            float dot = Vector2.Dot(d.normalized, PlayerFacingDirectionUtility.ToVector(f).normalized);
            if (dot > bestDot) { bestDot = dot; best = f; }
        }
        return best;
    }
}
