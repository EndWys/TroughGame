using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using ProjectCore.Template;
using UnityEngine;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MatchFeature : BaseMonoBehaviourFeature
    {
        [SerializeField] private MatchComponent _matchComponent;

        protected override void InstallBindings()
        {
            if (_matchComponent == null)
            {
                throw new InvalidOperationException("Match component must be configured.");
            }

            BindFromInstance<IMatchController, MatchComponent>(_matchComponent);
            BindInterfacesAndSelfAsSingle<MatchCheatHandler>();
        }

        protected override UniTask InitializeAsync(CancellationToken cancellationToken)
        {
            MatchValidation.ValidateEnemySpawnConfig(_matchComponent.EnemySpawnConfig);
            Resolve<MatchCheatHandler>().Initialize();
            return UniTask.CompletedTask;
        }
    }
}
