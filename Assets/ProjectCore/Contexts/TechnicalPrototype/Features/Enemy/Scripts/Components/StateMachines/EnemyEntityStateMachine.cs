using System;
using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    [UnityEngine.Scripting.APIUpdating.MovedFrom(
        true,
        sourceNamespace: "ProjectCore.TechnicalPrototype",
        sourceAssembly: "ProjectCore.Runtime",
        sourceClassName: "EnemyMovementStateMachine")]
    public sealed class EnemyEntityStateMachine : BaseEntityStateMachine<
        EnemyEntityState,
        BaseEntityState<EnemyEntityState, EnemyEntityPayload>,
        EnemyEntityPayload>,
        ICombatActiveAttackAccessor,
        ICombatActionTimelineAccessor
    {
        [SerializeField] private EnemyIdleState _idleState;
        [SerializeField] private EnemyLocomotionState _locomotionState;
        [SerializeField] private EnemyInputSourceComponent _inputSource;

        [SerializeField] private EnemyDeadState _deadState;
        [SerializeField] private EnemyHitstunState _hitstunState;

        private IEnemyAbilityCollection _abilityCollection;
        private IStateDataMutator<EnemyEntityState> _stateData;
        private ICombatHealthAccessor _health;
        private ICombatHitReactionAccessor _hitReaction;

        [Inject]
        private void Construct(
            IEnemyAbilityCollection abilityCollection,
            IStateDataMutator<EnemyEntityState> stateData,
            ICombatHealthAccessor health,
            ICombatHitReactionAccessor hitReaction)
        {
            _hitReaction = hitReaction ?? throw new ArgumentNullException(nameof(hitReaction));
            _stateData = stateData ?? throw new ArgumentNullException(nameof(stateData));
            _health = health ?? throw new ArgumentNullException(nameof(health));
            _abilityCollection = abilityCollection ??
                throw new ArgumentNullException(nameof(abilityCollection));
        }

        public ActionPhase CurrentActionPhase =>
            TryGetActionState(out IEnemyActionPhaseAccessor action) ? action.Phase : ActionPhase.None;

        public bool TryGetActiveAttack(out CombatActionProfileConfig profile)
        {
            if (TryGetActionState(out IEnemyActionPhaseAccessor action) && action.Phase == ActionPhase.Active)
            {
                profile = action.ActionProfile;
                return true;
            }

            profile = null;
            return false;
        }

        public bool TryGetRunningTimeline(out ActionTimingData timing, out int endTick)
        {
            if (_stateData.CurrentState is EnemyEntityState.Attack or EnemyEntityState.Dash &&
                TryGetActionState(out IEnemyActionPhaseAccessor action) &&
                action is ICombatActionTimelineAccessor timeline)
            {
                return timeline.TryGetRunningTimeline(out timing, out endTick);
            }

            timing = default;
            endTick = 0;
            return false;
        }

        protected override EnemyEntityState InitialState => EnemyEntityState.Idle;

        public override Dictionary<
            EnemyEntityState,
            BaseEntityState<EnemyEntityState, EnemyEntityPayload>>
            CreateStatesDictionary()
        {
            var entityStates = new Dictionary<
                EnemyEntityState,
                BaseEntityState<EnemyEntityState, EnemyEntityPayload>>
            {
                { EnemyEntityState.Idle, _idleState },
                { EnemyEntityState.Locomotion, _locomotionState },
                { EnemyEntityState.Dead, _deadState },
                { EnemyEntityState.Hitstun, _hitstunState },
            };

            foreach (IEnemyEntityStateContributor ability in
                     _abilityCollection.GetAbilities<IEnemyEntityStateContributor>())
            {
                ability.AddEntityStates(entityStates);
            }

            return entityStates;
        }

        protected override void BeforeStateUpdate(EnemyEntityPayload payload)
        {
            if (_health.IsDead && _stateData.CurrentState != EnemyEntityState.Dead)
            {
                ChangeState(EnemyEntityState.Dead);
            }
            else if (_hitReaction.IsHitstunActive &&
                _stateData.CurrentState != EnemyEntityState.Hitstun &&
                _stateData.CurrentState != EnemyEntityState.Dead)
            {
                ChangeState(EnemyEntityState.Hitstun);
            }
        }

        private bool TryGetActionState(out IEnemyActionPhaseAccessor action)
        {
            if (States != null &&
                States.TryGetValue(_stateData.CurrentState, out BaseEntityState<EnemyEntityState, EnemyEntityPayload> state) &&
                state is IEnemyActionPhaseAccessor accessor)
            {
                action = accessor;
                return true;
            }

            action = null;
            return false;
        }

        protected override bool TryGetPayload(out EnemyEntityPayload payload)
        {
            EnemyInputFrameData input = default;

            if (_inputSource != null)
            {
                _inputSource.TryGetInput(out input);
            }

            payload = new EnemyEntityPayload(
                direction: input.Direction,
                isDashRequested: input.IsDashRequested,
                dashTargetPosition: input.DashTargetPosition,
                isAttackRequested: input.IsAttackRequested);
            return true;
        }
    }
}
