using System;

namespace ProjectCore.GameCore
{
    /// <summary>Decides which pose of an action clip a render shows, given the pose of the previous render.</summary>
    public static class CombatAnimationClockUtility
    {
        /// <summary>
        /// How far before the Active phase a starting hitstop still belongs to this execution's own hit: the hit is
        /// confirmed in Active while the render time of the object can be slightly behind it.
        /// </summary>
        public const int HitstopContactToleranceTicks = 2;

        public static CombatAnimationFrameData Evaluate(
            CombatAnimationFrameData shown,
            uint executionId,
            ushort actionId,
            ActionTimingData timing,
            float elapsedTicks,
            bool isHitstopActive,
            bool isHeldByReceivedHit,
            CombatAnimationClipData clip)
        {
            // A corrected prediction can reuse the execution id for another action.
            bool sameExecution = executionId == shown.ExecutionId && actionId == shown.ActionId;
            // A new execution is never held: there is no earlier pose of it to keep.
            bool hitstop = sameExecution && isHitstopActive;

            if (hitstop)
            {
                // A late hitstop of an earlier hit can arrive early in a chained attack: it must not jump to contact.
                if (shown.IsHeldByHitstop || elapsedTicks < timing.PreparationTicks - HitstopContactToleranceTicks)
                {
                    return new CombatAnimationFrameData(
                        executionId, actionId, shown.ActionTime, shown.ActionPhase, true);
                }

                // Hitstop holds the contact pose, not the wind-up frame.
                elapsedTicks = Math.Max(elapsedTicks, timing.PreparationTicks);
            }
            else if (sameExecution && isHeldByReceivedHit)
            {
                // A target hit during its own action freezes as it is; the action itself keeps running.
                return new CombatAnimationFrameData(executionId, actionId, shown.ActionTime, shown.ActionPhase, false);
            }

            float time = CombatAnimationTimeUtility.EvaluateActionTime(timing, elapsedTicks, clip);

            // A prediction correction can move the start of the owner's action later; the shown frame is held until
            // the corrected timeline passes it, so frames never go backwards.
            if (sameExecution && time < shown.ActionTime)
            {
                return new CombatAnimationFrameData(
                    executionId, actionId, shown.ActionTime, shown.ActionPhase, hitstop);
            }

            ActionPhase phase = timing.Evaluate((int)Math.Floor(Math.Max(0f, elapsedTicks))).Phase;
            return new CombatAnimationFrameData(executionId, actionId, time, phase, hitstop);
        }
    }
}
