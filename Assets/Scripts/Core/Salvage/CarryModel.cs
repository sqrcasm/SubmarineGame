using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// Carrying (GameplayLoop §6.5): four slots, a heavy piece takes both hands and every slot, and the weight carried
    /// slows the diver, on land and on the seabed alike. Pure functions of <see cref="GameConfig"/>.
    /// </summary>
    public static class CarryModel
    {
        /// <summary>Slots a piece takes: all of them for a two-handed piece, else one.</summary>
        public static int SlotsFor(GameConfig config, ItemDefinition item) => item != null && item.TwoHanded ? Mathf.Max(1, config.CarrySlots) : 1;

        /// <summary>True when a diver using <paramref name="usedSlots"/> can take the piece.</summary>
        public static bool CanAdd(GameConfig config, int usedSlots, ItemDefinition item) => usedSlots + SlotsFor(config, item) <= config.CarrySlots;

        /// <summary>The share of the diver's speed left carrying <paramref name="kilograms"/>: linear in the weight, never
        /// below the floor (1 empty-handed).</summary>
        public static float SpeedFactor(GameConfig config, float kilograms)
        {
            if (config == null) return 1f;
            return Mathf.Clamp(1f - Mathf.Max(0f, kilograms) * config.CarrySlowPerKg, config.CarryMinSpeed, 1f);
        }
    }
}
