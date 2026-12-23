namespace ProjectCore.TechnicalPrototype
{
    public static class MatchWindowUtility
    {
        /// <summary>
        /// Entering Defeated opens the window, entering Running or Waiting closes it,
        /// without a state change only the toggle acts.
        /// </summary>
        public static bool ResolveIsOpen(bool isOpen, bool togglePressed, MatchState previous, MatchState current)
        {
            if (previous != current)
            {
                return current == MatchState.Defeated;
            }

            return togglePressed ? !isOpen : isOpen;
        }
    }
}
