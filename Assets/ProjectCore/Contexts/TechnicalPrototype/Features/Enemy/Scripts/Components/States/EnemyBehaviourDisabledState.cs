using System;
using Zenject;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class EnemyBehaviourDisabledState : BaseEnemyBehaviourState
    {
        private EnemyInputSourceComponent _inputSource;

        private IEnemyTargetMutator _target;

        [Inject]
        private void Construct(EnemyInputSourceComponent inputSource, IEnemyTargetMutator target)
        {
            _target = target ?? throw new ArgumentNullException(nameof(target));
            _inputSource = inputSource ?? throw new ArgumentNullException(nameof(inputSource));
        }

        public override void Enter()
        {
            _inputSource.SetInput(default);
            _target.ClearTargetEntityId();
        }

        public override EnemyBehaviourStateType Tick(EnemyBehaviourPayload payload)
        {
            return EnemyBehaviourStateType.Disabled;
        }
    }
}
