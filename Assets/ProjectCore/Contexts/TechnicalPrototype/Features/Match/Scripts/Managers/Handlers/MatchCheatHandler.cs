using System;
using ProjectCore.GameCore;
using ProjectCore.Template;

namespace ProjectCore.TechnicalPrototype
{
    public sealed class MatchCheatHandler : BaseCheatHandler
    {
        private readonly IMatchController _matchController;

        private readonly NetworkEntityRegistry _networkEntityRegistry;

        public MatchCheatHandler(IMatchController matchController, NetworkEntityRegistry networkEntityRegistry)
        {
            _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
            _networkEntityRegistry = networkEntityRegistry ??
                throw new ArgumentNullException(nameof(networkEntityRegistry));
        }

        [CheatCommand("match_start", "Match")]
        private string StartMatch()
        {
            if (!_matchController.RequestStart())
            {
                throw new InvalidOperationException(
                    "Match start is only available to a Solo or Host session in the Waiting state.");
            }

            return "Match start requested.";
        }

        [CheatCommand("match_restart", "Match")]
        private string RestartMatch()
        {
            if (!_matchController.RequestRestart())
            {
                throw new InvalidOperationException(
                    "Match restart is only available to a Solo or Host session in the Running or Defeated state.");
            }

            return "Match restart requested.";
        }

        [CheatCommand("match_state", "Match")]
        private string ShowState()
        {
            if (!_matchController.CanControl)
            {
                throw new InvalidOperationException(
                    "Match commands are only available in a running Solo or Host session.");
            }

            return $"Match state: {_matchController.State}.";
        }

        // Read-only on every peer, clients included: the lines are compared between peers.
        [CheatCommand("match_digest", "Match")]
        private string ShowDigest()
        {
            string digest = CombatDigestUtility.Format(CombatDigestUtility.Capture(_networkEntityRegistry));
            return $"Match {_matchController.State} | {digest}";
        }
    }
}
