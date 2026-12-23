using Shared;

namespace ProjectCore.TechnicalPrototype
{
    public static class PlayerAttackSetErrors
    {
        public static Error NotConfigured()
        {
            return new Error("Player.AttackSetNotConfigured", "Player attack set must be configured.");
        }

        public static Error InvalidSlotCount(string setName, int count)
        {
            return new Error(
                "Player.AttackSetInvalidSlotCount",
                $"Player attack set '{setName}' must contain 1..255 slots, but has {count}.");
        }

        public static Error ProfileNotConfigured(string setName, int index)
        {
            return new Error(
                "Player.AttackSetProfileNotConfigured",
                $"Player attack set '{setName}': slot {index} must reference an action profile.");
        }

        public static Error DuplicateActionId(string setName, int index, ushort actionId)
        {
            return new Error(
                "Player.AttackSetDuplicateActionId",
                $"Player attack set '{setName}': slot {index} repeats action id {actionId}.");
        }
    }
}
