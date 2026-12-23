// FEAT-002 CASE-008. Host + Client (-Network -NetworkProfile standard). Level I3.
// Expected:
//  A (late join): Enemy and Dash Enemy exist before the client joins; the joining client sees both, component initialized,
//    positions within 0.1 of the host, CurrentEntityState/PreviousEntityState equal to the host's.
//  B: after despawn on Host the client's entries disappear; newly spawned enemies appear on the client with new ids, reach
//    entity state Locomotion on the proxy, and settle to the Host's positions/states.
//  C: a dash of the Dash Enemy is visible on the client (entity state Dash, back to Locomotion, path through host dash start/end).
//  D: final despawn removes the entries on the client. Consoles clean.
// Late join: the host raises FusionBootstrap.VirtualInstanceConnectDelay (runtime field of the scene object, Play Mode only)
// and spawns enemies before the MPPM client is told the room; the session is not restarted.
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;

public static class PlaytestScenario
{
    const float PosTol = 0.1f;
    static NetworkEntityRegistry Reg;
    static List<EnemyNetworkEntityComponent> All() => Reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().ToList();
    static EnemyNetworkEntityComponent ById(string id) => All().FirstOrDefault(x => x.EntityId.ToString() == id);
    static int Objects() => Object.FindObjectsByType<EnemyNetworkEntityComponent>(FindObjectsSortMode.None).Length;
    static string N(float v) => v.ToString("R", CultureInfo.InvariantCulture);
    static float P(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    public static async Task Run(Playtest pt)
    {
        pt.MarkInputLevel("I3");
        if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != pt.ExpectedScene)
        {
            pt.Note("start shortcut: the Editor's open scene was not the gameplay scene; Scene_Preloader loaded at runtime");
            UnityEngine.SceneManagement.SceneManager.LoadScene("Scene_Preloader");
        }
        if (!await pt.WaitForScene()) return;
        if (pt.IsHost) await Host(pt); else await Client(pt);
    }

    static string Snapshot() => string.Join(";", All().Select(x =>
        $"{x.EntityId}|{(x.GetComponentInChildren<EnemyDashAbilityComponent>() != null ? "dash" : "enemy")}|{N(x.transform.position.x)}|{N(x.transform.position.y)}|{x.CurrentEntityState}|{x.PreviousEntityState}"));

    static async Task Settle(Playtest pt, string label)
    {
        var last = All().ToDictionary(x => x, x => x.transform.position);
        float since = Time.realtimeSinceStartup;
        bool ok = await pt.Until(() =>
        {
            foreach (var x in All())
                if (!last.ContainsKey(x) || Vector3.Distance(x.transform.position, last[x]) > 0.005f) { last[x] = x.transform.position; since = Time.realtimeSinceStartup; }
            return Time.realtimeSinceStartup - since >= 2f;
        }, 25f);
        pt.Note($"{label} settled={ok}");
    }

