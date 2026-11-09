using System;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// Where a boat must lie for a ruin's mooring collar to take it (the cradle's capture window, milestone 2), measured in
    /// the collar's frame from the moored pose: x away from the quay (to the moored boat's starboard), y up, z along the
    /// moored heading.
    /// </summary>
    [Serializable]
    public struct MooringWindow
    {
        [Tooltip("How far off the quay the boat may lie, metres (min, max) from its moored line.")]
        public Vector2 lateral;
        [Tooltip("How far fore or aft of its moored spot, metres.")]
        public float along;
        [Tooltip("How far above or below its moored height, metres.")]
        public float height;
        [Tooltip("The fastest the boat may be moving, m/s.")]
        public float speed;
        [Tooltip("How far the heading may be off the moored heading, degrees.")]
        public float angle;

        public static MooringWindow Default => new MooringWindow { lateral = new Vector2(-0.5f, 9f), along = 8f, height = 4f, speed = 1.2f, angle = 30f };
    }

    /// <summary>What keeps a boat out of a collar's window, the first thing to fix.</summary>
    public enum MooringFault : byte
    {
        None,
        Position,
        TooHigh,
        TooLow,
        Heading,
        Speed,
    }

    /// <summary>
    /// The anchor's rules (GameplayLoop §4 "Moor", milestone 2). The pilot brings the boat alongside a ruin's quay, inside
    /// the collar's window, and holds the release control: the anchor drops and the collar's winch draws the boat onto the
    /// quay, where it holds still. Holding it again lifts the anchor. Pure C#: the server runs it (SubmarineVessel) and the
    /// tests run it alone. The window check makes no garbage (the dash lamps and the collar's lamp ask every frame); the
    /// words come from <see cref="Describe"/> only when someone reads them.
    /// </summary>
    public static class MooringRules
    {
        /// <summary>What keeps a boat at <paramref name="offset"/> from the moored pose (collar frame), heading
        /// <paramref name="headingError"/> degrees off it and moving at <paramref name="speed"/>, out of the window:
        /// position first, then depth, then heading, then speed. <paramref name="amount"/> is the metres to dive or rise.</summary>
        public static MooringFault Check(in MooringWindow w, Vector3 offset, float headingError, float speed, out float amount)
        {
            amount = 0f;
            if (Mathf.Abs(offset.z) > w.along || offset.x > w.lateral.y || offset.x < w.lateral.x) return MooringFault.Position;
            float excess = HeightExcess(w, offset);
            if (excess > 0f)
            {
                amount = excess;
                return MooringFault.TooHigh;
            }

            if (excess < 0f)
            {
                amount = -excess;
                return MooringFault.TooLow;
            }

            if (Mathf.Abs(headingError) > w.angle) return MooringFault.Heading;
            return speed > w.speed ? MooringFault.Speed : MooringFault.None;
        }

        /// <summary>Metres above (+) or below (-) the window's height band; 0 inside it.</summary>
        public static float HeightExcess(in MooringWindow w, Vector3 offset) =>
            offset.y > w.height ? offset.y - w.height : offset.y < -w.height ? offset.y + w.height : 0f;

        public static string Describe(MooringFault fault, float amount)
        {
            switch (fault)
            {
                case MooringFault.Position: return "Come alongside the quay.";
                case MooringFault.TooHigh: return "Dive " + Mathf.CeilToInt(amount) + " M.";
                case MooringFault.TooLow: return "Rise " + Mathf.CeilToInt(amount) + " M.";
                case MooringFault.Heading: return "Line up with the quay.";
                case MooringFault.Speed: return "Too fast. Hold still.";
                default: return null;
            }
        }

        public static bool InWindow(in MooringWindow w, Vector3 offset, float headingError, float speed, out string reason)
        {
            MooringFault fault = Check(w, offset, headingError, speed, out float amount);
            reason = Describe(fault, amount);
            return fault == MooringFault.None;
        }

        /// <summary>Dropping the anchor: at sea, not already moored or busy (launching, docking, winching), and in a collar's
        /// window.</summary>
        public static bool CanDropAnchor(bool docked, bool busy, bool moored, bool nearCollar, bool inWindow, string windowReason, out string reason) =>
            CanDropAnchor(docked, false, busy, moored, nearCollar, inWindow, windowReason, out reason);

        /// <summary>As above, and not in the breach alarm: the station's tow is coming and would cut the anchor (pass 2, R2-3).</summary>
        public static bool CanDropAnchor(bool docked, bool breached, bool busy, bool moored, bool nearCollar, bool inWindow, string windowReason, out string reason)
        {
            reason = docked ? "Docked."
                : moored ? "Already moored."
                : breached ? "Hull breached. The tow is coming."
                : busy ? "Hold on: the boat is being moved."
                : !nearCollar ? "No mooring collar here."
                : !inWindow ? windowReason ?? "Come alongside the quay."
                : null;
            return reason == null;
        }

        /// <summary>Lifting the anchor: moored and not still being winched in. (The outer hatch is shut first, and leaving
        /// a diver outside takes a second hold: SubmarineVessel and PilotSeat.)</summary>
        public static bool CanLiftAnchor(bool moored, bool busy, out string reason)
        {
            reason = !moored ? "Not moored." : busy ? "Hold on: the anchor is still running." : null;
            return reason == null;
        }
    }
}
