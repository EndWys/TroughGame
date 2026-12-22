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
        [SerializeField] private CombatHitReactionComponent _hitReaction;
        [SerializeField] private CombatHitFeedbackComponent _feedback;

        private ICombatActionTimelineAccessor _timeline;
        private ICombatActionAccessor _action;
        private ICombatHealthAccessor _healthState;
        private ICombatHitReactionAccessor _reactionState;
        private uint _lastExecutionId;

        public float RenderTick { get; private set; }

        public float ActionTime { get; private set; }

        public int ActionClipIndex { get; private set; }

        public ActionPhase ActionPhase { get; private set; }

        public float HitTime { get; private set; }

        public float DeathTime { get; private set; }

        public bool IsHeldByHitstop { get; private set; }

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

        protected override void OnInitialize()
        {
            if (_timeline == null || _action == null || _healthState == null || _reactionState == null)
                throw new InvalidOperationException("Combat animation clock requires its injected combat accessors.");
            if (_health == null || _hitReaction == null || _feedback == null)
                throw new InvalidOperationException("Combat animation clock requires health, hit reaction and feedback components.");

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
                bool sameExecution = action.ExecutionId == _lastExecutionId;
                bool hitstop = sameExecution && _feedback.IsHitstopActive;
                if (!hitstop || !IsHeldByHitstop)
                {
                    // Hitstop holds the contact pose: the hit is confirmed in the Active phase while the render
                    // time can still be a fraction of a tick before it, which would freeze the wind-up frame.
                    if (hitstop) elapsed = Math.Max(elapsed, timing.PreparationTicks);

                    float time = CombatAnimationTimeUtility.EvaluateActionTime(timing, elapsed, clip);
                    // A prediction correction can move the start of the owner's action later; the shown frame
                    // is held until the corrected timeline passes it, so frames never go backwards.
                    if (!sameExecution || time >= ActionTime)
                    {
                        ActionTime = time;
                        ActionPhase = timing.Evaluate((int)Math.Floor(Math.Max(0f, elapsed))).Phase;
                    }
                }

                IsHeldByHitstop = hitstop;

                ActionClipIndex = clip.AnimatorClipIndex;
                _lastExecutionId = action.ExecutionId;
            }
            else
            {
                ActionTime = 0f;
                ActionClipIndex = 0;
                ActionPhase = ActionPhase.None;
                IsHeldByHitstop = false;
                // A rejected prediction can reuse the execution id, so nothing is carried over a gap.
                _lastExecutionId = 0;
            }

            HitTime = Progress(_reactionState.CombatHitReaction.HitstunTimer, _hitReaction.HitstunTicks, _config.HitFrames, 1f);
            DeathTime = Progress(_healthState.DeathTimer, _health.DeathTicks, _config.DeathFrames, _config.DeathClipPortion);
        }

        protected override void OnResetLocalRuntime()
        {
            ResetValues();
        }

        private float Progress(TickTimer timer, int durationTicks, int frames, float portion)
        {
            if (!timer.IsRunning || !timer.TargetTick.HasValue || durationTicks <= 0) return 0f;

            return CombatAnimationTimeUtility.EvaluateProgressTime(
                RenderTick - (timer.TargetTick.Value - durationTicks), durationTicks, frames, portion);
        }

        private void ResetValues()
        {
            RenderTick = 0f;
            ActionTime = 0f;
            ActionClipIndex = 0;
            ActionPhase = ActionPhase.None;
            HitTime = 0f;
            DeathTime = 0f;
            IsHeldByHitstop = false;
            _lastExecutionId = 0;
        }
    }
}