    static async Task Host(Playtest pt)
    {
        var bootstrap = Object.FindFirstObjectByType<FusionBootstrap>();
        pt.Check("host.bootstrap", bootstrap != null);
        if (bootstrap == null) return;
        bootstrap.VirtualInstanceConnectDelay = 12f;
        var net = pt.StartNetwork();
        bool up = await pt.Until(() => net.IsCompleted || (bootstrap.CurrentStage == FusionBootstrap.Stage.AllConnected && pt.Runner != null && pt.Runner.IsRunning), 360f);
        if (net.IsCompleted || !up) { pt.Check("host.up_before_client", false, $"completed={net.IsCompleted} stage={bootstrap.CurrentStage}"); await net; return; }
        await pt.Seconds(2f);
        Reg = pt.Resolve<NetworkEntityRegistry>();
        var spawner = Object.FindFirstObjectByType<EnemySpawnComponent>();
        int playersAtSpawn = pt.Runner.ActivePlayers.Count();
        pt.Check("host.late_join_enemies_spawned_before_client", playersAtSpawn == 1 && spawner.SpawnEnemy() && spawner.SpawnDashEnemy(), $"players_at_spawn={playersAtSpawn}");
        if (!await net) return;
        await pt.Seconds(1f);

        // A
        await Settle(pt, "A");
        pt.Check("host.A.two_enemies", All().Count == 2, Snapshot());
        pt.Publish("A.enemies", Snapshot());
        if (!await pt.WaitSignal("client.A.done")) { pt.Check("host.A.client_done", false); return; }

        // B
        spawner.DespawnEnemies();
        pt.Check("host.B.despawned", await pt.Until(() => All().Count == 0, 5f));
        pt.Signal("B.despawned");
        if (!await pt.WaitSignal("client.B.empty")) { pt.Check("host.B.client_empty", false); return; }
        pt.Check("host.B.spawn", spawner.SpawnEnemy() && spawner.SpawnDashEnemy());
        await pt.Seconds(1f);
        await Settle(pt, "B");
        pt.Publish("B.enemies", Snapshot());
        if (!await pt.WaitSignal("client.B.done")) { pt.Check("host.B.client_done", false); return; }

        // C
        spawner.DespawnEnemies();
        await pt.Until(() => All().Count == 0, 5f);
        await pt.Seconds(1f);
        pt.Check("host.C.spawn", spawner.SpawnDashEnemy());
        await pt.Until(() => All().Count == 1, 5f);
        var e = All().FirstOrDefault();
        if (e == null) { pt.Check("host.C.enemy", false); return; }
        await pt.Seconds(1.5f);
        pt.Publish("C.id", e.EntityId.ToString());
        if (!await pt.WaitSignal("client.C.watching")) { pt.Check("host.C.client_watching", false); return; }
        var players = pt.Runner.ActivePlayers.OrderBy(p => p.PlayerId).Select(p => pt.PlayerObject(p.PlayerId)).ToList();
        pt.Check("host.C.players", players.Count == 2 && players.All(p => p != null));
        Vector3 ep = e.transform.position;
        Vector2 dir = Vector2.zero;
        const float Sep = 3.4f, Second = 4.1f;
        bool Ignored(Transform t) => t.IsChildOf(e.transform) || players.Any(p => t.IsChildOf(p.transform));
        for (int a = 0; a < 360; a += 15)
        {
            Vector2 d = new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad));
            bool blocked = false;
            foreach (var h in Physics2D.CircleCastAll(ep, 0.3f, d, Second + 0.3f)) if (h.collider != null && !h.collider.isTrigger && !Ignored(h.collider.transform)) blocked = true;
            foreach (var dist in new[] { Sep, Second })
                foreach (var c in Physics2D.OverlapCircleAll((Vector2)ep + d * dist, 0.3f)) if (!c.isTrigger && !Ignored(c.transform)) blocked = true;
            if (!blocked) { dir = d; pt.Note($"free angle {a} deg"); break; }
        }
        pt.Check("host.C.free_direction", dir != Vector2.zero);
        if (dir == Vector2.zero) return;
        players[0].transform.position = ep + (Vector3)(dir * Sep);
        players[1].transform.position = ep + (Vector3)(dir * Second);
        Physics2D.SyncTransforms();
        var runner = pt.Runner;
        bool Active() => e.DashActionTimer.IsRunning && !e.DashActionTimer.ExpiredOrNotRunning(runner);
        Vector3 prev = e.transform.position, dashStart = prev, dashEnd = prev;
        int tickStart = 0;
        bool dashed = await pt.Until(() => { if (Active()) { dashStart = prev; tickStart = pt.Tick; return true; } prev = e.transform.position; return false; }, 15f);
        pt.Check("host.C.dash_started", dashed, $"state={e.CurrentEntityState} target={e.TargetEntityId}");
        if (dashed)
        {
            await pt.Until(() => { dashEnd = e.transform.position; return !Active(); }, 5f);
            int ticks = pt.Tick - tickStart;
            float disp = Vector3.Distance(dashStart, dashEnd);
            pt.Check("host.C.displacement_2.3_2.6", disp >= 2.3f && disp <= 2.6f, $"disp={Playtest.F(disp)} ticks={ticks}");
            pt.Check("host.C.duration_30_ticks", Mathf.Abs(ticks - 30) <= 3, $"ticks={ticks}");
            pt.Publish("C.dash", $"{N(dashStart.x)}|{N(dashStart.y)}|{N(dashEnd.x)}|{N(dashEnd.y)}");
        }
        await pt.Seconds(1f);
        await Settle(pt, "C");
        pt.Publish("C.enemies", Snapshot());
        if (!await pt.WaitSignal("client.C.done")) { pt.Check("host.C.client_done", false); return; }

        // D
        spawner.DespawnEnemies();
        pt.Check("host.D.despawned", await pt.Until(() => All().Count == 0, 5f));
        pt.Signal("D.despawned");
        pt.Check("host.D.client_done", await pt.WaitSignal("client.D.done"));
    }

    static async Task CompareSettled(Playtest pt, string phase, string snapshot)
    {
        var items = snapshot.Split(';').Select(s => s.Split('|')).ToList();
        pt.Check($"client.{phase}.ids_present", await pt.Until(() => items.All(i => ById(i[0]) != null) && All().Count == items.Count, 10f),
            $"host={snapshot} client={Snapshot()}");
        foreach (var i in items)
        {
            string id = i[0], kind = i[1];
            var hostPos = new Vector2(P(i[2]), P(i[3]));
            var x = ById(id);
            if (x == null) { pt.Check($"client.{phase}.{kind}.present", false, id); continue; }
            var machine = x.GetComponentInChildren<EnemyEntityStateMachine>();
            pt.Check($"client.{phase}.{kind}.component_available", machine != null && machine.IsComponentAvailable);
            pt.Check($"client.{phase}.{kind}.is_proxy", !x.HasStateAuthority && !x.HasInputAuthority);
            bool pos = await pt.Until(() => Vector2.Distance(x.transform.position, hostPos) <= PosTol, 5f);
            pt.Check($"client.{phase}.{kind}.position_converged", pos, $"host={Playtest.F((Vector3)hostPos)} client={Playtest.F(x.transform.position)}");
            bool state = await pt.Until(() => x.CurrentEntityState.ToString() == i[4] && x.PreviousEntityState.ToString() == i[5], 5f);
            pt.Check($"client.{phase}.{kind}.entity_state_matches", state, $"host={i[4]}/{i[5]} client={x.CurrentEntityState}/{x.PreviousEntityState}");
        }
    }

    static async Task Client(Playtest pt)
    {
        if (!await pt.StartNetwork()) return;
        pt.Sample("rtt", pt.Rtt);
        Reg = pt.Resolve<NetworkEntityRegistry>();

        // A
        string a = await pt.WaitValue("A.enemies");
        if (a == null) { pt.Check("client.A.received", false); return; }
        await CompareSettled(pt, "A", a);
        var oldIds = All().Select(x => x.EntityId.ToString()).ToList();
        pt.CaptureCamera("client_A_late_join");
        pt.Signal("client.A.done");

        // B
        if (!await pt.WaitSignal("B.despawned")) { pt.Check("client.B.signal", false); return; }
        pt.Check("client.B.entries_removed", await pt.Until(() => All().Count == 0 && Objects() == 0, 5f), $"registry={All().Count} objects={Objects()}");
        var states = new Dictionary<string, List<EnemyEntityState>>();
        void Watch()
        {
            foreach (var x in All())
            {
                string id = x.EntityId.ToString();
                if (!states.ContainsKey(id)) states[id] = new List<EnemyEntityState>();
                var l = states[id];
                if (l.Count == 0 || l[l.Count - 1] != x.CurrentEntityState) { l.Add(x.CurrentEntityState); pt.Sample("client.B.state." + id, x.CurrentEntityState); }
            }
        }
        pt.Signal("client.B.empty");
        await pt.Until(() => { Watch(); return pt.Read("B.enemies") != null; }, pt.TimeoutSeconds);
        string b = pt.Read("B.enemies");
        if (b == null) { pt.Check("client.B.received", false); return; }
        pt.Check("client.B.new_ids", states.Count == 2 && states.Keys.All(k => !oldIds.Contains(k)), $"old={string.Join(",", oldIds)} new={string.Join(",", states.Keys)}");
        foreach (var kv in states)
        {
            var x = ById(kv.Key);
            bool loco = kv.Value.Contains(EnemyEntityState.Locomotion) || (x != null && x.PreviousEntityState == EnemyEntityState.Locomotion);
            pt.Check($"client.B.{kv.Key}.locomotion_seen", loco, $"sequence={string.Join(">", kv.Value)} now={(x != null ? x.CurrentEntityState + "/" + x.PreviousEntityState : "gone")}");
        }
        await CompareSettled(pt, "B", b);
        pt.Signal("client.B.done");

        // C
        string cid = await pt.WaitValue("C.id");
        EnemyNetworkEntityComponent e = null;
        bool found = cid != null && await pt.Until(() => (e = ById(cid)) != null && All().Count == 1, 10f);
        pt.Check("client.C.dash_enemy_visible", found, $"id={cid} count={All().Count}");
        if (!found) return;
        await pt.Seconds(1f);
        var seq = new List<EnemyEntityState>();
        var path = new List<(float t, Vector2 p)>();
        void Record()
        {
            path.Add((Time.realtimeSinceStartup, e.transform.position));
            if (seq.Count == 0 || seq[seq.Count - 1] != e.CurrentEntityState) { seq.Add(e.CurrentEntityState); pt.Sample("client.C.state", e.CurrentEntityState); }
        }
        Record();
        pt.Signal("client.C.watching");
        await pt.Until(() => { Record(); return pt.Read("C.enemies") != null; }, pt.TimeoutSeconds);
        await pt.Seconds(1f, _ => Record());
        string dash = pt.Read("C.dash");
        string sequence = string.Join(">", seq);
        int i = seq.IndexOf(EnemyEntityState.Dash);
        pt.Check("client.C.dash_state_seen", i >= 0, sequence);
        pt.Check("client.C.locomotion_after_dash", i >= 0 && seq.Skip(i + 1).Contains(EnemyEntityState.Locomotion), sequence);
        float window = 0f;
        for (int m = 0; m < path.Count; m++)
            for (int n = m + 1; n < path.Count && path[n].t - path[m].t <= 0.7f; n++)
                window = Mathf.Max(window, Vector2.Distance(path[m].p, path[n].p));
        pt.Check("client.C.dash_movement_about_2.4", window >= 2.0f && window <= 3.2f, $"max_displacement_in_0.7s={Playtest.F(window)}");
        if (dash != null)
        {
            var d = dash.Split('|');
            var s = new Vector2(P(d[0]), P(d[1])); var f = new Vector2(P(d[2]), P(d[3]));
            float ds = path.Min(q => Vector2.Distance(q.p, s)), df = path.Min(q => Vector2.Distance(q.p, f));
            pt.Check("client.C.path_through_host_dash_points", ds <= 0.35f && df <= 0.35f, $"nearest_to_start={Playtest.F(ds)} nearest_to_end={Playtest.F(df)} host_disp={Playtest.F(Vector2.Distance(s, f))}");
        }
        else pt.Check("client.C.host_dash_published", false);
        string c = pt.Read("C.enemies");
        if (c != null) await CompareSettled(pt, "C", c);
        pt.Signal("client.C.done");

        // D
        if (!await pt.WaitSignal("D.despawned")) { pt.Check("client.D.signal", false); return; }
        pt.Check("client.D.entries_removed", await pt.Until(() => All().Count == 0 && Objects() == 0, 5f), $"registry={All().Count} objects={Objects()}");
        pt.Signal("client.D.done");
    }
}
