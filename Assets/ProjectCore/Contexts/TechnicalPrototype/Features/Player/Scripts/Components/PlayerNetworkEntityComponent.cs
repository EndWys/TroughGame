using System;
using System.Collections.Generic;
using Shared;
using Fusion;
using ProjectCore.GameCore;
using UnityEngine;
using UnityEngine.Serialization;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerNetworkEntityComponent :
        BaseNetworkEntityRoot,
        IColleague,
        IStateDataMutator<PlayerEntityState>,
        IEntityStateTimerMutator,
        IInputBufferStateMutator,
        IPlayerInputStateMutator,
        ICombatInvulnerabilityMutator,
        ICombatActionMutator,
        IPlayerFacingDirectionMutator,
        IPlayerDodgeDirectionMutator,
        IPlayerAttackSelectionMutator,
        ICombatHealthMutator,
        ICombatHitReactionMutator
    {
        #region Components

        [SerializeField] private CombatHitReactionComponent _combatHitReactionComponent;
        [SerializeField] private CombatHealthComponent _combatHealthComponent;
        [SerializeField] private CombatHurtboxComponent _combatHurtboxComponent;
        [SerializeField] private CombatHitProbeComponent _combatHitProbeComponent;
        [SerializeField] private CombatHitFeedbackComponent _combatHitFeedbackComponent;
        [SerializeField] private CombatAnimationClockComponent _combatAnimationClockComponent;
        [SerializeField] private CombatHealthBarComponent _combatHealthBarComponent;
        [SerializeField] private PlayerInputSourceComponent _inputSourceComponent;
        [SerializeField] private PlayerMediatorComponent _playerMediatorComponent;
        [FormerlySerializedAs("_movementStateMachine")]
        [SerializeField] private PlayerEntityStateMachine _entityStateMachine;
        [SerializeField] private TransformMovementBodyComponent _movementBodyComponent;
        [SerializeField] private CameraTargetComponent _cameraTargetComponent;
        [SerializeField] private TargetableNetworkEntityComponent _targetableNetworkEntityComponent;

        private Transform _entitiesContainer;

        [Inject]
        private void Construct(
            [Inject(Id = PlayerNetworkEntityConstants.EntitiesContainer)] Transform entitiesContainer)
        {
            _entitiesContainer = entitiesContainer != null
                ? entitiesContainer
                : throw new ArgumentNullException(nameof(entitiesContainer));
        }

        #endregion

        #region Networked State

        [Networked, OnChangedRender(nameof(OnCurrentStateChanged))]
        public PlayerEntityState CurrentState { get; private set; }
        [Networked] public PlayerEntityState PreviousState { get; private set; }
        [Networked, OnChangedRender(nameof(OnFacingDirectionChanged))]
        public PlayerFacingDirection FacingDirection { get; private set; }
        [Networked] public TickTimer EntityStateTimer { get; private set; }
        [Networked] private InputBufferStateModel InputBufferStateValue { get; set; }
        [Networked] public NetworkButtons PreviousButtons { get; private set; }
        [Networked] public PlayerAimStateModel LatestAim { get; private set; }
        [Networked] public PlayerAimStateModel LatestLookAim { get; private set; }
        [Networked] public Vector2 DodgeDirection { get; private set; }
        [Networked] public TickTimer InvulnerabilityStartTimer { get; private set; }
        [Networked] public TickTimer InvulnerabilityTimer { get; private set; }
        [Networked] public CombatActionStateModel CombatAction { get; private set; }
        [Networked] public CombatHealthStateModel CombatHealth { get; private set; }
        [Networked] public CombatHitReactionStateModel CombatHitReaction { get; private set; }
        // Default 0 is the first slot of the attack set, so no spawn-time initialization is needed.
        [Networked] private byte SelectedAttackSlotValue { get; set; }
        [Networked] private TickTimer AttackChangeRejectedTimer { get; set; }

        #endregion

        #region Facing Direction

        public void SetFacingDirection(PlayerFacingDirection facingDirection)
        {
            if (FacingDirection == facingDirection)
            {
                return;
            }

            FacingDirection = facingDirection;
        }

        #endregion

        #region Dodge Direction

        public void SetDodgeDirection(Vector2 direction)
        {
            DodgeDirection = direction;
        }

        #endregion

        #region Entity State Timing

        public bool IsStateTimerFinished =>
            EntityStateTimer.IsRunning && EntityStateTimer.ExpiredOrNotRunning(Runner);

        public void StartStateTimer(float durationSeconds)
        {
            if (durationSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(durationSeconds), "State timer duration must be positive.");
            }

            EntityStateTimer = TickTimer.CreateFromSeconds(Runner, durationSeconds);
        }

        public void StartStateTimerTicks(int durationTicks)
        {
            if (durationTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(durationTicks), "State timer duration must be positive.");
            }

            EntityStateTimer = TickTimer.CreateFromTicks(Runner, durationTicks);
        }

        public void StopStateTimer()
        {
            EntityStateTimer = TickTimer.None;
        }

        public int StateTimerRemainingTicks => EntityStateTimer.TargetTick.HasValue
            ? Math.Max(0, EntityStateTimer.TargetTick.Value - Runner.Tick)
            : 0;

        public float TickDeltaSeconds => Runner.DeltaTime;

        #endregion

        #region Player Input State

        public void SetPreviousButtons(NetworkButtons buttons)
        {
            PreviousButtons = buttons;
        }

        public void SetLatestAim(PlayerAimStateModel aim)
        {
            LatestAim = aim;
        }

        public void SetLatestLookAim(PlayerAimStateModel aim)
        {
            LatestLookAim = aim;
        }

        #endregion

        #region Attack Selection

        public int SelectedAttackIndex => SelectedAttackSlotValue;

        public void SetSelectedAttackIndex(int index)
        {
            if (index < 0 || index > byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            SelectedAttackSlotValue = (byte)index;
            AttackChangeRejectedTimer = TickTimer.None;
        }

        public bool IsAttackChangeRejected =>
            AttackChangeRejectedTimer.IsRunning && !AttackChangeRejectedTimer.Expired(Runner);

        public void RejectAttackChange()
        {
            AttackChangeRejectedTimer = TickTimer.CreateFromSeconds(
                Runner, PlayerNetworkEntityConstants.AttackChangeRejectedSeconds);
        }

        #endregion

        #region Invulnerability

        public bool IsInvulnerable =>
            InvulnerabilityStartTimer.Expired(Runner) &&
            InvulnerabilityTimer.IsRunning && !InvulnerabilityTimer.Expired(Runner);

        public void StartInvulnerability(int delayTicks, int durationTicks)
        {
            InvulnerabilityStartTimer = TickTimer.CreateFromTicks(Runner, delayTicks);
            InvulnerabilityTimer = TickTimer.CreateFromTicks(Runner, delayTicks + durationTicks);
        }

        public void ClearInvulnerability()
        {
            InvulnerabilityStartTimer = TickTimer.None;
            InvulnerabilityTimer = TickTimer.None;
        }

        #endregion

        #region Combat Health

        public int Health => CombatHealth.Health;

        public bool IsDead => CombatHealth.Health <= 0;

        public TickTimer DeathTimer => CombatHealth.DeathTimer;

        public void SetCombatHealth(CombatHealthStateModel state)
        {
            CombatHealth = state;
        }

        #endregion

        #region Combat Hit Reaction

        public bool IsHitstunActive =>
            CombatHitReaction.HitstunTimer.IsRunning && !CombatHitReaction.HitstunTimer.Expired(Runner);

        public int HitstunRemainingTicks => CombatHitReaction.HitstunTimer.TargetTick.HasValue
            ? Math.Max(0, CombatHitReaction.HitstunTimer.TargetTick.Value - Runner.Tick)
            : 0;

        public void SetCombatHitReaction(CombatHitReactionStateModel state)
        {
            CombatHitReaction = state;
        }

        #endregion

        #region Combat Action

        public void BeginCombatAction(ushort actionId, Vector2 direction)
        {
            CombatActionStateModel state = CombatAction;
            state.ActionId = actionId;
            state.ExecutionId++;
            state.Direction = direction;
            CombatAction = state;
        }

        public void EndCombatAction()
        {
            // ExecutionId is never reset: consumers distinguish executions by it.
            CombatActionStateModel state = CombatAction;
            state.ActionId = 0;
            state.Direction = default;
            CombatAction = state;
        }

        #endregion

        #region Input Buffer State

        public InputBufferCommandDescriptor BufferedCommand => new(InputBufferStateValue.BufferedCommandId);

        public TickTimer BufferedCommandTimer => InputBufferStateValue.BufferedCommandTimer;

        public bool IsLocked => InputBufferStateValue.IsLocked;

        public void SetBufferedCommand(InputBufferCommandDescriptor command, TickTimer expirationTimer)
        {
            if (command.CommandId == 0)
            {
                throw new ArgumentException("Input command id must be non-zero.", nameof(command));
            }

            InputBufferStateModel state = InputBufferStateValue;
            state.BufferedCommandId = command.CommandId;
            state.BufferedCommandTimer = expirationTimer;
            InputBufferStateValue = state;
        }

        public void ClearBufferedCommand()
        {
            InputBufferStateModel state = InputBufferStateValue;
            state.BufferedCommandId = 0;
            state.BufferedCommandTimer = TickTimer.None;
            InputBufferStateValue = state;
        }

        public void LockInput()
        {
            InputBufferStateModel state = InputBufferStateValue;
            state.IsLocked = true;
            InputBufferStateValue = state;
        }

        public void UnlockInput()
        {
            InputBufferStateModel state = InputBufferStateValue;
            state.IsLocked = false;
            InputBufferStateValue = state;
        }

        #endregion

        #region Entity Lifecycle

        protected override void BeforeComponentsInitialized()
        {
            if (HasStateAuthority || HasInputAuthority)
            {
                Runner.SetIsSimulated(Object, true);
            }
        }

        protected override void AfterComponentsInitialized()
        {
            transform.SetParent(_entitiesContainer, true);
            NotifyEntityStateChanged();
            NotifyFacingDirectionChanged();
        }

        protected override IEnumerable<INetworkEntityComponent> CreateComponents()
        {
            return new INetworkEntityComponent[]
            {
                _combatHitReactionComponent,
                _combatHealthComponent,
                _combatHurtboxComponent,
                _combatHitFeedbackComponent,
                _combatAnimationClockComponent,
                _inputSourceComponent,
                _playerMediatorComponent,
                _entityStateMachine,
                _movementBodyComponent,
                _combatHitProbeComponent,
                _cameraTargetComponent,
                _targetableNetworkEntityComponent,
                _combatHealthBarComponent,
            };
        }

        #endregion

        #region Entity State Mutation

        public void ChangeState(PlayerEntityState newState)
        {
            PreviousState = CurrentState;
            CurrentState = newState;
        }

        #endregion

        #region Entity State Presentation

        private void OnCurrentStateChanged()
        {
            NotifyEntityStateChanged();
        }

        private void OnFacingDirectionChanged()
        {
            NotifyFacingDirectionChanged();
        }

        private void NotifyEntityStateChanged()
        {
            _playerMediatorComponent.Notify(
                new PlayerEntityStateChangedPayload(this, CurrentState, PreviousState));
        }

        private void NotifyFacingDirectionChanged()
        {
            _playerMediatorComponent.Notify(new PlayerFacingDirectionChangedPayload(this, FacingDirection));
        }

        #endregion
    }
}
