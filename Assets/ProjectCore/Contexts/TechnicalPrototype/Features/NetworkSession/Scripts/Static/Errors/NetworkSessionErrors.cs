using Shared;

namespace ProjectCore.TechnicalPrototype
{
    public static class NetworkSessionErrors
    {
        public static Error LeaveInProgress()
        {
            return new Error("NetworkSession.LeaveInProgress", "Network session leave is already in progress.");
        }

        public static Error NotConnected(string stage)
        {
            return new Error(
                "NetworkSession.NotConnected",
                $"Network session can be left only when all peers are connected; current stage: {stage}.");
        }

        public static Error SceneTransitionInProgress()
        {
            return new Error(
                "NetworkSession.SceneTransitionInProgress",
                "Network session cannot be left while a scene transition is in progress.");
        }
    }
}
