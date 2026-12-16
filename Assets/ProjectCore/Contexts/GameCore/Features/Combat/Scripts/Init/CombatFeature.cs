using ProjectCore.Template;

namespace ProjectCore.GameCore
{
    public sealed class CombatFeature : BaseFeature
    {
        protected override void InstallBindings()
        {
            BindAsSingle<CombatHurtboxRegistry>();
            BindAsSingle<IDamageableEntityService, DamageableEntityService>();
            BindAsSingle<IDamageSourceEntityService, DamageSourceEntityService>();
        }
    }
}
