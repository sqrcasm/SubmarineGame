using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The text-mode pages of the Company terminals (playtest pass C): the same economy as before, written the way the
    /// Company's machines print it (fixed-width amounts, deadpan jargon, at most 40 columns). Every option is a request
    /// to the server; the answer comes back through GameSession.TransactionCompleted to the terminal's status line.
    /// </summary>
    public static class TerminalPages
    {
        private static string L(float liters) => Mathf.RoundToInt(liters).ToString("000");

        public static void Fuel(CrtPage page, GameSession session, StationTerminal terminal)
        {
            ExpeditionState s = session.State;
            float capacity = Mathf.Max(1f, session.Stats.fuelCapacity);
            float space = Mathf.Max(0f, capacity - s.subFuel);
            float price = session.Quotes.FuelPricePerLiter;
            page.Blank();
            page.Add(" TANK  " + CrtPage.Bar(s.subFuel / capacity, 20) + " " + L(s.subFuel) + "/" + L(capacity) + " L");
            string rate = " RATE  " + price.ToString("0.00") + " /L";
            if (session.Difficulty != null && !Mathf.Approximately(session.Difficulty.FuelCostMultiplier, 1f))
                rate += "   " + session.Difficulty.DisplayName.ToUpperInvariant() + " x" + session.Difficulty.FuelCostMultiplier.ToString("0.00");
            page.Add(rate);
            page.Add(" FUNDS " + CrtPage.Money(session.Money));
            page.Blank();
            bool docked = StationTerminal.SubDocked;
            int key = 1;
            foreach (float liters in new[] { 25f, 50f, 100f })
            {
                // An amount the tank can't take is shown as such rather than quietly priced as a top-up.
                bool fits = liters <= space + 0.5f;
                int cost = session.Quotes.QuoteFuel(Mathf.Min(liters, space));
                bool ok = docked && fits && cost <= session.Money;
                float buy = liters;
                page.AddOption(key++, "ADD  " + L(liters) + " L", fits ? CrtPage.Money(cost) : "NO ROOM", () =>
                {
                    terminal.Pending("DIESEL BLEND " + L(Mathf.Min(buy, space)) + " L", true);
                    session.RequestBuyFuel(buy);
                }, ok);
            }

            int fullCost = session.Quotes.QuoteFuel(space);
            page.AddOption(key, space < 0.5f ? "TANK FULL" : "FILL TANK  " + L(space) + " L", space < 0.5f ? null : CrtPage.Money(fullCost), () =>
            {
                terminal.Pending("DIESEL BLEND " + L(space) + " L", true);
                session.RequestBuyFuel(space + 1f);
            }, docked && space >= 0.5f && session.Money > 0);
            page.Blank();
            page.Add(docked ? " PUMP READY. HOSE SEATED." : " HOSE WON'T REACH. DOCK THE SUB FIRST.", docked ? CrtStyle.Normal : CrtStyle.Warn);
        }

        public static void Salvage(CrtPage page, GameSession session, StationTerminal terminal)
        {
            GameConfig config = session.Config;
            float rate = session.Difficulty != null ? session.Difficulty.ScrapValueMultiplier : 1f;
            PlayerInventory inv = DiverController.Local != null ? DiverController.Local.Inventory : null;
            page.Blank();
            page.Add(" IN YOUR HANDS");
            int handTotal = 0;
            if (inv == null || inv.Count == 0)
            {
                page.Add("   NOTHING. BRING SALVAGE FROM THE RUINS.", CrtStyle.Dim);
            }
            else
            {
                for (int i = 0; i < inv.Count; i++)
                {
                    CarriedItem c = inv[i];
                    ItemDefinition def = c.ItemIndex >= 0 && c.ItemIndex < config.Items.Count ? config.Items[c.ItemIndex] : null;
                    int value = Mathf.RoundToInt(c.Value * rate);
                    handTotal += value;
                    string name = "   " + (def != null ? def.DisplayName.ToUpperInvariant() : "SCRAP") + " ";
                    string amount = " " + CrtPage.Money(value);
                    page.Add(name + new string('.', Mathf.Max(1, CrtPage.Columns - name.Length - amount.Length - 1)) + amount);
                }
            }

            var hold = session.State.cargoHold;
            int holdTotal = session.Quotes.QuoteScrap(hold);
            page.Blank();
            page.Add(" CARGO HOLD  " + hold.Count.ToString("00") + " ITEMS   APPRAISED " + CrtPage.Money(holdTotal));
            page.Blank();
            page.AddOption(1, "SELL WHAT I CARRY", CrtPage.Money(handTotal), () =>
            {
                terminal.Pending("SALVAGE  " + (inv != null ? inv.Count : 0).ToString("00") + " PCS", true);
                session.RequestSellCarried();
            }, inv != null && inv.Count > 0);
            page.AddOption(2, "UNLOAD AND SELL THE HOLD", CrtPage.Money(holdTotal), () =>
            {
                terminal.Pending("CARGO HOLD  " + hold.Count.ToString("00") + " PCS", true);
                session.RequestSellHold();
            }, hold.Count > 0 && StationTerminal.SubDocked);
            if (!Mathf.Approximately(rate, 1f)) page.Add(" EXCHANGE RATE x" + rate.ToString("0.00"), CrtStyle.Dim);
        }

        public static void Supplies(CrtPage page, GameSession session, StationTerminal terminal)
        {
            var stock = session.Config.StoreStock;
            page.Blank();
            page.Add(" REQUISITIONS. LOADED ABOARD BEFORE LAUNCH.");
            page.Add(" FUNDS " + CrtPage.Money(session.Money));
            page.Blank();
            int key = 1;
            for (int i = 0; i < stock.Count && key <= 9; i++)
            {
                ItemDefinition item = stock[i];
                if (item == null) continue;
                int owned = session.State.GetStoreCount(item.Id);
                ItemDefinition captured = item;
                page.AddOption(key++, item.DisplayName.ToUpperInvariant() + " (" + owned + ")", CrtPage.Money(item.BuyPrice), () =>
                {
                    terminal.Pending(captured.DisplayName.ToUpperInvariant(), true);
                    session.RequestBuySupply(captured);
                }, item.BuyPrice <= session.Money, item.Description);
            }
        }

        public static void Workshop(CrtPage page, GameSession session, StationTerminal terminal)
        {
            ExpeditionState s = session.State;
            SubmarineStats st = session.Stats;
            float maxHull = Mathf.Max(1f, st.maxHull);
            bool docked = StationTerminal.SubDocked;
            page.Add(" HULL  " + CrtPage.Bar(s.subHull / maxHull, 20) + " " + L(s.subHull) + "/" + L(maxHull));
            int repair = session.Quotes.QuoteRepair();
            page.AddOption(1, repair <= 0 ? "HULL IS SOUND" : "PATCH THE HULL", repair <= 0 ? null : CrtPage.Money(repair), () =>
            {
                terminal.Pending("HULL PATCH", true);
                session.RequestRepair();
            }, repair > 0 && docked && session.Money > 0, "Rivets, plates and sealant, fitted in the cradle.");
            page.Add(" REFITS                          MK");
            var upgrades = session.Config.Upgrades;
            int key = 2;
            for (int i = 0; i < upgrades.Count && key <= 9; i++)
            {
                UpgradeDefinition u = upgrades[i];
                if (u == null) continue;
                int level = s.GetUpgradeLevel(u.Id);
                UpgradeDefinition.Tier next = u.GetTier(level + 1);
                int cost = session.Quotes.QuoteUpgrade(u);
                UpgradeDefinition captured = u;
                string label = u.DisplayName.ToUpperInvariant() + "  " + level + "/" + u.MaxLevel;
                page.AddOption(key++, label, next != null && cost >= 0 ? CrtPage.Money(cost) : "MAXED", () =>
                {
                    terminal.Pending(captured.DisplayName.ToUpperInvariant() + " MK " + (level + 1), true);
                    session.RequestBuyUpgrade(captured);
                }, next != null && cost >= 0 && cost <= session.Money && docked, next != null ? "NEXT: " + next.summary : u.Description);
            }

            if (!docked) page.Add(" SUB AWAY. REFITS NEED THE CRADLE.", CrtStyle.Warn);
        }

        public static void Expedition(CrtPage page, GameSession session, StationTerminal terminal)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;
            page.Add(" DESTINATION            DIST  DEPTH  RISK");
            int key = 1;
            for (int i = 0; i < config.Maps.Count; i++)
            {
                MapDefinition map = config.Maps[i];
                if (map == null) continue;
                bool selected = map.Id == s.selectedMapId;
                string risk = new string('*', Mathf.Clamp(map.ThreatLevel, 0, 5));
                string name = map.Unlocked ? map.DisplayName.ToUpperInvariant() : "UNCHARTED";
                if (name.Length > 18) name = name.Substring(0, 18);
                string label = name.PadRight(18) + (map.Unlocked ? Mathf.RoundToInt(map.DistanceMeters).ToString("0000") + "  " + Mathf.RoundToInt(map.MaxDepthMeters).ToString("000") + "M  " + risk.PadRight(5) : "   --    --   ??");
                MapDefinition captured = map;
                page.AddOption(key++, label + (selected ? " <" : string.Empty), null, () =>
                {
                    terminal.Pending(null, false);
                    session.RequestSelectMap(captured);
                }, map.Unlocked && !selected, map.Unlocked ? map.Description : "Uncharted. The hydrophones pick up singing.");
            }

            page.Add(" DIFFICULTY" + (s.expeditionStarted ? "  (LOCKED FOR THIS EXPEDITION)" : string.Empty));
            DifficultyDefinition current = session.Difficulty;
            for (int i = 0; i < config.Difficulties.Count && key <= 9; i++)
            {
                DifficultyDefinition d = config.Difficulties[i];
                if (d == null) continue;
                DifficultyDefinition captured = d;
                page.AddOption(key++, d.DisplayName.ToUpperInvariant() + (d == current ? " <" : string.Empty), null, () =>
                {
                    terminal.Pending(null, false);
                    session.RequestSetDifficulty(captured);
                }, (!s.expeditionStarted || d == current) && d != current, d.Description);
            }

            MapDefinition target = session.SelectedMap;
            if (target != null && session.Stats.maxSpeed > 0f && config.SubmarineStats != null)
            {
                float need = FuelModel.RoundTrip(config.SubmarineStats, session.Stats, target.DistanceMeters);
                bool enough = s.subFuel >= need;
                page.Add(" ROUND TRIP ~" + L(need) + " L   TANK " + L(s.subFuel) + " L", enough ? CrtStyle.Ok : CrtStyle.Warn);
            }
        }
    }
}
