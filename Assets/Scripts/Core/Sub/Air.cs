using System;

namespace SubGame.Core
{
    /// <summary>Where a diver's air comes from right now (milestone 3, D-125). The server classes every diver each tick.</summary>
    public enum BreathSource : byte
    {
        /// <summary>The station's air: in the station or its pool, or anywhere while the boat is in the cradle.</summary>
        Station,
        /// <summary>Aboard and dry with the boat away: the boat's air, which her own draw on the banks covers.</summary>
        Cabin,
        /// <summary>In the water with the boat away (open water, or the flooded airlock): the banks, through the helmet.</summary>
        Water,
    }

    /// <summary>How a diver is breathing (milestone 3, D-124).</summary>
    public enum BreathMode : byte
    {
        /// <summary>Good air: the station's, the boat's, or the banks through the helmet.</summary>
        Free,
        /// <summary>In the water with the banks empty: the bail-out bottle.</summary>
        Bottle,
        /// <summary>Aboard with the banks empty: the cabin is going stale (a headache, then harm).</summary>
        Stale,
        /// <summary>In the water with the banks and the bottle empty.</summary>
        Drowning,
    }

    /// <summary>What the bank's level just crossed (the recall horn).</summary>
    public enum AirAlarm : byte
    {
        None,
        /// <summary>The reserve line: the recall horn.</summary>
        Reserve,
        /// <summary>Empty: the helmets go quiet and the cabin starts to go stale.</summary>
        Empty,
    }

    /// <summary>
    /// The air banks (GameplayLoop §6.1, milestone 3, D-123). One bank, in cubic metres of free air, feeds two things:
    /// the boat's own air, a steady draw whenever she is away from the cradle whoever is aboard (the cabin's renewal,
    /// "the crew's breathing"), and each diver in the water, whose draw grows with depth as real divers' does: with the
    /// absolute pressure, 1 + depth / 10 m. Not a draw per person aboard: a solo diver would then have the bank to
    /// themselves and get twice the intended crew's time on site (§2.1 of the milestone log). The gauge reads it as
    /// pressure, 200 bar full; the recall horn sounds at the reserve line. Pure, so the server, the dash, the checklist,
    /// the tests and the balance simulation all use the same arithmetic.
    /// </summary>
    public static class AirModel
    {
        /// <summary>At or below this the banks are empty.</summary>
        public const float Empty = 0.001f;
        /// <summary>The gauge's full scale: the banks charged.</summary>
        public const float FullBar = 200f;
        /// <summary>The planned transit: FuelModel's cruise, three quarters of the top speed.</summary>
        public const float CruiseThrottle = 0.75f;

        /// <summary>A diver's draw at a depth, against the surface: 1 + depth / the config's depth scale.</summary>
        public static float DepthFactor(GameConfig config, float depth) =>
            1f + Math.Max(0f, depth) / Math.Max(1f, config != null ? config.AirDepthScale : 10f);

        /// <summary>Cubic metres a minute a diver in the water draws at this depth.</summary>
        public static float DiverDraw(GameConfig config, float depth) => config == null ? 0f : config.AirDiverDraw * DepthFactor(config, depth);

        /// <summary>Cubic metres a minute the boat draws for her own air: only while she is away from the cradle.</summary>
        public static float BoatDraw(GameConfig config, bool away) => config == null || !away ? 0f : config.AirBoatDraw;

        /// <summary>
        /// Where a diver breathes (D-125), from what the server sees itself (milestone 3 follow-up, R1-5: it was the owner's
        /// lead-boots flag). With the boat in the cradle everyone is on the station's air. Aboard, the boat's own air, unless
        /// the flooded airlock covers the chest. Anywhere else, the sea where the chest is under water outside the station's
        /// swim column, and the station's air where it isn't.
        /// </summary>
        public static BreathSource Source(bool boatAway, bool aboard, bool chestInAirlockWater, bool chestInOpenWater)
        {
            if (!boatAway) return BreathSource.Station;
            if (aboard) return chestInAirlockWater ? BreathSource.Water : BreathSource.Cabin;
            return chestInOpenWater ? BreathSource.Water : BreathSource.Station;
        }

        /// <summary>The air left after drawing <paramref name="perMinute"/> for <paramref name="seconds"/> (never below zero).</summary>
        public static float Draw(float air, float perMinute, float seconds) => Math.Max(0f, air - Math.Max(0f, perMinute) * Math.Max(0f, seconds) / 60f);

        /// <summary>The reserve line in cubic metres.</summary>
        public static float Reserve(GameConfig config, float capacity) => capacity * (config != null ? config.AirReserveFraction : 0.25f);

        /// <summary>The bank's pressure on the gauge, 0..200 bar.</summary>
        public static float Bar(float air, float capacity) => capacity <= 0f ? 0f : Clamp01(air / capacity) * FullBar;

