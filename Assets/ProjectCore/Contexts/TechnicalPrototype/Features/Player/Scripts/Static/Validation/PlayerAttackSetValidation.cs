using System;
using System.Collections.Generic;
using ProjectCore.GameCore;

namespace ProjectCore.TechnicalPrototype
{
    public static class PlayerAttackSetValidation
    {
        /// <summary>Validates the attack set and returns the compiled timeline of every slot.</summary>
        public static ActionTimingData[] Compile(PlayerAttackSetConfig set, float tickDeltaSeconds)
        {
            if (set == null)
            {
                throw new InvalidOperationException(PlayerAttackSetErrors.NotConfigured().Message);
            }

            IReadOnlyList<PlayerAttackSlotData> slots = set.Slots;

            if (slots.Count < 1 || slots.Count > byte.MaxValue)
            {
                throw new InvalidOperationException(
                    PlayerAttackSetErrors.InvalidSlotCount(set.name, slots.Count).Message);
            }

            var timings = new ActionTimingData[slots.Count];
            var actionIds = new HashSet<ushort>();

            for (int index = 0; index < slots.Count; index++)
            {
                CombatActionProfileConfig profile = slots[index]?.Profile;

                if (profile == null)
                {
                    throw new InvalidOperationException(
                        PlayerAttackSetErrors.ProfileNotConfigured(set.name, index).Message);
                }

                if (!actionIds.Add(profile.ActionId))
                {
                    throw new InvalidOperationException(
                        PlayerAttackSetErrors.DuplicateActionId(set.name, index, profile.ActionId).Message);
                }

                timings[index] = CombatActionProfileValidation.CompileTiming(profile, tickDeltaSeconds);
            }

            return timings;
        }

        public static string GetLabel(PlayerAttackSlotData slot)
        {
            return string.IsNullOrWhiteSpace(slot.Label) ? slot.Profile.name : slot.Label;
        }
    }
}
