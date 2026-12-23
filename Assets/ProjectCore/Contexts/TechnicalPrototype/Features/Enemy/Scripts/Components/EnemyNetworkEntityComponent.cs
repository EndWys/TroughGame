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
    public sealed class EnemyNetworkEntityComponent :
        BaseNetworkEntityRoot,
        IEnemyBehaviourStateMutator,
        IEnemyTargetMutator,
        IEnemyDashStateMutator,
        IEnemyAttackStateMutator,
        IStateDataMutator<EnemyEntityState>,
        ICombatHealthMutator,
        ICombatHitReactionMutator,
        ICombatActionMutator
    {
        [SerializeField] private CombatHitReactionComponent _combatHitReactionComponent;
        [SerializeField] private CombatHealthComponent _combatHealthComponent;
        [SerializeField] private CombatHurtboxComponent _combatHurtboxComponent;
        [SerializeField] private CombatHitProbeComponent _combatHitProbeComponent;
        [SerializeField] private CombatHitFeedbackComponent _combatHitFeedbackComponent;
        [SerializeField] private CombatAnimationClockComponent _combatAnimationClockComponent;
        [SerializeField] private CombatHealthBarComponent _combatHealthBarComponent;
        [SerializeField] private EnemyAnimatorComponent _enemyAnimatorComponent;
        [SerializeField] private EnemyInputSourceComponent _inputSourceComponent;
        [SerializeField] private EnemyBehaviourStateMachine _behaviourStateMachine;
        [SerializeField] private EnemyAbilityCollectionComponent _abilityCollectionComponent;
        [FormerlySerializedAs("_movementStateMachine")]
        [SerializeField] private EnemyEntityStateMachine _entityStateMachine;
        [SerializeField] private TransformMovementBodyComponent _movementBodyComponent;

        private Transform _entitiesContainer;
        private NetworkEntitySpawner _networkEntitySpawner;

        [Networked] public EnemyBehaviourStateType CurrentBehaviourState { get; private set; }
        [Networked] public EnemyBehaviourStateType PreviousBehaviourState { get; private set; }
        [Networked] public EnemyEntityState CurrentEntityState { get; private set; }
        [Networked] public EnemyEntityState PreviousEntityState { get; private set; }
        [Networked] private uint TargetEntityIdValue { get; set; }
        [Networked] private EnemyDashStateModel DashStateValue { get; set; }
        [Networked] private EnemyAttackStateModel AttackStateValue { get; set; }
        [Networked] public CombatHealthStateModel CombatHealth { get; private set; }
        [Networked] public CombatHitReactionStateModel CombatHitReaction { get; private set; }
        [Networked] public CombatActionStateModel CombatAction { get; private set; }

        [Inject]
        private void Construct(
            [Inject(Id = EnemyNetworkEntityConstants.EntitiesContainer)] Transform entitiesContainer,
            NetworkEntitySpawner networkEntitySpawner)
        {
            _networkEntitySpawner = networkEntitySpawner ??
                throw new ArgumentNullException(nameof(networkEntitySpawner));
            _entitiesContainer = entitiesContainer != null
                ? entitiesContainer
                : throw new ArgumentNullException(nameof(entitiesContainer));
        }

        protected override IEnumerable<INetworkEntityComponent> CreateComponents()
        {
            return new INetworkEntityComponent[]
            {
                _combatHitReactionComponent,
                _combatHealthComponent,
                _combatHurtboxComponent,
                _combatHitFeedbackComponent,
                _inputSourceComponent,
                _abilityCollectionComponent,
                _behaviourStateMachine,
                _entityStateMachine,
                _movementBodyComponent,
                _combatHitProbeComponent,
                _combatAnimationClockComponent,
                _enemyAnimatorComponent,
                _combatHealthBarComponent,
            };
        }

        public override void FixedUpdateNetwork()
        {
            base.FixedUpdateNetwork();

            // Outside the component loop: despawning clears the component list.
            if (HasStateAuthority && IsDead && DeathTimer.Expired(Runner))
            {
                _networkEntitySpawner.Despawn(this);
            }
        }

        protected override void AfterComponentsInitialized()
        {
            transform.SetParent(_entitiesContainer, true);
        }

        public int Health => CombatHealth.Health;

        public bool IsDead => CombatHealth.Health <= 0;

        public TickTimer DeathTimer => CombatHealth.DeathTimer;

        public void SetCombatHealth(CombatHealthStateModel state)
        {
            CombatHealth = state;
        }

        public bool IsHitstunActive =>
            CombatHitReaction.HitstunTimer.IsRunning && !CombatHitReaction.HitstunTimer.Expired(Runner);

        public int HitstunRemainingTicks => CombatHitReaction.HitstunTimer.TargetTick.HasValue
            ? Math.Max(0, CombatHitReaction.HitstunTimer.TargetTick.Value - Runner.Tick)
            : 0;

        public void SetCombatHitReaction(CombatHitReactionStateModel state)
        {
            CombatHitReaction = state;
        }

        public EnemyBehaviourStateType CurrentState => CurrentBehaviourState;

        public EnemyBehaviourStateType PreviousState => PreviousBehaviourState;

        public NetworkEntityIdData TargetEntityId => new(TargetEntityIdValue);

        public Vector2 DashTargetPosition => DashStateValue.TargetPosition;

        public Vector2 DashDirection => DashStateValue.Direction;

        public TickTimer DashActionTimer => DashStateValue.ActionTimer;

        public TickTimer DashCooldownTimer => DashStateValue.CooldownTimer;

        public bool IsDashActionFinished =>
            DashActionTimer.IsRunning && DashActionTimer.ExpiredOrNotRunning(Runner);

        public bool IsDashCooldownFinished =>
            !DashCooldownTimer.IsRunning || DashCooldownTimer.ExpiredOrNotRunning(Runner);

        public bool IsStateTimerFinished => IsDashActionFinished;

        EnemyEntityState IStateDataAccessor<EnemyEntityState>.CurrentState => CurrentEntityState;

        EnemyEntityState IStateDataAccessor<EnemyEntityState>.PreviousState => PreviousEntityState;

        void IStateDataMutator<EnemyEntityState>.ChangeState(EnemyEntityState newState)
        {
            PreviousEntityState = CurrentEntityState;
            CurrentEntityState = newState;
        }

        public void ChangeState(EnemyBehaviourStateType newState)
        {
            PreviousBehaviourState = CurrentBehaviourState;
            CurrentBehaviourState = newState;
        }

        public void SetTargetEntityId(NetworkEntityIdData targetEntityId)
        {
            NetworkEntityIdValidation.ValidateAssignedId(targetEntityId, nameof(targetEntityId));
            TargetEntityIdValue = targetEntityId.Value;
        }

        public void ClearTargetEntityId()
        {
            TargetEntityIdValue = NetworkEntityIdData.None.Value;
        }

        public void StartDash(
            Vector2 targetPosition,
            Vector2 direction,
            float durationSeconds,
            float cooldownSeconds)
        {
            if (direction.sqrMagnitude <= Mathf.Epsilon)
            {
                throw new ArgumentException("Dash direction must be non-zero.", nameof(direction));
            }

            if (durationSeconds <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            }

            if (cooldownSeconds < 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(cooldownSeconds));
            }

            DashStateValue = new EnemyDashStateModel
            {
                TargetPosition = targetPosition,
                Direction = direction.normalized,
                ActionTimer = TickTimer.CreateFromSeconds(Runner, durationSeconds),
                CooldownTimer = TickTimer.CreateFromSeconds(Runner, cooldownSeconds),
            };
        }

        public void StopDash()
        {
            EnemyDashStateModel state = DashStateValue;
            state.ActionTimer = TickTimer.None;
            DashStateValue = state;
        }

        public TickTimer ActionTimer => AttackStateValue.ActionTimer;

        public TickTimer CooldownTimer => AttackStateValue.CooldownTimer;

        public bool IsCooldownFinished =>
            !CooldownTimer.IsRunning || CooldownTimer.ExpiredOrNotRunning(Runner);

        public int ActionRemainingTicks => ActionTimer.TargetTick.HasValue
            ? Math.Max(0, ActionTimer.TargetTick.Value - Runner.Tick)
            : 0;

        public float TickDeltaSeconds => Runner.DeltaTime;

        public void BeginAttackTimeline(int totalTicks)
        {
            if (totalTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(totalTicks));
            }

            EnemyAttackStateModel state = AttackStateValue;
            state.ActionTimer = TickTimer.CreateFromTicks(Runner, totalTicks);
            AttackStateValue = state;
        }

        public void StartAttackCooldown(int ticks)
        {
            if (ticks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ticks));
            }

            EnemyAttackStateModel state = AttackStateValue;
            state.CooldownTimer = TickTimer.CreateFromTicks(Runner, ticks);
            AttackStateValue = state;
        }

        public void EndAttackTimeline()
        {
            EnemyAttackStateModel state = AttackStateValue;
            state.ActionTimer = TickTimer.None;
            AttackStateValue = state;
        }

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
    }
}
