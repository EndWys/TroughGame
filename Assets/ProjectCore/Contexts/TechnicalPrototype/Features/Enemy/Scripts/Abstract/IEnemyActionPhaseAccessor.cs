using ProjectCore.GameCore;

namespace ProjectCore.TechnicalPrototype
{
    /// <summary>Implemented by enemy states that run a phased combat action.</summary>
    public interface IEnemyActionPhaseAccessor
    {
        ActionPhase Phase { get; }
        CombatActionProfileConfig ActionProfile { get; }
    }
}
