using System;
using System.Collections.Generic;
using Fusion;
using Zenject;

namespace ProjectCore.GameCore
{
    public sealed class CombatHitProbeComponent : BaseNetworkEntityComponent
    {
        private const int InitialTargetCapacity = 16;

        private readonly List<ICombatHurtbox> _candidates = new(InitialTargetCapacity);
        private readonly List<NetworkId> _hitTargets = new(InitialTargetCapacity);
        private ICombatActiveAttackAccessor _attack;
        private ICombatActionAccessor _action;
        private CombatHealthComponent _health;
        private ICombatHitReaction _hitReaction;
        private CombatHurtboxRegistry _registry;
        private uint _ledgerExecutionId;

        [Inject]
        private void Construct(
            ICombatActiveAttackAccessor attack,
            ICombatActionAccessor action,
            CombatHealthComponent health,
            ICombatHitReaction hitReaction,
            CombatHurtboxRegistry registry)
        {
            _hitReaction = hitReaction ?? throw new ArgumentNullException(nameof(hitReaction));
            _attack = attack ?? throw new ArgumentNullException(nameof(attack));
            _action = action ?? throw new ArgumentNullException(nameof(action));
            _health = health != null ? health : throw new ArgumentNullException(nameof(health));
            _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        }

        /// <summary>Number of targets damaged by the latest execution (Host only).</summary>
        public int HitCount => _hitTargets.Count;

        /// <summary>Hitbox of the latest Active tick (Host only, for debug drawing).</summary>
        public bool HasHitbox { get; private set; }

        public CombatShapeData LastHitbox { get; private set; }

        protected override void OnInitialize()
        {
            if (_attack == null || _action == null || _health == null || _hitReaction == null || _registry == null)
                throw new InvalidOperationException("Hit probe requires attack, action, health and registry dependencies.");
        }

        protected override void OnNetworkTick()
        {
            NetworkBehaviour parent = ParentNetworkBehaviour;
            // The ledger is plain Host state: only the State Authority uses it and it never resimulates.
            if (!parent.Runner.IsServer || !parent.HasStateAuthority || !parent.Runner.IsForward) return;
            if (_health.IsDead || !_attack.TryGetActiveAttack(out CombatActionProfileConfig profile))
            {
                HasHitbox = false;
                return;
            }

            CombatActionStateModel action = _action.CombatAction;
            if (action.ExecutionId != _ledgerExecutionId)
            {
                _hitTargets.Clear();
                _ledgerExecutionId = action.ExecutionId;
            }

            CombatShapeData shape = CombatGeometryUtility.CreateWorldShape(
                profile.Hitbox, parent.transform.position, action.Direction);
            LastHitbox = shape;
            HasHitbox = true;
            _registry.FillOverlapping(_health.Team, shape, _candidates);

            byte damage = (byte)profile.Damage;
            CombatHitImpactData impact = CombatHitReactionValidation.CompileImpact(profile, parent.Runner.DeltaTime);
            bool confirmed = false;
            for (int i = 0; i < _candidates.Count; i++)
            {
                ICombatHurtbox target = _candidates[i];
                if (!_hitTargets.Contains(target.TargetId) && target.TryApplyDamage(damage, impact))
                {
                    _hitTargets.Add(target.TargetId);
                    confirmed = true;
                }
            }

            // One hitstop event per attacker tick, however many targets accepted the damage.
            if (confirmed) _hitReaction.RegisterConfirmedHit(impact);
        }

        protected override void OnResetLocalRuntime()
        {
            _candidates.Clear();
            _hitTargets.Clear();
            _ledgerExecutionId = 0;
            HasHitbox = false;
        }
    }
}