        /// <summary>What a fall from <paramref name="before"/> to <paramref name="after"/> crossed: empty first, then the
        /// reserve line. A rise (a charge at the pump) crosses nothing.</summary>
        public static AirAlarm Crossed(float before, float after, float reserve)
        {
            if (after >= before) return AirAlarm.None;
            if (before > Empty && after <= Empty) return AirAlarm.Empty;
            if (before > reserve && after <= reserve) return AirAlarm.Reserve;
            return AirAlarm.None;
        }

        /// <summary>The divers a crew of this size sends out (GameplayLoop §5: solo dives alone, a pair keeps a tender,
        /// three send two, four send three).</summary>
        public static int DiversFor(int crew) => Math.Max(1, crew - 1);

        /// <summary>Seconds to cover a distance at the planned cruise (FuelModel.RoundTrip's assumption).</summary>
        public static float CruiseSeconds(in SubmarineStats stats, float distanceMeters) =>
            stats.maxSpeed <= 0f ? 0f : Math.Max(0f, distanceMeters) / Math.Max(0.5f, stats.maxSpeed * CruiseThrottle);

        /// <summary>Cubic metres a minute on site: the boat, and <paramref name="divers"/> in the water at the ruin's depth.</summary>
        public static float SiteDraw(GameConfig config, int divers, float depth) => BoatDraw(config, true) + Math.Max(0, divers) * DiverDraw(config, depth);

        /// <summary>Minutes on site from <paramref name="air"/>, until the reserve line, having sailed out at cruise.</summary>
        public static float MinutesOnSite(GameConfig config, in SubmarineStats stats, float air, float capacity, float distanceMeters, float depth, int divers)
        {
            float transit = CruiseSeconds(stats, distanceMeters) / 60f;
            float left = air - Reserve(config, capacity) - BoatDraw(config, true) * transit;
            float draw = SiteDraw(config, divers, depth);
            return draw <= 0f ? float.PositiveInfinity : Math.Max(0f, left / draw);
        }

