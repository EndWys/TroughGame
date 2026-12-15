using Shared;

namespace ProjectCore.GameCore
{
    public interface INetworkEntityComponent : IComposite<INetworkEntityComponent>
    {
        bool IsInitialized { get; }

        bool IsComponentAvailable { get; }

        void Init();

        void NetworkTick();

        void ClientRender();

        void ResetLocalRuntime();
    }
}
