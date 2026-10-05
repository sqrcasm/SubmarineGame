using SubGame.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// Modal station terminal: fuel pump, salvage exchange, supply locker, workshop (upgrades + repairs) and the
    /// expedition board (destination + difficulty). Rebuilt from the session state on every change; every action is a
    /// request to the server, whose answer comes back as a toast.
    /// </summary>
    public sealed class TerminalView
    {
        private readonly VisualElement shade;
        private readonly Label eyebrow;
        private readonly Label title;
        private readonly Label flavor;
        private readonly ScrollView body;
        private readonly Label footerMoney;
        private StationTerminal current;
        private PlayerInventory watchedInventory;

        // Reference check on purpose: a terminal destroyed while open must still count as open so Close() runs.
        public bool IsOpen => !ReferenceEquals(current, null);

        public TerminalView(VisualElement parent)
        {
            shade = UiBuild.Div(parent, "modal-shade sg-hidden");
            VisualElement panel = UiBuild.Div(shade, "panel");
            eyebrow = UiBuild.Text(panel, string.Empty, "panel__eyebrow");
            title = UiBuild.Text(panel, string.Empty, "panel__title");
            flavor = UiBuild.Text(panel, string.Empty, "panel__flavor");
            UiBuild.Div(panel, "rule");
            body = new ScrollView(ScrollViewMode.Vertical);
            body.AddToClassList("panel__body");
            body.AddToClassList("scroll");
            panel.Add(body);
            UiBuild.Div(panel, "rule");
            VisualElement footer = UiBuild.Div(panel, "panel__footer");
            VisualElement funds = UiBuild.Div(footer);
            UiBuild.Text(funds, "CREW FUNDS", "caption");
            footerMoney = UiBuild.Text(funds, string.Empty, "readout readout--money");
            UiBuild.Btn(footer, "CLOSE  [ESC]", Close, "sg-button--ghost");
        }

        public void Dispose()
        {
            if (IsOpen) Close();
        }

        public void Open(StationTerminal terminal)
        {
            if (terminal == null) return;
            if (IsOpen) Unwatch();
            else UIState.PushBlock();
            current = terminal;
            UiBuild.Show(shade, true);
            AudioDirector.PlayUI(SfxId.UiOpen);
            eyebrow.text = terminal.Eyebrow;
            title.text = terminal.DisplayName;
            flavor.text = terminal.Flavor;
            UiBuild.Show(flavor, !string.IsNullOrEmpty(terminal.Flavor));
            GameSession.StateChanged += Rebuild;
            watchedInventory = DiverController.Local != null ? DiverController.Local.Inventory : null;
            if (watchedInventory != null) watchedInventory.Changed += Rebuild;
            Rebuild();
        }

        public void Close()
        {
            if (!IsOpen) return;
            Unwatch();
            current = null;
            UiBuild.Show(shade, false);
            AudioDirector.PlayUI(SfxId.UiClose);
            UIState.PopBlock();
        }

        private void Unwatch()
        {
            GameSession.StateChanged -= Rebuild;
            if (watchedInventory != null) watchedInventory.Changed -= Rebuild;
            watchedInventory = null;
        }

        public void Tick()
        {
            if (!IsOpen) return;
            DiverController local = DiverController.Local;
            // Walked away, or the terminal was destroyed (scene change, despawn): close and release the input block.
            if (current == null || local == null || (local.transform.position - current.transform.position).sqrMagnitude > 16f) Close();
        }

        private void Rebuild()
        {
            if (current == null) return;
            body.Clear();
            GameSession session = GameSession.Instance;
            if (session == null || !session.IsReady)
            {
                UiBuild.Text(body, "Connecting to the station ledger...", "hint");
                return;
            }

            footerMoney.text = session.FormatMoney(session.Money);
            switch (current.Kind)
            {
                case TerminalKind.FuelPump: BuildFuel(session); break;
                case TerminalKind.Salvage: BuildSalvage(session); break;
                case TerminalKind.Supplies: BuildSupplies(session); break;
                case TerminalKind.Workshop: BuildWorkshop(session); break;
                case TerminalKind.ExpeditionBoard: BuildExpedition(session); break;
            }
        }

        private static bool SubDocked => SubmarineVessel.Main != null && SubmarineVessel.Main.IsDocked;

        // ------------------------------------------------------------------ fuel pump

        private void BuildFuel(GameSession session)
        {
            ExpeditionState s = session.State;
            float capacity = Mathf.Max(1f, session.Stats.fuelCapacity);
            float space = Mathf.Max(0f, capacity - s.subFuel);
            float price = session.Quotes.FuelPricePerLiter;

            UiBuild.Text(body, "TANK", "caption");
            UiBuild.Text(body, $"{s.subFuel:0} / {capacity:0} L", "readout");
            UiBuild.Bar(body, out VisualElement fill);
            UiBuild.SetFill(fill, s.subFuel / capacity);
            UiBuild.Text(body, $"Diesel-electric blend: {session.FormatMoney(Mathf.RoundToInt(price * 100f))} per 100 L at the current rates.", "hint");
            if (session.Difficulty != null && !Mathf.Approximately(session.Difficulty.FuelCostMultiplier, 1f))
                UiBuild.Text(body, $"{session.Difficulty.DisplayName} rates: fuel x{session.Difficulty.FuelCostMultiplier:0.##}", "hint");

            if (!SubDocked)
            {
                UiBuild.Text(body, "The hose won't reach: dock the submarine first.", "readout readout--small readout--warn mt-m");
                return;
            }

            VisualElement row = UiBuild.Div(body, "row mt-m");
            AddFuelButton(session, row, 25f, space);
            AddFuelButton(session, row, 50f, space);
            AddFuelButton(session, row, 100f, space);
            int fullCost = session.Quotes.QuoteFuel(space);
            Button fillUp = UiBuild.Btn(body, space < 0.5f ? "TANK FULL" : $"FILL THE TANK  ({space:0} L  {session.FormatMoney(fullCost)})",
                () => session.RequestBuyFuel(space + 1f), "sg-button--amber sg-button--wide");
            fillUp.SetEnabled(space >= 0.5f && session.Money > 0);
        }

        private static void AddFuelButton(GameSession session, VisualElement row, float liters, float space)
        {
            float amount = Mathf.Min(liters, space);
            int cost = session.Quotes.QuoteFuel(amount);
            Button b = UiBuild.Btn(row, $"+{liters:0} L  {session.FormatMoney(cost)}", () => session.RequestBuyFuel(liters), "gap-s");
            b.SetEnabled(space >= 0.5f && cost <= session.Money);
        }

        // ------------------------------------------------------------------ salvage

        private void BuildSalvage(GameSession session)
        {
            GameConfig config = session.Config;
            float rate = session.Difficulty != null ? session.Difficulty.ScrapValueMultiplier : 1f;
            PlayerInventory inv = DiverController.Local != null ? DiverController.Local.Inventory : null;

            UiBuild.Text(body, "IN YOUR HANDS", "caption");
            int handTotal = 0;
            if (inv == null || inv.Count == 0)
            {
                UiBuild.Text(body, "Nothing. Bring salvage from the ruins (or the crates on the dock).", "hint");
            }
            else
            {
                for (int i = 0; i < inv.Count; i++)
                {
                    CarriedItem c = inv[i];
                    ItemDefinition def = c.ItemIndex >= 0 && c.ItemIndex < config.Items.Count ? config.Items[c.ItemIndex] : null;
                    int value = Mathf.RoundToInt(c.Value * rate);
                    handTotal += value;
                    Listing(def != null ? def.DisplayName : "Scrap", def != null ? def.Description : null, null, session.FormatMoney(value));
                }
            }

            Button sellHands = UiBuild.Btn(body, $"SELL WHAT I CARRY  ({session.FormatMoney(handTotal)})", session.RequestSellCarried, "sg-button--amber sg-button--wide");
            sellHands.SetEnabled(inv != null && inv.Count > 0);

            UiBuild.Text(body, "SUBMARINE CARGO HOLD", "caption mt-m");
            var hold = session.State.cargoHold;
            int holdTotal = session.Quotes.QuoteScrap(hold);
            UiBuild.Text(body, hold.Count == 0 ? "Empty." : $"{hold.Count} item{(hold.Count == 1 ? "" : "s")} stowed, appraised at {session.FormatMoney(holdTotal)}.", "hint");
            Button sellHold = UiBuild.Btn(body, $"UNLOAD AND SELL THE HOLD  ({session.FormatMoney(holdTotal)})", session.RequestSellHold, "sg-button--wide");
            sellHold.SetEnabled(hold.Count > 0 && SubDocked);
            if (!Mathf.Approximately(rate, 1f)) UiBuild.Text(body, $"Exchange rate x{rate:0.##} ({session.Difficulty.DisplayName}).", "hint mt-s");
        }

        // ------------------------------------------------------------------ supplies

        private void BuildSupplies(GameSession session)
        {
            var stock = session.Config.StoreStock;
            if (stock.Count == 0) UiBuild.Text(body, "The locker is bare.", "hint");
            for (int i = 0; i < stock.Count; i++)
            {
                ItemDefinition item = stock[i];
                if (item == null) continue;
                int owned = session.State.GetStoreCount(item.Id);
                VisualElement row = Listing(item.DisplayName, item.Description, owned > 0 ? $"Aboard: {owned}" : "Aboard: none", session.FormatMoney(item.BuyPrice));
                Button b = UiBuild.Btn(row, "BUY", () => session.RequestBuySupply(item));
                b.SetEnabled(item.BuyPrice <= session.Money);
            }
        }

        // ------------------------------------------------------------------ workshop

        private void BuildWorkshop(GameSession session)
        {
            ExpeditionState s = session.State;
            SubmarineStats st = session.Stats;
            float maxHull = Mathf.Max(1f, st.maxHull);

            UiBuild.Text(body, "HULL INTEGRITY", "caption");
            UiBuild.Text(body, $"{s.subHull:0} / {maxHull:0}", "readout");
            UiBuild.Bar(body, out VisualElement fill);
            UiBuild.SetFill(fill, s.subHull / maxHull);
            int repair = session.Quotes.QuoteRepair();
            Button patch = UiBuild.Btn(body, repair <= 0 ? "HULL IS SOUND" : $"PATCH THE HULL  ({session.FormatMoney(repair)})", session.RequestRepair, "sg-button--amber sg-button--wide");
            patch.SetEnabled(repair > 0 && SubDocked && session.Money > 0);

            UiBuild.Text(body, "REFITS", "caption mt-m");
            var upgrades = session.Config.Upgrades;
            for (int i = 0; i < upgrades.Count; i++)
            {
                UpgradeDefinition u = upgrades[i];
                if (u == null) continue;
                int level = s.GetUpgradeLevel(u.Id);
                UpgradeDefinition.Tier next = u.GetTier(level + 1);
                int cost = session.Quotes.QuoteUpgrade(u);
                string meta = next != null ? $"Next: Mk {level + 1}  {next.summary}" : "Fully refitted.";
                VisualElement row = Listing(u.DisplayName, u.Description, meta, cost >= 0 ? session.FormatMoney(cost) : "--");
                VisualElement pips = UiBuild.Div(row.Q(className: "listing__main"), "pips");
                for (int p = 0; p < u.MaxLevel; p++) UiBuild.Div(pips, p < level ? "pip pip--on" : "pip");
                Button b = UiBuild.Btn(row, next != null ? "INSTALL" : "MAXED", () => session.RequestBuyUpgrade(u));
                b.SetEnabled(next != null && cost >= 0 && cost <= session.Money && SubDocked);
            }

            UiBuild.Text(body, $"Top speed {st.maxSpeed * 1.944f:0.0} kn  ·  thrust {st.engineThrust / 1000f:0} kN  ·  tank {st.fuelCapacity:0} L  ·  lamps {st.lightRange:0} m  ·  sonar {st.sonarRange:0} m", "hint mt-m");
            if (!SubDocked) UiBuild.Text(body, "The submarine is away: refits and repairs need it in the cradle.", "readout readout--small readout--warn mt-s");
        }

        // ------------------------------------------------------------------ expedition board

        private void BuildExpedition(GameSession session)
        {
            GameConfig config = session.Config;
            ExpeditionState s = session.State;

            UiBuild.Text(body, "DESTINATION", "caption");
            for (int i = 0; i < config.Maps.Count; i++)
            {
                MapDefinition map = config.Maps[i];
                if (map == null) continue;
                bool selected = map.Id == s.selectedMapId;
                string threat = new string('◆', Mathf.Clamp(map.ThreatLevel, 0, 5)) + new string('◇', Mathf.Clamp(5 - map.ThreatLevel, 0, 5));
                string meta = map.Unlocked ? $"{map.DistanceMeters:0} m out  ·  down to {map.MaxDepthMeters:0} m  ·  threat {threat}" : "Uncharted";
                VisualElement row = Listing(map.DisplayName, map.Description, meta, null);
                row.EnableInClassList("listing--selected", selected);
                row.EnableInClassList("listing--locked", !map.Unlocked);
                Button b = UiBuild.Btn(row, selected ? "PLOTTED" : "PLOT", () => session.RequestSelectMap(map));
                b.SetEnabled(map.Unlocked && !selected);
            }

            UiBuild.Text(body, "DIFFICULTY", "caption mt-m");
            VisualElement chips = UiBuild.Div(body, "row mt-s");
            DifficultyDefinition current = session.Difficulty;
            for (int i = 0; i < config.Difficulties.Count; i++)
            {
                DifficultyDefinition d = config.Difficulties[i];
                if (d == null) continue;
                Button chip = UiBuild.Btn(chips, d.DisplayName.ToUpperInvariant(), () => session.RequestSetDifficulty(d), "chip");
                chip.EnableInClassList("chip--on", d == current);
                chip.SetEnabled(!s.expeditionStarted || d == current);
            }

            if (current != null)
            {
                UiBuild.Text(body, current.Description, "hint mt-s");
                UiBuild.Text(body, $"Fuel cost x{current.FuelCostMultiplier:0.##}  ·  scrap value x{current.ScrapValueMultiplier:0.##}  ·  hull damage x{current.HullDamageMultiplier:0.##}  ·  refits x{current.UpgradeCostMultiplier:0.##}  ·  monster aggression {current.MonsterAggression:0.##}", "hint");
            }

            if (s.expeditionStarted) UiBuild.Text(body, "Difficulty is locked for this expedition.", "hint");

            MapDefinition target = session.SelectedMap;
            if (target != null && session.Stats.maxSpeed > 0f && config.SubmarineStats != null)
            {
                float cruise = session.Stats.maxSpeed * 0.75f;
                float seconds = target.DistanceMeters * 2f / Mathf.Max(0.5f, cruise);
                float burn = FuelModel.BurnRate(config.SubmarineStats, session.Stats, 0.75f, 0.2f);
                float need = burn * seconds;
                bool enough = s.subFuel >= need;
                UiBuild.Text(body, $"Round trip at cruise: about {need:0} L of fuel (tank holds {s.subFuel:0} L).",
                    enough ? "readout readout--small mt-m" : "readout readout--small readout--warn mt-m");
            }

            UiBuild.Text(body, "To launch: board through the airlock, take the helm and pull the clamp lever on the left of the console.", "hint mt-s");
        }

        // ------------------------------------------------------------------ shared

        private VisualElement Listing(string name, string description, string meta, string price)
        {
            VisualElement row = UiBuild.Div(body, "listing");
            VisualElement main = UiBuild.Div(row, "listing__main");
            UiBuild.Text(main, name, "listing__name");
            if (!string.IsNullOrEmpty(description)) UiBuild.Text(main, description, "listing__desc");
            if (!string.IsNullOrEmpty(meta)) UiBuild.Text(main, meta, "listing__meta");
            if (price != null) UiBuild.Text(row, price, "listing__price");
            return row;
        }
    }
}
