using UnityEngine;

namespace SubGame.Core
{
    public enum AirlockPhase : byte
    {
        Dry,
        Flooding,
        Flooded,
        Draining,
    }

    /// <summary>What the airlock's rules need to know about the boat and its two doors. A door is shut when it is closed
    /// all the way and nobody has asked it open.</summary>
    public readonly struct AirlockContext
    {
        public readonly bool Docked;
        public readonly bool Moored;
        public readonly bool InnerShut;
        public readonly bool OuterShut;
        /// <summary>Held by a ruin's collar but not moored: the anchor going down, or the hatch sealing before it comes up.</summary>
        public readonly bool AtCollar;

        public AirlockContext(bool docked, bool moored, bool innerShut, bool outerShut, bool atCollar = false)
        {
            Docked = docked;
            Moored = moored;
            InnerShut = innerShut;
            OuterShut = outerShut;
            AtCollar = atCollar;
        }
    }

    /// <summary>
    /// The lockout (GameplayLoop §4, milestone 2): the boat's airlock floods and drains, and its two doors open only when
    /// it is safe. Away from the station the outer hatch opens only with the boat moored and the airlock flooded, the inner
    /// door only with it drained, and never both at once. In the station's air (docked) the lock stands open both ways, as
    /// it always has, and a flooded airlock drains on the station's pumps. Pure C#: the server runs it (SubAirlock) and the
    /// tests run it alone.
    /// </summary>
    public sealed class AirlockModel
    {
        public float FloodSeconds = 12f;
        public float DrainSeconds = 10f;

        /// <summary>0 dry, 1 flooded to the ceiling.</summary>
        public float Level { get; private set; }
        public AirlockPhase Phase { get; private set; }
        public bool IsDry => Phase == AirlockPhase.Dry;
        public bool IsFlooded => Phase == AirlockPhase.Flooded;
        public bool Cycling => Phase == AirlockPhase.Flooding || Phase == AirlockPhase.Draining;

        /// <summary>Puts the model in a state (a client mirroring the server, a test).</summary>
        public void Set(AirlockPhase phase, float level)
        {
            Phase = phase;
            Level = Mathf.Clamp01(level);
        }

        public bool CanFlood(in AirlockContext c, out string reason)
        {
            reason = c.Docked ? "Docked: the airlock is open to the station."
                : Phase == AirlockPhase.Flooded ? "The airlock is flooded."
                : Phase == AirlockPhase.Flooding ? "Flooding."
                : !c.InnerShut ? "Shut the inner door first."
                : null;
            return reason == null;
        }

        public bool CanDrain(in AirlockContext c, out string reason)
        {
            reason = Phase == AirlockPhase.Dry ? "The airlock is dry."
                : Phase == AirlockPhase.Draining ? "Draining."
                : !c.OuterShut ? "Shut the outer hatch first."
                : null;
            return reason == null;
        }

        /// <summary>The inner door, between the airlock and the boat: only with the airlock dry and, at sea, the outer
        /// hatch shut.</summary>
        public bool CanOpenInner(in AirlockContext c, out string reason)
        {
            reason = Phase == AirlockPhase.Draining ? "Draining. The inner door stays locked."
                : Phase == AirlockPhase.Flooding ? "Flooding. The inner door stays locked."
                : Phase != AirlockPhase.Dry ? "The airlock is flooded. Drain it first."
                : !c.Docked && !c.OuterShut ? "Shut the outer hatch first."
                : null;
            return reason == null;
        }

        /// <summary>The outer hatch, to the sea: docked, once the airlock is dry; at sea, only moored, with the inner door
        /// shut and the airlock flooded.</summary>
        public bool CanOpenOuter(in AirlockContext c, out string reason)
        {
            if (c.Docked)
            {
                reason = Phase == AirlockPhase.Dry ? null : "Draining on the station's pumps.";
                return reason == null;
            }

            reason = !c.Moored ? (c.AtCollar ? "The anchor is running. The hatch stays sealed." : "The outer hatch stays sealed while under way.")
                : !c.InnerShut ? "Shut the inner door first."
                : Phase == AirlockPhase.Flooding ? "Flooding. Wait for the lamp."
                : Phase != AirlockPhase.Flooded ? "Flood the airlock first."
                : null;
            return reason == null;
        }

        /// <summary>Starts flooding (or turns a drain round). False when the rules refuse.</summary>
        public bool Flood(in AirlockContext c)
        {
            if (!CanFlood(c, out _)) return false;
            Phase = AirlockPhase.Flooding;
            return true;
        }

        /// <summary>Starts draining (or turns a flood round). False when the rules refuse.</summary>
        public bool Drain(in AirlockContext c)
        {
            if (!CanDrain(c, out _)) return false;
            Phase = AirlockPhase.Draining;
            return true;
        }

        /// <summary>Advances a cycle. True when the phase changed (the water reached the top or the floor, or the station's
        /// pumps took over).</summary>
        public bool Tick(float dt, in AirlockContext c)
        {
            AirlockPhase before = Phase;
            if (c.Docked && c.OuterShut && (Phase == AirlockPhase.Flooded || Phase == AirlockPhase.Flooding)) Phase = AirlockPhase.Draining;
            if (Phase == AirlockPhase.Flooding)
            {
                Level = Mathf.Min(1f, Level + dt / Mathf.Max(0.1f, FloodSeconds));
                if (Level >= 1f) Phase = AirlockPhase.Flooded;
            }
            else if (Phase == AirlockPhase.Draining)
            {
                Level = Mathf.Max(0f, Level - dt / Mathf.Max(0.1f, DrainSeconds));
                if (Level <= 0f) Phase = AirlockPhase.Dry;
            }

            return Phase != before;
        }
    }
}
