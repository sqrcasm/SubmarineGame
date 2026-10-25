using System;
using System.Collections.Generic;
using UnityEngine;

namespace SubGame.Core
{
    /// <summary>A place in a ruin where a piece of salvage can lie: how deep in it is (0 the entrance .. 3 the deepest room)
    /// and whether a heavy, two-handed piece fits there.</summary>
    public readonly struct LootPoint
    {
        public readonly int Tier;
        public readonly bool Heavy;

        public LootPoint(int tier, bool heavy)
        {
            Tier = tier;
            Heavy = heavy;
        }
    }

    /// <summary>One piece the ruin holds this dive: the point it lies at, the item, and its rolled base value.</summary>
    public readonly struct LootDrop
    {
        public readonly int Point;
        public readonly ItemDefinition Item;
        public readonly int Value;

        public LootDrop(int point, ItemDefinition item, int value)
        {
            Point = point;
            Item = item;
            Value = value;
        }
    }

    /// <summary>
    /// What a ruin holds at the start of a dive (milestone 2, GameplayLoop §8). The server rolls it when the boat launches
    /// and clears it when the boat docks, so unlike the station's one-off stash it is new every dive. The count comes from
    /// the map's range; the guaranteed pieces (the heavy ones) go first, at heavy points, deepest first; every other point
    /// picked takes an item from the weighted table among those allowed that deep, and each value is the item's roll times
    /// a draw from the map's value band. Pure C#, seeded by the caller, so the tests and the balance simulation roll the
    /// same ruin the server does.
    /// </summary>
    public static class RuinLoot
    {
        public static void Roll(MapDefinition map, IReadOnlyList<LootPoint> points, System.Random rng, List<LootDrop> into)
        {
            into.Clear();
            if (map == null || points == null || points.Count == 0 || rng == null) return;
            Vector2Int range = map.LootCount;
            int lo = Math.Max(0, Math.Min(range.x, range.y)), hi = Math.Max(range.x, range.y);
            int count = Math.Min(points.Count, rng.Next(lo, hi + 1));
            var free = new List<int>(points.Count);
            for (int i = 0; i < points.Count; i++) free.Add(i);

            IReadOnlyList<ItemDefinition> guaranteed = map.GuaranteedLoot;
            for (int g = 0; g < guaranteed.Count && into.Count < count; g++)
            {
                ItemDefinition item = guaranteed[g];
                if (item == null) continue;
                int slot = DeepestFree(points, free, rng, item.TwoHanded);
                if (slot < 0) continue;
                into.Add(new LootDrop(free[slot], item, RollValue(item, map, rng)));
                free.RemoveAt(slot);
            }

            while (into.Count < count && free.Count > 0)
            {
                int slot = rng.Next(free.Count);
                int point = free[slot];
                free.RemoveAt(slot);
                ItemDefinition item = PickItem(map.Loot, points[point], rng);
                if (item != null) into.Add(new LootDrop(point, item, RollValue(item, map, rng)));
            }
        }

        /// <summary>The item's own value roll times a draw from the map's band, at least 1.</summary>
        public static int RollValue(ItemDefinition item, MapDefinition map, System.Random rng)
        {
            int roll = item.RollValue(rng);
            Vector2 band = map != null ? map.ValueBand : Vector2.one;
            float scale = Mathf.Lerp(Mathf.Min(band.x, band.y), Mathf.Max(band.x, band.y), (float)rng.NextDouble());
            return Mathf.Max(1, Mathf.RoundToInt(roll * Mathf.Max(0f, scale)));
        }

        /// <summary>A weighted pick among the entries allowed at this point: deep enough, and two-handed ones only where a
        /// heavy piece fits. Null when nothing is allowed there.</summary>
        public static ItemDefinition PickItem(IReadOnlyList<LootEntry> table, in LootPoint point, System.Random rng)
        {
            float total = 0f;
            for (int i = 0; i < table.Count; i++)
            {
                if (Allowed(table[i], point)) total += table[i].weight;
            }

            if (total <= 0f) return null;
            float pick = (float)rng.NextDouble() * total;
            ItemDefinition last = null;
            for (int i = 0; i < table.Count; i++)
            {
                if (!Allowed(table[i], point)) continue;
                last = table[i].item;
                pick -= table[i].weight;
                if (pick < 0f) return last;
            }

            return last;
        }

        private static bool Allowed(in LootEntry e, in LootPoint point) =>
            e.item != null && e.weight > 0f && point.Tier >= e.minTier && (!e.item.TwoHanded || point.Heavy);

        /// <summary>Index into <paramref name="free"/> of a free point for a guaranteed piece: among the deepest tier that
        /// has one (heavy points only for a two-handed piece), picked at random. -1 when none is free.</summary>
        private static int DeepestFree(IReadOnlyList<LootPoint> points, List<int> free, System.Random rng, bool heavy)
        {
            int tier = -1, n = 0;
            for (int i = 0; i < free.Count; i++)
            {
                LootPoint p = points[free[i]];
                if (heavy && !p.Heavy) continue;
                if (p.Tier > tier)
                {
                    tier = p.Tier;
                    n = 1;
                }
                else if (p.Tier == tier)
                {
                    n++;
                }
            }

            if (n == 0) return -1;
            int k = rng.Next(n);
            for (int i = 0; i < free.Count; i++)
            {
                LootPoint p = points[free[i]];
                if ((heavy && !p.Heavy) || p.Tier != tier) continue;
                if (k-- == 0) return i;
            }

            return -1;
        }
    }
}
