using System.Collections.Generic;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    [CreateAssetMenu(
        fileName = "Config_TechnicalPrototype_Player_AttackSet",
        menuName = "SO/TechnicalPrototype/Player/AttackSet")]
    public sealed class PlayerAttackSetConfig : ScriptableObject
    {
        // Order is the selection cycle order; slot 0 is the initial one.
        [SerializeField] private PlayerAttackSlotData[] _slots = System.Array.Empty<PlayerAttackSlotData>();

        public IReadOnlyList<PlayerAttackSlotData> Slots => _slots;
    }
}
