namespace ProjectCore.GameCore
{
    public interface IEntityStateTimerMutator : IEntityStateTimerAccessor
    {
        void StartStateTimer(float durationSeconds);

        void StopStateTimer();
    }
}
