using System.Linq;
using NUnit.Framework;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MatchRuleUtilityTests
    {
        [TestCase(MatchState.Waiting, true, false)]
        [TestCase(MatchState.Running, false, true)]
        [TestCase(MatchState.Defeated, false, true)]
        public void StateAllowsStartOrRestart(MatchState state, bool canStart, bool canRestart)
        {
            Assert.That(MatchRuleUtility.CanStart(state), Is.EqualTo(canStart));
            Assert.That(MatchRuleUtility.CanRestart(state), Is.EqualTo(canRestart));
        }

        [TestCase(0, 0, false)]
        [TestCase(2, 0, true)]
        [TestCase(2, 1, false)]
        public void DefeatNeedsPlayersAndNobodyAlive(int playerCount, int aliveCount, bool expected)
        {
            Assert.That(MatchRuleUtility.IsDefeated(playerCount, aliveCount), Is.EqualTo(expected));
        }

        [Test]
        public void EveryThirdSpawnIsDashEnemy()
        {
            bool[] dash = Enumerable.Range(0, 6).Select(i => MatchRuleUtility.IsDashEnemySpawn(i, 3)).ToArray();

            Assert.That(dash, Is.EqualTo(new[] { false, false, true, false, false, true }));
        }

        [Test]
        public void ZeroPeriodDisablesDashEnemy()
        {
            Assert.That(Enumerable.Range(0, 6).Any(i => MatchRuleUtility.IsDashEnemySpawn(i, 0)), Is.False);
        }
    }
}
