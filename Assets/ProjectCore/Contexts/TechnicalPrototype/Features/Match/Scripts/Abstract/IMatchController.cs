namespace ProjectCore.TechnicalPrototype
{
    public interface IMatchController
    {
        MatchState State { get; }

        /// <summary>True only on the Host of a running session.</summary>
        bool CanControl { get; }

        /// <summary>Queues a start for the next tick; false when not Host or not allowed in this state.</summary>
        bool RequestStart();

        /// <summary>Queues a restart for the next tick; false when not Host or not allowed in this state.</summary>
        bool RequestRestart();
    }
}
