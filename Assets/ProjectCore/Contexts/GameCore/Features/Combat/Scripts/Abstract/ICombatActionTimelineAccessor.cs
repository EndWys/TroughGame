namespace ProjectCore.GameCore
{
    public interface ICombatActionTimelineAccessor
    {
        /// <summary>
        /// True while an action timeline runs. <paramref name="timing"/> is the timing of the running action
        /// (resolved by the networked action id) and <paramref name="endTick"/> the target tick of its timer.
        /// </summary>
        bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick);
    }
}
