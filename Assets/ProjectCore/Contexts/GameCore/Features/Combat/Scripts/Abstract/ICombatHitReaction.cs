namespace ProjectCore.GameCore
{
    public interface ICombatHitReaction
    {
        /// <summary>Reaction to damage that does not come from an attack: the hitstun of this entity, no hitstop.</summary>
        CombatHitImpactData DefaultImpact { get; }

        /// <summary>Target role, Host only: Host-accepted damage was applied to this entity.</summary>
        void RegisterReceivedHit(CombatHitImpactData impact, bool isLethal);

        /// <summary>Attacker role, Host only: at least one of this entity's hits was accepted this tick.</summary>
        void RegisterConfirmedHit(CombatHitImpactData impact);
    }
}
