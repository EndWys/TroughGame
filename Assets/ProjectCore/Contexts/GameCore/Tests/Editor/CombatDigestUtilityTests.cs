using System.Globalization;
using NUnit.Framework;

namespace ProjectCore.GameCore
{
    public sealed class CombatDigestUtilityTests
    {
        [Test]
        public void AccumulateCountsAliveDeadSumsAndFlags()
        {
            CombatDigestTeamData team = default;
            team = CombatDigestUtility.Accumulate(team, 100, false, 3, 5, true, false);
            team = CombatDigestUtility.Accumulate(team, 0, true, 7, 1, false, true);

            Assert.That(team.Count, Is.EqualTo(2));
            Assert.That(team.Alive, Is.EqualTo(1));
            Assert.That(team.Dead, Is.EqualTo(1));
            Assert.That(team.HealthSum, Is.EqualTo(100));
            Assert.That(team.ReceivedHitSum, Is.EqualTo(10UL));
            Assert.That(team.ConfirmedHitSum, Is.EqualTo(6UL));
            Assert.That(team.Invulnerable, Is.EqualTo(1));
            Assert.That(team.Hitstun, Is.EqualTo(1));
        }

        [Test]
        public void AccumulateSumsCountersBeyondTheUintRange()
        {
            CombatDigestTeamData team = default;
            team = CombatDigestUtility.Accumulate(team, 1, false, uint.MaxValue, uint.MaxValue, false, false);
            team = CombatDigestUtility.Accumulate(team, 1, false, uint.MaxValue, uint.MaxValue, false, false);

            Assert.That(team.ReceivedHitSum, Is.EqualTo(2UL * uint.MaxValue));
            Assert.That(team.ConfirmedHitSum, Is.EqualTo(2UL * uint.MaxValue));
        }

        [Test]
        public void FormatIsStableAndCultureIndependent()
        {
            CombatDigestTeamData players = default;
            players = CombatDigestUtility.Accumulate(players, 100, false, 1, 2, true, false);
            players = CombatDigestUtility.Accumulate(players, 100, false, 0, 0, false, false);
            CombatDigestTeamData enemies = default;
            enemies = CombatDigestUtility.Accumulate(enemies, 42, false, 1, 0, false, true);
            enemies = CombatDigestUtility.Accumulate(enemies, 50, false, 0, 0, false, false);
            enemies = CombatDigestUtility.Accumulate(enemies, 0, true, 7, 3, false, false);
            var digest = new CombatDigestData(players, enemies);
            const string expected =
                "players 2 (alive 2, dead 0) hp 200 rx 1 cx 2 | enemies 3 (alive 2, dead 1) hp 92 rx 8 cx 3 | " +
                "invulnerable 1 hitstun 1";

            Assert.That(FormatIn(CultureInfo.InvariantCulture, digest), Is.EqualTo(expected));
            Assert.That(FormatIn(CultureInfo.GetCultureInfo("de-DE"), digest), Is.EqualTo(expected));
        }

        private static string FormatIn(CultureInfo culture, CombatDigestData digest)
        {
            CultureInfo previous = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = culture;

            try
            {
                return CombatDigestUtility.Format(digest);
            }
            finally
            {
                CultureInfo.CurrentCulture = previous;
            }
        }
    }
}
