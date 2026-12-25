// tg-34 MS-02 CASE-012 (AC-14; RQ-12, MS-02-REV-004). Host + Client (-Network, profile standard run by the driver), Level I1: each
// peer's own virtual Gamepad (the scenario adds it). Written before the first run. Baseline: both players alive, not dead.
// Two directions, each with a fresh placement by the Host (only the Host places characters):
//   Direction 1: Host acts, Client is idle. Host at (-0.6, -1.4), Client at (-1.18, 0).
//   Direction 2: Client acts, Host is idle. Client at (-0.6, -1.4), Host at (-1.18, 0).
// Each direction: the idle peer holds its right stick at (0, 0.5) (its camera shift up, about 0.3) and waits for the settle;
// the acting peer presses right stick (1, 0) with South (dodge to the right) and holds the stick through the dodge.
// Expected:
//  Acting peer: its LocalCameraComponent dodge-follow flag (private _isDodgeFollow) is true during its dodge and false after it;
//               its path is 1.6 +- 0.1 to the right.
//  Idle peer:   its camera offset from its own character stays within 0.02 of the offset it settled at, during the whole dodge
//               and 0.5 s after it; its dodge-follow flag never becomes true; it sees the other character in the Dodge state.
// The acting peer checks its own path with Physics2D.CircleCast (radius 0.2, body offset (0, 0.2), layer 9) before the press;
// a blocked path stops the scenario with a setup error (inconclusive), not a product result.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class PlaytestScenario
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly Vector2 DodgeGround = new Vector2(-0.6f, -1.4f);
    static readonly Vector2 Park = new Vector2(-1.18f, 0f);
    static readonly Vector2 UpHalf = new Vector2(0f, 0.5f);
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Still = Vector2.zero;
    static readonly FieldInfo DodgeFollowField = typeof(LocalCameraComponent).GetField("_isDodgeFollow", BindingFlags.Instance | BindingFlags.NonPublic);

    sealed class Frame
    {
        public string Phase;
        public Vector2 Player;
        public Vector2 Offset;
        public bool Flag;
        public PlayerEntityState Own;
        public PlayerEntityState Remote;
    }

    static ILocalInputReader Reader;
    static PlayerNetworkEntityComponent HostP, ClientP, Own, Remote;
    static LocalCameraComponent Lc;
    static Camera Cam;
    static Gamepad Pad;
    static string Phase = "start";
    static readonly List<Frame> Frames = new List<Frame>();

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;

        int myId = pt.Runner.LocalPlayer.PlayerId;
        pt.Publish("c12.pid." + pt.Role, myId);
        string hostText = await pt.WaitValue("c12.pid.host");
        string clientText = await pt.WaitValue("c12.pid.client");
        if (hostText == null || clientText == null) { pt.Check(pt.Role + ".ids", false, "player ids not published"); return; }
        int hostId = int.Parse(hostText, Inv), clientId = int.Parse(clientText, Inv);
        bool visible = await pt.Until(() => PlayersReady(pt, hostId, clientId), 15f, Track);
        pt.Check(pt.Role + ".players_visible", visible, $"host id {hostId}, client id {clientId}");
        if (!visible) return;

        Own = pt.IsHost ? HostP : ClientP;
        Remote = pt.IsHost ? ClientP : HostP;
        Lc = UnityEngine.Object.FindFirstObjectByType<LocalCameraComponent>();
        Cam = Lc != null ? Lc.GetComponent<Camera>() : null;
        bool ready = Lc != null && Cam != null && DodgeFollowField != null;
        pt.Check(pt.Role + ".camera_found", ready, $"camera={(Lc != null)} flag={(DodgeFollowField != null)}");
        if (!ready) return;

        Reader = pt.Resolve<ILocalInputReader>();
        Pad = InputSystem.AddDevice<Gamepad>("CASE-012 Pad " + pt.Role);
        try
        {
            await Direction(pt, 1, acting: "host");
            await Direction(pt, 2, acting: "client");
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    static async Task Direction(Playtest pt, int d, string acting)
    {
        string tag = "c12.d" + d;
        string me = pt.Role;
        bool iAct = me == acting;
        string idleRole = acting == "host" ? "client" : "host";

        Phase = "d" + d + ".place";
        if (pt.IsHost)
        {
            PlayerNetworkEntityComponent actingP = acting == "host" ? HostP : ClientP;
            PlayerNetworkEntityComponent idleP = acting == "host" ? ClientP : HostP;
            actingP.transform.position = new Vector3(DodgeGround.x, DodgeGround.y, actingP.transform.position.z);
            idleP.transform.position = new Vector3(Park.x, Park.y, idleP.transform.position.z);
            Physics2D.SyncTransforms();
            pt.Signal(tag + ".placed");
        }
        else
        {
            bool got = await WaitSig(pt, tag + ".placed", 60f);
            if (!got) { pt.Check(me + ".d" + d + ".placed", false, "the Host did not place the characters"); return; }
        }

        Vector2 expectedMine = iAct ? DodgeGround : Park;
        Phase = "d" + d + ".settle";
        Send(Still, Still, false);
        bool at = await pt.Until(() => Vector2.Distance(Own.transform.position, expectedMine) <= 0.15f, 5f, Track);
        pt.Check(me + ".d" + d + ".placed_visible", at,
            $"own=({Playtest.F(Own.transform.position.x)}, {Playtest.F(Own.transform.position.y)}) expected=({expectedMine.x}, {expectedMine.y})");
        await Hold(pt, 0.8f);

        if (!iAct)
        {
            // Idle peer: a stick shift of its own, settled before the other peer dodges.
            Phase = "d" + d + ".idle";
            // Run 1 measured the baseline while the camera was still catching up after the placement (client baseline x 1.18),
            // and used a literal 0.3 that ignores the stick dead zone (0.5 deflection reads 0.43). Both fixed: wait until the
            // offset is still for 0.5 s, then take the baseline; the expected shift is rule-based (0.6 x the action value).
            Send(Still, UpHalf, false);
            Vector2 last = Offset();
            int still = 0;
            bool settled = false;
            for (int i = 0; i < 80 && !settled; i++)
            {
                await Hold(pt, 0.1f);
                Vector2 now = Offset();
                still = Vector2.Distance(now, last) <= 0.005f ? still + 1 : 0;
                last = now;
                settled = still >= 5;
            }
            Vector2 baseline = Offset();
            Vector2 actionValue = Reader.ReadValue<Vector2>(PlayerInputActionConstants.AimStick);
            pt.Check(me + ".d" + d + ".idle_settled", settled, $"baseline=({Playtest.F(baseline.x)}, {Playtest.F(baseline.y)})");
            pt.Check(me + ".d" + d + ".idle_shift_set", Vector2.Distance(baseline, actionValue * 0.6f) <= 0.02f,
                $"baseline=({Playtest.F(baseline.x)}, {Playtest.F(baseline.y)}) action=({Playtest.F(actionValue.x)}, {Playtest.F(actionValue.y)})");
            pt.Signal(tag + ".idle_ready");

            Phase = "d" + d + ".watch";
            await WaitSig(pt, tag + ".done", 60f);
            await Hold(pt, 0.5f);
            Send(Still, Still, false);
            await Hold(pt, 0.2f);

            List<Frame> watch = Frames.Where(f => f.Phase == "d" + d + ".watch").ToList();
            float maxDev = watch.Count == 0 ? float.PositiveInfinity : watch.Max(f => Vector2.Distance(f.Offset, baseline));
            pt.Check(me + ".d" + d + ".idle_shift_kept", watch.Count > 0 && maxDev <= 0.02f,
                $"frames={watch.Count} max deviation={Playtest.F(maxDev)}");
            pt.Check(me + ".d" + d + ".idle_flag_stays_false", watch.Count > 0 && watch.All(f => !f.Flag), "");
            pt.Check(me + ".d" + d + ".sees_other_dodge", watch.Any(f => f.Remote == PlayerEntityState.Dodge), "");
        }
        else
        {
            bool got = await WaitSig(pt, tag + ".idle_ready", 60f);
            if (!got) { pt.Check(me + ".d" + d + ".idle_ready", false, "the idle peer did not settle"); return; }

            Vector2 start = Own.transform.position;
            if (!PathFree(Right, 1.6f))
                throw new InvalidOperationException("setup: the dodge path (1.6 to the right from (-0.6, -1.4)) is blocked; scenario placement is wrong");

            Phase = "d" + d + ".dodge";
            Send(Still, Right, south: true);
            await Hold(pt, 0.1f);
            bool began = await pt.Until(() => Own.CurrentState == PlayerEntityState.Dodge, 1f, Track);
            pt.Check(me + ".d" + d + ".started", began, Own.CurrentState.ToString());
            await pt.Until(() => Own.CurrentState != PlayerEntityState.Dodge, 3f, Track);
            await Hold(pt, 0.6f);
            Send(Still, Still, false);
            await Hold(pt, 0.3f);

            List<Frame> dodge = Frames.Where(f => f.Phase == "d" + d + ".dodge").ToList();
            List<Frame> during = dodge.Where(f => f.Own == PlayerEntityState.Dodge).ToList();
            pt.Check(me + ".d" + d + ".flag_true_during_dodge", during.Any(f => f.Flag), $"dodge frames={during.Count}");
            pt.Check(me + ".d" + d + ".flag_false_after_dodge", dodge.Count > 0 && !dodge.Last().Flag, "");
            if (during.Count > 0)
            {
                Vector2 path = dodge.Last().Player - start;
                pt.Check(me + ".d" + d + ".path_1.6_right", Math.Abs(path.magnitude - 1.6f) <= 0.1f && Vector2.Angle(path, Vector2.right) <= 2f,
                    $"length={Playtest.F(path.magnitude)} angle={Playtest.F(Vector2.Angle(path, Vector2.right))}");
            }
            pt.Signal(tag + ".done");
        }
    }

    static bool PlayersReady(Playtest pt, int hostId, int clientId)
    {
        var h = pt.PlayerObject(hostId);
        var c = pt.PlayerObject(clientId);
        HostP = h == null ? null : h.GetComponent<PlayerNetworkEntityComponent>();
        ClientP = c == null ? null : c.GetComponent<PlayerNetworkEntityComponent>();
        return HostP != null && ClientP != null;
    }

    static bool PathFree(Vector2 dir, float distance)
    {
        Physics2D.SyncTransforms();
        Vector2 origin = Own.transform.position;
        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin + new Vector2(0f, 0.2f), 0.2f, dir.normalized, distance, 1 << 9);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider != null && !hit.collider.transform.IsChildOf(Own.transform)) return false;
        }
        return true;
    }

    static Vector2 Offset() => (Vector2)Cam.transform.position - (Vector2)Own.transform.position;

    static void Send(Vector2 left, Vector2 rightStick, bool south)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = rightStick;
        state = state.WithButton(GamepadButton.South, south);
        InputSystem.QueueStateEvent(Pad, state);
    }

    static async Task Hold(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());

    static async Task<bool> WaitSig(Playtest pt, string name, float timeout)
    {
        Task<bool> wait = pt.WaitSignal(name, timeout);
        while (!wait.IsCompleted) { Track(); await Playtest.NextFrame(); }
        return await wait;
    }

    // Every rendered frame of this peer: its own camera offset and flag, and both characters' states.
    static void Track()
    {
        if (HostP == null || ClientP == null || Cam == null || Lc == null) return;
        Frames.Add(new Frame
        {
            Phase = Phase,
            Player = Own.transform.position,
            Offset = Offset(),
            Flag = (bool)DodgeFollowField.GetValue(Lc),
            Own = Own.CurrentState,
            Remote = Remote.CurrentState,
        });
    }
}
