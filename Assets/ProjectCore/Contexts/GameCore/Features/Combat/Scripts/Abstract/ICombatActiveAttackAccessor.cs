namespace ProjectCore.GameCore
{
    public interface ICombatActiveAttackAccessor
    {
        /// <summary>True only during the Active phase of an attack.</summary>
        bool TryGetActiveAttack(out CombatActionProfileConfig profile);
    }
}
