namespace ProjectCore.TechnicalPrototype
{
    public static class EnemyEntityStateUtility
    {
        /// <summary>True while the enemy executes an action (or is stunned/dead) and AI must not decide anything.</summary>
        public static bool IsActionInProgress(EnemyEntityState state)
        {
            return state == EnemyEntityState.Attack ||
                state == EnemyEntityState.Dash ||
                state == EnemyEntityState.Hitstun ||
                state == EnemyEntityState.Dead;
        }
    }
}
