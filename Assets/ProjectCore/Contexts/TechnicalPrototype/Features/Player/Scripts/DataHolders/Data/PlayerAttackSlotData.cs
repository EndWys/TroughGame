using System;
using ProjectCore.GameCore;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    [Serializable]
    public sealed class PlayerAttackSlotData
    {
        [SerializeField] private string _label;
        [SerializeField] private CombatActionProfileConfig _profile;

        public string Label => _label;
        public CombatActionProfileConfig Profile => _profile;
    }
}
