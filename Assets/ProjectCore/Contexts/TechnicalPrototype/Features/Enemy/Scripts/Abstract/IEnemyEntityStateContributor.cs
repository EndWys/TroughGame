using System.Collections.Generic;
using ProjectCore.GameCore;
using Shared;

namespace ProjectCore.TechnicalPrototype
{
    public interface IEnemyEntityStateContributor : IEnemyAbility
    {
        void AddEntityStates(
            IDictionary<EnemyEntityState, BaseEntityState<EnemyEntityState, EnemyEntityPayload>>
                entityStates);

        void AddTransitionProcessors(
            EnemyEntityState sourceEntityState,
            IList<IStateProcessor<EnemyEntityState, EnemyEntityPayload>> processors);
    }
}
