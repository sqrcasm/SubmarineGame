namespace SubGame
{
    /// <summary>
    /// Physics layer contract (names are written into TagManager by ProjectSetup). Layers 0-8 pre-date this branch.
    /// InteriorProxy/PlayerProxy only collide with each other: they are the static copy of a submarine interior that
    /// characters walk in while the real hull moves.
    /// </summary>
    public static class GameLayers
    {
        public const int Default = 0;
        public const int Water = 4;
        public const int Player = 6;
        public const int Submarine = 7;
        public const int Monster = 8;
        public const int InteriorProxy = 9;
        public const int PlayerProxy = 10;
        public const int Interactable = 11;
        public const int SubWalk = 12;

        public const int InteractMask = (1 << Default) | (1 << Interactable) | (1 << Submarine) | (1 << SubWalk);
        public const int ProxyInteractMask = (1 << InteriorProxy) | (1 << Interactable);
        public const int WorldStaticMask = (1 << Default);
    }
}
