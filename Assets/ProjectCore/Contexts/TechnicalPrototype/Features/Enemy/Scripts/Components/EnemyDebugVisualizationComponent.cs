using System;
using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyDebugVisualizationComponent : BaseDebugInspectableComponent, IDebugDrawable
    {
        private const string BehaviourChannel = "Enemy/Behaviour";
        private const string TargetChannel = "Enemy/Target";
        private const string SteeringChannel = "Enemy/Steering";
        private const string AttackChannel = "Enemy/Attack";

        [SerializeField] private EnemyNetworkEntityComponent _enemyNetworkEntity;

        private CombatHurtboxComponent _hurtbox;
        private CombatHitProbeComponent _hitProbe;
        private EnemyEntityStateMachine _entityStateMachine;
        private CombatHitFlashDebugData _hitFlash;
        private NetworkEntityRegistry _networkEntityRegistry;
        private IEnemySteeringService _enemySteeringService;

        [Inject]
        private void Construct(
            NetworkEntityRegistry networkEntityRegistry,
            IEnemySteeringService enemySteeringService)
        {
            _networkEntityRegistry = networkEntityRegistry ??
                throw new ArgumentNullException(nameof(networkEntityRegistry));
            _enemySteeringService = enemySteeringService ??
                throw new ArgumentNullException(nameof(enemySteeringService));
        }

        public void DrawDebug(DebugVisualizationContextAdapter context)
        {
            if (_enemyNetworkEntity == null)
            {
                return;
            }

            context.Value(BehaviourChannel, "Current", _enemyNetworkEntity.CurrentBehaviourState);
            context.Value(BehaviourChannel, "Health", _enemyNetworkEntity.Health);
            context.Value(BehaviourChannel, "Previous", _enemyNetworkEntity.PreviousBehaviourState);
            context.Value(TargetChannel, "Entity", _enemyNetworkEntity.TargetEntityId);
            if (_hurtbox == null) _hurtbox = _enemyNetworkEntity.GetComponentInChildren<CombatHurtboxComponent>(true);
            if (_hurtbox != null && _hurtbox.IsComponentAvailable)
            {
                _hitFlash.Update(_enemyNetworkEntity.Health);
                CombatShapeDebugUtility.Draw(
                    context,
                    _hurtbox.WorldShape,
                    transform.position.z,
                    _hitFlash.IsActive ? CombatShapeDebugUtility.HurtboxHitChannel : CombatShapeDebugUtility.HurtboxChannel);
            }

            DrawAttack(context);

            EnemySteeringData steering = _enemySteeringService.LastCalculation;
            context.Value(SteeringChannel, "Approach position", steering.ApproachPosition);
            context.Line(transform.position, steering.ApproachPosition, SteeringChannel);

            if (_networkEntityRegistry == null ||
                !_networkEntityRegistry.TryGet(_enemyNetworkEntity.TargetEntityId, out BaseNetworkEntityRoot target))
            {
                return;
            }

            context.Line(transform.position, target.transform.position, TargetChannel);
        }

        private void DrawAttack(DebugVisualizationContextAdapter context)
        {
            if (_entityStateMachine == null)
                _entityStateMachine = _enemyNetworkEntity.GetComponentInChildren<EnemyEntityStateMachine>(true);
            if (_hitProbe == null) _hitProbe = _enemyNetworkEntity.GetComponentInChildren<CombatHitProbeComponent>(true);

            CombatActionStateModel action = _enemyNetworkEntity.CombatAction;
            context.Value(AttackChannel, "State", _enemyNetworkEntity.CurrentEntityState);
            context.Value(AttackChannel, "Phase",
                _entityStateMachine != null && _entityStateMachine.IsComponentAvailable
                    ? _entityStateMachine.CurrentActionPhase
                    : ActionPhase.None);
            context.Value(AttackChannel, "Action Id", action.ActionId);
            context.Value(AttackChannel, "Execution Id", action.ExecutionId);

            if (_enemyNetworkEntity.Runner != null)
            {
                context.Value(AttackChannel, "Action Ticks Left", _enemyNetworkEntity.ActionRemainingTicks);
                context.Value(AttackChannel, "Cooldown Finished", _enemyNetworkEntity.IsCooldownFinished);
            }

            if (_hitProbe == null)
            {
                return;
            }

            context.Value(CombatShapeDebugUtility.HitboxChannel, "Hit Count", _hitProbe.HitCount);
            if (_hitProbe.HasHitbox)
            {
                CombatShapeDebugUtility.Draw(
                    context, _hitProbe.LastHitbox, transform.position.z, CombatShapeDebugUtility.HitboxChannel);
            }
        }
    }
}
