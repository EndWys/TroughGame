using System;
using ProjectCore.GameCore;

namespace ProjectCore.TechnicalPrototype
{
    public static class EnemyAttackValidation
    {
        /// <summary>Validates the short-attack setup and returns its compiled timeline.</summary>
        public static ActionTimingData ValidateShortAttack(EnemyShortAttackAbilityConfig config, float tickDeltaSeconds)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));

            ActionTimingData timing = ValidateProfile(config.AttackProfile, config.name, tickDeltaSeconds);

            if (float.IsNaN(config.TriggerDistance) || config.TriggerDistance <= 0f)
                throw new InvalidOperationException(EnemyAttackErrors.InvalidTriggerDistance(config.name));

            if (CountTicks(config.CooldownSeconds, tickDeltaSeconds) < timing.TotalTicks)
                throw new InvalidOperationException(EnemyAttackErrors.ShortAttackCooldownTooShort(config.name));

            return timing;
        }

        /// <summary>
        /// Validates that the dash attack profile matches the dash flight and returns its compiled timeline.
        /// Active must be exactly the flight, and a tick step must not exceed the hitbox diameter, so the
        /// circles of neighbouring ticks overlap and the flight has no gaps.
        /// </summary>
        public static ActionTimingData ValidateDashAttack(
            DashMovementConfig dash,
            CombatActionProfileConfig profile,
            float tickDeltaSeconds)
        {
            if (dash == null) throw new ArgumentNullException(nameof(dash));

            string owner = dash.name;
            ActionTimingData timing = ValidateProfile(profile, owner, tickDeltaSeconds);

            int flightTicks = CountTicks(dash.DurationSeconds, tickDeltaSeconds);

            if (timing.ActiveTicks != flightTicks)
                throw new InvalidOperationException(
                    EnemyAttackErrors.ActiveDiffersFromFlight(profile.name, timing.ActiveTicks, owner, flightTicks));

            if (dash.Speed * tickDeltaSeconds > 2f * profile.Hitbox.Radius)
                throw new InvalidOperationException(EnemyAttackErrors.HitboxSmallerThanDashStep(profile.name, owner));

            if (CountTicks(dash.CooldownSeconds, tickDeltaSeconds) < timing.TotalTicks)
                throw new InvalidOperationException(EnemyAttackErrors.DashCooldownTooShort(owner));

            return timing;
        }

        public static int CountTicks(float seconds, float tickDeltaSeconds)
        {
            return (int)Math.Ceiling((double)seconds / tickDeltaSeconds);
        }

        private static ActionTimingData ValidateProfile(
            CombatActionProfileConfig profile,
            string owner,
            float tickDeltaSeconds)
        {
            if (profile == null)
                throw new InvalidOperationException(EnemyAttackErrors.MissingProfile(owner));

            ActionTimingData timing = CombatActionProfileValidation.CompileTiming(profile, tickDeltaSeconds);

            if (profile.Hitbox.ShapeType != CombatShapeType.Circle)
                throw new InvalidOperationException(EnemyAttackErrors.HitboxMustBeCircle(profile.name));

            if (timing.HasRecoveryCancelWindow)
                throw new InvalidOperationException(EnemyAttackErrors.RecoveryCancelWindowNotAllowed(profile.name));

            return timing;
        }
    }
}
