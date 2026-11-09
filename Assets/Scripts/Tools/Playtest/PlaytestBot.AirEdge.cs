#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 3, improvement pass 1: the air banks' edge cases on real input. The boat is placed beside the chapel's
    /// quay rather than sailed there (the air scenario sails it).
    /// <list type="bullet">
    /// <item>The pump at its edges: full banks offer no charge; short of money the charge buys what the money buys.</item>
    /// <item>A launch at empty takes the second hold, and the cabin is stale from the first seconds at sea; the wrist key
    /// does nothing at the helm.</item>
    /// <item>The airlock at empty: flooding puts the diver on the bail-out bottle, draining back into the stale cabin, and
    /// the bottle keeps what is left without refilling from empty banks.</item>
    /// <item>The recall with nobody in the water: the three blasts are heard aboard, and the horn doesn't repeat while
    /// nobody is out. Air again aboard refills the bottle.</item>
    /// <item>A blackout on the quay with a piece in hand: the wrist key does nothing carrying or blacked out; the piece
    /// falls at the feet; the tow shuts the hatch it finds open on the flooded airlock and takes the boat home, where the
    /// airlock drains; the diver wakes in the station and the sea is cleared.</item>
    /// <item>A launch below the reserve from the cabin's red release lever: the first pull warns of the air, the second
    /// launches (the milestone 3 follow-up, R1-10). Out of the cradle the recall's three blasts sound once; then empty, and a
    /// blackout at the helm under way: the seat is let go, and the tow comes.</item>
    /// <item>Quit and reload at empty with the diver on the bottle in the flooded airlock (D-134): in the cradle, the trip
    /// home burned, the banks still empty, the diver breathing free with a full bottle, the checklist's air step open and
    /// the launch warning up.</item>
    /// </list>
    /// Setting the banks (DebugSetAir), the funds, and running a diver's breathing forward (DebugAdvanceBreath, on the
    /// game's own rules) is test setup, as the other scenarios' teleports are.
    /// </summary>
    public partial class PlaytestBot
    {
        private IEnumerator AirEdgeScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            HelmDisplay dash = sub.GetComponent<HelmDisplay>();
            PilotSeat seat = sub.GetComponentInChildren<PilotSeat>(true);
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            StationTerminal pump = Terminal(TerminalKind.FuelPump);
            LaunchChecklist checklist = LaunchChecklist.Instance;
            if (!Check(airlock != null && valve != null && dash != null && seat != null && chapelRoot != null && chapel != null && board != null
                       && pump != null && checklist != null, "the boat's airlock, dash and helm, the chapel, the board, the pump and the checklist are there")) yield break;
            bool saved = !RuntimeFlags.DisablePersistence && !GameSession.DisablePersistence;
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            SubDoor inner = airlock.InnerDoor, hatch = airlock.OuterHatch;
            SubDoorHandle handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == inner);
            sub.RecallSounded += OnRecall;
            sub.BanksEmptied += OnBanksEmptied;
            SetGameView(1920, 1080);
            float t;

            // ---- 1. the pump at its edges
            yield return PlotChapel(board, chapel, config);
            int money0 = session.Money;
            yield return OpenTerminal(pump);
            Check(pump.PageText.Contains("BANKS CHARGED"), "with the banks full the pump offers no charge (BANKS CHARGED)");
            yield return Tap(Key.Digit6);
            yield return Wait(1.0f);
            Check(session.Money == money0 && sub.AirBar > 199.5f, "and key 6 charges nothing");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            sub.DebugSetAir(0.2f);
            session.State.money = 20;
            float air0 = session.State.subAir;
            yield return OpenTerminal(pump);
            Log("pump, $20 and 40 bar:\n" + pump.PageText);
            yield return Tap(Key.Digit6);
            yield return Wait(1.2f);
            float bought = session.State.subAir - air0;
            Check(session.Money <= 1 && Mathf.Abs(bought - 20f / session.Quotes.AirPricePerCubicMetre) < 1.2f,
                $"with $20 the charge to 200 bar buys what $20 buys ({bought:0.0} m3, {session.Money} left)");
            yield return Tap(Key.Digit6);
            yield return Wait(1.0f);
            Check(Mathf.Abs(session.State.subAir - air0 - bought) < 0.01f, "with nothing left it charges nothing more");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            session.State.money = money0;

            // ---- 2. a launch at empty: the second hold, then the stale cabin from the first seconds at sea
            sub.DebugSetAir(0f);
            yield return Wait(1.0f);
            Check(sub.LowAirForDive && !checklist.IsDone(LaunchChecklist.AirStep), "at empty the checklist's air step is open " + ChecklistState());
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("airedge sit");
            if (!Check(d.IsSeated, "seated at the helm")) yield break;
            Hold(Key.X);
            yield return Wait(0.8f);
            Check(!d.WristRaised && !d.Animation.WristUp, "at the helm, holding X leaves the forearm down");
            Release(Key.X);
            int heard = toasts.Count;
            yield return HoldFor(0.9f, Key.C);
            yield return Wait(0.5f);
            Check(sub.IsDocked && !sub.IsReleasePending && toasts.Skip(heard).Any(m => m.StartsWith("Air ")),
                "a launch at empty warns of the air first (toasts: " + string.Join(" | ", toasts.Skip(heard)) + ")");
            yield return Wait(0.3f);
            int empty0 = banksEmptied;
            heard = toasts.Count;
            yield return HoldFor(0.9f, Key.C);
            yield return WaitLaunched(sub);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, "the second hold launches her at empty")) yield break;
            yield return Wait(2.0f);
            Check(d.Breath.mode == BreathMode.Stale && d.Breath.stale > 0.5f, $"at sea at empty the cabin is stale from the first seconds ({d.Breath.mode}, {d.Breath.stale:0.0} s)");
            Check(banksEmptied == empty0 + 1 && toasts.Skip(heard).Any(m => m.StartsWith("The air banks are empty")),
                "out of the cradle at empty, the word is said once (pass 1, R1-10)");
            Check(dash.PageText.Contains("AIR EMPTY") || dash.PageText.Contains("AIR BANKS EMPTY"), "and the dash says the banks are empty");

            // ---- 3. the airlock at empty: flooding puts the diver on the bottle, draining back into the stale cabin
            RuinMarker marker = RuinMarker.ForSelectedMap();
            if (!Check(marker != null && marker.HasCollar, "the chapel's collar is there")) yield break;
            PlaceSub(rb, marker.MooredPosition + marker.MooredRotation * new Vector3(4f, 0f, 0f), marker.MooredRotation);
            yield return Wait(1.0f);
            yield return HoldFor(0.9f, Key.C);
            for (t = 0f; t < 16f && !sub.IsMoored; t += Time.deltaTime) yield return null;
            if (!Check(sub.IsMoored, "moored at the chapel's collar")) yield break;
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            yield return IntoAirlock(sub, inner, handle);
            float staleBefore = d.Breath.stale;
            yield return Press(valve, "flood");
            for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            yield return Wait(0.5f);
            Log($"  flooded at empty: {DiverState()}, breath {d.Breath.mode}, bottle {d.Breath.bottle:0.0} s, stale {d.Breath.stale:0.0} s (was {staleBefore:0.0})");
            Check(d.Breath.mode == BreathMode.Bottle && d.Breath.bottle < config.BottleSeconds, $"in the flooded airlock at empty: on the bail-out bottle ({d.Breath.mode}, {d.Breath.bottle:0.0} s)");
            yield return Wait(5f);
            yield return Press(valve, "drain");
            for (t = 0f; t < 16f && (airlock.Phase != AirlockPhase.Dry || d.Breath.mode != BreathMode.Stale); t += Time.deltaTime) yield return null;
            float kept = d.Breath.bottle;
            Log($"  drained at empty: {d.Breath.mode}, bottle {kept:0.0} s, stale {d.Breath.stale:0.0} s");
            Check(airlock.Phase == AirlockPhase.Dry && d.Breath.mode == BreathMode.Stale, $"drained, back in the stale cabin ({d.Breath.mode})");
            // Pass 1, R1-2 on real input (pass 2, R2-5: it was only logged): the dip didn't give the cabin's clock back.
            Check(d.Breath.stale >= staleBefore, $"the stale cabin's clock waited on the bottle, not reset ({staleBefore:0} s before the dip, {d.Breath.stale:0} s after)");
            Check(kept > 0f && kept < config.BottleSeconds - 3f, $"the bottle keeps what is left ({kept:0.0} s of {config.BottleSeconds:0})");
            yield return Wait(4f);
            Check(Mathf.Abs(d.Breath.bottle - kept) < 0.3f, $"and doesn't refill from empty banks ({d.Breath.bottle:0.0} s after 4 s aboard)");

            // ---- 4. the recall with nobody in the water: heard aboard, no repeat while nobody is out
            int recalls0 = recallSounds;
            heard = toasts.Count;
            sub.DebugSetAir(config.AirReserveFraction + 0.006f);
            for (t = 0f; t < 25f && recallSounds == recalls0; t += Time.deltaTime) yield return null;
            float hornAt = Time.time;
            Check(recallSounds == recalls0 + 1 && recallBlasts >= 3, $"the banks cross the reserve with the diver aboard: the recall's three blasts ({t:0.0} s)");
            yield return Wait(0.5f);
            Check(toasts.Skip(heard).Any(m => m.StartsWith("RECALL")), "heard aboard, with the subtitle");
            for (t = 0f; t < 12f && d.Breath.bottle < config.BottleSeconds - 0.1f; t += Time.deltaTime) yield return null;
            Check(d.Breath.mode == BreathMode.Free && d.Breath.bottle >= config.BottleSeconds - 0.1f,
                $"with air in the banks again the cabin is fresh and the bottle refills aboard ({d.Breath.bottle:0.0} s after {t:0.0} s)");
            sub.DebugSetAir(config.AirReserveFraction - 0.004f);
            while (Time.time - hornAt < config.RecallRepeatSeconds + 5f) yield return null;
            Check(recallSounds == recalls0 + 1, $"nobody in the water: no repeat in {config.RecallRepeatSeconds + 5f:0} s (horn {recallSounds - recalls0} time(s))");

            // ---- 5. out on the quay with a piece in hand; the blackout; the tow with the hatch open; waking
            yield return Press(valve, "flood");
            for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            yield return Press(hatch, "open the outer hatch");
            yield return Wait(1.8f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-2.3f, -0.8f, 0.3f)), 0.35f, 8f);
            Vector3 doorstep = sub.transform.TransformPoint(new Vector3(-3.75f, -0.8f, 0.3f));
            yield return WalkTo(doorstep + (doorstep - sub.transform.position).normalized * 1.2f, 0.4f, 10f);
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out on the quay in lead boots")) yield break;
            ItemDefinition kind = config.Items.FirstOrDefault(i => i != null && !i.TwoHanded && i.WorldPrefab != null && i.Id.Contains("chalice"))
                ?? config.Items.FirstOrDefault(i => i != null && !i.TwoHanded && i.WorldPrefab != null);
            Vector3 lay = d.Position + d.transform.forward * 1.1f + Vector3.up * 0.3f;
            session.ServerSpawnScrap(new CarriedItem(config.IndexOfItem(kind), 30), lay, Quaternion.identity);
            yield return Wait(1.2f);
            ScrapPickup laid = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Where(p => p != null && p.IsSpawned)
                .OrderBy(p => (p.transform.position - lay).sqrMagnitude).FirstOrDefault();
            if (laid != null)
            {
                yield return LookAtPoint(laid.transform.position);
                yield return Tap(Key.E);
                yield return Wait(0.9f);
            }

            if (!Check(d.Inventory.Count == 1, "a piece in hand on the quay")) yield break;
            Hold(Key.X);
            yield return Wait(0.8f);
            Check(!d.WristRaised && !d.Animation.WristUp, "with a piece in hand, holding X leaves the forearm down");
            Release(Key.X);
            Vector3 fellAt = d.Position;
            int dives0 = session.State.divesLeft, money1 = session.Money;
            sub.DebugSetAir(0f);
            for (t = 0f; t < 5f && d.Breath.mode != BreathMode.Bottle; t += Time.deltaTime) yield return null;
            d.DebugAdvanceBreath(BreathSource.Water, false, config.BottleSeconds + config.DrownSeconds - 3f);
            for (t = 0f; t < 8f && !d.IsDead; t += Time.deltaTime) yield return null;
            fellAt = d.Position;
            if (!Check(d.IsDead, $"the bottle and then the water: the diver blacks out on the quay ({d.Breath.mode})")) yield break;
            Hold(Key.X);
            yield return Wait(0.6f);
            Check(!d.WristRaised && !d.Animation.WristUp, "blacked out, holding X does nothing");
            Release(Key.X);
            ScrapPickup fallen = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Where(p => p != null && p.IsSpawned)
                .OrderBy(p => (p.transform.position - fellAt).sqrMagnitude).FirstOrDefault();
            Vector3 offset = fallen != null ? fallen.transform.position - fellAt : Vector3.one * 99f;
            Log($"  the piece fell {new Vector2(offset.x, offset.z).magnitude:0.00} m from the feet, {offset.y:+0.00;-0.00} m up");
            Check(d.Inventory.Count == 0 && fallen != null && new Vector2(offset.x, offset.z).magnitude < 1.5f && Mathf.Abs(offset.y) < 0.6f,
                "what the diver carried lies at their feet on the quay");
            for (t = 0f; t < 20f && !sub.IsDocked; t += Time.deltaTime) yield return null;
            Log($"  the tow: {SubState()}, the airlock {airlock.Phase}, the hatch {(hatch.TargetOpen ? "open" : "shut")}");
            Check(sub.IsDocked && session.Money < money1 && session.State.divesLeft == dives0 - 1,
                $"the whole crew down: the tow brought her home, charged ({money1} -> {session.Money}), and the dive counts");
            Check(!hatch.TargetOpen, "the tow shut the hatch it found open at the quay: she never moves with the sea door open (D-110)");
            for (t = 0f; t < 20f && airlock.Phase != AirlockPhase.Dry; t += Time.deltaTime) yield return null;
            Check(airlock.Phase == AirlockPhase.Dry, $"in the cradle the flooded airlock drains on the station's pumps ({airlock.Phase}, {t:0} s)");
            Check(inner.MayOpen(out string innerWhy), "and the inner door may open again (" + (innerWhy ?? "free") + ")");
            for (t = 0f; t < 40f && d.IsDead; t += Time.deltaTime) yield return null;
            Check(!d.IsDead && d.CurrentInterior == null && d.Breath.mode == BreathMode.Free, $"the diver wakes in the station ({t:0} s)");
            Check(ChapelLoot().Length == 0, "and the sea is cleared, the dropped piece with it");

            // ---- 6. a launch below the reserve sounds the recall once she is out (pass 2, R2-7); then empty, and a blackout at
            //         the helm under way: the seat is let go, and the tow comes
            yield return OpenTerminal(pump);
            yield return Tap(Key.Digit4);   // a full tank, so the only warning is the air's (pass 2, R2-5: it could launch on fumes)
            yield return Wait(1.2f);
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            sub.DebugSetAir(config.AirReserveFraction * 0.8f);
            recalls0 = recallSounds;
            int blasts0 = recallBlasts;
            // From the cabin's red release lever this time: it asks the helm's second confirmation too (the milestone 3
            // follow-up, R1-10: the lever launched short of air without a word).
            SubLever releaseLever = Lever(SubLever.Kind.Clamps);
            if (!Check(releaseLever != null, "the cabin's red release lever is there")) yield break;
            d.DebugTeleportIntoSubmarine(new Vector3(-1.05f, -0.8f, 8.25f));
            yield return Wait(0.6f);
            heard = toasts.Count;
            yield return Press(releaseLever, "the red release lever, below the reserve");
            yield return Wait(0.8f);
            Check(sub.IsDocked && !sub.IsReleasePending && toasts.Skip(heard).Any(m => m.StartsWith("Air ") && m.Contains("Pull the lever again")),
                "the red release lever warns of the air first (toasts: " + string.Join(" | ", toasts.Skip(heard)) + ")");
            yield return Press(releaseLever, "the red release lever again");
            yield return WaitLaunched(sub);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, $"the second pull launches her below the reserve ({sub.AirBar:0} bar)")) yield break;
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("airedge sit after the lever");
            if (!Check(d.IsSeated, "then at the helm")) yield break;
            for (t = 0f; t < 5f && recallSounds == recalls0; t += Time.deltaTime) yield return null;
            Check(recallSounds == recalls0 + 1 && recallBlasts - blasts0 == 3, $"out of the cradle below the reserve, the recall's three blasts sound once ({recallBlasts - blasts0} blasts)");
            yield return SailTo(new Vector3(0f, -12f, 40f), 10f, 4f, through: true);
            Check(recallSounds == recalls0 + 1, "and not again with nobody in the water");
            empty0 = banksEmptied;
            sub.DebugSetAir(0f);
            yield return Wait(1.0f);
            Check(banksEmptied == empty0 + 1, "the banks run dry: the word once");
            dives0 = session.State.divesLeft;
            money1 = session.Money;
            Hold(Key.W);
            yield return Wait(1.0f);
            d.DebugAdvanceBreath(BreathSource.Cabin, false, config.StaleGraceSeconds + config.StaleHarmSeconds - 4f);
            for (t = 0f; t < 10f && !d.IsDead; t += Time.deltaTime) yield return null;
            bool seatHeld = seat.IsOccupied;
            Release(Key.W);
            if (!Check(d.IsDead, $"the stale cabin's harm runs out at the helm: the pilot blacks out ({t:0.0} s)")) yield break;
            Check(!seatHeld && !d.IsSeated, "and lets go of the seat");
            for (t = 0f; t < 20f && !sub.IsDocked; t += Time.deltaTime) yield return null;
            Check(sub.IsDocked && session.Money < money1 && session.State.divesLeft == dives0 - 1, $"the tow brought her home ({money1} -> {session.Money})");
            for (t = 0f; t < 40f && d.IsDead; t += Time.deltaTime) yield return null;
            Check(!d.IsDead && !d.IsSeated && d.CurrentInterior == null, $"the pilot wakes in the station ({t:0} s)");
            sub.RecallSounded -= OnRecall;
            sub.BanksEmptied -= OnBanksEmptied;

            // ---- 7. quit and reload at empty, on the bottle in the flooded airlock (D-134)
            yield return OpenTerminal(pump);
            yield return Tap(Key.Digit4);
            yield return Wait(1.2f);
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            if (session.State.divesLeft <= 0)
            {
                Log("  audit day: no dive left to quit at sea");
                yield break;
            }

            yield return QuitLaunch("at empty");
            if (!quitReady) yield break;
            yield return QuitMoor();
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            airlock = sub.GetComponentInChildren<SubAirlock>(true);
            valve = sub.GetComponentInChildren<AirlockValve>(true);
            handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == airlock.InnerDoor);
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            yield return IntoAirlock(sub, airlock.InnerDoor, handle);
            yield return Press(valve, "flood");
            for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            yield return Wait(1.0f);
            if (!Check(DiverController.Local.Breath.mode == BreathMode.Bottle && !sub.HasAir, "at empty, on the bottle in the flooded airlock")) yield break;
            yield return QuitAndReload("on the bottle at empty", saved);
            if (!quitReady || !saved) yield break;
            sub = SubmarineVessel.Main;
            d = DiverController.Local;
            checklist = LaunchChecklist.Instance;
            yield return Wait(1.0f);
            // The resume must not refill the banks (0 isn't "unknown"); the diver's breath is a new session's, so it is only logged
            // (pass 2, R2-5: a check on it couldn't fail).
            Check(sub.Air < 0.01f, $"reloaded: the banks are still empty ({sub.AirBar:0} bar)");
            Log($"  reloaded: {d.Breath.mode}, bottle {d.Breath.bottle:0} s, distress {d.Breath.distress:0.00}");
            Check(sub.LowAirForDive && checklist != null && !checklist.IsDone(LaunchChecklist.AirStep), "reloaded: the checklist's air step is open and the helm will warn");
        }
    }
}
#endif
