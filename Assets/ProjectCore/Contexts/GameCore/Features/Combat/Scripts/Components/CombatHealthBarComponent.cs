using System;
using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    /// <summary>
    /// Render-only health bar: shortens the fill to the current health share of this object in its render timeframe.
    /// Writes the fill only when the health changes; the first Render always applies. Nothing here is networked.
    /// </summary>
    public sealed class CombatHealthBarComponent : BaseNetworkEntityComponent
    {
        [SerializeField] private CombatHealthComponent _health;
        [SerializeField] private Transform _fill;

        private ICombatHealthAccessor _healthState;
        private Vector3 _fullScale;
        private Vector3 _fullPosition;
        // The lifecycle resets local runtime before the first initialization, so the full layout is
        // captured once from the authored prefab and restored only after it was captured.
        private bool _hasFullLayout;

        /// <summary>Health applied to the fill; -1 until the first Render.</summary>
        public int DisplayedHealth { get; private set; } = -1;

        public float DisplayedFraction { get; private set; } = 1f;

        [Inject]
        private void Construct(ICombatHealthAccessor healthState)
        {
            _healthState = healthState ?? throw new ArgumentNullException(nameof(healthState));
        }

        protected override void OnInitialize()
        {
            if (_healthState == null)
                throw new InvalidOperationException("Health bar requires an injected health state.");
            if (_health == null || _fill == null)
                throw new InvalidOperationException("Health bar requires health and fill references.");

            if (!_hasFullLayout)
            {
                _fullScale = _fill.localScale;
                _fullPosition = _fill.localPosition;
                _hasFullLayout = true;
            }

            DisplayedHealth = -1;
            DisplayedFraction = 1f;
        }

        protected override void OnClientRender()
        {
            int health = _healthState.Health;
            if (health == DisplayedHealth) return;

            DisplayedHealth = health;
            DisplayedFraction = CombatHealthBarUtility.Fraction(health, _health.MaxHealth);
            CombatHealthBarUtility.LayoutFill(DisplayedFraction, _fullScale, _fullPosition, out Vector3 scale, out Vector3 position);
            _fill.localScale = scale;
            _fill.localPosition = position;
        }

        protected override void OnResetLocalRuntime()
        {
            DisplayedHealth = -1;
            DisplayedFraction = 1f;
            if (_fill != null && _hasFullLayout)
            {
                _fill.localScale = _fullScale;
                _fill.localPosition = _fullPosition;
            }
        }
    }
}
