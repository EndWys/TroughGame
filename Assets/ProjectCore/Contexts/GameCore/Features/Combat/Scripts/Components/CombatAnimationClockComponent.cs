using System;
using Fusion;
using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    /// <summary>
    /// Render-only clock of combat clips: converts the networked action, hitstun and death timers into normalized
    /// clip times in the render timeframe of the object. Nothing here is networked or simulated.
    /// </summary>
    public sealed class CombatAnimationClockComponent : BaseNetworkEntityComponent
    {
        [SerializeField] private CombatAnimationConfig _config;
        [SerializeField] private CombatHealthComponent _health;
        [SerializeField] private CombatHitFeedbackComponent _feedback;

        private ICombatActionTimelineAccessor _timeline;
        private ICombatActionAccessor _action;
        private ICombatHealthAccessor _healthState;
        private ICombatHitReactionAccessor _reactionState;
        private CombatAnimationFrameData _shown;
        private int _shownHitstunEndTick;
        private int _shownDeathEndTick;

        [Inject]
        private void Construct(
            ICombatActionTimelineAccessor timeline,
            ICombatActionAccessor action,
            ICombatHealthAccessor healthState,
            ICombatHitReactionAccessor reactionState)
        {
            _timeline = timeline ?? throw new ArgumentNullException(nameof(timeline));
            _action = action ?? throw new ArgumentNullException(nameof(action));
            _healthState = healthState ?? throw new ArgumentNullException(nameof(healthState));
            _reactionState = reactionState ?? throw new ArgumentNullException(nameof(reactionState));
        }

        public float RenderTick { get; private set; }

        public float ActionTime => _shown.ActionTime;

        public int ActionClipIndex { get; private set; }

        public ActionPhase ActionPhase => _shown.ActionPhase;

        public float HitTime { get; private set; }

        public float DeathTime { get; private set; }

        public bool IsHeldByHitstop => _shown.IsHeldByHitstop;

        /// <summary>Target role: every clip of this entity, including those played by the animator itself, keeps its pose.</summary>
        public bool IsHeldByReceivedHit => _feedback.IsReceivedHitstopActive;

        /// <summary>
        /// The shown hit started a hitstun. The entity state follows a tick later, so the presentation takes the hit
        /// pose from here: otherwise the freeze would begin on the previous pose and change it midway.
        /// </summary>
        public bool IsHitPoseStarted { get; private set; }

        /// <summary>The shown state of health is dead; as with the hit pose, the entity state follows later.</summary>
        public bool IsDeathPoseStarted { get; private set; }

        protected override void OnInitialize()
        {
            if (_timeline == null || _action == null || _healthState == null || _reactionState == null)
                throw new InvalidOperationException("Combat animation clock requires its injected combat accessors.");
            if (_health == null || _feedback == null)
                throw new InvalidOperationException("Combat animation clock requires health and feedback components.");

            CombatAnimationValidation.Validate(_config);
            ResetValues();
        }

        protected override void OnClientRender()
        {
            NetworkBehaviour owner = ParentNetworkBehaviour;
            // Timers read in Render belong to the render timeframe of the object, not to the predicted Runner.Tick.
            RenderTick = owner.Object.RenderTime / owner.Runner.DeltaTime;

            CombatActionStateModel action = _action.CombatAction;
            if (_timeline.TryGetRunningTimeline(out ActionTimingData timing, out int endTick) &&
                _config.TryGetClip(action.ActionId, out CombatAnimationClipData clip))
            {
                float elapsed = RenderTick - (endTick - timing.TotalTicks);
                _shown = CombatAnimationClockUtility.Evaluate(
                    _shown, action.ExecutionId, action.ActionId, timing, elapsed, _feedback.IsHitstopActive,
                    IsHeldByReceivedHit, clip);
                ActionClipIndex = clip.AnimatorClipIndex;
            }
            else
            {
                // A rejected prediction can reuse the execution id, so nothing is carried over a gap.
                _shown = default;
                ActionClipIndex = 0;
            }

            CombatHitReactionStateModel reaction = _reactionState.CombatHitReaction;
            // Once started, the pose stays until the freeze ends, even when the hitstun is shorter than the rest of it.
            IsHitPoseStarted = IsHeldByReceivedHit && (IsHitPoseStarted ||
                (reaction.HitstunTimer.TargetTick.HasValue && RenderTick < reaction.HitstunTimer.TargetTick.Value));
            IsDeathPoseStarted = _healthState.DeathTimer.IsRunning;
            HitTime = Progress(
                reaction.HitstunTimer, reaction.HitstunTicks, _config.HitFrames, 1f, HitTime, ref _shownHitstunEndTick);
            DeathTime = Progress(
                _healthState.DeathTimer, _health.DeathTicks, _config.DeathFrames, _config.DeathClipPortion, DeathTime,
                ref _shownDeathEndTick);
        }

        protected override void OnResetLocalRuntime()
        {
            ResetValues();
        }

        private float Progress(
            TickTimer timer, int durationTicks, int frames, float portion, float shownTime, ref int shownEndTick)
        {
            if (!timer.IsRunning || !timer.TargetTick.HasValue || durationTicks <= 0)
            {
                shownEndTick = 0;
                return 0f;
            }

            int endTick = timer.TargetTick.Value;
            // A reaction that starts with this hit shows its first pose; the hold keeps whatever pose is shown.
            if (IsHeldByReceivedHit && endTick == shownEndTick) return shownTime;

            shownEndTick = endTick;
            return CombatAnimationTimeUtility.EvaluateProgressTime(
                RenderTick - (endTick - durationTicks), durationTicks, frames, portion);
        }

        private void ResetValues()
        {
            RenderTick = 0f;
            _shown = default;
            ActionClipIndex = 0;
            HitTime = 0f;
            DeathTime = 0f;
            _shownHitstunEndTick = 0;
            _shownDeathEndTick = 0;
            IsHitPoseStarted = false;
            IsDeathPoseStarted = false;
        }
    }
}
