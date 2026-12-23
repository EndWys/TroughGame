using System;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>
    /// Render-only presentation of an enemy: writes the entity state, the diagonal facing and the clip time of
    /// the combat animation clock into the animator. Nothing here is networked.
    /// </summary>
    public sealed class EnemyAnimatorComponent : BaseNetworkEntityComponent
    {
        private const float MoveDistance = 0.05f;
        private const float AxisThreshold = 0.2f;
        private static readonly Vector2 DefaultFacing = new Vector2(-1f, -1f).normalized;
        private static readonly int EntityStateParameter = Animator.StringToHash("EntityState");
        private static readonly int DirectionXParameter = Animator.StringToHash("DirectionX");
        private static readonly int DirectionYParameter = Animator.StringToHash("DirectionY");
        private static readonly int ActionTimeParameter = Animator.StringToHash("ActionTime");

        [SerializeField] private Animator _animator;
        [SerializeField] private CombatAnimationClockComponent _animationClock;

        private IStateDataAccessor<EnemyEntityState> _state;
        private ICombatActionAccessor _action;
        private Vector2 _anchor;
        private bool _hasAnchor;

        [Inject]
        private void Construct(IStateDataAccessor<EnemyEntityState> state, ICombatActionAccessor action)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
            _action = action ?? throw new ArgumentNullException(nameof(action));
        }

        public EnemyEntityState CurrentState { get; private set; }

        public Vector2 FacingDirection { get; private set; } = DefaultFacing;

        public float ClipTime { get; private set; }

        protected override void OnInitialize()
        {
            if (_animator == null || _animationClock == null)
            {
                throw new InvalidOperationException("Enemy animator component requires an animator and the animation clock.");
            }

            ResetValues();
        }

        protected override void OnClientRender()
        {
            CurrentState = _animationClock.IsDeathPoseStarted ? EnemyEntityState.Dead :
                _animationClock.IsHitPoseStarted ? EnemyEntityState.Hitstun : _state.CurrentState;
            Vector2 position = ParentNetworkBehaviour.transform.position;
            CombatActionStateModel action = _action.CombatAction;

            switch (CurrentState)
            {
                case EnemyEntityState.Attack:
                case EnemyEntityState.Dash:
                    if (action.ActionId != 0 && action.Direction.sqrMagnitude > Mathf.Epsilon)
                    {
                        FacingDirection = EnemyFacingUtility.ToDiagonal(action.Direction, FacingDirection, AxisThreshold);
                    }

                    _anchor = position;
                    _hasAnchor = true;
                    break;

                case EnemyEntityState.Idle:
                case EnemyEntityState.Locomotion:
                    if (!_hasAnchor)
                    {
                        _anchor = position;
                        _hasAnchor = true;
                    }
                    else if ((position - _anchor).sqrMagnitude > MoveDistance * MoveDistance)
                    {
                        FacingDirection = EnemyFacingUtility.ToDiagonal((position - _anchor).normalized, FacingDirection, AxisThreshold);
                        _anchor = position;
                    }

                    break;

                default:
                    _anchor = position;
                    _hasAnchor = true;
                    break;
            }

            ClipTime = CurrentState switch
            {
                EnemyEntityState.Attack => _animationClock.ActionTime,
                EnemyEntityState.Dash => _animationClock.ActionTime,
                EnemyEntityState.Hitstun => _animationClock.HitTime,
                EnemyEntityState.Dead => _animationClock.DeathTime,
                _ => 0f,
            };

            // Clips with an explicit time are held by the clock; the animator must keep running to enter their states.
            bool isPaused = _animationClock.IsHeldByReceivedHit &&
                CurrentState is EnemyEntityState.Idle or EnemyEntityState.Locomotion;
            _animator.speed = isPaused ? 0f : 1f;
            _animator.SetInteger(EntityStateParameter, (int)CurrentState);
            _animator.SetFloat(DirectionXParameter, FacingDirection.x);
            _animator.SetFloat(DirectionYParameter, FacingDirection.y);
            _animator.SetFloat(ActionTimeParameter, ClipTime);
        }

        protected override void OnResetLocalRuntime()
        {
            ResetValues();
        }

        private void ResetValues()
        {
            CurrentState = EnemyEntityState.Idle;
            FacingDirection = DefaultFacing;
            ClipTime = 0f;
            _hasAnchor = false;
            if (_animator != null) _animator.speed = 1f;
        }
    }
}
