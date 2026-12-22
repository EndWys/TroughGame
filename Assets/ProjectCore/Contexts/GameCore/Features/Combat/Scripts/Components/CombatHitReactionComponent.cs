using System;
using Fusion;
using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    /// <summary>Host decision for hitstun, its protection interval and the hit event counters.</summary>
    public sealed class CombatHitReactionComponent : BaseNetworkEntityComponent, ICombatHitReaction
    {
        [SerializeField] private CombatHitReactionConfig _config;

        private ICombatHitReactionMutator _state;
        private CombatHitReactionTimingData _timing;

        [Inject]
        private void Construct(ICombatHitReactionMutator state)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public int HitstunTicks => _timing.HitstunTicks;

        public void RegisterReceivedHit(bool isLethal)
        {
            if (!IsComponentAvailable || !HasHostAuthority) return;

            NetworkRunner runner = ParentNetworkBehaviour.Runner;
            CombatHitReactionStateModel state = _state.CombatHitReaction;

            state.ReceivedHitId++;
            bool protectionOver = !state.ProtectionTimer.IsRunning || state.ProtectionTimer.Expired(runner);
            if (!isLethal && protectionOver)
            {
                // Both timers start on the same tick: the protection interval counts from the hitstun start.
                state.HitstunTimer = TickTimer.CreateFromTicks(runner, _timing.HitstunTicks);
                state.ProtectionTimer = _timing.ProtectionTicks > 0
                    ? TickTimer.CreateFromTicks(runner, _timing.ProtectionTicks)
                    : TickTimer.None;
            }

            _state.SetCombatHitReaction(state);
        }

        public void RegisterConfirmedHit()
        {
            if (!IsComponentAvailable || !HasHostAuthority) return;

            CombatHitReactionStateModel state = _state.CombatHitReaction;
            state.ConfirmedHitId++;
            _state.SetCombatHitReaction(state);
        }

        protected override void OnInitialize()
        {
            if (_state == null)
                throw new InvalidOperationException("Combat hit reaction requires an injected state.");

            _timing = CombatHitReactionValidation.CompileTiming(_config, ParentNetworkBehaviour.Runner.DeltaTime);
        }

        private bool HasHostAuthority =>
            ParentNetworkBehaviour.Runner.IsServer && ParentNetworkBehaviour.HasStateAuthority;
    }
}
