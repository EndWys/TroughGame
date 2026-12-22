using Fusion;

namespace ProjectCore.GameCore
{
    public interface IEntityStateTimerMutator : IEntityStateTimerAccessor
    {
        void StartStateTimer(float durationSeconds);

        void StartStateTimerTicks(int durationTicks);

        void StopStateTimer();

        TickTimer EntityStateTimer { get; }

        int StateTimerRemainingTicks { get; }

        float TickDeltaSeconds { get; }
    }
}
