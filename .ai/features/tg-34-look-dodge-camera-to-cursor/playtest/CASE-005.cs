// tg-34 MS-01 CASE-005 (AC-08; RQ-04, RQ-05, RQ-06). Host + Client (-Network, profile standard run by the driver), Level I1: each
// peer's own virtual Gamepad (the scenario adds it; pt.Pad is not used). Written before the first run.
// Baseline: both players alive, not dead.
// Turn order: the Host dodges first (H-S standing, H-W walking), then the Client (C-S standing, C-W walking). Each owner:
//   S: right stick aim A = (0.8, 0.6), standing, dodge.           Expected: direction A, facing NorthEast.
//   W: left stick walks left (-1, 0), right stick aim B = (0.8, -0.6), dodge while walking.
//      Expected: direction B, facing SouthEast. The Client also changes both sticks 0.05 s after its dodge starts
//      (right stick (-0.8, 0.6), left stick right): the direction must not follow them.
// Both peers record every dodge event of both characters (a dodge starts at the state change to Dodge): start position,
// DodgeDirection (first non-zero value), facing during the dodge, and the final position 0.3 s after the dodge ended.
// Checks:
//   - owner: direction within 0.5 degree of the expected one, facing as expected, path 1.6 +- 0.1 and within 2 degrees of the direction;
//   - both peers: each event of a character, as seen here and as seen by the other peer, agrees within the FEAT-02 tolerances:
//     direction 0.5 degree, facing equal, start and final positions 0.1 unit, path length 0.1 unit, path direction 2 degrees.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public static class PlaytestScenario
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly Vector2 A = new Vector2(0.8f, 0.6f);
    static readonly Vector2 B = new Vector2(0.8f, -0.6f);
    static readonly Vector2 MidAim = new Vector2(-0.8f, 0.6f);
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Still = Vector2.zero;

    sealed class Ev
    {
        public string Who;          // "host" or "client": whose character
        public int Index;           // dodge number of that character in this run
        public Vector2 Start;
        public Vector2 Dir;
        public bool HasDir;
        public readonly SortedSet<string> Facings = new SortedSet<string>();
        public Vector2 Final;
        public bool HasFinal;
        public bool Pending;        // the dodge ended; Final is taken 0.3 s later
        public float LeaveTime;
    }

    static PlayerNetworkEntityComponent HostP, ClientP, Own, Remote;
    static Gamepad Pad;
    static readonly List<Ev> Events = new List<Ev>();
    static readonly Dictionary<string, PlayerEntityState> LastState = new Dictionary<string, PlayerEntityState>();
    static readonly Dictionary<string, Ev> Current = new Dictionary<string, Ev>();
    static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;

        int myId = pt.Runner.LocalPlayer.PlayerId;
        pt.Publish("c5.pid." + pt.Role, myId);
        string hostText = await pt.WaitValue("c5.pid.host");
        string clientText = await pt.WaitValue("c5.pid.client");
        if (hostText == null || clientText == null) { pt.Check(pt.Role + ".ids", false, "player ids not published"); return; }
        int hostId = int.Parse(hostText, Inv), clientId = int.Parse(clientText, Inv);
        bool visible = await pt.Until(() => PlayersReady(pt, hostId, clientId), 15f, Track);
        pt.Check(pt.Role + ".players_visible", visible, $"host id {hostId}, client id {clientId}");
        if (!visible) return;

        Own = pt.IsHost ? HostP : ClientP;
        Remote = pt.IsHost ? ClientP : HostP;
        string me = pt.IsHost ? "host" : "client";
        Pad = InputSystem.AddDevice<Gamepad>("CASE-005 Pad " + pt.Role);
        try
        {
            if (pt.IsHost)
            {
                await OwnDodges(pt, me, changeMidDodge: false);
                pt.Signal("c5.host.done");
                await WaitSig(pt, "c5.client.done", 150f);
            }
            else
            {
                await WaitSig(pt, "c5.host.done", 150f);
                await OwnDodges(pt, me, changeMidDodge: true);
                pt.Signal("c5.client.done");
            }
            await Hold(pt, 1.0f);
            await Records(pt, me);
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    // ---------- owner's own dodges ----------

    static async Task OwnDodges(Playtest pt, string me, bool changeMidDodge)
    {
        // S: standing, aim A.
        Send(Still, A, false);
        await Hold(pt, 0.4f);
        await Until(pt, () => Own.CurrentState == PlayerEntityState.Idle || Own.CurrentState == PlayerEntityState.Locomotion, 3f);
        await Hold(pt, 0.2f);
        Send(Still, A, true);
        await Hold(pt, 0.1f);
        Send(Still, A, false);
        bool began = await Until(pt, () => Own.CurrentState == PlayerEntityState.Dodge, 1f);
        pt.Check(pt.Role + ".S.started", began, Own.CurrentState.ToString());
        await Until(pt, () => Own.CurrentState != PlayerEntityState.Dodge, 3f);
        await Hold(pt, 0.6f);
        Send(Still, Still, false);
        await Hold(pt, 0.3f);

        // W: walking left, aim B, dodge; the Client changes both sticks during its dodge.
        Send(Left, B, false);
        await Hold(pt, 0.4f);
        Send(Left, B, true);
        await Hold(pt, 0.1f);
        Send(Left, B, false);
        began = await Until(pt, () => Own.CurrentState == PlayerEntityState.Dodge, 1f);
        pt.Check(pt.Role + ".W.started", began, Own.CurrentState.ToString());
        if (changeMidDodge)
        {
            await Hold(pt, 0.05f);
            Send(Right, MidAim, false);
        }
        await Until(pt, () => Own.CurrentState != PlayerEntityState.Dodge, 3f);
        Send(Still, Still, false);
        await Hold(pt, 0.6f);
        await Hold(pt, 0.3f);
    }

    // ---------- recording ----------

    static bool PlayersReady(Playtest pt, int hostId, int clientId)
    {
        var h = pt.PlayerObject(hostId);
        var c = pt.PlayerObject(clientId);
        HostP = h == null ? null : h.GetComponent<PlayerNetworkEntityComponent>();
        ClientP = c == null ? null : c.GetComponent<PlayerNetworkEntityComponent>();
        return HostP != null && ClientP != null;
    }

    // Both characters, every rendered frame: a new dodge event on the state change to Dodge.
    static void Track()
    {
        if (HostP == null || ClientP == null) return;
        Observe("host", HostP);
        Observe("client", ClientP);
    }

    static void Observe(string who, PlayerNetworkEntityComponent p)
    {
        PlayerEntityState now = p.CurrentState;
        LastState.TryGetValue(who, out PlayerEntityState prev);
        Current.TryGetValue(who, out Ev ev);
        if (now == PlayerEntityState.Dodge && prev != PlayerEntityState.Dodge)
        {
            Counts.TryGetValue(who, out int n);
            Counts[who] = n + 1;
            ev = new Ev { Who = who, Index = n, Start = p.transform.position };
            Events.Add(ev);
            Current[who] = ev;
        }
        if (now == PlayerEntityState.Dodge && ev != null)
        {
            if (!ev.HasDir && p.DodgeDirection.sqrMagnitude > 0.0001f) { ev.Dir = p.DodgeDirection; ev.HasDir = true; }
            ev.Facings.Add(p.FacingDirection.ToString());
        }
        if (now != PlayerEntityState.Dodge && prev == PlayerEntityState.Dodge && ev != null)
        {
            ev.Pending = true;
            ev.LeaveTime = Time.realtimeSinceStartup;
            Current.Remove(who);
        }
        foreach (Ev e in Events.Where(e => e.Pending && !e.HasFinal && Time.realtimeSinceStartup - e.LeaveTime >= 0.3f))
        {
            PlayerNetworkEntityComponent owner = e.Who == "host" ? HostP : ClientP;
            e.Final = owner.transform.position;
            e.HasFinal = true;
        }
        LastState[who] = now;
    }

    static async Task Records(Playtest pt, string me)
    {
        await pt.Until(() => Events.All(e => e.HasFinal), 3f, Track);
        pt.Publish("c5.rec." + pt.Role, Serialize());
        pt.Signal("c5.rec." + pt.Role);
        string peerRole = pt.IsHost ? "client" : "host";
        bool got = await WaitSig(pt, "c5.rec." + peerRole, 150f);
        string peer = got ? pt.Read("c5.rec." + peerRole) : null;
        if (peer == null) { pt.Check(pt.Role + ".peer_records", false, "peer records not received"); return; }

        var mine = Parse(Serialize());
        var theirs = Parse(peer);
        pt.Check(pt.Role + ".events_match_peer", mine.Count == theirs.Count && mine.Count > 0,
            $"mine={mine.Count} peer={theirs.Count}");
        foreach (var kv in mine)
        {
            if (!theirs.TryGetValue(kv.Key, out Rec o)) { pt.Check(pt.Role + "." + kv.Key + ".on_peer", false, "missing on peer"); continue; }
            Rec r = kv.Value;
            bool dirOk = r.HasDir && o.HasDir && Vector2.Angle(r.Dir, o.Dir) <= 0.5f;
            pt.Check(pt.Role + "." + kv.Key + ".direction_agrees", dirOk,
                $"mine=({Playtest.F(r.Dir.x)}, {Playtest.F(r.Dir.y)}) peer=({Playtest.F(o.Dir.x)}, {Playtest.F(o.Dir.y)})");
            pt.Check(pt.Role + "." + kv.Key + ".facing_agrees", r.Facings == o.Facings, $"mine={r.Facings} peer={o.Facings}");
            float s = Vector2.Distance(r.Start, o.Start), f = Vector2.Distance(r.Final, o.Final);
            pt.Check(pt.Role + "." + kv.Key + ".positions_agree", s <= 0.1f && f <= 0.1f,
                $"start diff={Playtest.F(s)} final diff={Playtest.F(f)}");
            float lr = Vector2.Distance(r.Start, r.Final), lo = Vector2.Distance(o.Start, o.Final);
            bool pathOk = Math.Abs(lr - lo) <= 0.1f && (lr < 0.5f || Vector2.Angle(r.Final - r.Start, o.Final - o.Start) <= 2f);
            pt.Check(pt.Role + "." + kv.Key + ".path_agrees", pathOk, $"length mine={Playtest.F(lr)} peer={Playtest.F(lo)}");
        }

        // Owner's own dodges against the expected direction, facing and length (observed on this peer, 2 degree tolerance).
        var ownWho = me;
        foreach (Ev e in Events.Where(e => e.Who == ownWho))
        {
            Vector2 expected = e.Index == 0 ? A : B;
            string expectedFacing = e.Index == 0 ? "NorthEast" : "SouthEast";
            Vector2 path = e.Final - e.Start;
            pt.Check($"{pt.Role}.own{e.Index}.direction", e.HasDir && Vector2.Angle(e.Dir, expected) <= 0.5f,
                e.HasDir ? $"dir=({Playtest.F(e.Dir.x)}, {Playtest.F(e.Dir.y)})" : "no DodgeDirection recorded");
            pt.Check($"{pt.Role}.own{e.Index}.facing", e.Facings.Count == 1 && e.Facings.Contains(expectedFacing), string.Join(",", e.Facings));
            pt.Check($"{pt.Role}.own{e.Index}.path", Math.Abs(path.magnitude - 1.6f) <= 0.1f && Vector2.Angle(path, expected) <= 2f,
                $"length={Playtest.F(path.magnitude)} angle={Playtest.F(Vector2.Angle(path, expected))}");
        }
    }

    // ---------- serialization ----------

    sealed class Rec
    {
        public Vector2 Start, Dir, Final;
        public bool HasDir;
        public string Facings;
    }

    static string Serialize()
    {
        var parts = new List<string>();
        foreach (Ev e in Events.Where(x => x.HasFinal))
        {
            parts.Add(string.Join("/", new[]
            {
                e.Who + ":" + e.Index,
                F(e.Start.x), F(e.Start.y), e.HasDir ? "1" : "0", F(e.Dir.x), F(e.Dir.y), F(e.Final.x), F(e.Final.y),
                string.Join(",", e.Facings),
            }));
        }
        return string.Join(";", parts);
    }

    static Dictionary<string, Rec> Parse(string text)
    {
        var result = new Dictionary<string, Rec>();
        if (string.IsNullOrEmpty(text)) return result;
        foreach (string item in text.Split(';'))
        {
            string[] f = item.Split('/');
            if (f.Length != 9) continue;
            result[f[0]] = new Rec
            {
                Start = new Vector2(P(f[1]), P(f[2])),
                HasDir = f[3] == "1",
                Dir = new Vector2(P(f[4]), P(f[5])),
                Final = new Vector2(P(f[6]), P(f[7])),
                Facings = f[8],
            };
        }
        return result;
    }

    static string F(float v) => v.ToString("R", Inv);
    static float P(string s) => float.Parse(s, Inv);

    // ---------- input and waits ----------

    static void Send(Vector2 left, Vector2 right, bool south)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = right;
        state = state.WithButton(GamepadButton.South, south);
        InputSystem.QueueStateEvent(Pad, state);
    }

    static async Task Hold(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());
    static async Task<bool> Until(Playtest pt, Func<bool> condition, float timeout) => await pt.Until(condition, timeout, Track);

    // Signal waits keep sampling both characters: the other owner dodges during them.
    static async Task<bool> WaitSig(Playtest pt, string name, float timeout)
    {
        Task<bool> wait = pt.WaitSignal(name, timeout);
        while (!wait.IsCompleted) { Track(); await Playtest.NextFrame(); }
        return await wait;
    }
}
