using Fusion;

namespace ProjectCore.GameCore
{
    public interface ICombatHurtbox
    {
        NetworkId TargetId { get; }

        CombatTeam Team { get; }

        bool IsAvailable { get; }

        CombatShapeData WorldShape { get; }

        bool TryApplyDamage(byte amount, CombatHitImpactData impact);
    }
}
