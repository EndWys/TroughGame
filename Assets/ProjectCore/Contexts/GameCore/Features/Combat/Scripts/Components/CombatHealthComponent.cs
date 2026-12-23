using System;
using Fusion;
using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    public sealed class CombatHealthComponent : BaseDamageableComponent
    {
        [SerializeField] private CombatHealthConfig _config;

        private ICombatHealthMutator _health;
        private ICombatInvulnerabilityAccessor _invulnerability;
        private ICombatHitReaction _hitReaction;

        [Inject]
        private void Construct(
            ICombatHealthMutator health,
            ICombatHitReaction hitReaction,
            [InjectOptional] ICombatInvulnerabilityAccessor invulnerability)
        {
            _hitReaction = hitReaction ?? throw new ArgumentNullException(nameof(hitReaction));
            _health = health ?? throw new ArgumentNullException(nameof(health));
            _invulnerability = invulnerability;
        }

        /// <summary>Death duration in simulation ticks, compiled on every peer; the despawn timer and the death clip use it.</summary>
        public int DeathTicks { get; private set; }

        public CombatTeam Team => _config.Team;

        public int MaxHealth => _config.MaxHealth;

        public bool IsDead => _health.IsDead;

        public override int Durability => _health.Health;

        public override bool IsDestroyed => _health.IsDead;

        public override void ApplyDamage(byte amount)
        {
            TryApplyDamage(amount);
        }

        /// <summary>Host only. Damage that does not come from an attack. Returns false when the damage was rejected.</summary>
        public bool TryApplyDamage(byte amount)
        {
            return TryApplyDamage(amount, _hitReaction.DefaultImpact);
        }

        /// <summary>Host only. Returns false when the damage was rejected.</summary>
        public bool TryApplyDamage(byte amount, CombatHitImpactData impact)
        {
            if (amount == 0 || !IsComponentAvailable || !HasHostAuthority) return false;
            if (_health.IsDead || _invulnerability?.IsInvulnerable == true) return false;

            int health = Math.Max(0, _health.Health - amount);
            _health.SetCombatHealth(new CombatHealthStateModel
            {
                Health = health,
                DeathTimer = health == 0
                    ? TickTimer.CreateFromTicks(ParentNetworkBehaviour.Runner, DeathTicks)
                    : TickTimer.None,
            });
            _hitReaction.RegisterReceivedHit(impact, health == 0);
            return true;
        }

        protected override void OnInitialize()
        {
            if (_health == null)
                throw new InvalidOperationException("Combat health requires an injected health state.");

            CombatHealthValidation.Validate(_config);
            DeathTicks = CombatHealthValidation.CompileDeathTicks(_config, ParentNetworkBehaviour.Runner.DeltaTime);

            if (HasHostAuthority)
                _health.SetCombatHealth(new CombatHealthStateModel { Health = _config.MaxHealth });
        }

        private bool HasHostAuthority =>
            ParentNetworkBehaviour.Runner.IsServer && ParentNetworkBehaviour.HasStateAuthority;
    }
}
