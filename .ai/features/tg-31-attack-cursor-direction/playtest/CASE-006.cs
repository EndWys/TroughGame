// tg-31 MS-01 CASE-006 (AC-05, AC-07; RQ-02, RQ-06). Host + Client (-Network, profile standard run by the driver), I1: each
// peer's own virtual Gamepad (the scenario adds it; pt.Pad is not used). First scenario of its session: the stick is
// untouched at the start. Written before the first run. Baseline: both players alive, full health, no enemy.
// Turn order: the host does all its steps first, then the client does all of its (the other side waits by signals).
// Per player:
//   U1  stick untouched, walking right, attack          U2  stick untouched, walking left, attack
//       expected: U1 and U2 have the same direction, unit length; facing = nearest of four of that direction
//   D1  stick deflected up-left (-0.707, 0.707), walking right (against movement), attack
//       expected: direction up-left within 0.5 degree, facing NorthWest
//   R1  stick released, walking left, attack
//       expected: direction still up-left (the last stick direction)
//   D2  stick deflected up-left, standing still; the host places two AI-disabled enemies 0.7 from the player on both
//       sides of the aim line; expected: the aimed-side enemy takes damage, the opposite one does not (Host decides);
//       the other peer reads the same enemy health (within 3 s).
// Both peers record CombatAction.Direction and FacingDirection of every ExecutionId of both players while it runs
// (the field is cleared at the end of an attack), then compare the two records: same executions, direction within
// 0.5 degree, equal facing.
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
    static readonly Vector2 UpLeft = new Vector2(-0.70710678f, 0.70710678f);
    static readonly Vector2 Right = Vector2.right;
    static readonly Vector2 Left = Vector2.left;
    static readonly Vector2 Still = Vector2.zero;

    sealed class Rec
    {
        public Vector2 Dir;
        public PlayerFacingDirection Facing;
    }

    static readonly Dictionary<string, Rec> Recs = new Dictionary<string, Rec>();
    static NetworkEntityRegistry Reg;
    static Gamepad Pad;
    static PlayerNetworkEntityComponent HostP, ClientP;

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I1");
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

        var me = pt.IsHost ? HostP : ClientP;
        Pad = InputSystem.AddDevice<Gamepad>("CASE-006 Pad " + pt.Role);
        try
        {
            if (pt.IsHost) await HostFlow(pt, me, myId);
            else await ClientFlow(pt, me, myId);
        }
        finally
        {
            if (Pad != null && Pad.added) InputSystem.RemoveDevice(Pad);
            Pad = null;
        }
    }

    // ---------- flows ----------

    static async Task HostFlow(Playtest pt, PlayerNetworkEntityComponent me, int myId)
    {
        await StickPhase(pt, "host", me, myId);
        await HostOwnD2(pt, me, myId);
        pt.Check("host.client_compared_host_d2", await WaitSig(pt,"client.compared.host", 150f), "client.compared.host");
        await ClearEnemies(pt);
        pt.Signal("host.phase.done");

        await HostServesClientD2(pt);
        pt.Check("host.client_compared_client_d2", await WaitSig(pt,"client.compared.client", 150f), "client.compared.client");
        await ClearEnemies(pt);
        await Records(pt, "host", "client");
    }

    static async Task ClientFlow(Playtest pt, PlayerNetworkEntityComponent me, int myId)
    {
        pt.Check("client.host_d2_checked", await WaitSig(pt,"host.d2.checked", 200f), "host.d2.checked");
        await CompareHealth(pt, "client.sees_host_d2_health", "d2.host");
        pt.Signal("client.compared.host");

        pt.Check("client.host_phase_done", await WaitSig(pt,"host.phase.done", 150f), "host.phase.done");
        await StickPhase(pt, "client", me, myId);
        await ClientOwnD2(pt, me, myId);
        pt.Signal("client.compared.client");

        await Until(pt, () => Enemies().Count == 0, 10f);
        await Records(pt, "client", "host");
    }

    // ---------- stick phase (U1, U2, D1, R1) ----------

    static async Task StickPhase(Playtest pt, string tag, PlayerNetworkEntityComponent me, int myId)
    {
        uint u1 = await Strike(pt, tag + ".U1", me, Right, Still);
        uint u2 = await Strike(pt, tag + ".U2", me, Left, Still);
        uint d1 = await Strike(pt, tag + ".D1", me, Right, UpLeft);
        uint r1 = await Strike(pt, tag + ".R1", me, Left, Still);

        Rec a = Get(myId, u1), b = Get(myId, u2), d = Get(myId, d1), r = Get(myId, r1);
        pt.Check(tag + ".U1.unit_length", a != null && Mathf.Abs(a.Dir.magnitude - 1f) < 0.01f, Desc(a));
        pt.Check(tag + ".U2_same_as_U1", a != null && b != null && Vector2.Angle(a.Dir, b.Dir) <= 0.5f, Desc(a) + " / " + Desc(b));
        pt.Check(tag + ".U1_facing_nearest", a != null && a.Facing == Nearest(a.Dir), Desc(a));
        CheckDirection(pt, tag + ".D1", d, UpLeft);
        pt.Check(tag + ".D1_facing_NorthWest", d != null && d.Facing == PlayerFacingDirection.NorthWest, Desc(d));
        CheckDirection(pt, tag + ".R1_released", r, UpLeft);
    }

    // ---------- enemy checks ----------

    // Host: its own stationary deflected attack with the enemies around its position.
    static async Task HostOwnD2(Playtest pt, PlayerNetworkEntityComponent me, int myId)
    {
        await SettleIdle(pt, me);
        var pair = await PlaceEnemies(pt, me.transform.position, UpLeft);
        if (pair == null) { pt.Signal("host.d2.checked"); return; }
        int[] before = { pair[0].Health, pair[1].Health };
        uint e = await Strike(pt, "host.D2", me, Still, UpLeft);
        CheckDirection(pt, "host.D2", Get(myId, e), UpLeft);
        await Wait(pt, 0.5f);
        CheckDamage(pt, "host.D2", pair, before);
        Publish(pt, "d2.host", pair);
        pt.Signal("host.d2.checked");
    }

    // Host: serves the client's stationary deflected attack (enemies around the client's published position).
    static async Task HostServesClientD2(Playtest pt)
    {
        bool ready = await WaitSig(pt,"client.ready.d2", 150f);
        pt.Check("host.client_ready_d2", ready, "client.ready.d2");
        if (!ready) return;
        Vector2 origin = ParseVector(pt.Read("d2.client.origin"));
        var pair = await PlaceEnemies(pt, origin, UpLeft);
        if (pair == null) { pt.Signal("d2.enemies.client"); pt.Signal("d2.client.checked"); return; }
        int[] before = { pair[0].Health, pair[1].Health };
        pt.Signal("d2.enemies.client");
        bool attacked = await WaitSig(pt,"client.d2.attacked", 60f);
        pt.Check("host.client_attack_finished", attacked, "client.d2.attacked");
        await Wait(pt, 0.5f);
        CheckDamage(pt, "host.clientD2", pair, before);
        Publish(pt, "d2.client", pair);
        pt.Signal("d2.client.checked");
    }

    // Client: its own stationary deflected attack; the host places the enemies first.
    static async Task ClientOwnD2(Playtest pt, PlayerNetworkEntityComponent me, int myId)
    {
        await SettleIdle(pt, me);
        pt.Publish("d2.client.origin", Fmt(me.transform.position));
        pt.Signal("client.ready.d2");
        bool placed = await WaitSig(pt,"d2.enemies.client", 150f);
        pt.Check("client.D2_enemies_placed", placed, "d2.enemies.client");
        if (placed)
        {
            uint e = await Strike(pt, "client.D2", me, Still, UpLeft);
            CheckDirection(pt, "client.D2", Get(myId, e), UpLeft);
        }
        pt.Signal("client.d2.attacked");
        pt.Check("client.host_checked_client_d2", await WaitSig(pt,"d2.client.checked", 150f), "d2.client.checked");
        await CompareHealth(pt, "client.sees_client_d2_health", "d2.client");
    }

    // Both peers: the same enemies, the aimed one damaged and the other untouched (Host decides; checked by the Host).
    static void CheckDamage(Playtest pt, string prefix, EnemyNetworkEntityComponent[] pair, int[] before)
    {
        pt.Check(prefix + ".aimed_side_damaged", pair[0].Health < before[0], $"aimed hp {before[0]} -> {pair[0].Health}");
        pt.Check(prefix + ".opposite_side_untouched", pair[1].Health == before[1], $"opposite hp {before[1]} -> {pair[1].Health}");
    }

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

    static void Publish(Playtest pt, string prefix, EnemyNetworkEntityComponent[] pair)
    {
        pt.Publish(prefix + ".ids", pair[0].EntityId.ToString() + "," + pair[1].EntityId.ToString());
        pt.Publish(prefix + ".hp", pair[0].Health.ToString(Inv) + "," + pair[1].Health.ToString(Inv));
    }

    // The other peer: its replicated enemies show the same health as the Host published (within 3 s).
    static async Task CompareHealth(Playtest pt, string check, string prefix)
    {
        string ids = await pt.WaitValue(prefix + ".ids", 10f);
        string hp = await pt.WaitValue(prefix + ".hp", 10f);
        if (ids == null || hp == null) { pt.Check(check, false, "no health published by the Host"); return; }
        string[] idArr = ids.Split(',');
        string[] hpArr = hp.Split(',');
        bool same = await Until(pt, () => HealthMatches(idArr, hpArr), 3f);
        pt.Check(check, same, $"host hp={hp}; local hp=" + LocalHealth(idArr));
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

    // ---------- one attack ----------

    // Walk with `walk` for 0.4 s, tap buttonWest with the stick held at `stick`, release the stick and wait for Idle.
    static async Task<uint> Strike(Playtest pt, string tag, PlayerNetworkEntityComponent me, Vector2 walk, Vector2 stick)
    {
        Send(walk, stick, false);
        await Wait(pt, 0.4f);
        uint before = me.CombatAction.ExecutionId;
        Send(walk, stick, true);
        await Wait(pt, 0.12f);
        Send(walk, stick, false);
        bool started = await Until(pt, () => me.CombatAction.ExecutionId != before, 1.5f);
        pt.Check(tag + ".attack_started", started, $"execution {before} -> {me.CombatAction.ExecutionId}");
        await Until(pt, () => me.CurrentState != PlayerEntityState.Attack, 4f);
        Send(Still, Still, false);
        await SettleIdle(pt, me);
        return me.CombatAction.ExecutionId;
    }

    static async Task SettleIdle(Playtest pt, PlayerNetworkEntityComponent me)
    {
        Send(Still, Still, false);
        await Until(pt, () => me.CurrentState == PlayerEntityState.Idle, 3f);
        await Wait(pt, 0.3f);
    }

    static void Send(Vector2 left, Vector2 right, bool west)
    {
        GamepadState state = new GamepadState();
        state.leftStick = left;
        state.rightStick = right;
        state = state.WithButton(GamepadButton.West, west);
        InputSystem.QueueStateEvent(Pad, state);
    }

    // ---------- records and comparison ----------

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

    // ---------- helpers ----------

    static Rec Get(int pid, uint exec) => Recs.TryGetValue(pid + ":" + exec, out Rec r) ? r : null;

    static void CheckDirection(Playtest pt, string check, Rec r, Vector2 expected)
    {
        pt.Check(check, r != null && Vector2.Angle(r.Dir, expected) <= 0.5f, Desc(r));
    }

    static string Desc(Rec r) =>
        r == null ? "not recorded" : $"dir=({Playtest.F(r.Dir.x)}, {Playtest.F(r.Dir.y)}) facing={r.Facing}";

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

    static Task<bool> Until(Playtest pt, Func<bool> condition, float timeout) => pt.Until(condition, timeout, Track);
}
