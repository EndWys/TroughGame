using UnityEngine;
using Zenject;

namespace ProjectCore.GameCore
{
    public sealed class TargetableNetworkEntityComponent :
        BaseNetworkEntityComponent,
        ITargetableNetworkEntity
    {
        private ICombatHealthAccessor _health;

        [Inject]
        private void Construct([InjectOptional] ICombatHealthAccessor health)
        {
            _health = health;
        }

        public Vector2 TargetPosition => transform.position;

        public bool IsTargetable => _health == null || !_health.IsDead;
    }
}
