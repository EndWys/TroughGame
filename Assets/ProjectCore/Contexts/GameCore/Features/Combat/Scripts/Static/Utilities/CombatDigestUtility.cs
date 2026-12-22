using System;

namespace ProjectCore.GameCore
{
    /// <summary>Read-only combat summary of the registered entities; it has no cache and writes nothing.</summary>
    public static class CombatDigestUtility
    {
        public static CombatDigestTeamData Accumulate(
            CombatDigestTeamData team,
            int health,
            bool isDead,
            uint receivedHitId,
            uint confirmedHitId,
            bool isInvulnerable,
            bool isHitstunActive)
        {
            return new CombatDigestTeamData(
                team.Count + 1,
                team.Alive + (isDead ? 0 : 1),
                team.Dead + (isDead ? 1 : 0),
                team.HealthSum + health,
                team.ReceivedHitSum + receivedHitId,
                team.ConfirmedHitSum + confirmedHitId,
                team.Invulnerable + (isInvulnerable ? 1 : 0),
                team.Hitstun + (isHitstunActive ? 1 : 0));
        }

        public static CombatDigestData Capture(NetworkEntityRegistry registry)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            CombatDigestTeamData players = default;
            CombatDigestTeamData enemies = default;

            foreach (BaseNetworkEntityRoot root in registry.EntitiesById.Values)
            {
                if (root == null || root.Object == null || !root.Object.IsValid) continue;
                if (!root.TryGetRootContract(out ICombatHealthAccessor health) ||
                    !root.TryGetEntityComponent(out CombatHealthComponent combat)) continue;

                root.TryGetRootContract(out ICombatHitReactionAccessor reaction);
                root.TryGetRootContract(out ICombatInvulnerabilityAccessor invulnerability);
                CombatHitReactionStateModel hits = reaction?.CombatHitReaction ?? default;
                bool isInvulnerable = invulnerability?.IsInvulnerable == true;
                bool isHitstunActive = reaction?.IsHitstunActive == true;

                if (combat.Team == CombatTeam.Players)
                {
                    players = Accumulate(players, health.Health, health.IsDead, hits.ReceivedHitId,
                        hits.ConfirmedHitId, isInvulnerable, isHitstunActive);
                }
                else
                {
                    enemies = Accumulate(enemies, health.Health, health.IsDead, hits.ReceivedHitId,
                        hits.ConfirmedHitId, isInvulnerable, isHitstunActive);
                }
            }

            return new CombatDigestData(players, enemies);
        }

        public static string Format(CombatDigestData digest)
        {
            int invulnerable = digest.Players.Invulnerable + digest.Enemies.Invulnerable;
            int hitstun = digest.Players.Hitstun + digest.Enemies.Hitstun;
            return FormattableString.Invariant(
                $"{FormatTeam("players", digest.Players)} | {FormatTeam("enemies", digest.Enemies)} | invulnerable {invulnerable} hitstun {hitstun}");
        }

        private static string FormatTeam(string name, CombatDigestTeamData team) => FormattableString.Invariant(
            $"{name} {team.Count} (alive {team.Alive}, dead {team.Dead}) hp {team.HealthSum} rx {team.ReceivedHitSum} cx {team.ConfirmedHitSum}");
    }
}
