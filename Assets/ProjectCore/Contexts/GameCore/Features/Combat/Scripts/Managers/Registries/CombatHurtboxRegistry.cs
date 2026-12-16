using System;
using System.Collections.Generic;

namespace ProjectCore.GameCore
{
    public sealed class CombatHurtboxRegistry
    {
        private readonly List<ICombatHurtbox> _hurtboxes = new();

        public void Register(ICombatHurtbox hurtbox)
        {
            if (hurtbox == null) throw new ArgumentNullException(nameof(hurtbox));
            if (!_hurtboxes.Contains(hurtbox)) _hurtboxes.Add(hurtbox);
        }

        public void Unregister(ICombatHurtbox hurtbox)
        {
            _hurtboxes.Remove(hurtbox);
        }

        /// <summary>Replaces the results with available hurtboxes of other teams that overlap the shape.</summary>
        public void FillOverlapping(CombatTeam attackerTeam, in CombatShapeData shape, List<ICombatHurtbox> results)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            results.Clear();

            for (int i = 0; i < _hurtboxes.Count; i++)
            {
                ICombatHurtbox hurtbox = _hurtboxes[i];
                if (hurtbox.Team == attackerTeam || !hurtbox.IsAvailable) continue;
                if (CombatGeometryUtility.Overlaps(shape, hurtbox.WorldShape)) results.Add(hurtbox);
            }
        }
    }
}
