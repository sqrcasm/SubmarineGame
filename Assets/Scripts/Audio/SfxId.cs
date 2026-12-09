namespace SubGame
{
    /// <summary>Every one-shot sound in the game. Values are stable (they index the SfxLibrary table); append only.</summary>
    public enum SfxId
    {
        None = 0,

        // diver
        FootstepMetal = 1,
        FootstepGrate = 2,
        LandHeavy = 3,
        Jump = 4,
        Splash = 5,
        SwimStroke = 6,
        SeatCreak = 7,
        PickUp = 8,
        Drop = 9,

        // UI
        UiHover = 20,
        UiClick = 21,
        UiBack = 22,
        UiBuy = 23,
        UiSell = 24,
        UiDeny = 25,
        UiOpen = 26,
        UiClose = 27,

        // the diver's manual (D-157): a leaf turning, the boards opening and closing
        PageTurn = 28,
        BookOpen = 29,
        BookClose = 30,

        // station
        FuelPump = 40,
        Register = 41,
        Repair = 42,
        UpgradeInstall = 43,

        // submarine
        LeverClunk = 60,
        SwitchClick = 61,
        DoorSlideOpen = 62,
        DoorSlideClose = 63,
        HatchOpen = 64,
        HatchClose = 65,
        ClampsRelease = 66,
        ClampsEngage = 67,
        HullImpactLight = 68,
        HullImpactHeavy = 69,
        MetalCreak = 70,
        MetalGroan = 71,
        SonarPing = 72,
        Bubbles = 73,
        Alarm = 74,
        Drip = 75,
        EngineStart = 76,
        EngineStop = 77,
        Spark = 78,

        // navigation (the hydrophone and the proximity sounder)
        TransponderPing = 79,
        HomingBell = 80,
        EchoTick = 81,

        // ambience
        DistantMoan = 90,
        DistantKnock = 91,
        WhaleCall = 92,

        // the dive (milestone 2): the anchor, the airlock, the bottom
        AnchorChain = 100,
        CollarLatch = 101,
        ValveTurn = 102,
        AirlockEqualize = 103,
        FootstepSilt = 104,
        FootstepStone = 105,

        // the air banks (milestone 3): the recall horn, the helmets' air cut off at empty, the bail-out bottle's valve
        RecallHorn = 106,
        AirCutOff = 107,
        BottleValve = 108,

        // the Congregation (milestone 4): stone taking a diver, a flare struck under water
        StoneTake = 109,
        FlareStrike = 110,
        BellToll = 111,
    }
}
