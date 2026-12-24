// tg-31 MS-01 CASE-007 (AC-07; RQ-01, RQ-06). Host + Client (-Network, profile standard run by the driver), Level I2: on the
// Client the PlayerNetworkInputComponent's ILocalInputReader is replaced in memory by a reader that reports a mouse
// point aim (LastPressDevice KeyboardMouse, AimPoint = screen position of a world point through the scene camera), and
// the original reader is put back at the end. Written before the first run. Baseline: both alive, full health, no enemy.
// Steps (the Client attacks, the Host decides damage):
//   A  standing: the Client's aim point is origin + (-1.5, -1.0) (direction SouthWest); the Host places two AI-disabled
//      enemies 0.7 from the client on both sides of that aim line. Expected: direction = normalized offset within 0.5 degree,
//      facing SouthWest, LatestAim.Kind Point; the aimed-side enemy takes damage, the opposite one does not.
//   B  after walking: the Client walks right for 0.6 s, stops and waits for Idle, then aims at origin + (-2, 1)
//      (direction NorthWest) and attacks; the same expectations with NorthWest.
// The Client reads the same enemy health as the Host (within 3 s). Both peers compare the ExecutionId records of
// CombatAction.Direction and FacingDirection (0.5 degree, equal facing).
// Note: "immediately after walking" is taken as the first attack after the walk has ended at Idle: the enemies must be
// placed before the attack, so the stop point has to be known.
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
    static readonly Vector2 OffsetA = new Vector2(-1.5f, -1f);
    static readonly Vector2 OffsetB = new Vector2(-2f, 1f);
    static readonly Vector2 Right = Vector2.right;

    sealed class Rec
    {
        public Vector2 Dir;
        public PlayerFacingDirection Facing;
    }

    // Mouse aim as the Client's input reader would report it: the world point is projected through the scene camera.
    sealed class MouseAimReader : ILocalInputReader
    {
        public Camera Cam;
        public Vector2 AimWorld;
        public Vector2 Move;
        public bool AttackHeld;

        public void Capture() { }

        public T ReadValue<T>(string actionPath) where T : struct
        {
            object value;
            if (actionPath == PlayerInputActionConstants.Move) value = Move;
            else if (actionPath == PlayerInputActionConstants.AimPoint) value = (Vector2)Cam.WorldToScreenPoint(AimWorld);
            else value = Vector2.zero;
            return (T)value;
        }

        public LocalButtonStateData ReadButton(string actionPath)
        {
            if (actionPath == PlayerInputActionConstants.Attack)
                return new LocalButtonStateData(AttackHeld, AttackHeld, false, AttackHeld, LocalInputDeviceKind.KeyboardMouse);
            return new LocalButtonStateData(false, false, false, false);
        }
    }

    static readonly Dictionary<string, Rec> Recs = new Dictionary<string, Rec>();
    static NetworkEntityRegistry Reg;
    static PlayerNetworkEntityComponent HostP, ClientP;

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I2");
        if (!await pt.WaitForScene()) return;
        if (!await pt.StartNetwork()) return;
        Reg = pt.Resolve<NetworkEntityRegistry>();

        int myId = pt.Runner.LocalPlayer.PlayerId;
        pt.Publish("pid." + pt.Role, myId);
        string hostText = await pt.WaitValue("pid.host");
        string clientText = await pt.WaitValue("pid.client");
        if (hostText == null || clientText == null) { pt.Check(pt.Role + ".ids", false, "player ids not published"); return; }
        int hostId = int.Parse(hostText, Inv);
        int clientId = int.Parse(clientText, Inv);
        bool visible = await Until(pt, () => PlayersReady(pt, hostId, clientId), 15f);
        pt.Check(pt.Role + ".players_visible", visible, $"host id {hostId}, client id {clientId}");
        if (!visible) return;

        if (pt.IsHost) await HostFlow(pt);
        else await ClientFlow(pt, myId);
    }

    // ---------- Host ----------

    static async Task HostFlow(Playtest pt)
    {
        await HostStep(pt, "A", OffsetA);
        await HostStep(pt, "B", OffsetB);
        await Records(pt, "host", "client");
    }

    static async Task HostStep(Playtest pt, string tag, Vector2 offset)
    {
        bool got = await WaitSig(pt,tag + ".origin", 150f);
        pt.Check("host." + tag + ".origin_received", got, tag + ".origin");
        if (!got) return;
        Vector2 origin = ParseVector(pt.Read(tag + ".origin"));
        var pair = await PlaceEnemies(pt, origin, offset.normalized);
        if (pair == null) { pt.Signal(tag + ".enemies"); pt.Signal(tag + ".checked"); return; }
        int[] before = { pair[0].Health, pair[1].Health };
        pt.Signal(tag + ".enemies");

        bool attacked = await WaitSig(pt,tag + ".attacked", 60f);
        pt.Check("host." + tag + ".attack_finished", attacked, tag + ".attacked");
        await Wait(pt, 0.5f);
        pt.Check("host." + tag + ".aimed_side_damaged", pair[0].Health < before[0], $"aimed hp {before[0]} -> {pair[0].Health}");
        pt.Check("host." + tag + ".opposite_side_untouched", pair[1].Health == before[1], $"opposite hp {before[1]} -> {pair[1].Health}");
        pt.Publish(tag + ".ids", pair[0].EntityId.ToString() + "," + pair[1].EntityId.ToString());
        pt.Publish(tag + ".hp", pair[0].Health.ToString(Inv) + "," + pair[1].Health.ToString(Inv));
        pt.Signal(tag + ".checked");

        await WaitSig(pt,tag + ".compared", 60f);
        await ClearEnemies(pt);
    }

    // ---------- Client ----------

    static async Task ClientFlow(Playtest pt, int myId)
    {
        var me = ClientP;
        var cam = UnityEngine.Object.FindFirstObjectByType<LocalCameraComponent>();
        Camera camera = cam != null ? cam.GetComponent<Camera>() : Camera.main;
        var reader = new MouseAimReader { Cam = camera };

        var input = FindOwnInput(pt);
        FieldInfo field = typeof(PlayerNetworkInputComponent).GetField("_localInputReader", BindingFlags.Instance | BindingFlags.NonPublic);
        pt.Check("client.reader_replaceable", input != null && field != null && camera != null,
            $"input={(input != null)} field={(field != null)} camera={(camera != null)}");
        if (input == null || field == null || camera == null) return;

        object original = field.GetValue(input);
        field.SetValue(input, reader);
        try
        {
            await ClientStep(pt, me, reader, myId, "A", null, OffsetA);
            await ClientStep(pt, me, reader, myId, "B", Right, OffsetB);
        }
        finally
        {
            field.SetValue(input, original);
        }

        await Until(pt, () => Enemies().Count == 0, 10f);
        await Records(pt, "client", "host");
    }

    static async Task ClientStep(Playtest pt, PlayerNetworkEntityComponent me, MouseAimReader reader, int myId,
        string tag, Vector2? walk, Vector2 offset)
    {
        if (walk.HasValue)
        {
            float x0 = me.transform.position.x;
            reader.Move = walk.Value;
            await Wait(pt, 0.6f);
            reader.Move = Vector2.zero;
            float dx = me.transform.position.x - x0;
            pt.Check("client." + tag + ".walked_right", dx > 0.3f, $"walk dx={Playtest.F(dx)}");
        }
        await Until(pt, () => me.CurrentState == PlayerEntityState.Idle, 3f);
        await Wait(pt, 0.3f);

        Vector2 origin = me.transform.position;
        reader.AimWorld = origin + offset;
        pt.Publish(tag + ".origin", Fmt(origin));
        pt.Signal(tag + ".origin");
        bool placed = await WaitSig(pt,tag + ".enemies", 150f);
        pt.Check("client." + tag + ".enemies_placed", placed, tag + ".enemies");
        if (!placed) return;

        uint before = me.CombatAction.ExecutionId;
        reader.AttackHeld = true;
        await Wait(pt, 0.12f);
        reader.AttackHeld = false;
        bool started = await Until(pt, () => me.CombatAction.ExecutionId != before, 1.5f);
        pt.Check("client." + tag + ".attack_started", started, $"execution {before} -> {me.CombatAction.ExecutionId}");
        await Until(pt, () => me.CurrentState != PlayerEntityState.Attack, 4f);
        await Until(pt, () => me.CurrentState == PlayerEntityState.Idle, 3f);
        await Wait(pt, 0.3f);

        uint exec = me.CombatAction.ExecutionId;
        Rec r = Get(myId, exec);
        Vector2 expected = offset.normalized;
        pt.Check("client." + tag + ".direction_to_point", r != null && Vector2.Angle(r.Dir, expected) <= 0.5f,
            r == null ? "not recorded" : $"dir=({Playtest.F(r.Dir.x)}, {Playtest.F(r.Dir.y)}) expected=({Playtest.F(expected.x)}, {Playtest.F(expected.y)})");
        pt.Check("client." + tag + ".facing_nearest", r != null && r.Facing == Nearest(expected), r == null ? "not recorded" : r.Facing.ToString());
        pt.Check("client." + tag + ".aim_kind_point", me.LatestAim.Kind == PlayerAimKind.Point, me.LatestAim.Kind.ToString());

        pt.Signal(tag + ".attacked");
        pt.Check("client." + tag + ".host_checked", await WaitSig(pt,tag + ".checked", 150f), tag + ".checked");
        string ids = await pt.WaitValue(tag + ".ids", 10f);
        string hp = await pt.WaitValue(tag + ".hp", 10f);
        if (ids == null || hp == null) pt.Check("client." + tag + ".health_published", false, "no health published");
        else
        {
            string[] idArr = ids.Split(',');
            string[] hpArr = hp.Split(',');
            bool same = await Until(pt, () => HealthMatches(idArr, hpArr), 3f);
            pt.Check("client." + tag + ".sees_same_health", same, $"host hp={hp}; local hp=" + LocalHealth(idArr));
        }
        pt.Signal(tag + ".compared");
        await Until(pt, () => Enemies().Count == 0, 10f);
    }

    // ---------- shared ----------

    static async Task<EnemyNetworkEntityComponent[]> PlaceEnemies(Playtest pt, Vector2 origin, Vector2 direction)
    {
        await ClearEnemies(pt);
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        spawner.SpawnEnemy();
        spawner.SpawnEnemy();
        await Until(pt, () => Enemies().Count == 2, 6f);
        var list = Enemies();
        pt.Check("host.two_enemies_spawned", list.Count == 2, $"enemies={list.Count}");
        if (list.Count != 2) return null;
        foreach (var enemy in list) enemy.ChangeState(EnemyBehaviourStateType.Disabled);
        list[0].transform.position = origin + direction * 0.7f;
        list[1].transform.position = origin - direction * 0.7f;
        Physics2D.SyncTransforms();
        await Wait(pt, 0.3f);
        return new[] { list[0], list[1] };
    }

    static async Task ClearEnemies(Playtest pt)
    {
        var spawner = UnityEngine.Object.FindFirstObjectByType<EnemySpawnComponent>();
        if (spawner != null) spawner.DespawnEnemies();
        await Until(pt, () => Enemies().Count == 0, 6f);
    }

    static bool HealthMatches(string[] idArr, string[] hpArr)
    {
        for (int i = 0; i < 2; i++)
        {
            string id = idArr[i];
            var enemy = Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
            if (enemy == null || enemy.Health != int.Parse(hpArr[i], Inv)) return false;
        }
        return true;
    }

    static string LocalHealth(string[] idArr)
    {
        return string.Join(",", idArr.Select(id =>
        {
            var enemy = Enemies().FirstOrDefault(e => e.EntityId.ToString() == id);
            return enemy == null ? "missing" : enemy.Health.ToString(Inv);
        }));
    }

    static async Task Records(Playtest pt, string role, string peerRole)
    {
        string mine = Serialize();
        pt.Publish("rec." + role, mine);
        pt.Signal("rec." + role);
        bool got = await WaitSig(pt,"rec." + peerRole, 150f);
        string peer = got ? pt.Read("rec." + peerRole) : null;
        string detail = "peer records not received";
        bool agree = got && peer != null && CompareRecords(mine, peer, out detail);
        pt.Check(role + ".records_agree_with_peer", agree, detail);
    }

    static void Track()
    {
        foreach (var p in Players())
        {
            if (p.Object == null) continue;
            uint exec = p.CombatAction.ExecutionId;
            Vector2 dir = p.CombatAction.Direction;
            if (exec == 0 || dir.sqrMagnitude < 0.0001f) continue;
            Recs[p.Object.InputAuthority.PlayerId + ":" + exec] = new Rec { Dir = dir, Facing = p.FacingDirection };
        }
    }

    static string Serialize()
    {
        var parts = new List<string>();
        foreach (var kv in Recs)
            parts.Add(kv.Key + "/" + kv.Value.Dir.x.ToString("R", Inv) + "/" + kv.Value.Dir.y.ToString("R", Inv) + "/" + ((int)kv.Value.Facing).ToString(Inv));
        return string.Join(";", parts);
    }

    static bool CompareRecords(string mine, string peer, out string detail)
    {
        var a = ParseRecs(mine);
        var b = ParseRecs(peer);
        var problems = new List<string>();
        foreach (var kv in a)
        {
            if (!b.TryGetValue(kv.Key, out Rec other)) { problems.Add(kv.Key + " missing on peer"); continue; }
            if (Vector2.Angle(kv.Value.Dir, other.Dir) > 0.5f) problems.Add(kv.Key + " direction differs");
            if (kv.Value.Facing != other.Facing) problems.Add(kv.Key + " facing differs");
        }
        foreach (var kv in b)
            if (!a.ContainsKey(kv.Key)) problems.Add(kv.Key + " missing locally");
        detail = $"records={a.Count} peer={b.Count}" + (problems.Count > 0 ? "; " + string.Join("; ", problems) : "");
        return problems.Count == 0 && a.Count > 0;
    }

    static Dictionary<string, Rec> ParseRecs(string text)
    {
        var result = new Dictionary<string, Rec>();
        if (string.IsNullOrEmpty(text)) return result;
        foreach (string item in text.Split(';'))
        {
            string[] f = item.Split('/');
            if (f.Length != 4) continue;
            result[f[0]] = new Rec
            {
                Dir = new Vector2(float.Parse(f[1], Inv), float.Parse(f[2], Inv)),
                Facing = (PlayerFacingDirection)int.Parse(f[3], Inv),
            };
        }
        return result;
    }

    static Rec Get(int pid, uint exec) => Recs.TryGetValue(pid + ":" + exec, out Rec r) ? r : null;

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

    static string Fmt(Vector2 v) => v.x.ToString("R", Inv) + "," + v.y.ToString("R", Inv);

    static Vector2 ParseVector(string text)
    {
        if (string.IsNullOrEmpty(text)) return Vector2.zero;
        string[] s = text.Split(',');
        return new Vector2(float.Parse(s[0], Inv), float.Parse(s[1], Inv));
    }

    static bool PlayersReady(Playtest pt, int hostId, int clientId)
    {
        var h = pt.PlayerObject(hostId);
        var c = pt.PlayerObject(clientId);
        HostP = h == null ? null : h.GetComponent<PlayerNetworkEntityComponent>();
        ClientP = c == null ? null : c.GetComponent<PlayerNetworkEntityComponent>();
        return HostP != null && ClientP != null;
    }

    static List<PlayerNetworkEntityComponent> Players() =>
        Reg == null ? new List<PlayerNetworkEntityComponent>()
        : Reg.GetByType(PlayerNetworkEntityConstants.Player).OfType<PlayerNetworkEntityComponent>().ToList();

    static List<EnemyNetworkEntityComponent> Enemies() =>
        Reg == null ? new List<EnemyNetworkEntityComponent>()
        : Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();

    static async Task Wait(Playtest pt, float seconds) => await pt.Seconds(seconds, _ => Track());

    // Signal waits keep sampling the records (the other player's attacks happen during them).
    static async Task<bool> WaitSig(Playtest pt, string name, float timeout)
    {
        Task<bool> wait = pt.WaitSignal(name, timeout);
        while (!wait.IsCompleted) { Track(); await Playtest.NextFrame(); }
        return await wait;
    }

    // The input component sits on the player's network object, not on the entity component: pick the Client's own.
    static PlayerNetworkInputComponent FindOwnInput(Playtest pt) =>
        UnityEngine.Object.FindFirstObjectByType<PlayerNetworkInputComponent>();

    static Task<bool> Until(Playtest pt, Func<bool> condition, float timeout) => pt.Until(condition, timeout, Track);
}
