#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 3 (GameplayLoop §6.1, §14 row 3): the air banks on real input, over two dives to the Sunken Chapel.
    /// <list type="bullet">
    /// <item>At the station: a new crew's banks start charged; low banks open the checklist's air step, warn on the dash
    /// and the reserve lamp, and the helm asks for a second hold; pump No. 2 charges them.</item>
    /// <item>Dive 1: the boat's draw in transit and a diver's at the quay; the recall horn at the reserve line (three
    /// blasts) and again a minute later; at empty the bail-out bottle, read on the raised wrist gauge; back aboard before
    /// it runs out, the stale cabin's headache (the tunnel, the laboured breathing); the boat still sails; the headache
    /// turns to harm, the blackout, the station's tow, and waking in the station.</item>
    /// <item>Dive 2: at empty, a diver who stays out drowns when the bottle runs dry, blacks out, and the tow comes for
    /// the boat.</item>
    /// </list>
    /// Setting the banks' level (DebugSetAir) is test setup, as the other scenarios' teleports are: everything it starts
    /// runs on the game's own clocks and the keys. With subgame.m3tag set it takes the milestone's shots into
    /// Docs/Milestones/M3_Screenshots/{tag}.
    /// </summary>
    public partial class PlaytestBot
    {
        private string m3Tag;
        private int recallSounds, recallBlasts, banksEmptied;

        private void OnRecall(int blasts)
        {
            recallSounds++;
            recallBlasts += blasts;
            Log($"HORN: {blasts} blast(s)");
        }

        private void OnBanksEmptied()
        {
            banksEmptied++;
            Log("BANKS EMPTY");
        }

        private IEnumerator AirScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            HelmDisplay dash = sub.GetComponent<HelmDisplay>();
            SubInstruments instruments = sub.GetComponentInChildren<SubInstruments>(true);
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            StationTerminal pump = Terminal(TerminalKind.FuelPump);
            LaunchChecklist checklist = LaunchChecklist.Instance;
            var effects = d.GetComponent<DiverAirEffects>();
            var wrist = d.GetComponent<DiverWristGauge>();
            if (!Check(airlock != null && valve != null && dash != null && instruments != null && chapelRoot != null && chapel != null && board != null && pump != null
                       && checklist != null, "the boat's airlock and dash, the chapel, the board, the pump and the checklist are there")) yield break;
            Check(effects != null && wrist != null && wrist.Gauge != null, "the diver has the air's effects and the wrist gauge strapped on");
            sub.RecallSounded += OnRecall;
            sub.BanksEmptied += OnBanksEmptied;
            sub.Impacted += OnImpact;
            assists = 0;
            SetGameView(1920, 1080);
            float capacity = sub.AirCapacity;
            Log($"banks: {capacity:0} m3; boat {config.AirBoatDraw} m3/min, diver {config.AirDiverDraw} m3/min x (1 + depth / {config.AirDepthScale} m); reserve {config.AirReserveFraction:P0}");

            // ---- 1. at the station: charged banks, and the checklist and the dash agree
            yield return PlotChapel(board, chapel, config);
            yield return OpenTerminal(pump);
            Log("pump:\n" + pump.PageText);
            Check(pump.PageText.Contains("BANKS") && pump.PageText.Contains("200 BAR"), "pump No. 2 shows the banks in bar and offers the charge");
            yield return Tap(Key.Digit4);
            yield return Wait(1.5f);
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            Check(Mathf.Abs(session.State.subAir - capacity) < 0.05f && sub.AirBar > 199.5f, $"a new crew's banks start charged ({sub.AirBar:0} bar)");
            Check(checklist.IsDone(LaunchChecklist.AirStep), "with the banks charged the checklist's step 3 (the air banks) is done " + ChecklistState());
            yield return Wait(0.6f);
            Log("dash, docked:\n" + dash.PageText);
            Check(dash.PageText.Contains("AIR 200 BAR") && dash.PageText.Contains("NEED"), "the dash's launch check sets AIR 200 BAR against what the dive needs");
            Check(instruments.HasAirGauge && instruments.AirNeedle > 0.95f, $"the dash's air gauge reads full ({instruments.AirNeedle:0.00})");
            Check(dash.LampLevel(4) < 0.1f, "the reserve lamp is dark with the banks charged");

            // ---- 2. banks too low for the dive: the step opens, the dash and the lamp warn, the helm wants a second hold
            sub.DebugSetAir(0.3f);
            yield return Wait(1.0f);
            Check(sub.LowAirForDive && !checklist.IsDone(LaunchChecklist.AirStep) && checklist.NextStep == LaunchChecklist.AirStep,
                $"at {sub.AirBar:0} bar (the dive needs {sub.DiveAirNeedBar:0}) step 3 opens and NEXT blinks on it " + ChecklistState());
            Check(dash.PageText.Contains("NEED") && dash.LampLevel(4) > 0.5f, "the dash's AIR row and the gauge's reserve lamp warn");
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("air sit");
            if (!Check(d.IsSeated, "seated at the helm")) yield break;
            int heard = toasts.Count;
            yield return HoldFor(0.9f, Key.C);
            yield return Wait(0.5f);
            Check(sub.IsDocked && !sub.IsReleasePending && toasts.Skip(heard).Any(m => m.StartsWith("Air ") && m.Contains("need")),
                "holding C with the banks short warns of the air first and leaves the clamps on (toasts: " + string.Join(" | ", toasts.Skip(heard)) + ")");
            yield return Tap(Key.E);
            yield return Wait(0.8f);
            int money0 = session.Money;
            float charge = capacity - session.State.subAir;
            int quote = session.Quotes.QuoteAir(charge);
            string slip = null;
            System.Action<GameSession.Slip> onSlip = s => slip = s.Label;
            GameSession.SlipPrinted += onSlip;
            yield return OpenTerminal(pump);
            Log("pump, banks low:\n" + pump.PageText);
            yield return Tap(Key.Digit6);
            yield return Wait(1.5f);
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            GameSession.SlipPrinted -= onSlip;
            Check(sub.AirBar > 199.5f && session.Money == money0 - quote, $"key 6 at the pump charges the banks to 200 bar for {session.FormatMoney(quote)} ({money0} -> {session.Money})");
            Check(Mathf.Abs(quote - Mathf.RoundToInt(charge * config.AirPricePerCubicMetre)) <= 1, $"at {config.AirPricePerCubicMetre:0.00} a cubic metre ({charge:0} m3)");
            Check(checklist.IsDone(LaunchChecklist.AirStep), "charged, step 3 is done again " + ChecklistState());
            // This charge's own slip (pass 1, R1-6: the fuel's slip printed a few seconds earlier still hung there).
            Check(slip != null && slip.StartsWith("COMPRESSED AIR"), $"and the pump printed its receipt ('{slip}')");

            // ---- 3. dive 1: launch, and the boat's own draw on the way out
            yield return LaunchFromCradle(sub, d);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, "launched for the chapel")) yield break;
            float a0 = session.State.subAir, t0 = Time.time;
            RouteLights line = FindObjectsByType<RouteLights>(FindObjectsInactive.Include).FirstOrDefault(l => l.Map == chapel);
            Vector3 laneEnd = new Vector3(0f, -12f, 40f);
            yield return SailTo(laneEnd, 10f, 4f, through: true);
            float transitDraw = (a0 - session.State.subAir) / (Time.time - t0) * 60f;
            Log($"transit draw: {transitDraw:0.00} m3/min over {Time.time - t0:0} s (the boat's {config.AirBoatDraw})");
            Check(Mathf.Abs(transitDraw - config.AirBoatDraw) < 0.25f, $"in transit only the boat draws ({transitDraw:0.00} m3/min, the pilot aboard breathing her air)");
            yield return SailToCollarAndMoor(sub, line, laneEnd, chapel);
            if (!Check(sub.IsMoored, "moored at the chapel's collar")) yield break;

            // ---- 4. lock out onto the quay: a diver in the water draws by depth
            Vector3 doorstep = Vector3.zero;
            yield return LockOutOntoTheQuay(sub, d, airlock, valve, s => doorstep = s);
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out on the quay in lead boots")) yield break;
            float depth = WaterWorld.Instance.DepthAt(d.Position + Vector3.up * 1.2f);
            a0 = session.State.subAir;
            t0 = Time.time;
            yield return Wait(15f);
            float siteDraw = (a0 - session.State.subAir) / (Time.time - t0) * 60f;
            float expected = config.AirBoatDraw + AirModel.DiverDraw(config, depth);
            Log($"draw with a diver out at {depth:0} m: {siteDraw:0.00} m3/min (the model: {expected:0.00})");
            Check(Mathf.Abs(siteDraw - expected) < 0.2f, $"with a diver in the water at {depth:0} m the banks draw {siteDraw:0.00} m3/min ({expected:0.00} expected)");
            Check(d.Breath.mode == BreathMode.Free && d.Breath.bottle > config.BottleSeconds - 0.5f, "on the banks: breathing free, the bottle untouched");

            // ---- 5. the recall horn at the reserve line, and again a minute later while the diver is still out
            sub.DebugSetAir(config.AirReserveFraction + 0.008f);
            int recalls0 = recallSounds;
            heard = toasts.Count;
            float t = 0f;
            while (t < 25f && recallSounds == recalls0)
            {
                yield return null;
                t += Time.deltaTime;
            }

            float hornAt = Time.time;
            Check(recallSounds == recalls0 + 1 && recallBlasts >= 3, $"crossing the reserve line sounds the recall horn: three blasts ({t:0.0} s after 51 bar)");
            yield return Wait(0.5f);
            Check(toasts.Skip(heard).Any(m => m.StartsWith("RECALL")), "and the subtitle says what it means");
            yield return LookAtPoint(sub.transform.position + Vector3.up * 2f);
            yield return M3Shot("01_recall_at_the_quay");
            Check(sub.AirAtReserve && dash.LampLevel(4) > 0.5f, "the gauge's reserve lamp is lit");
            Check(Mathf.Abs(instruments.AirNeedle - sub.Air01) < 0.05f, $"the air gauge's needle reads the banks ({instruments.AirNeedle:0.00} against {sub.Air01:0.00})");
            Check(dash.PageText.Contains("RESERVE"), "the dash's moored page says RESERVE");
            sub.DebugSetAir(config.AirReserveFraction - 0.002f);   // keep it above empty for the minute
            int blasts0 = recallBlasts;
            while (Time.time - hornAt < config.RecallRepeatSeconds + 6f && recallSounds == recalls0 + 1) yield return null;
            float gap = Time.time - hornAt;
            // A minute, one blast (pass 1, R1-6: the gap was only logged, so a horn that sounded again at once passed).
            Check(recallSounds == recalls0 + 2 && Mathf.Abs(gap - config.RecallRepeatSeconds) < 5f && recallBlasts - blasts0 == 1,
                $"with the diver still out the horn sounds again a minute later, once ({gap:0} s, {recallBlasts - blasts0} blast)");

            // ---- 6. empty: the bail-out bottle, read on the raised wrist gauge
            sub.DebugSetAir(0.004f);
            int empty0 = banksEmptied;
            heard = toasts.Count;
            t = 0f;
            while (t < 15f && banksEmptied == empty0)
            {
                yield return null;
                t += Time.deltaTime;
            }

            yield return Wait(1.2f);
            float onBottleAt = Time.time - 1.2f;
            Check(banksEmptied == empty0 + 1 && !sub.HasAir, $"the banks run dry ({t:0.0} s)");
            Check(d.Breath.mode == BreathMode.Bottle, $"in the water at empty: on the bail-out bottle ({d.Breath.mode}, {d.Breath.bottle:0} s left)");
            Check(toasts.Skip(heard).Any(m => m.Contains("bail-out bottle")), "the subtitle says so");
            Check(BreathingAudio.Lead == "bottle", $"the helmet's breathing is the bottle's ({BreathingAudio.Lead})");
            Check(sub.AirBar < 0.5f && instruments.AirNeedle < 0.05f, "the gauge reads empty");
            // Raise the wrist and read it.
            yield return LookAtPoint(d.CameraTransform.position + d.transform.forward * 3f - Vector3.up * 0.6f);
            yield return RaiseWrist(d);
            Check(d.Animation.WristUp && d.Animation.ArmsVisible, "holding X raises the left forearm into view");
            float needle = wrist.Needle;
            Check(needle < 1f && needle > 0.6f && Mathf.Abs(needle - d.Breath.bottle / config.BottleSeconds) < 0.06f,
                $"the wrist gauge reads the bottle ({needle:0.00} of full, {d.Breath.bottle:0} s left)");
            if (!string.IsNullOrEmpty(m3Tag)) yield return M3Shot("02_wrist_gauge_on_the_bottle");
            yield return WristReport(d, wrist);
            Release(Key.X);
            yield return Wait(0.6f);
            Check(!d.Animation.WristUp, "letting go lowers it");

            // ---- 7. back aboard before the bottle runs out: the stale cabin
            yield return LockIn(sub, d, airlock, valve, doorstep);
            float bottleLeft = d.Breath.bottle;
            Log($"aboard and dry {Time.time - onBottleAt:0} s after the banks ran dry: {d.Breath.mode}, bottle {bottleLeft:0.0} s");
            Check(d.Breath.mode == BreathMode.Stale && bottleLeft > 0f, $"aboard and dry at empty the cabin is stale ({d.Breath.mode}); the bottle kept {bottleLeft:0} s");
            yield return Wait(20f);
            Log($"stale cabin after 20 s: narrowing {effects.Narrowing:0.00}, breathing {BreathingAudio.Lead}, stale {d.Breath.stale:0} s, distress {d.Breath.distress:0.00}");
            Check(effects.Narrowing > 0.04f && effects.Narrowing < 0.35f, $"the headache narrows the vision a little ({effects.Narrowing:0.00})");
            Check(BreathingAudio.Lead == "labored", $"and the breathing labours ({BreathingAudio.Lead})");
            Check(d.Breath.distress < 0.01f, "but no harm yet");
            yield return M3Shot("03_stale_cabin");

            // ---- 8. the boat can still sail
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 1.6f)), 0.45f, 10f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 10f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 6.9f)), 0.4f, 10f);
            yield return TrySit("air sit stale");
            if (!Check(d.IsSeated, "at the helm in the stale cabin")) yield break;
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            t = 0f;
            while (t < 12f && sub.IsHeldByCollar)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Check(!sub.IsHeldByCollar, $"with the banks empty the anchor still comes up ({t:0.0} s)");
            Vector3 p0 = sub.transform.position;
            float fuel0 = session.State.subFuel;
            yield return SailLine(sub.transform.position, sub.transform.position + sub.transform.forward * 30f + Vector3.up * 2f, 2f, 99f, 6f, 12f);
            Check(Vector3.Distance(p0, sub.transform.position) > 5f && session.State.subFuel < fuel0, $"and she sails ({Vector3.Distance(p0, sub.transform.position):0} m on the helm keys)");
            Log("dash in the stale cabin:\n" + dash.PageText);
            // EMPTY, and the lamp blinking (3 Hz through the filament's 0.3 s cooling: it swings 0.44 to 1) within a second and
            // a half (pass 1, R1-6: every page has "AIR" on it now, and the lamp is lit steady at the reserve too).
            float lampHigh = 0f, lampLow = 1f;
            for (t = 0f; t < 1.5f; t += Time.deltaTime)
            {
                lampHigh = Mathf.Max(lampHigh, dash.LampLevel(4));
                lampLow = Mathf.Min(lampLow, dash.LampLevel(4));
                yield return null;
            }

            Check(dash.PageText.Contains("EMPTY") && lampHigh > 0.8f && lampHigh - lampLow > 0.3f,
                $"the dash reads the banks empty, the reserve lamp blinking (between {lampLow:0.00} and {lampHigh:0.00})");

            // ---- 9. the headache turns to harm, the blackout, the station's tow, waking in the station
            int dives0 = session.State.divesLeft, money1 = session.Money;
            t = 0f;
            while (t < 120f && d.Breath.stale < config.StaleGraceSeconds + 8f)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Check(d.Breath.distress > 0.02f, $"after {config.StaleGraceSeconds:0} s the stale cabin does harm (distress {d.Breath.distress:0.00} at {d.Breath.stale:0} s)");
            t = 0f;
            bool harmShot = false;
            while (t < config.StaleHarmSeconds + 20f && !d.IsDead)
            {
                // Halfway through the harm, the milestone's shot of what a stale cabin looks like (pass 1: the shot 20 s
                // in showed hardly any narrowing).
                if (!harmShot && d.Breath.distress >= 0.5f)
                {
                    harmShot = true;
                    Log($"stale cabin halfway through the harm: narrowing {effects.Narrowing:0.00}, distress {d.Breath.distress:0.00}");
                    yield return M3Shot("03b_stale_cabin_harm");
                }

                yield return null;
                t += Time.deltaTime;
            }

            float wokeWait = 0f;
            Log($"blackout after {d.Breath.stale:0} s stale: {DiverState()}");
            Check(d.IsDead && d.Breath.BlackedOut, $"the harm fills the distress meter and the diver blacks out ({t:0} s of harm)");
            yield return Wait(1.5f);
            Check(effects.Black > 0.9f, $"the view goes black ({effects.Black:0.00})");
            while (wokeWait < 40f && d.IsDead)
            {
                yield return null;
                wokeWait += Time.deltaTime;
            }

            Log($"woke after {wokeWait:0} s: {DiverState()} / {SubState()}");
            Check(sub.IsDocked, "the whole crew down at sea: the station's tow brought her home");
            Check(session.Money < money1, $"and charged the tow ({money1} -> {session.Money})");
            Check(session.State.divesLeft == dives0 - 1 && !session.State.expeditionStarted, $"the dive counts ({dives0} -> {session.State.divesLeft} left)");
            Check(!d.IsDead && d.CurrentInterior == null && !d.IsSeated && d.Breath.mode == BreathMode.Free && d.Breath.distress < 0.01f,
                "the diver wakes in the station, breathing free");
            Check(toasts.Any(m => m.StartsWith("You came to at Hadal Rest")), "and is told how they got there");
            yield return Wait(2.5f);
            Check(effects.Black < 0.1f, $"the view comes back ({effects.Black:0.00})");

            // ---- 10. dive 2: a diver who stays out at empty drowns when the bottle runs dry
            yield return OpenTerminal(pump);
            yield return Tap(Key.Digit4);
            yield return Wait(1.2f);
            yield return Tap(Key.Digit6);
            yield return Wait(1.2f);
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            Check(sub.AirBar > 199.5f && !sub.LowFuelForTrip, "tank filled and banks charged for dive 2");
            yield return LaunchFromCradle(sub, d);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, "launched for dive 2")) yield break;
            yield return SailTo(laneEnd, 10f, 4f, through: true);
            yield return SailToCollarAndMoor(sub, line, laneEnd, chapel);
            if (!Check(sub.IsMoored, "moored again")) yield break;
            yield return LockOutOntoTheQuay(sub, d, airlock, valve, s => doorstep = s);
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out on the quay again")) yield break;
            dives0 = session.State.divesLeft;
            money1 = session.Money;
            sub.DebugSetAir(0.004f);
            t = 0f;
            while (t < 15f && d.Breath.mode != BreathMode.Bottle)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Check(d.Breath.mode == BreathMode.Bottle, "empty again: on the bottle");
            float bottleStart = Time.time;
            while (Time.time - bottleStart < config.BottleSeconds + 5f && d.Breath.mode != BreathMode.Drowning) yield return null;
            float bottleLasted = Time.time - bottleStart;
            Check(d.Breath.mode == BreathMode.Drowning && Mathf.Abs(bottleLasted - config.BottleSeconds) < 2f, $"the bottle lasts {bottleLasted:0} s, then nothing ({d.Breath.mode})");
            yield return Wait(config.DrownSeconds * 0.6f);
            Check(effects.Narrowing > 0.5f && BreathingAudio.Lead == "labored", $"drowning closes the vision ({effects.Narrowing:0.00}) and the breath labours ({BreathingAudio.Lead})");
            yield return M3Shot("04_drowning");
            t = 0f;
            while (t < config.DrownSeconds + 5f && !d.IsDead)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Check(d.IsDead, $"{config.DrownSeconds:0} s without air: the diver blacks out ({Time.time - bottleStart - config.BottleSeconds:0} s after the bottle)");
            wokeWait = 0f;
            while (wokeWait < 40f && d.IsDead)
            {
                yield return null;
                wokeWait += Time.deltaTime;
            }

            Check(sub.IsDocked && session.Money < money1 && session.State.divesLeft == dives0 - 1, $"the whole crew down: the tow brought the boat home, charged ({money1} -> {session.Money}), and the dive counts");
            Check(!d.IsDead && d.CurrentInterior == null, $"the diver wakes in the station ({wokeWait:0} s)");
            Check(ChapelLoot().Length == 0, "the sea is cleared");
            Log($"impacts {impacts}, nav assists {assists}; horn {recallSounds} times, banks emptied {banksEmptied} times");
            sub.RecallSounded -= OnRecall;
            sub.BanksEmptied -= OnBanksEmptied;
            sub.Impacted -= OnImpact;
        }

        /// <summary>The wrist gauge on its own, in the station: hold X, check it is in view and facing the eye, and (with
        /// subgame.m3tag) take the shot. Twenty seconds, for judging the strap and the dial without a dive.</summary>
        private IEnumerator WristScenario()
        {
            DiverController d = DiverController.Local;
            var wrist = d.GetComponent<DiverWristGauge>();
            if (!Check(wrist != null && wrist.Gauge != null, "the wrist gauge is strapped on")) yield break;
            StationTerminal pump = Terminal(TerminalKind.FuelPump);
            Vector3 at = pump != null ? pump.transform.position + pump.transform.forward * 2.2f : d.Position;
            at.y = 0.02f;
            d.DebugTeleportWorld(at, at + Vector3.forward * 4f);
            yield return Wait(0.8f);
            yield return RaiseWrist(d);
            Check(d.Animation.WristUp && d.Animation.ArmsVisible, "holding X raises the left forearm into view");
            Check(wrist.Needle > 0.97f, $"in the station the bottle reads full ({wrist.Needle:0.00})");
            yield return WristReport(d, wrist);
            // The dial reads upright: its 12 o'clock (the gauge's +Y) points up the screen, its face toward the eye.
            Camera eye = d.PlayerCamera;
            Vector3 up = eye.transform.InverseTransformDirection(wrist.Gauge.up);
            Log($"  the dial's 12 o'clock on screen: ({up.x:0.00}, {up.y:0.00}, {up.z:0.00}) in the view's frame");
            Check(up.y > 0.3f, "the dial reads upright: 12 o'clock up the screen");
            yield return M3Shot("02b_wrist_gauge_in_the_station");
            // Raised, as a crewmate sees it from in front (pass 2: the strap had only been judged in first person).
            if (!string.IsNullOrEmpty(m3Tag))
                yield return ThirdPersonShot("wrist_3p_raised", d.transform, new Vector3(0.15f, 1.35f, 0.75f), new Vector3(0.05f, 1.15f, 0.1f), M3Path("02c_wrist_gauge_raised_others_view"));
            Release(Key.X);
            yield return Wait(1.2f);
            if (string.IsNullOrEmpty(m3Tag)) yield break;
            // The arm at the side, as everyone else sees it most of the time: face on to the dial, and along the forearm to
            // see the strap round the sleeve.
            yield return ThirdPersonShot("wrist_3p_down", wrist.Gauge, new Vector3(0f, 0.04f, 0.42f), Vector3.zero, M3Path("02d_wrist_gauge_arm_down_others_view"));
            yield return ThirdPersonShot("wrist_3p_strap", wrist.Gauge, new Vector3(0.30f, 0.06f, 0.16f), new Vector3(0f, 0f, -0.04f), M3Path("02e_wrist_gauge_strap_others_view"));
        }

        /// <summary>A milestone 3 shot's path (subgame.m3tag set), or null.</summary>
        private string M3Path(string name)
        {
            if (string.IsNullOrEmpty(m3Tag)) return null;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Milestones", "M3_Screenshots", m3Tag);
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, name + ".jpg");
        }

        // ------------------------------------------------------------------ air helpers

        private IEnumerator PlotChapel(StationTerminal board, MapDefinition chapel, GameConfig config)
        {
            GameSession session = GameSession.Instance;
            yield return OpenTerminal(board);
            if (session.SelectedMap != chapel)
            {
                int index = 0;
                while (index < config.Maps.Count && config.Maps[index] != chapel) index++;
                yield return Tap(Key.Digit1 + index);
                yield return Wait(0.6f);
            }

            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            Check(session.SelectedMap == chapel, "the chapel is plotted");
        }

        /// <summary>Aboard, at the helm, a held C (twice when the first is a warning).</summary>
        private IEnumerator LaunchFromCradle(SubmarineVessel sub, DiverController d)
        {
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("air launch sit");
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                Log("first hold was a warning; holding again");
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
        }

        /// <summary>The chapel bot's way in: along the route lights, the run-in beside the quay at walking pace, C to moor.</summary>
        private IEnumerator SailToCollarAndMoor(SubmarineVessel sub, RouteLights line, Vector3 laneEnd, MapDefinition chapel)
        {
            RuinMarker marker = RuinMarker.ForSelectedMap();
            if (line == null || marker == null) yield break;
            Vector3 lastLamp = line.LampPosition(line.LampCount - 1) + Vector3.up * 10f;
            yield return SailAlongLamps(line, laneEnd, true);
            Vector3 alongside = marker.MooredPosition + marker.MooredRotation * new Vector3(6.5f, 0f, 0f);
            yield return SailLine(lastLamp, Vector3.Lerp(lastLamp, alongside, 0.45f), 3f, 99f, 4f);
            yield return SailLine(lastLamp, alongside, 2.2f, 0.8f, 4f);
            yield return Wait(1.0f);
            Check(sub.InCollarWindow, "in the collar's window");
            yield return HoldFor(0.9f, Key.C);
            float t = 0f;
            while (t < 16f && !sub.IsMoored)
            {
                yield return null;
                t += Time.deltaTime;
            }
        }

        /// <summary>Leave the helm, shut the inner door, flood, open the hatch and step onto the quay (the chapel bot's way).</summary>
        private IEnumerator LockOutOntoTheQuay(SubmarineVessel sub, DiverController d, SubAirlock airlock, AirlockValve valve, System.Action<Vector3> doorstepOut)
        {
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            SubDoor inner = airlock.InnerDoor, hatch = airlock.OuterHatch;
            SubDoorHandle handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == inner);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 4.6f)), 0.45f, 12f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.82f, -0.8f, 0.3f)), 0.4f, 12f);
            if (!inner.TargetOpen)
            {
                yield return Press(inner, "open the inner door");
                yield return Wait(1.6f);
            }

            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.5f, -0.8f, 0.3f)), 0.3f, 8f);
            yield return Press(handle, "shut the inner door from inside the airlock");
            yield return Wait(1.6f);
            yield return Press(valve, "turn the flood valve");
            float t = 0f;
            while (t < 16f && airlock.Phase != AirlockPhase.Flooded)
            {
                yield return null;
                t += Time.deltaTime;
            }

            yield return Press(hatch, "open the outer hatch");
            yield return Wait(1.8f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-2.3f, -0.8f, 0.3f)), 0.35f, 8f);
            Vector3 doorstep = sub.transform.TransformPoint(new Vector3(-3.75f, -0.8f, 0.3f));
            doorstepOut(doorstep);
            yield return WalkTo(doorstep + (doorstep - sub.transform.position).normalized * 1.2f, 0.4f, 10f);
            Log("on the quay: " + DiverState());
        }

        /// <summary>Back through the hatch, shut it, drain, open the inner door and step into the cabin.</summary>
        private IEnumerator LockIn(SubmarineVessel sub, DiverController d, SubAirlock airlock, AirlockValve valve, Vector3 doorstep)
        {
            SubDoor inner = airlock.InnerDoor, hatch = airlock.OuterHatch;
            SubDoorHandle handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == inner);
            yield return WalkTo(doorstep, 0.4f, 20f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.2f, -0.8f, 0.3f)), 0.4f, 12f);
            SubLever hatchLever = Lever(SubLever.Kind.Hatch);
            yield return Press(hatchLever != null ? (Component)hatchLever : OpenLeaf(hatch), "shut the outer hatch", hatch);
            yield return Wait(1.8f);
            yield return Press(valve, "turn the valve to drain");
            float t = 0f;
            while (t < 14f && airlock.Phase != AirlockPhase.Dry)
            {
                yield return null;
                t += Time.deltaTime;
            }

            yield return Wait(0.5f);
            yield return Press(handle, "open the inner door");
            yield return Wait(1.6f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 0.3f)), 0.4f, 8f);
            Log("aboard: " + DiverState());
        }

        /// <summary>Holds X until the forearm is up (3 s at most), then lets the pose and the view's glance settle. When it
        /// doesn't come up, logs what the raise depends on: the PlayMode suite once saw it stay down (milestone 3).</summary>
        private IEnumerator RaiseWrist(DiverController d)
        {
            Hold(Key.X);
            float t = 0f;
            while (t < 3f && !(d.Animation.WristUp && d.Animation.ArmsVisible))
            {
                yield return null;
                t += Time.deltaTime;
            }

            if (d.Animation.WristUp && d.Animation.ArmsVisible)
            {
                Log($"  the forearm came up in {t:0.00} s");
                yield return Wait(0.9f);
                yield break;
            }

            DiverInput controls = d.Controls;
            Log($"  the forearm stayed down: raised={d.WristRaised} held={(controls != null && controls.WristHeld)} " +
                $"blocked={UIState.InputBlocked} seated={d.IsSeated} dead={d.IsDead} " +
                $"items={(d.Inventory != null ? d.Inventory.Count : -1)} animator up={d.Animation.WristUp} " +
                $"params={d.Animation.WristParams} arms={d.Animation.ArmsVisible} {DiverState()}");
        }

        /// <summary>Where the raised wrist gauge sits in the view (evidence for the strap's fit).</summary>
        private IEnumerator WristReport(DiverController d, DiverWristGauge wrist)
        {
            yield return null;
            Camera eye = d.PlayerCamera;
            if (eye == null || wrist.Gauge == null) yield break;
            Vector3 vp = eye.WorldToViewportPoint(wrist.Gauge.position);
            Vector3 toEye = eye.transform.position - wrist.Gauge.position, along = wrist.Gauge.right;   // the model's X: up the forearm
            float facing = Vector3.Angle(wrist.Gauge.forward, toEye);
            // How far round the forearm the dial would have to sit to face the eye squarely, in this pose (+: about the forearm's
            // axis pointing up the arm, by the left-hand rule): the evidence for DiverWristGauge's dial roll.
            float roll = Vector3.SignedAngle(Vector3.ProjectOnPlane(wrist.Gauge.forward, along), Vector3.ProjectOnPlane(toEye, along), along);
            Log($"  wrist gauge in view: viewport ({vp.x:0.00}, {vp.y:0.00}, {vp.z:0.00} m), its face {facing:0} deg off the eye " +
                $"({roll:+0;-0} deg round the forearm would face it squarely; the dial's roll is {wrist.DialRoll:+0;-0;0} deg)");
            Check(vp.z > 0.1f && vp.x > 0f && vp.x < 1f && vp.y > 0f && vp.y < 1f, "the raised wrist gauge is in view");
            StrapFitReport(wrist);
        }

        /// <summary>
        /// The strap's fit, in the pose of the moment, from each skinned mesh baked: how the surface stands against the strap's
        /// inner face round the band. The strap is a band about the gauntlet's axis (the gauge's X), the case on top (+Z), its
        /// inner radius the gauge's StrapRadius at the middle, tapering with the cone (StrapTaper). The surface is sampled across
        /// every triangle near the band, not only at its vertices: the gauntlet's cone has vertices only at its two rims (the
        /// milestone 3 follow-up). Logged per mesh by 15° of the band (0 = under the case, + toward the little finger): the gap
        /// from the outermost surface to the strap, in mm (model units); negative, the surface stands through the band.
        /// </summary>
        private void StrapFitReport(DiverWristGauge wrist, float halfWidth = 0.011f)
        {
            Transform g = wrist.Gauge;
            if (g == null) return;
            float strapRadius = wrist.StrapRadius, taper = DiverWristGauge.StrapTaper;
            var mesh = new Mesh();
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            bool armsMeasured = false;
            foreach (SkinnedMeshRenderer smr in wrist.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                smr.BakeMesh(mesh, true);
                Matrix4x4 toGauge = g.worldToLocalMatrix * Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                mesh.GetVertices(vertices);
                var local = new Vector3[vertices.Count];
                for (int i = 0; i < local.Length; i++) local[i] = toGauge.MultiplyPoint3x4(vertices[i]);
                var outer = new float[15];   // per bin: the outermost surface's radius less the strap's there
                for (int i = 0; i < outer.Length; i++) outer[i] = float.NegativeInfinity;
                int samples = 0;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    mesh.GetTriangles(triangles, s);
                    for (int k = 0; k < triangles.Count; k += 3)
                    {
                        Vector3 a = local[triangles[k]], b = local[triangles[k + 1]], c = local[triangles[k + 2]];
                        if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > halfWidth || Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < -halfWidth) continue;
                        if (Far(a) && Far(b) && Far(c)) continue;
                        const int n = 10;
                        for (int u = 0; u <= n; u++)
                        {
                            for (int v = 0; u + v <= n; v++)
                            {
                                Vector3 p = a + (b - a) * (u / (float)n) + (c - a) * (v / (float)n);
                                if (Mathf.Abs(p.x) > halfWidth) continue;
                                float y = p.y, z = p.z + strapRadius, r = Mathf.Sqrt(y * y + z * z);
                                if (r > strapRadius * 2f) continue;
                                int bin = Mathf.RoundToInt((Mathf.Atan2(y, z) * Mathf.Rad2Deg + 105f) / 15f);
                                if (bin < 0 || bin >= outer.Length) continue;
                                outer[bin] = Mathf.Max(outer[bin], r - (strapRadius + taper * p.x));
                                samples++;
                            }
                        }
                    }
                }

                if (samples == 0) continue;
                bool any(float o) => !float.IsNegativeInfinity(o);
                Log($"  strap fit on {smr.name} ({samples} surface samples in the band, {(smr.enabled ? "drawn" : "hidden")}), the gap to the strap by angle " +
                    $"(the strap {strapRadius * 1000f:0.0} mm at its middle, model units): " +
                    string.Join(" ", outer.Select((o, i) => $"{i * 15 - 105:+0;-0}:{(any(o) ? (-o * 1000f).ToString("0.0") : "-")}")));
                if (!smr.name.Contains("ArmsFP")) continue;
                armsMeasured = true;
                // The first-person arms are what the owner reads it on (the body's own mesh has the chest in the band's slab in this
                // pose): nothing under the band may stand through the strap, and the strap must sit on the gauntlet all round its arc.
                float[] gaps = outer.Where(any).Select(o => -o).ToArray();
                float closest = gaps.Min(), widest = gaps.Max();
                Check(closest > 0f, $"the strap clears the gauntlet under its band (the closest {closest * 1000f:0.00} mm, model units)");
                Check(widest < 0.0025f, $"the strap sits on the gauntlet all round its band (gaps {closest * 1000f:0.0} to {widest * 1000f:0.0} mm, model units)");
            }

            // Pass 2, R2-5: with nothing measured under the band the checks above were skipped without a word.
            Check(armsMeasured, "the first-person arms were measured under the strap");
            Destroy(mesh);

            bool Far(Vector3 p) => p.y * p.y + (p.z + strapRadius) * (p.z + strapRadius) > 4f * strapRadius * strapRadius;
        }

        private IEnumerator M3Shot(string name)
        {
            if (string.IsNullOrEmpty(m3Tag)) yield break;
            yield return Wait(0.3f);
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Milestones", "M3_Screenshots", m3Tag);
            Directory.CreateDirectory(dir);
            yield return ShotTo(Path.Combine(dir, name + ".jpg"));
        }
    }
}
#endif
