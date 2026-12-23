namespace ProjectCore.TechnicalPrototype
{
    public interface IPlayerSpawner
    {
        /// <summary>Host only: re-creates every player at its start point and returns their number.</summary>
        int RespawnPlayers();
    }
}
