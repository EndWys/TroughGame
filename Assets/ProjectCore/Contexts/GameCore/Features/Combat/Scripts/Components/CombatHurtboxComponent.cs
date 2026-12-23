using System;
using Fusion;
using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    public sealed class CombatHurtboxComponent : BaseNetworkEntityComponent, ICombatHurtbox
    {
        [SerializeField] private CombatShapeSettings _shape =
            new(CombatShapeType.Circle, new Vector2(0f, 0.2f), 0.25f, Vector2.zero, 0f);

        private CombatHealthComponent _health;
        private CombatHurtboxRegistry _registry;

        [Inject]
        private void Construct(CombatHealthComponent health, CombatHurtboxRegistry registry)
        {
            _health = health != null ? health : throw new ArgumentNullException(nameof(health));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        public NetworkId TargetId => ParentNetworkBehaviour.Object.Id;

        public CombatTeam Team => _health.Team;

        public bool IsAvailable => IsComponentAvailable && !_health.IsDead;

        // The offset is authored in world axes: the body does not rotate with facing.
        public CombatShapeData WorldShape => CombatGeometryUtility.CreateWorldShape(
            _shape, ParentNetworkBehaviour.transform.position, Vector2.right);

        public bool TryApplyDamage(byte amount)
        {
            return IsAvailable && _health.TryApplyDamage(amount);
        }

        public bool TryApplyDamage(byte amount, CombatHitImpactData impact)
        {
            return IsAvailable && _health.TryApplyDamage(amount, impact);
        }

        protected override void OnInitialize()
        {
            if (_health == null || _registry == null)
                throw new InvalidOperationException("Hurtbox requires health and registry dependencies.");

            CombatShapeValidation.ValidateSettings(_shape);
            _registry.Register(this);
        }

        protected override void OnResetLocalRuntime()
        {
            _registry?.Unregister(this);
        }
    }
}
