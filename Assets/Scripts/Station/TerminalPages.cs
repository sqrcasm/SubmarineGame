using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The text-mode pages of the Company terminals (playtest pass C): the same economy as before, written the way the
    /// Company's machines print it (fixed-width amounts, deadpan jargon, at most 40 columns). Every option is a request
    /// to the server; the answer comes back through GameSession.TransactionCompleted to the terminal's status line, and a
    /// paid transaction's slip through GameSession.SlipPrinted to every peer's printer.
    /// </summary>
    public static class TerminalPages
    {
        private static string L(float liters) => Mathf.RoundToInt(liters).ToString("000");

        /// <summary>A rate as the Company prints it: "65%".</summary>
        internal static string Percent(float rate) => Mathf.RoundToInt(rate * 100f) + "%";

        public static void Fuel(CrtPage page, GameSession session)
        {
            ExpeditionState s = session.State;
            float capacity = Mathf.Max(1f, session.Stats.fuelCapacity);
            float space = Mathf.Max(0f, capacity - s.subFuel);
            float price = session.Quotes.FuelPricePerLiter;
            // Milestone 3: the pump also charges the boat's air banks, shown as their gauge reads them (bar).
            float airCapacity = Mathf.Max(1f, session.Stats.airCapacity);
            float air = Mathf.Max(0f, s.subAir);
            float airSpace = Mathf.Max(0f, airCapacity - air);
            float airPrice = session.Quotes.AirPricePerCubicMetre;
            page.Add(" TANK  " + CrtPage.Bar(s.subFuel / capacity, 20) + " " + L(s.subFuel) + "/" + L(capacity) + " L");
            // " BANKS [####...] 150 BAR": 37 columns (with "/200" it ran to 41 and the CRT cut the unit off).
            page.Add(" BANKS " + CrtPage.Bar(air / airCapacity, 20) + " " + L(AirModel.Bar(air, airCapacity)) + " BAR");
            string rate = " RATE  " + price.ToString("0.00") + " /L  AIR " + (airPrice * airCapacity / AirModel.FullBar).ToString("0.00") + " /BAR";
            if (session.Difficulty != null && !Mathf.Approximately(session.Difficulty.FuelCostMultiplier, 1f))
                rate += "  x" + session.Difficulty.FuelCostMultiplier.ToString("0.00");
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
                page.AddOption(key++, "ADD  " + L(liters) + " L", fits ? CrtPage.Money(cost) : "NO ROOM", () => session.RequestBuyFuel(buy, price), ok);
            }

            int fullCost = session.Quotes.QuoteFuel(space);
            page.AddOption(key++, space < 0.5f ? "TANK FULL" : "FILL TANK  " + L(space) + " L", space < 0.5f ? null : CrtPage.Money(fullCost),
                () => session.RequestBuyFuel(space + 1f, price), docked && space >= 0.5f && session.Money > 0);

            // 5: 50 bar more, shown as NO ROOM when the banks can't take it (as the fuel rows are); 6: charge to 200 bar.
            float step = airCapacity * 0.25f;
            bool stepFits = step <= airSpace + 0.05f;
            int stepCost = session.Quotes.QuoteAir(Mathf.Min(step, airSpace));
            page.AddOption(key++, "CHARGE  050 BAR", stepFits ? CrtPage.Money(stepCost) : "NO ROOM", () => session.RequestBuyAir(step, airPrice),
                docked && stepFits && stepCost <= session.Money);
            page.AddOption(key, airSpace < 0.5f ? "BANKS CHARGED" : "CHARGE TO 200 BAR", airSpace < 0.5f ? null : CrtPage.Money(session.Quotes.QuoteAir(airSpace)),
                () => session.RequestBuyAir(airSpace + 0.5f, airPrice), docked && airSpace >= 0.5f && session.Money > 0);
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

        /// <summary>What Marta keeps of a sale, said at the moment of selling (Pass 1, R-3). Nothing on audit day.</summary>
        private static string Cut(bool audit, int now, int full) => audit || full <= 0 ? null : "MARTA KEEPS " + CrtPage.Money(full - now) + " OF " + CrtPage.Money(full) + ".";

        /// <summary>
        /// The salvage exchange (milestone 1): every piece priced at Marta's rate beside the Company's, so the cost of
        /// selling before audit day is on the screen, not in the manual, and each sell option says what Marta keeps.
        /// On audit day there is only the Company's price.
        /// </summary>
        public static void Salvage(CrtPage page, GameSession session)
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
            int handNow = 0, handFull = 0;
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
                    int now = quotes.PriceOf(c.Value, today), full = quotes.PriceOf(c.Value, company);
                    handNow += now;
                    handFull += full;
                    string name = "   " + (def != null ? def.DisplayName.ToUpperInvariant() : "SCRAP");
                    page.Add(PriceRow(name, audit ? null : CrtPage.Money(now), CrtPage.Money(full)));
                }
            }

            // The hold row follows the pieces directly: the page needs the row for the sell options' line of detail.
            var hold = session.State.cargoHold;
            int holdNow = quotes.QuoteScrap(hold, today), holdFull = quotes.QuoteScrap(hold, company);
            page.Add(PriceRow(" CARGO HOLD " + hold.Count.ToString("00") + " PCS", audit ? null : CrtPage.Money(holdNow), CrtPage.Money(holdFull)));
            page.Blank();
            // The sale goes at the price on this screen, into this cycle, or not at all: the server refuses it if the
            // audit closes or opens, or the difficulty changes, before it lands (pass 2: a hold priced at the Company
            // rate could be paid Marta's; pass 3: a crewmate's difficulty change could reprice it).
            int cycle = session.State.cycle;
            page.AddOption(1, "SELL WHAT I CARRY", CrtPage.Money(handNow), () => session.RequestSellCarried(cycle, handNow), inv != null && inv.Count > 0,
                Cut(audit, handNow, handFull));
            page.AddOption(2, "UNLOAD AND SELL THE HOLD", CrtPage.Money(holdNow), () => session.RequestSellHold(cycle, holdNow),
                hold.Count > 0 && StationTerminal.SubDocked, Cut(audit, holdNow, holdFull));
        }

        /// <summary>The exchange's idle screen, read from across the hangar like the board's (Pass 2, R-2): the two rates in
        /// double-size type, so a crew walking past sees that selling before audit day costs money.</summary>
        public static void SalvageIdle(CrtPage page, GameSession session)
        {
            GameConfig config = session.Config;
            page.Blank();
            if (session.State.auditDay)
            {
                page.AddLarge(" AUDIT DAY", CrtStyle.Warn);
                page.AddLarge(" COMPANY PAYS " + Percent(config.CompanyRate));
                return;
            }

            page.AddLarge(" TODAY MARTA " + Percent(config.BrokerRate));
            page.AddLarge(" AUDIT DAY " + Percent(config.CompanyRate), CrtStyle.Dim);
        }

        public static void Supplies(CrtPage page, GameSession session)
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
                // The flares already in the divers' pouches are still the crew's (milestone 4).
                if (item.Id == FlareModel.ItemId) owned += DiverFlares.TotalPouched();
                ItemDefinition captured = item;
                // A pack counts what is aboard in its own units: "FLARE BUNDLE (12 FLARES)" (milestone 4).
                string unit = item.UnitLabel ?? string.Empty;
                if (owned == 1 && unit.EndsWith("s")) unit = unit.Substring(0, unit.Length - 1);
                string count = item.UnitsPerPurchase > 1 && unit.Length > 0 ? owned + " " + unit.ToUpperInvariant() : owned.ToString();
                page.AddOption(key++, item.DisplayName.ToUpperInvariant() + " (" + count + ")", CrtPage.Money(item.BuyPrice),
                    () => session.RequestBuySupply(captured), item.BuyPrice <= session.Money, item.Description);
            }
        }

        public static void Workshop(CrtPage page, GameSession session)
        {
            ExpeditionState s = session.State;
            SubmarineStats st = session.Stats;
            float maxHull = Mathf.Max(1f, st.maxHull);
            bool docked = StationTerminal.SubDocked;
            page.Add(" HULL  " + CrtPage.Bar(s.subHull / maxHull, 20) + " " + L(s.subHull) + "/" + L(maxHull));
            int repair = session.Quotes.QuoteRepair();
            page.AddOption(1, repair <= 0 ? "HULL IS SOUND" : "PATCH THE HULL", repair <= 0 ? null : CrtPage.Money(repair), session.RequestRepair,
                repair > 0 && docked && session.Money > 0, "Rivets, plates and sealant, fitted in the cradle.");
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
                page.AddOption(key++, label, next != null && cost >= 0 ? CrtPage.Money(cost) : "MAXED", () => session.RequestBuyUpgrade(captured, level, cost),
                    next != null && cost >= 0 && cost <= session.Money && docked, next != null ? "NEXT: " + next.summary : u.Description);
            }

            if (!docked) page.Add(" SUB AWAY. REFITS NEED THE CRADLE.", CrtStyle.Warn);
        }

        /// <summary>Pieces nobody has sold yet: the hold and every diver's hands (Pass 1, R-4). After the audit they go at
        /// Marta's rate.</summary>
        private static int Unsold(ExpeditionState s)
        {
            int pieces = s.cargoHold.Count;
            foreach (DiverController diver in DiverController.All)
            {
                if (diver != null && diver.Inventory != null) pieces += diver.Inventory.Count;
            }

            return pieces;
        }

        /// <summary>
        /// The contract at the top of the board (milestone 1): the quota against what has been sold, the dives left and
        /// today's rate, the first thing on the page. On audit day the audit is the first option; docked with a dry tank,
        /// the scrub (Pass 1, C-1). True when one of those took a row.
        /// </summary>
        private static bool ContractRows(CrtPage page, GameSession session, StationTerminal terminal, ref int key)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;
            bool met = s.soldThisCycle >= s.quotaTarget;
            page.Add(" QUOTA " + CrtPage.Money(s.quotaTarget) + "   SOLD " + CrtPage.Money(s.soldThisCycle) + (met ? "   MET" : string.Empty),
                met ? CrtStyle.Ok : CrtStyle.Normal);
            if (!s.auditDay)
            {
                // During a dive, which one is out (Pass 2, R-7): DIVES LEFT would still count it, read as one more after.
                page.Add((s.expeditionStarted ? " DIVE " + DiveOut(config, s) + " AT SEA" : " DIVES LEFT " + s.divesLeft) + "   TODAY MARTA PAYS " + Percent(config.BrokerRate));
                if (!session.Quotes.CanScrubDive || !StationTerminal.SubDocked) return false;
                // Docked and dry: a crew with no money for fuel could never reach the audit without this.
                int seen = s.divesLeft;
                page.AddOption(key++, "SCRUB THE NEXT DIVE", "TANK DRY", () =>
                {
                    // Armed for this count only: if another crew member's scrub lands between the two presses, the
                    // second press warns again instead of scrubbing a second dive.
                    if (!terminal.Confirm("scrub" + seen, "A DIVE IS LOST. SELECT AGAIN TO SCRUB.")) return;
                    session.RequestScrubDive(seen);
                }, true, "Tank dry. Buy fuel, or the Company logs the dive as made, empty.");
                return true;
            }

            page.Add(" AUDIT DAY. TODAY THE COMPANY PAYS " + Percent(config.CompanyRate), CrtStyle.Warn);
            int cycle = s.cycle, shortBy = s.quotaTarget - s.soldThisCycle;
            int unsold = Unsold(s);
            string detail = !met ? "Closing short ends the contract. The exchange pays " + Percent(config.CompanyRate) + " today."
                : unsold > 0 ? "Quota met. " + unsold.ToString("00") + " pieces unsold: " + Percent(config.CompanyRate) + " today, " + Percent(config.BrokerRate) + " after."
                : "Quota met. Overtime pays " + Percent(config.OvertimeRate) + " of the sales over quota.";
            page.AddOption(key++, "CLOSE THE AUDIT", met ? "QUOTA MET" : "SHORT " + CrtPage.Money(shortBy), () =>
            {
                // Closing short fires the crew and wipes the ledger; closing with pieces unsold drops them to Marta's rate.
                // Either takes a second press, armed for this cycle only (pass 2 added the unsold case). The warnings
                // fit the status row's 39 columns (pass 3: "PIECES" cut the last full stop).
                if ((!met || unsold > 0) && !terminal.Confirm("audit" + cycle,
                        !met ? "SHORT " + CrtPage.Money(shortBy) + ". SELECT AGAIN TO CLOSE." : unsold.ToString("00") + " PCS UNSOLD. SELECT AGAIN TO CLOSE.")) return;
                session.RequestCloseAudit();
            }, true, detail);
            return true;
        }

        /// <summary>
        /// The board's idle screen, read from across the hangar (Pass 2, R-2): the contract alone, in double-size type. At
        /// 3 m the 40-column page was about 6 px a character. During a dive it says which one is out (Pass 2, R-7).
        /// </summary>
        public static void ExpeditionIdle(CrtPage page, GameSession session)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;
            bool met = s.soldThisCycle >= s.quotaTarget;
            page.Blank();
            page.AddLarge(" QUOTA " + CrtPage.Money(s.quotaTarget));
            page.AddLarge(" SOLD  " + CrtPage.Money(s.soldThisCycle) + (met ? " MET" : string.Empty), met ? CrtStyle.Ok : CrtStyle.Normal);
            if (s.auditDay)
            {
                page.AddLarge(" AUDIT DAY", CrtStyle.Warn);
                page.AddLarge(" COMPANY PAYS " + Percent(config.CompanyRate));
                return;
            }

            page.AddLarge(s.expeditionStarted ? " DIVE " + DiveOut(config, s) + " AT SEA" : " DIVES LEFT " + s.divesLeft);
            page.AddLarge(" MARTA PAYS " + Percent(config.BrokerRate));
        }

        /// <summary>The dive under way as "1/3" (a dive is used when it ends, so DIVES LEFT still counts it).</summary>
        private static string DiveOut(GameConfig config, ExpeditionState s) => (config.DivesPerCycle - s.divesLeft + 1) + "/" + config.DivesPerCycle;

        /// <summary>One destination row, fitted to the 40 columns (Pass 1, R-1: the old 18-wide name column pushed the
        /// plotted course's "<" and the third risk star off the screen):
        /// "  2  THE SUNKEN CHAPEL 0420 140M  **  <". Risk shows up to three stars.</summary>
        private static string DestinationLabel(MapDefinition map, bool plotted)
        {
            string name = map.Unlocked ? map.DisplayName.ToUpperInvariant() : "UNCHARTED";
            if (name.Length > 17) name = name.Substring(0, 17);
            string figures = map.Unlocked
                ? Mathf.RoundToInt(map.DistanceMeters).ToString("0000") + " " + Mathf.RoundToInt(map.MaxDepthMeters).ToString("000") + "M  " +
                  new string('*', Mathf.Clamp(map.ThreatLevel, 0, 3)).PadRight(3)
                : "  --  --   ?? ";
            return name.PadRight(17) + " " + figures + (plotted ? " <" : string.Empty);
        }

        public static void Expedition(CrtPage page, GameSession session, StationTerminal terminal)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;
            int key = 1;
            bool offering = ContractRows(page, session, terminal, ref key);
            page.Add(" DESTINATION           DIST DEPTH RISK");
            for (int i = 0; i < config.Maps.Count; i++)
            {
                MapDefinition map = config.Maps[i];
                if (map == null) continue;
                bool selected = map.Id == s.selectedMapId;
                MapDefinition captured = map;
                // While she is out the course is hers (milestone 3, pass 2, R2-3): the server refuses a new one, and the board
                // says so rather than offering it.
                page.AddOption(key++, DestinationLabel(map, selected), null, () => session.RequestSelectMap(captured),
                    map.Unlocked && !selected && !s.expeditionStarted,
                    !map.Unlocked ? "Uncharted. The hydrophones pick up singing."
                        : s.expeditionStarted ? "The boat is out. Her course stands until she's home." : map.Description);
            }

            // The difficulty is part of the contract (Pass 1, C-2): set until the audit once it is fixed for the cycle
            // (EconomyService.DifficultyFixed). The board asks the rule the server applies (pass 3: after a purchase it
            // still offered the keys, and the server refused them).
            bool open = !session.Quotes.DifficultyFixed;
            page.Add(" DIFFICULTY" + (open ? string.Empty : "  (SET FOR THIS CONTRACT)"));
            DifficultyDefinition current = session.Difficulty;
            for (int i = 0; i < config.Difficulties.Count && key <= 9; i++)
            {
                DifficultyDefinition d = config.Difficulties[i];
                if (d == null) continue;
                DifficultyDefinition captured = d;
                page.AddOption(key++, d.DisplayName.ToUpperInvariant() + (d == current ? " <" : string.Empty), null,
                    () => session.RequestSetDifficulty(captured), open && d != current, d.Description);
            }

            // When the audit or the scrub takes a row, the round trip gives way (the board has 11 rows between header and
            // status).
            MapDefinition target = session.SelectedMap;
            if (!offering && target != null && session.Stats.maxSpeed > 0f && config.SubmarineStats != null)
            {
                float need = FuelModel.RoundTrip(config.SubmarineStats, session.Stats, target.DistanceMeters);
                bool enough = s.subFuel >= need;
                page.Add(" ROUND TRIP ~" + L(need) + " L   TANK " + L(s.subFuel) + " L", enough ? CrtStyle.Ok : CrtStyle.Warn);
            }
        }
    }
}
