using System;
using System.Collections.Generic;
using ProjectCore.GameCore;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class PlayerRosterService : IPlayerRosterProbe
    {
        private readonly NetworkEntityRegistry _networkEntityRegistry;

        public PlayerRosterService(NetworkEntityRegistry networkEntityRegistry)
        {
            _networkEntityRegistry = networkEntityRegistry ??
                throw new ArgumentNullException(nameof(networkEntityRegistry));
        }

        public int PlayerCount => Players.Count;

        public int AlivePlayerCount
        {
            get
            {
                IReadOnlyList<BaseNetworkEntityRoot> players = Players;
                int aliveCount = 0;

                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i].TryGetRootContract(out ICombatHealthAccessor health) && !health.IsDead)
                    {
                        aliveCount++;
                    }
                }

                return aliveCount;
            }
        }

        private IReadOnlyList<BaseNetworkEntityRoot> Players =>
            _networkEntityRegistry.GetByType(PlayerNetworkEntityConstants.Player);
    }
}
