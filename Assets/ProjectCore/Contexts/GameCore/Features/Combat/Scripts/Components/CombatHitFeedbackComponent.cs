using System;
using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    /// <summary>Render-only hit feedback: target flash and shake, hitstop flags of both roles (clips are held by the animation clock). Nothing here is networked.</summary>
    public sealed class CombatHitFeedbackComponent : BaseNetworkEntityComponent
    {
        private static readonly int FlashAmountProperty = Shader.PropertyToID("_FlashAmount");

        [SerializeField] private SpriteRenderer _flashRenderer;
        [SerializeField] private Transform _shakeTarget;
        [SerializeField] private CombatHitFeedbackConfig _config;

        private ICombatHitReactionAccessor _reaction;
        private MaterialPropertyBlock _block;
        private Vector3 _baseLocalPosition;
        private float _appliedFlashAmount = float.NaN;
        private bool _positionDisplaced;
        private bool _receivedBaseline;
        private bool _confirmedBaseline;
        private uint _lastReceivedId;
        private uint _lastConfirmedId;
        private float _flashElapsed;
        private float _shakeElapsed;
        private float _hitstopElapsed;
        private float _hitstopSeconds;
        private float _receivedHitstopElapsed;
        private float _receivedHitstopSeconds;

        [Inject]
        private void Construct(ICombatHitReactionAccessor reaction)
        {
            _reaction = reaction ?? throw new ArgumentNullException(nameof(reaction));
        }

        public float FlashAmount { get; private set; }

        public Vector2 ShakeOffset { get; private set; }

        /// <summary>Attacker role: a hit of this entity was confirmed.</summary>
        public bool IsHitstopActive { get; private set; }

        /// <summary>Target role: this entity was hit.</summary>
        public bool IsReceivedHitstopActive { get; private set; }

        public int ReceivedFeedbackCount { get; private set; }

        public int HitstopFeedbackCount { get; private set; }

        protected override void OnInitialize()
        {
            if (_reaction == null)
                throw new InvalidOperationException("Hit feedback requires an injected hit reaction state.");
            if (_flashRenderer == null || _shakeTarget == null)
                throw new InvalidOperationException("Hit feedback requires a flash renderer and a shake target.");

            CombatHitReactionValidation.Validate(_config);
            _baseLocalPosition = _shakeTarget.localPosition;
            ResetPresentation();
        }

        protected override void OnClientRender()
        {
            CombatHitReactionStateModel state = _reaction.CombatHitReaction;
            if (CombatHitEventUtility.Consume(state.ReceivedHitId, ref _receivedBaseline, ref _lastReceivedId))
            {
                _flashElapsed = 0f;
                _shakeElapsed = 0f;
                // A weaker hit during a freeze never shortens it.
                float remaining = Mathf.Max(0f, _receivedHitstopSeconds - _receivedHitstopElapsed);
                _receivedHitstopSeconds = Mathf.Max(remaining, ToSeconds(state.ReceivedHitstopTicks));
                _receivedHitstopElapsed = 0f;
                ReceivedFeedbackCount++;
            }

            if (CombatHitEventUtility.Consume(state.ConfirmedHitId, ref _confirmedBaseline, ref _lastConfirmedId))
            {
                _hitstopElapsed = 0f;
                _hitstopSeconds = ToSeconds(state.ConfirmedHitstopTicks);
                HitstopFeedbackCount++;
            }

            Advance(Time.deltaTime);
        }

        protected override void OnResetLocalRuntime()
        {
            _receivedBaseline = false;
            _confirmedBaseline = false;
            ResetPresentation();
        }

        private float ToSeconds(int ticks) => ticks > 0 ? ticks * ParentNetworkBehaviour.Runner.DeltaTime : 0f;

        private void Advance(float deltaTime)
        {
            _flashElapsed += deltaTime;
            _shakeElapsed += deltaTime;
            _hitstopElapsed += deltaTime;
            _receivedHitstopElapsed += deltaTime;

            FlashAmount = CombatHitFeedbackUtility.FlashAmount(_flashElapsed, _config.FlashSeconds);
            ShakeOffset = CombatHitFeedbackUtility.ShakeOffset(
                _shakeElapsed, _config.ShakeSeconds, _config.ShakeAmplitude, _config.ShakeFrequencyHz);
            IsHitstopActive = _hitstopElapsed < _hitstopSeconds;
            IsReceivedHitstopActive = _receivedHitstopElapsed < _receivedHitstopSeconds;
            Apply();
        }

        private void ResetPresentation()
        {
            _flashElapsed = float.MaxValue;
            _shakeElapsed = float.MaxValue;
            _hitstopElapsed = float.MaxValue;
            _receivedHitstopElapsed = float.MaxValue;
            FlashAmount = 0f;
            ShakeOffset = Vector2.zero;
            IsHitstopActive = false;
            IsReceivedHitstopActive = false;
            Apply();
        }

        private void Apply()
        {
            if (_flashRenderer == null || _shakeTarget == null) return;

            if (!Mathf.Approximately(_appliedFlashAmount, FlashAmount) || float.IsNaN(_appliedFlashAmount))
            {
                _block ??= new MaterialPropertyBlock();
                _flashRenderer.GetPropertyBlock(_block);
                _block.SetFloat(FlashAmountProperty, FlashAmount);
                _flashRenderer.SetPropertyBlock(_block);
                _appliedFlashAmount = FlashAmount;
            }

            // The target position is owned by others (clips, spawn); it is written only while shaking
            // and once more when the shake ends to restore the base.
            bool shaking = ShakeOffset.sqrMagnitude > 0f;
            if (shaking || _positionDisplaced)
            {
                _shakeTarget.localPosition = _baseLocalPosition + (Vector3)ShakeOffset;
                _positionDisplaced = shaking;
            }
        }
    }
}
