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

        protected override void BindAdditionalComponents()
        {
            Container.BindInterfacesAndSelfTo<ClassFactory>().AsSingle();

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
