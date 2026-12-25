using System.Linq;
using ProjectCore.TechnicalPrototype;
// Starting state of a network session (Host + Client): both players exist and are alive. The network cases move the characters
// but do not damage them, so a dead or missing player makes the next case start in a fresh session.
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
        }
        return null;
    }
}
