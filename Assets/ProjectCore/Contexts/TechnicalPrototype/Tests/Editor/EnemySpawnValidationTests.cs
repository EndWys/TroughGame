using System;
using NUnit.Framework;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemySpawnValidationTests
    {
        [TestCase(0, 3)]
        [TestCase(-1, 3)]
        [TestCase(65, 3)]
        [TestCase(24, -1)]
        public void ValidateWaveRejectsOutOfRangeArguments(int count, int dashEveryNth)
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => EnemySpawnValidation.ValidateWave(count, dashEveryNth));
        }

        [TestCase(1, 0)]
        [TestCase(24, 3)]
        [TestCase(64, 0)]
        public void ValidateWaveAcceptsAllowedArguments(int count, int dashEveryNth)
        {
            Assert.DoesNotThrow(() => EnemySpawnValidation.ValidateWave(count, dashEveryNth));
        }
    }
}
