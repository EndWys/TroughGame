namespace ProjectCore.GameCore
{
    public interface ICombatHealthMutator : ICombatHealthAccessor
    {
        void SetCombatHealth(CombatHealthStateModel state);
    }
}
