using ProjectCore.Template;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class NetworkSessionFeature : BaseFeature
    {
        protected override void InstallBindings()
        {
            BindInterfacesAsSingle<NetworkSessionService>();
        }
    }
}
