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
                throw new InvalidOperationException(
                    $"Short attack config '{config.name}' must have a positive trigger distance.");

            if (CountTicks(config.CooldownSeconds, tickDeltaSeconds) < timing.TotalTicks)
                throw new InvalidOperationException(
                    $"Short attack config '{config.name}' cooldown must not be shorter than the action.");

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
                    $"Dash attack '{profile.name}' Active ({timing.ActiveTicks} ticks) must equal the flight of '{owner}' ({flightTicks} ticks).");

            if (dash.Speed * tickDeltaSeconds > 2f * profile.Hitbox.Radius)
                throw new InvalidOperationException(
                    $"Dash attack '{profile.name}' hitbox diameter must cover the dash step of '{owner}'.");

            if (CountTicks(dash.CooldownSeconds, tickDeltaSeconds) < timing.TotalTicks)
                throw new InvalidOperationException(
                    $"Dash '{owner}' cooldown must not be shorter than the attack action.");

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
                throw new InvalidOperationException($"Enemy attack of '{owner}' requires an action profile.");

            ActionTimingData timing = CombatActionProfileValidation.CompileTiming(profile, tickDeltaSeconds);

            if (profile.Hitbox.ShapeType != CombatShapeType.Circle)
                throw new InvalidOperationException($"Enemy attack profile '{profile.name}' must use a circle hitbox.");

            if (timing.HasRecoveryCancelWindow)
                throw new InvalidOperationException(
                    $"Enemy attack profile '{profile.name}' must not define a recovery cancel window.");

            return timing;
        }
    }
}
