using System;

namespace SubGame.Core
{
    /// <summary>Fuel burn math shared by the submarine, the HUD's range estimate and the tests.</summary>
    public static class FuelModel
    {
        /// <summary>Liters per second for the given absolute throttle (0..1) and ballast pump use (0..1).</summary>
        public static float BurnRate(SubmarineStatsDefinition definition, in SubmarineStats stats, float throttle01, float ballast01)
        {
            if (definition == null) return 0f;
            float throttle = Clamp01(Math.Abs(throttle01));
            float ballast = Clamp01(Math.Abs(ballast01));
            float raw = definition.IdleBurnPerSecond
                        + definition.ThrustBurnPerSecond * throttle
                        + definition.BallastBurnPerSecond * ballast;
            return raw * (1f - Clamp01(stats.fuelEfficiency));
        }

        /// <summary>Returns the fuel left after burning for <paramref name="deltaTime"/> seconds (never below zero).</summary>
        public static float Consume(float fuel, float burnRate, float deltaTime)
        {
            return Math.Max(0f, fuel - burnRate * Math.Max(0f, deltaTime));
        }

        /// <summary>Seconds of running at <paramref name="burnRate"/> before the tank is empty.</summary>
        public static float Endurance(float fuel, float burnRate)
        {
            return burnRate <= 0f ? float.PositiveInfinity : fuel / burnRate;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    /// <summary>Collision damage model: harmless bumps under a safe speed, then superlinear growth.</summary>
    public static class HullDamageModel
    {
        public const float Exponent = 1.6f;
        public const float Scale = 6f;

        public static float ImpactDamage(float impactSpeed, float safeSpeed, float damageResistance, float difficultyMultiplier)
        {
            float excess = impactSpeed - safeSpeed;
            if (excess <= 0f) return 0f;
            float resist = damageResistance < 0f ? 0f : (damageResistance > 0.9f ? 0.9f : damageResistance);
            return (float)Math.Pow(excess, Exponent) * Scale * (1f - resist) * Math.Max(0f, difficultyMultiplier);
        }
    }
}
