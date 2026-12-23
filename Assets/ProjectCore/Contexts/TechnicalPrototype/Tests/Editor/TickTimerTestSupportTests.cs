using System;
using System.Reflection;
using Fusion;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Builds running <see cref="TickTimer"/> values without a runner for fake network state.</summary>
    internal static class TickTimerTestSupportTests
    {
        public static TickTimer FromTarget(int targetTick)
        {
            object boxed = default(TickTimer);
            foreach (FieldInfo field in typeof(TickTimer).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                if (field.FieldType != typeof(int)) continue;

                field.SetValue(boxed, targetTick);
                var timer = (TickTimer)boxed;
                if (timer.TargetTick == targetTick) return timer;

                field.SetValue(boxed, 0);
            }

            throw new InvalidOperationException("Could not build a TickTimer with a target tick.");
        }
    }
}
