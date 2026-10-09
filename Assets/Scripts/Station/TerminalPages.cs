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

        /// <summary>"   BRASS GEAR ......... 0029.00  0045.00": a name, dot leaders and fixed-width amounts, the last one at
        /// column 39 like the option rows. With <paramref name="marta"/> null only the Company column is printed.</summary>
        private static string PriceRow(string name, string marta, string company)
        {
            string tail = " " + (marta != null ? marta + "  " : string.Empty) + company;
            return name + " " + new string('.', Mathf.Max(1, CrtPage.Columns - 1 - name.Length - 1 - tail.Length)) + tail;
        }

        /// <summary>The column heads over <see cref="PriceRow"/>'s amounts.</summary>
        private static string PriceHeads(string left, bool marta)
        {
            string tail = " " + (marta ? "  MARTA  " : string.Empty) + "COMPANY";
            return left.PadRight(CrtPage.Columns - 1 - tail.Length) + tail;
        }

        /// <summary>
        /// The salvage exchange (milestone 1): every piece priced at Marta's rate beside the Company's, so the cost of
        /// selling before audit day is on the screen, not in the manual. On audit day there is only the Company's.
        /// </summary>
        public static void Salvage(CrtPage page, GameSession session, StationTerminal terminal)
        {
            GameConfig config = session.Config;
            EconomyService quotes = session.Quotes;
            bool audit = session.State.auditDay;
            float today = quotes.SaleRate, company = config.CompanyRate;
            PlayerInventory inv = DiverController.Local != null ? DiverController.Local.Inventory : null;
            if (audit)
            {
                page.Add(" AUDIT DAY. THE COMPANY PAYS " + Percent(company) + ".", CrtStyle.Ok);
                page.Add(" MARTA'S CUT RETURNS AFTER THE AUDIT.", CrtStyle.Dim);
            }
            else
            {
                page.Add(" MARTA PAYS " + Percent(config.BrokerRate) + " OF VALUE. HER CUT " + Percent(1f - config.BrokerRate) + ".");
                page.Add(" THE COMPANY PAYS " + Percent(company) + " ON AUDIT DAY.", CrtStyle.Dim);
            }

            DifficultyDefinition difficulty = session.Difficulty;
            if (difficulty != null && !Mathf.Approximately(difficulty.ScrapValueMultiplier, 1f))
                page.Add(" " + difficulty.DisplayName.ToUpperInvariant() + " PRICES x" + difficulty.ScrapValueMultiplier.ToString("0.00"), CrtStyle.Dim);
            else
                page.Blank();

            page.Add(PriceHeads(" IN YOUR HANDS", !audit));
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
                    int now = quotes.PriceOf(c.Value, today);
                    handTotal += now;
                    string name = "   " + (def != null ? def.DisplayName.ToUpperInvariant() : "SCRAP");
                    page.Add(PriceRow(name, audit ? null : CrtPage.Money(now), CrtPage.Money(quotes.PriceOf(c.Value, company))));
                }
            }

            var hold = session.State.cargoHold;
            int holdNow = quotes.QuoteScrap(hold, today);
            page.Blank();
            page.Add(PriceRow(" CARGO HOLD " + hold.Count.ToString("00") + " PCS", audit ? null : CrtPage.Money(holdNow),
                CrtPage.Money(quotes.QuoteScrap(hold, company))));
            page.Blank();
            page.AddOption(1, "SELL WHAT I CARRY", CrtPage.Money(handTotal), () =>
            {
                terminal.Pending("SALVAGE  " + (inv != null ? inv.Count : 0).ToString("00") + " PCS", true);
                session.RequestSellCarried();
            }, inv != null && inv.Count > 0);
            page.AddOption(2, "UNLOAD AND SELL THE HOLD", CrtPage.Money(holdNow), () =>
            {
                terminal.Pending("CARGO HOLD  " + hold.Count.ToString("00") + " PCS", true);
                session.RequestSellHold();
            }, hold.Count > 0 && StationTerminal.SubDocked);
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

        /// <summary>A rate as the Company prints it: "65%".</summary>
        private static string Percent(float rate) => Mathf.RoundToInt(rate * 100f) + "%";

        /// <summary>
        /// The contract at the top of the board (milestone 1), where the idle screen shows it to the whole hangar: the
        /// quota against what has been sold, the dives left and today's rate. On audit day the audit is the first option.
        /// </summary>
        private static void ContractRows(CrtPage page, GameSession session, StationTerminal terminal, ref int key)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;
            bool met = s.soldThisCycle >= s.quotaTarget;
            page.Add(" QUOTA " + CrtPage.Money(s.quotaTarget) + "   SOLD " + CrtPage.Money(s.soldThisCycle) + (met ? "   MET" : string.Empty),
                met ? CrtStyle.Ok : CrtStyle.Normal);
            if (!s.auditDay)
            {
                page.Add(" DIVES LEFT " + s.divesLeft + "   TODAY MARTA PAYS " + Percent(config.BrokerRate));
                return;
            }

            page.Add(" AUDIT DAY. TODAY THE COMPANY PAYS " + Percent(config.CompanyRate), CrtStyle.Warn);
            int shortBy = s.quotaTarget - s.soldThisCycle;
            string detail = !met ? "Closing short ends the contract. The exchange pays " + Percent(config.CompanyRate) + " today."
                : s.cargoHold.Count > 0 ? "Quota met. Sell the hold first: " + Percent(config.CompanyRate) + " today, " + Percent(config.BrokerRate) + " after the audit."
                : "Quota met. Overtime pays " + Percent(config.OvertimeRate) + " of the sales over quota.";
            page.AddOption(key++, "CLOSE THE AUDIT", met ? "QUOTA MET" : "SHORT " + CrtPage.Money(shortBy), () =>
            {
                // Closing short fires the crew and wipes the ledger: it takes a second press.
                if (!met && !terminal.Confirm("audit", "SHORT " + CrtPage.Money(shortBy) + ". SELECT AGAIN TO CLOSE.")) return;
                terminal.Pending("QUOTA AUDIT", false);
                session.RequestCloseAudit();
            }, true, detail);
        }

        public static void Expedition(CrtPage page, GameSession session, StationTerminal terminal)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;
            int key = 1;
            ContractRows(page, session, terminal, ref key);
            page.Add(" DESTINATION            DIST  DEPTH  RISK");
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

            // On audit day the round trip gives way to the audit row (the board has 11 rows between header and status).
            MapDefinition target = session.SelectedMap;
            if (!s.auditDay && target != null && session.Stats.maxSpeed > 0f && config.SubmarineStats != null)
            {
                float need = FuelModel.RoundTrip(config.SubmarineStats, session.Stats, target.DistanceMeters);
                bool enough = s.subFuel >= need;
                page.Add(" ROUND TRIP ~" + L(need) + " L   TANK " + L(s.subFuel) + " L", enough ? CrtStyle.Ok : CrtStyle.Warn);
            }
        }
    }
}
