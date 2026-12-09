using System;
using System.Collections.Generic;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>How a stone figure stands. A live one rises when it first moves and reaches out once it is close.</summary>
    public enum FigurePose : byte
    {
        Standing = 0,
        Kneeling = 1,
        Reaching = 2,
    }

    /// <summary>
    /// The Congregation's one rule (GameplayLoop §7, milestone 4): a live figure moves only while no lamp and no flare is
    /// on it. This is the rule's geometry and bookkeeping, shared by the server (which decides) and every peer (which
    /// draws a figure still while it sees a light on it). Line of sight is the caller's: it needs the physics scene.
    /// </summary>
    public static class CongregationRules
    {
        /// <summary>Whether a point lies in a lamp's cone: no further than <paramref name="range"/> from the lamp and within
        /// <paramref name="halfAngleDeg"/> of its axis.</summary>
        public static bool InCone(Vector3 origin, Vector3 axis, float range, float halfAngleDeg, Vector3 point)
        {
            Vector3 to = point - origin;
            float d2 = to.sqrMagnitude;
            if (d2 > range * range) return false;
            if (d2 < 1e-6f) return true;
            float axisLength = axis.magnitude;
            if (axisLength < 1e-6f) return false;
            float cos = Vector3.Dot(to, axis) / (Mathf.Sqrt(d2) * axisLength);
            return cos >= Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad);
        }

        /// <summary>Whether a point lies in a burning flare's light.</summary>
        public static bool InFlare(Vector3 flare, float radius, Vector3 point) => (point - flare).sqrMagnitude <= radius * radius;

        /// <summary>The live figures for a dive: <paramref name="count"/> distinct spots of <paramref name="spots"/>, each
        /// equally likely, in ascending order (a partial Fisher-Yates shuffle on the server's seeded random).</summary>
        public static void PickLive(int spots, int count, System.Random rng, List<int> into)
        {
            into.Clear();
            if (spots <= 0 || count <= 0 || rng == null) return;
            count = Math.Min(count, spots);
            Shuffle(spots, rng, into);
            into.RemoveRange(count, into.Count - count);
            into.Sort();
        }

        /// <summary>Every spot in a random order (the roll's order of preference, so a spot that can't go live is replaced by
        /// the next one).</summary>
        public static void Shuffle(int spots, System.Random rng, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < spots; i++) into.Add(i);
            if (rng == null) return;
            for (int i = 0; i < spots - 1; i++)
            {
                int j = rng.Next(i, spots);
                (into[i], into[j]) = (into[j], into[i]);
            }
        }

        /// <summary>The pose a figure shows: its own at rest; once it has moved, standing (a kneeler rises); within
        /// <paramref name="reachDistance"/> of the diver it is after, reaching. It changes only while nothing lights it.</summary>
        public static FigurePose PoseFor(FigurePose rest, bool hasMoved, float toQuarry, float reachDistance)
        {
            if (!hasMoved) return rest;
            return toQuarry <= reachDistance ? FigurePose.Reaching : FigurePose.Standing;
        }

        /// <summary>Points on a figure where light holds it: the hood, the chest, the knees (a kneeler's lower), and a
        /// reaching figure's hands, out in front of it (pass 1, R1-1: they are 0.65 to 0.87 m ahead of its axis, and a reacher
        /// half behind a jamb could move its lit hands).</summary>
        public static int SampleCount(FigurePose pose) => pose == FigurePose.Reaching ? 4 : 3;

        public static Vector3 SamplePoint(FigurePose pose, int index, Vector3 basePosition, Vector3 forward)
        {
            if (index == 3) return basePosition + Vector3.up * 1.22f + forward * 0.75f;
            return basePosition + Vector3.up * SampleHeight(pose, index);
        }

        /// <summary>The heights above a figure's base of its first three samples: the hood, the chest and the knees.</summary>
        public static float SampleHeight(FigurePose pose, int index)
        {
            bool kneeling = pose == FigurePose.Kneeling;
            switch (index)
            {
                case 0: return kneeling ? 1.0f : 1.6f;
                case 1: return kneeling ? 0.7f : 1.15f;
                default: return kneeling ? 0.3f : 0.5f;
            }
        }

        public const int Samples = 3;

        /// <summary>Whether a figure is close enough to take a diver: within <paramref name="reach"/> across the floor and
        /// <paramref name="rise"/> up or down (not through the crypt's ceiling).</summary>
        public static bool CanTake(Vector3 figure, Vector3 diver, float reach, float rise)
        {
            Vector3 d = diver - figure;
            if (Mathf.Abs(d.y) > rise) return false;
            d.y = 0f;
            return d.sqrMagnitude <= reach * reach;
        }

        /// <summary>
        /// When the figures wake, in minutes of time on site (pass 1, P1-1). Until the Stir exists (milestone 5), the time on
        /// site alone stands in for it: GameplayLoop §6.2 raises the Stir by <paramref name="perMinute"/> × the map's threat ×
        /// the difficulty's aggression a minute, and ruin monsters start moving at Uneasy (<paramref name="uneasy"/>). The
        /// chapel (threat 2) on Diver: 25 / (2 × 2 × 1) = 6.25 minutes.
        /// </summary>
        public static float WakeMinutes(float uneasy, float perMinute, int threat, float aggression)
        {
            float rate = perMinute * Math.Max(1, threat) * Math.Max(0.05f, aggression);
            return rate > 0f ? uneasy / rate : float.PositiveInfinity;
        }
    }

    /// <summary>
    /// A magnesium flare (GameplayLoop §9: it holds the Congregation and marks rooms and routes) and the pouch each diver
    /// carries them in. The pouch fills from the boat's stores whenever the diver is dry in good air (aboard, or in the
    /// station), as the bail-out bottle recharges.
    /// </summary>
    public static class FlareModel
    {
        public const string ItemId = "supply_flares";

        /// <summary>How brightly a flare burns at <paramref name="age"/> seconds: up to full in a quarter of a second, steady
        /// for its life, failing over its last five seconds, then out.</summary>
        public static float Brightness(float age, float burnSeconds)
        {
            if (age < 0f || age >= burnSeconds) return 0f;
            float rise = Mathf.Clamp01(age / 0.25f);
            float fade = Mathf.Clamp01((burnSeconds - age) / 5f);
            return rise * Mathf.Sqrt(fade);
        }

        /// <summary>Holding: whenever it gives any light (pass 1, R1-4: it used to stop a second early, still 45 % bright, and a
        /// figure moved in a flare that was visibly burning).</summary>
        public static bool Holds(float age, float burnSeconds) => Brightness(age, burnSeconds) > 0.02f;

        /// <summary>Tops a pouch up to <paramref name="capacity"/> from the stores. Returns the pouch's new count.</summary>
        public static int TopUp(ExpeditionState state, int pouch, int capacity)
        {
            if (state == null) return pouch;
            while (pouch < capacity && state.TryUseStore(ItemId)) pouch++;
            return pouch;
        }
    }
}
