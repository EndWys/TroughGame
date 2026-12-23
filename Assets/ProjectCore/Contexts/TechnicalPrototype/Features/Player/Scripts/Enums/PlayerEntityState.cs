namespace ProjectCore.TechnicalPrototype
{
    public enum PlayerEntityState : byte
    {
        Idle = 0,
        Locomotion = 1,
        Dodge = 2,
        Attack = 3,
        Dead = 4,
        Hitstun = 5,
    }
}
