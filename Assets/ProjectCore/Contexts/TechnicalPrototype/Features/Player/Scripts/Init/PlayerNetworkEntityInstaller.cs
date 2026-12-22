using ProjectCore.GameCore;
using ProjectCore.Template;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerNetworkEntityInstaller :
        BaseNetworkEntityInstaller<PlayerNetworkEntityComponent>
    {
        [SerializeField] private PlayerMediatorComponent _playerMediatorComponent;
        [SerializeField] private PlayerInputSourceComponent _inputSource;
        [SerializeField] private TransformMovementBodyComponent _movementBody;
        [SerializeField] private CombatHealthComponent _combatHealth;
        [SerializeField] private CombatHitReactionComponent _combatHitReaction;
        [SerializeField] private PlayerEntityStateMachine _entityStateMachine;

        protected override void BindAdditionalComponents()
        {
            Container.BindInterfacesAndSelfTo<ClassFactory>().AsSingle();

            BindComponentFromInstance(_combatHealth);
            Container.Bind<ICombatHitReaction>()
                .FromInstance(_combatHitReaction)
                .AsSingle();
            Container.Bind<ICombatActiveAttackAccessor>()
                .FromInstance(_entityStateMachine)
                .AsSingle();
            Container.Bind<ICombatActionTimelineAccessor>()
                .FromInstance(_entityStateMachine)
                .AsSingle();

            Container.BindInterfacesAndSelfTo<TransformMovementBodyComponent>()
                .FromInstance(_movementBody)
                .AsSingle();

            Container.Bind<IPlayerInputAccessor>()
                .FromInstance(_inputSource)
                .AsSingle();

            Container.BindInterfacesAndSelfTo<PlayerMediatorComponent>()
                .FromInstance(_playerMediatorComponent)
                .AsCached();

            Container.BindInterfacesAndSelfTo<InputBufferController>()
                .AsSingle();
        }
    }
}
