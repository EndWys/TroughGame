using System;
using ProjectCore.Template;

namespace ProjectCore.GameCore
{
    public abstract class BaseEntityStateMachine<TStateType, TState, TPayload> :
        BaseNetworkEntityStateMachine<TStateType, TState, TPayload>
        where TStateType : struct, Enum
        where TState : BaseProcessorsBasedMonoBehaviourState<TStateType, TPayload>
        where TPayload : struct
    {
        protected abstract TStateType InitialState { get; }

        protected override void OnInitialize()
        {
            InitializeStateMachine();

            foreach (TState state in States.Values)
            {
                state.Init();
            }

            if (ShouldSimulate())
            {
                ChangeState(InitialState);
            }
        }

        protected override void OnNetworkTick()
        {
            if (!ShouldSimulate() || !TryGetPayload(out TPayload payload))
            {
                return;
            }

            BeforeStateUpdate(payload);
            UpdateStates(payload);
        }

        protected abstract bool TryGetPayload(out TPayload payload);

        protected virtual void BeforeStateUpdate(TPayload payload) { }

        protected virtual bool ShouldSimulate()
        {
            return HasSimulationAuthority;
        }
    }
}
