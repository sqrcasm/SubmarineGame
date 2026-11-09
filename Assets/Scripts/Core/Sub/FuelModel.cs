using System;

namespace SubGame.Core
{
    /// <summary>The Hull Patch Kit (CR-22): one kit is used by the crew when the hull falls below a threshold at sea.</summary>
    public static class PatchKit
    {
        public const string ItemId = "supply_patch_kit";
        public const float Threshold = 0.3f;   // of max hull
        public const float Amount = 0.25f;     // of max hull restored

        /// <summary>Uses a kit from the stores if the hull has fallen below the threshold; returns the new hull.</summary>
        public static float Apply(ExpeditionState state, float maxHull)
        {
            if (state == null || state.subHull >= maxHull * Threshold || !state.TryUseStore(ItemId)) return state != null ? state.subHull : 0f;
            state.subHull = UnityEngine.Mathf.Min(maxHull, state.subHull + maxHull * Amount);
            return state.subHull;
        }
    }

    /// <summary>Fuel burn math shared by the submarine, the HUD's range estimate and the tests.</summary>
    public static class FuelModel
    {
        /// <summary>At or below this the tank is dry: the engine is dead and the sub can't launch.</summary>
        public const float DryTank = 0.001f;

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
        /// <summary>
        /// Fuel for a round trip to a destination at cruise (75% throttle, light ballast work). Shared by the expedition
        /// board and the launch check at the helm.
        /// </summary>
        public static float RoundTrip(SubmarineStatsDefinition definition, in SubmarineStats stats, float distanceMeters)
        {
            if (definition == null || stats.maxSpeed <= 0f) return 0f;
            float cruise = stats.maxSpeed * 0.75f;
            float seconds = distanceMeters * 2f / System.Math.Max(0.5f, cruise);
            return BurnRate(definition, stats, 0.75f, 0.2f) * seconds;
        }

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
            float resist = damageResistance < 0f ? 0f : (damageResistance > SubmarineStats.MaxFraction ? SubmarineStats.MaxFraction : damageResistance);
            return (float)Math.Pow(excess, Exponent) * Scale * (1f - resist) * Math.Max(0f, difficultyMultiplier);
        }
    }
}
