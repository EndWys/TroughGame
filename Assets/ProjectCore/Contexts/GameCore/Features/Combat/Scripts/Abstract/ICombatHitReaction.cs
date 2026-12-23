namespace ProjectCore.GameCore
{
    public interface ICombatHitReaction
    {
        /// <summary>Target role, Host only: Host-accepted damage was applied to this entity.</summary>
        void RegisterReceivedHit(bool isLethal);

        /// <summary>Attacker role, Host only: at least one of this entity's hits was accepted this tick.</summary>
        void RegisterConfirmedHit();
    }
}