        /// <summary>What a planned dive needs in the banks at the launch: the boat's draw on the way out, <paramref name="minutes"/>
        /// on site for the divers, and the reserve, which is the way home.</summary>
        public static float DiveNeed(GameConfig config, in SubmarineStats stats, float capacity, float distanceMeters, float depth, int divers, float minutes)
        {
            float transit = CruiseSeconds(stats, distanceMeters) / 60f;
            return Reserve(config, capacity) + BoatDraw(config, true) * transit + Math.Max(0f, minutes) * SiteDraw(config, divers, depth);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>
    /// One diver's breathing (milestone 3, D-124): the bail-out bottle, the stale cabin's headache, and the distress that
    /// ends in a blackout (D-127). Plain state, stepped by the server every tick from where the diver is and whether the
    /// banks hold air, and replicated to the diver's peers packed in 32 bits.
    /// </summary>
    [Serializable]
    public struct DiverBreath
    {
        /// <summary>Seconds of breathing left in the bail-out bottle.</summary>
        public float bottle;
        /// <summary>Seconds spent in a stale cabin (the headache, then harm).</summary>
        public float stale;
        /// <summary>0..1; full is a blackout.</summary>
        public float distress;
        public BreathMode mode;

        public static DiverBreath Fresh(GameConfig config) => new DiverBreath { bottle = config != null ? config.BottleSeconds : 60f };

        public bool BlackedOut => distress >= 1f;

        /// <summary>
        /// Seconds this diver could still breathe with the banks empty (pass 2, R2-4: a resume at sea needs it, and the
        /// breath itself isn't saved). In the water, the bottle first; then the stale cabin's grace left and its harm left,
        /// assuming a diver on the bottle gets back aboard. Drowning, what the meter has left of its 15 s.
        /// </summary>
        public float SecondsLeft(GameConfig config, bool inWater)
        {
            if (config == null) return 0f;
            if (BlackedOut) return 0f;
            if (mode == BreathMode.Drowning || (inWater && bottle <= 0f)) return (1f - distress) * config.DrownSeconds;
            float cabin = Math.Max(0f, config.StaleGraceSeconds - stale) + (1f - distress) * config.StaleHarmSeconds;
            return (inWater ? Math.Max(0f, bottle) : 0f) + cabin;
        }

        /// <summary>One tick. <paramref name="banksHaveAir"/> is whether the boat's banks hold any air.</summary>
        public void Step(GameConfig config, BreathSource source, bool banksHaveAir, float dt)
        {
            if (config == null || dt <= 0f || BlackedOut) return;
            float full = config.BottleSeconds;
            switch (source)
            {
                case BreathSource.Station:
                    Breathe(config, dt);
                    Refill(full, config.BottleRefillSeconds, dt);
                    break;
                case BreathSource.Cabin when banksHaveAir:
                    Breathe(config, dt);
                    Refill(full, config.BottleRefillSeconds, dt);
                    break;
                case BreathSource.Cabin:
                    // The banks are empty: the cabin goes stale. A headache first, then harm.
                    mode = BreathMode.Stale;
                    stale += dt;
                    float harm = stale - config.StaleGraceSeconds;
                    if (harm > 0f) distress = Math.Min(1f, distress + Math.Min(harm, dt) / config.StaleHarmSeconds);
                    break;
                case BreathSource.Water when banksHaveAir:
                    Breathe(config, dt);
                    break;
                default:
                    // In the water with the banks empty: the bail-out bottle, then nothing. The stale cabin's clock and its harm
                    // wait for the diver to come back aboard: only fresh air clears them (pass 1, R1-2: a dip into the flooded
                    // airlock was a fresh 90 s of grace; pass 2, R2-2: the bottle then drained the harm six times faster than
                    // the cabin filled it, so a dip still bought minutes).
                    if (bottle > 0f)
                    {
                        mode = BreathMode.Bottle;
                        float used = Math.Min(bottle, dt);
                        bottle -= used;
                        float rest = dt - used;
                        if (rest > 0f) Drown(config, rest);
                    }
                    else
                    {
                        Drown(config, dt);
                    }

                    break;
            }
        }

        private void Breathe(GameConfig config, float dt)
        {
            mode = BreathMode.Free;
            stale = 0f;
            Recover(config, dt);
        }

        private void Recover(GameConfig config, float dt) => distress = Math.Max(0f, distress - dt / config.DistressRecoverSeconds);

        private void Drown(GameConfig config, float dt)
        {
            mode = BreathMode.Drowning;
            distress = Math.Min(1f, distress + dt / config.DrownSeconds);
        }

        private void Refill(float full, float refillSeconds, float dt) => bottle = Math.Min(full, bottle + dt * full / Math.Max(0.1f, refillSeconds));

        /// <summary>How far the vision has closed, 0..1 (1 is black): the stale cabin's headache narrows it a little over
        /// its grace, harm and drowning close it, and a blackout is black.</summary>
        public float Narrowing(GameConfig config)
        {
            if (BlackedOut) return 1f;
            float grace = config != null ? Math.Max(1f, config.StaleGraceSeconds) : 90f;
            switch (mode)
            {
                case BreathMode.Stale: return Math.Min(1f, 0.3f * Math.Min(1f, stale / grace) + 0.7f * distress);
                case BreathMode.Drowning: return Math.Min(1f, 0.3f + 0.7f * distress);
                default: return 0.8f * distress;
            }
        }

        /// <summary>How hard the diver is labouring for breath, 0..1: the stale cabin from its first second, the bottle's last
        /// quarter, drowning, and whatever distress is left.</summary>
        public float Labour(GameConfig config)
        {
            float grace = config != null ? Math.Max(1f, config.StaleGraceSeconds) : 90f;
            float full = config != null ? Math.Max(1f, config.BottleSeconds) : 60f;
            switch (mode)
            {
                case BreathMode.Stale: return Math.Min(1f, 0.45f + 0.35f * Math.Min(1f, stale / grace) + 0.2f * distress);
                case BreathMode.Drowning: return 1f;
                case BreathMode.Bottle: return Math.Max(distress, Math.Max(0f, 1f - bottle / (full * 0.25f)) * 0.6f);
                default: return distress;
            }
        }

        // ---- replication: mode (8 bits) | bottle (8, in 255ths of a full bottle) | stale (8, whole seconds, capped) | distress (8)

        public uint Pack(GameConfig config)
        {
            float full = config != null ? Math.Max(1f, config.BottleSeconds) : 60f;
            uint b = (uint)Math.Round(Math.Min(1f, Math.Max(0f, bottle / full)) * 255f);
            uint s = (uint)Math.Min(255.0, Math.Floor(Math.Max(0f, stale)));
            uint d = (uint)Math.Round(Math.Min(1f, Math.Max(0f, distress)) * 255f);
            return (uint)mode | (b << 8) | (s << 16) | (d << 24);
        }

        public static DiverBreath Unpack(GameConfig config, uint packed)
        {
            float full = config != null ? Math.Max(1f, config.BottleSeconds) : 60f;
            return new DiverBreath
            {
                mode = (BreathMode)(packed & 0xFF),
                bottle = ((packed >> 8) & 0xFF) / 255f * full,
                stale = (packed >> 16) & 0xFF,
                distress = ((packed >> 24) & 0xFF) / 255f,
            };
        }
    }
}
