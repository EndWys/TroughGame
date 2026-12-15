using System;
using System.Collections.Generic;
using Fusion;
using Zenject;

namespace ProjectCore.GameCore
{
    public abstract class BaseNetworkEntityBehaviourComponent : NetworkBehaviour, INetworkEntityComponent
    {
        private static readonly IReadOnlyList<INetworkEntityComponent> _emptyComponents =
            Array.Empty<INetworkEntityComponent>();

        private readonly NetworkEntityComponentLifecycleProcessor _lifecycle = new();

        [Inject]
        private void ConstructBaseNetworkEntityBehaviourComponent(
            INetworkBehaviourAccessor networkBehaviourAccessor)
        {
            ParentNetworkBehaviour = networkBehaviourAccessor.ParentNetworkBehaviour;
        }

        public NetworkBehaviour ParentNetworkBehaviour { get; private set; }

        public bool IsInitialized => _lifecycle.IsInitialized;

        public bool HasValidNetworkContext => _lifecycle.HasValidNetworkContext(ParentNetworkBehaviour);

        public bool HasSimulationAuthority =>
            HasValidNetworkContext
            && (ParentNetworkBehaviour.HasStateAuthority || ParentNetworkBehaviour.HasInputAuthority);

        public bool IsComponentAvailable =>
            IsInitialized && HasValidNetworkContext && isActiveAndEnabled;

        public virtual IReadOnlyList<INetworkEntityComponent> Components => _emptyComponents;

        public void Init()
        {
            _lifecycle.Initialize(OnInitialize, OnResetLocalRuntime);
        }

        public void NetworkTick()
        {
            if (IsComponentAvailable)
            {
                OnNetworkTick();
            }
        }

        public void ClientRender()
        {
            if (IsComponentAvailable)
            {
                OnClientRender();
            }
        }

        public void ResetLocalRuntime()
        {
            _lifecycle.Reset(OnResetLocalRuntime);
        }

        protected virtual void OnInitialize() { }

        protected virtual void OnNetworkTick() { }

        protected virtual void OnClientRender() { }

        protected virtual void OnResetLocalRuntime() { }
    }
}
