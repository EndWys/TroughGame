namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerAttackSelectionMutator : IPlayerAttackSelectionAccessor
    {
        void SetSelectedAttackIndex(int index);

        void RejectAttackChange();
    }
}
