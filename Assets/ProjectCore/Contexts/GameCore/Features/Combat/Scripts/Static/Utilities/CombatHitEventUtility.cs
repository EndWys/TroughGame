namespace ProjectCore.GameCore
{
    public static class CombatHitEventUtility
    {
        /// <summary>
        /// Detects a change of an event counter on this peer. The first call only records the baseline
        /// (a late joiner does not replay old events); later calls return true once per observed change.
        /// </summary>
        public static bool Consume(uint current, ref bool hasBaseline, ref uint lastSeen)
        {
            if (!hasBaseline)
            {
                hasBaseline = true;
                lastSeen = current;
                return false;
            }

            if (current == lastSeen) return false;

            lastSeen = current;
            return true;
        }
    }
}
