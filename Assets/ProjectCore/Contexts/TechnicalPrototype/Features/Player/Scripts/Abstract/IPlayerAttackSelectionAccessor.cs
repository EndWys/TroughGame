namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerAttackSelectionAccessor
    {
        int SelectedAttackIndex { get; }

        /// <summary>A change was pressed while it is forbidden; stays true for a short time as feedback.</summary>
        bool IsAttackChangeRejected { get; }
    }
}
