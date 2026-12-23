using NUnit.Framework;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MatchWindowUtilityTests
    {
        [TestCase(false, MatchState.Running, MatchState.Defeated, true)]
        [TestCase(true, MatchState.Waiting, MatchState.Running, false)]
        [TestCase(true, MatchState.Defeated, MatchState.Waiting, false)]
        public void StateChangeDecidesVisibility(
            bool isOpen, MatchState previous, MatchState current, bool expected)
        {
            Assert.That(MatchWindowUtility.ResolveIsOpen(isOpen, false, previous, current), Is.EqualTo(expected));
        }

        [TestCase(MatchState.Waiting)]
        [TestCase(MatchState.Running)]
        [TestCase(MatchState.Defeated)]
        public void ToggleActsOnlyWithoutStateChange(MatchState state)
        {
            Assert.That(MatchWindowUtility.ResolveIsOpen(false, true, state, state), Is.True);
            Assert.That(MatchWindowUtility.ResolveIsOpen(true, true, state, state), Is.False);
            Assert.That(MatchWindowUtility.ResolveIsOpen(false, false, state, state), Is.False);
            Assert.That(MatchWindowUtility.ResolveIsOpen(true, false, state, state), Is.True);
        }
    }
}
