using Cysharp.Threading.Tasks;
using Fusion;
using Shared;

namespace ProjectCore.TechnicalPrototype
{
    public interface INetworkSessionService
    {
        bool IsLeaving { get; }

        UniTask<Result> LeaveAsync(FusionBootstrap bootstrap);
    }
}
