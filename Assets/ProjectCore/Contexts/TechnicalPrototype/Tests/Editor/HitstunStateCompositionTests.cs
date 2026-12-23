using NUnit.Framework;
using ProjectCore.GameCore;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class HitstunStateCompositionTests
    {
        [Test]
        public void HitstunIsAppendedToTheNetworkedStateLayouts()
        {
            Assert.That((byte)PlayerEntityState.Hitstun, Is.EqualTo(5));
            Assert.That((byte)PlayerEntityState.Dead, Is.EqualTo(4));
            Assert.That((byte)EnemyEntityState.Hitstun, Is.EqualTo(5));
            Assert.That((byte)EnemyEntityState.Attack, Is.EqualTo(4));
        }

        [Test]
        public void AttackSelectionStaysAllowedInHitstun()
        {
            Assert.That(PlayerAttackSelectionUtility.CanChange(PlayerEntityState.Hitstun), Is.True);
        }

        internal sealed class FakeHitReaction : ICombatHitReactionAccessor
        {
            public bool IsHitstunActive { get; set; }
            public CombatHitReactionStateModel CombatHitReaction => default;
            public int HitstunRemainingTicks => IsHitstunActive ? 1 : 0;
        }
    }
}
