using System.Linq;
using ProjectCore.GameCore;
using ProjectCore.TechnicalPrototype;
// Starting state of a combat network session (Host + Client): both players exist, are alive, have full health
// and no enemy is present. A case that kills a player or leaves enemies makes the next case start in a fresh session.
public static class PlaytestBaseline
{
    public static string Problem(Playtest pt)
    {
        foreach (int id in new[] { 1, 2 })
        {
            var o = pt.PlayerObject(id);
            var p = o == null ? null : o.GetComponent<PlayerNetworkEntityComponent>();
            if (p == null) return $"player {id} not found";
            if (p.IsDead) return $"player {id} is dead";
            if (p.CombatHealth.Health < 100) return $"player {id} health {p.CombatHealth.Health}";
        }
        var reg = pt.Resolve<NetworkEntityRegistry>();
        int enemies = reg == null ? 0 : reg.GetByType(EnemyNetworkEntityConstants.Enemy).OfType<EnemyNetworkEntityComponent>().Count();
        if (enemies > 0) return $"{enemies} enemy(ies) present";
        return null;
    }
}
