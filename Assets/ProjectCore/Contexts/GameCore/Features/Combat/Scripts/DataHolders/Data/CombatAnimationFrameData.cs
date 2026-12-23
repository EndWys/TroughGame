namespace ProjectCore.GameCore
{
    /// <summary>Pose of an action clip shown by the last render; default means that no execution is shown.</summary>
    public readonly struct CombatAnimationFrameData
    {
        public CombatAnimationFrameData(
            uint executionId, ushort actionId, float actionTime, ActionPhase actionPhase, bool isHeldByHitstop)
        {
            ExecutionId = executionId;
            ActionId = actionId;
            ActionTime = actionTime;
            ActionPhase = actionPhase;
            IsHeldByHitstop = isHeldByHitstop;
        }

        public uint ExecutionId { get; }

        public ushort ActionId { get; }

        public float ActionTime { get; }

        public ActionPhase ActionPhase { get; }

        public bool IsHeldByHitstop { get; }
    }
}
