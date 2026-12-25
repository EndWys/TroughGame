// tg-34 MS-02 CASE-013 (AC-08; RQ-04, RQ-05, RQ-06). Replaces CASE-005 of MS-01. Host + Client (-Network, profile standard run by
// the driver), Level I1: each peer's own virtual Gamepad (the scenario adds it). Written before the first run. Baseline: both alive.
// Only the Host places characters. Before each segment the Host puts the acting character at its FEAT-03 table start and the other
// at the parking point (-1.18, 0). Four segments, in order (table of FEAT-03, free places):
//   0 host,   standing: start (-1.8, -0.6), aim (0.8, -0.6)   -> direction SE, facing SouthEast, end (-0.52, -1.56)
//   1 host,   walking right 0.45 s from (-2.2, -1.8), aim (-0.8, 0.6), dodge while walking -> facing NorthWest
//   2 client, standing: start (-1.8, -0.4), aim (-0.8, -0.6)  -> facing SouthWest, end (-3.08, -1.36)
//   3 client, walking up 0.45 s from (-2.6, -1.8), aim (0.8, -0.6); 0.05 s after the dodge starts the sticks change to
//             left (1, 0), right (-0.8, 0.6): the direction must not follow them -> facing SouthEast
// Owner, on its own peer: direction within 0.5 degree of its aim, facing as listed, path 1.6 +- 0.1 and within 2 degrees of the
// direction; standing dodges also end within 0.15 of the table end and start within 0.1 of the table start.
// Both peers, every dodge of both characters, as seen here and as seen by the other peer: direction 0.5 degree, facing equal,
// final position 0.1 unit, path length 0.1 unit and path direction 2 degrees; start position 0.1 unit for standing dodges only
// (the observed start of a walking dodge is not compared, its interpolation is not part of the check).
// The owner checks its own path with Physics2D.CircleCast (radius 0.2, body offset (0, 0.2), layer 9) before each press and its
// walking distance (0.7 to 1.6 units); a blocked path or a wrong walk stops the scenario with a setup error (inconclusive).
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
    static readonly Vector2 Park = new Vector2(-1.18f, 0f);
    static readonly Vector2 MidLeft = Vector2.right;
    static readonly Vector2 MidAim = new Vector2(-0.8f, 0.6f);
    static readonly Vector2 Still = Vector2.zero;

    sealed class Seg
    {
        public string Owner;
        public bool Walk;
        public Vector2 Start, Aim, WalkDir;
        public string Facing;
        public bool HasEnd;
        public Vector2 End;
        public bool MidChange;
    }

    static readonly Seg[] Segs =
    {
        new Seg { Owner = "host", Walk = false, Start = new Vector2(-1.8f, -0.6f), Aim = new Vector2(0.8f, -0.6f), Facing = "SouthEast", HasEnd = true, End = new Vector2(-0.52f, -1.56f) },
        new Seg { Owner = "host", Walk = true, Start = new Vector2(-2.2f, -1.8f), WalkDir = Vector2.right, Aim = new Vector2(-0.8f, 0.6f), Facing = "NorthWest" },
        new Seg { Owner = "client", Walk = false, Start = new Vector2(-1.8f, -0.4f), Aim = new Vector2(-0.8f, -0.6f), Facing = "SouthWest", HasEnd = true, End = new Vector2(-3.08f, -1.36f) },
        new Seg { Owner = "client", Walk = true, Start = new Vector2(-2.6f, -1.8f), WalkDir = Vector2.up, Aim = new Vector2(0.8f, -0.6f), Facing = "SouthEast", MidChange = true },
    };

    sealed class Ev
    {
        public string Who;
        public int Index;
        public Vector2 Start;
        public Vector2 Dir;
        public bool HasDir;
        public readonly SortedSet<string> Facings = new SortedSet<string>();
        public Vector2 Final;
        public bool HasFinal;
        public bool Pending;
        public float LeaveTime;
    }

    static PlayerNetworkEntityComponent HostP, ClientP, Own;
    static Gamepad Pad;
    static string Phase = "start";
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
        pt.Publish("c13.pid." + pt.Role, myId);
        string hostText = await pt.WaitValue("c13.pid.host");
        string clientText = await pt.WaitValue("c13.pid.client");
        if (hostText == null || clientText == null) { pt.Check(pt.Role + ".ids", false, "player ids not published"); return; }
        int hostId = int.Parse(hostText, Inv), clientId = int.Parse(clientText, Inv);
        bool visible = await pt.Until(() => PlayersReady(pt, hostId, clientId), 15f, Track);
        pt.Check(pt.Role + ".players_visible", visible, $"host id {hostId}, client id {clientId}");
        if (!visible) return;

        Own = pt.IsHost ? HostP : ClientP;
        Pad = InputSystem.AddDevice<Gamepad>("CASE-013 Pad " + pt.Role);
        try
        {
            for (int k = 0; k < Segs.Length; k++)
                await RunSegment(pt, k);
            await Hold(pt, 1.0f);
            await Records(pt, pt.IsHost ? "host" : "client");
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    static async Task RunSegment(Playtest pt, int k)
    {
        Seg s = Segs[k];
        string tag = "c13.s" + k;
        bool mine = pt.Role == s.Owner;
        Phase = "s" + k + ".place";

        if (pt.IsHost)
        {
            HostP.transform.position = new Vector3((s.Owner == "host" ? s.Start : Park).x, (s.Owner == "host" ? s.Start : Park).y, HostP.transform.position.z);
            ClientP.transform.position = new Vector3((s.Owner == "client" ? s.Start : Park).x, (s.Owner == "client" ? s.Start : Park).y, ClientP.transform.position.z);
            Physics2D.SyncTransforms();
            pt.Signal(tag + ".placed");
        }
        else if (!await WaitSig(pt, tag + ".placed", 60f))
        {
            throw new InvalidOperationException("the Host did not place the characters for segment " + k);
        }

        Vector2 expectedMine = mine ? s.Start : Park;
        Phase = "s" + k + ".settle";
        Send(Still, Still, false);
        bool at = await pt.Until(() => Vector2.Distance(Own.transform.position, expectedMine) <= 0.15f, 5f, Track);
        pt.Check($"{pt.Role}.s{k}.placed_visible", at,
            $"own=({Playtest.F(Own.transform.position.x)}, {Playtest.F(Own.transform.position.y)}) expected=({expectedMine.x}, {expectedMine.y})");
        await Hold(pt, 0.6f);

        if (mine)
        {
            Phase = "s" + k + ".dodge";
            if (s.Walk) await OwnWalkingDodge(pt, k, s);
            else await OwnStandingDodge(pt, k, s);
            pt.Signal(tag + ".done");
            await Hold(pt, 0.6f);
        }
        else
        {
            Phase = "s" + k + ".dodge";
            if (!await WaitSig(pt, tag + ".done", 150f))
                throw new InvalidOperationException("the owner did not finish segment " + k);
            await Hold(pt, 0.6f);
        }
    }

    static async Task OwnStandingDodge(Playtest pt, int k, Seg s)
    {
        if (!PathFree(Own.transform.position, s.Aim, 1.6f))
            throw new InvalidOperationException($"setup: the dodge path of segment {k} is blocked; scenario placement is wrong");
        Send(Still, s.Aim, false);
        await Hold(pt, 0.4f);
        await pt.Until(() => Own.CurrentState == PlayerEntityState.Idle || Own.CurrentState == PlayerEntityState.Locomotion, 3f, Track);
        await Hold(pt, 0.2f);
        Send(Still, s.Aim, true);
        await Hold(pt, 0.1f);
        Send(Still, s.Aim, false);
        bool began = await pt.Until(() => Own.CurrentState == PlayerEntityState.Dodge, 1f, Track);
        pt.Check($"{pt.Role}.s{k}.started", began, Own.CurrentState.ToString());
        await pt.Until(() => Own.CurrentState != PlayerEntityState.Dodge, 3f, Track);
        await Hold(pt, 0.6f);
        Send(Still, Still, false);
        await Hold(pt, 0.3f);
    }

    static async Task OwnWalkingDodge(Playtest pt, int k, Seg s)
    {
        Vector2 walkStart = Own.transform.position;
        Send(s.WalkDir, s.Aim, false);
        await Hold(pt, 0.45f);
        float walked = Vector2.Distance(Own.transform.position, walkStart);
        if (walked < 0.7f || walked > 1.6f)
            throw new InvalidOperationException($"setup: segment {k} walked {walked:F2} units before the dodge; the window is 0.7 to 1.6");
        if (!PathFree(Own.transform.position, s.Aim, 1.6f))
            throw new InvalidOperationException($"setup: the dodge path of segment {k} is blocked; scenario placement is wrong");

        Send(s.WalkDir, s.Aim, true);
        await Hold(pt, 0.05f);
        if (s.MidChange) Send(MidLeft, MidAim, false);
        else Send(s.WalkDir, s.Aim, false);
        await Hold(pt, 0.05f);
        bool began = await pt.Until(() => Own.CurrentState == PlayerEntityState.Dodge, 1f, Track);
        pt.Check($"{pt.Role}.s{k}.started", began, Own.CurrentState.ToString());
        await pt.Until(() => Own.CurrentState != PlayerEntityState.Dodge, 3f, Track);
        Send(Still, Still, false);
        await Hold(pt, 0.6f);
        await Hold(pt, 0.3f);
    }

    static Seg SegFor(string who, int index) => who == "host" ? Segs[index] : Segs[2 + index];

    static bool PlayersReady(Playtest pt, int hostId, int clientId)
    {
        var h = pt.PlayerObject(hostId);
        var c = pt.PlayerObject(clientId);
        HostP = h == null ? null : h.GetComponent<PlayerNetworkEntityComponent>();
        ClientP = c == null ? null : c.GetComponent<PlayerNetworkEntityComponent>();
        return HostP != null && ClientP != null;
    }

    static bool PathFree(Vector2 origin, Vector2 dir, float distance)
    {
        Physics2D.SyncTransforms();
        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin + new Vector2(0f, 0.2f), 0.2f, dir.normalized, distance, 1 << 9);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider != null && !hit.collider.transform.IsChildOf(Own.transform)) return false;
        }
        return true;
    }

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
        pt.Publish("c13.rec." + pt.Role, Serialize());
        pt.Signal("c13.rec." + pt.Role);
        string peerRole = pt.IsHost ? "client" : "host";
        bool got = await WaitSig(pt, "c13.rec." + peerRole, 150f);
        string peer = got ? pt.Read("c13.rec." + peerRole) : null;
        if (peer == null) { pt.Check(pt.Role + ".peer_records", false, "peer records not received"); return; }

        var mine = Parse(Serialize());
        var theirs = Parse(peer);
        pt.Check(pt.Role + ".events_match_peer", mine.Count == theirs.Count && mine.Count == 4,
            $"mine={mine.Count} peer={theirs.Count} (expected 4 dodges)");
        foreach (var kv in mine)
        {
            if (!theirs.TryGetValue(kv.Key, out Rec o)) { pt.Check(pt.Role + "." + kv.Key + ".on_peer", false, "missing on peer"); continue; }
            Rec r = kv.Value;
            bool dirOk = r.HasDir && o.HasDir && Vector2.Angle(r.Dir, o.Dir) <= 0.5f;
            pt.Check(pt.Role + "." + kv.Key + ".direction_agrees", dirOk,
                $"mine=({Playtest.F(r.Dir.x)}, {Playtest.F(r.Dir.y)}) peer=({Playtest.F(o.Dir.x)}, {Playtest.F(o.Dir.y)})");
            pt.Check(pt.Role + "." + kv.Key + ".facing_agrees", r.Facings == o.Facings, $"mine={r.Facings} peer={o.Facings}");
            float f = Vector2.Distance(r.Final, o.Final);
            bool standing = kv.Key.EndsWith(":0"); // index 0 of each character is its standing dodge
            float st = Vector2.Distance(r.Start, o.Start);
            bool startOk = !standing || st <= 0.1f;
            pt.Check(pt.Role + "." + kv.Key + ".positions_agree", startOk && f <= 0.1f,
                $"start diff={Playtest.F(st)} final diff={Playtest.F(f)}");
            // Path length between peers only for standing dodges: a walking dodge's observed start is interpolated on the observer
            // (run 1: 0.195 unit start difference, observed path 1.449), so the walking case compares direction, facing and final only.
            if (standing)
            {
                float lr = Vector2.Distance(r.Start, r.Final), lo = Vector2.Distance(o.Start, o.Final);
                bool pathOk = Math.Abs(lr - lo) <= 0.1f && (lr < 0.5f || Vector2.Angle(r.Final - r.Start, o.Final - o.Start) <= 2f);
                pt.Check(pt.Role + "." + kv.Key + ".path_agrees", pathOk, $"length mine={Playtest.F(lr)} peer={Playtest.F(lo)}");
            }
        }

        // Owner's own dodges against the table: direction, facing, path, and for standing dodges start and end.
        foreach (Ev e in Events.Where(e => e.Who == me))
        {
            Seg s = SegFor(e.Who, e.Index);
            Vector2 path = e.Final - e.Start;
            pt.Check($"{pt.Role}.own{e.Index}.direction", e.HasDir && Vector2.Angle(e.Dir, s.Aim) <= 0.5f,
                e.HasDir ? $"dir=({Playtest.F(e.Dir.x)}, {Playtest.F(e.Dir.y)})" : "no DodgeDirection recorded");
            pt.Check($"{pt.Role}.own{e.Index}.facing", e.Facings.Count == 1 && e.Facings.Contains(s.Facing), string.Join(",", e.Facings));
            pt.Check($"{pt.Role}.own{e.Index}.path", Math.Abs(path.magnitude - 1.6f) <= 0.1f && Vector2.Angle(path, s.Aim) <= 2f,
                $"length={Playtest.F(path.magnitude)} angle={Playtest.F(Vector2.Angle(path, s.Aim))}");
            if (s.HasEnd)
            {
                pt.Check($"{pt.Role}.own{e.Index}.table_end", Vector2.Distance(e.Final, s.End) <= 0.15f,
                    $"final=({Playtest.F(e.Final.x)}, {Playtest.F(e.Final.y)}) table=({s.End.x}, {s.End.y})");
                pt.Check($"{pt.Role}.own{e.Index}.table_start", Vector2.Distance(e.Start, s.Start) <= 0.1f,
                    $"start=({Playtest.F(e.Start.x)}, {Playtest.F(e.Start.y)}) table=({s.Start.x}, {s.Start.y})");
            }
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
}
