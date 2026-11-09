#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace SubGame.Playtest
{
    /// <summary>
    /// Milestone 2's quit and reload (improvement pass 2), in three states of a dive to the chapel: under way at the helm,
    /// halfway through the lockout at the collar, and moored with the airlock flooded, the hatch open and the diver out on
    /// the quay with scrap in hand. The quit is the in-process one the PlayMode tests use between tests: the network shuts
    /// down (the session saves as it despawns, as on a quit to the desktop), the scene loads again and the bootstrap opens a
    /// new solo session, which loads the save. Each reload must resume as coming home does (D-73, D-97, D-134): in the
    /// cradle, the dive used, the trip home from the ruin burned (its fuel and the boat's air; no fee while the tank covers
    /// it), the hold kept, the hands empty (R1-8), the airlock as every expedition starts and nothing at sea; and the next
    /// launch rolls the ruin again. With persistence off (the PlayMode suite) a reload is a new expedition, so only the
    /// reset is checked. Milestone 3 adds three states: in the cradle's grip, deep in a stale cabin, and a killed process
    /// under way (no closing save: the resume reads the save written at sea every 10 s).
    /// </summary>
    public partial class PlaytestBot
    {
        private bool quitReady;

        private IEnumerator ChapelQuitScenario()
        {
            bool saved = !RuntimeFlags.DisablePersistence && !GameSession.DisablePersistence;
            if (!saved) Log("  persistence is off: each reload starts a new expedition, so only the reset is checked");
            SetGameView(1920, 1080);

            // ---- 1. under way beside the chapel's quay, seated at the helm
            yield return QuitLaunch("1");
            if (!quitReady) yield break;
            SubmarineVessel sub = SubmarineVessel.Main;
            RuinMarker marker = RuinMarker.ForSelectedMap();
            PlaceSub(sub.GetComponent<Rigidbody>(), marker.MooredPosition + marker.MooredRotation * new Vector3(6f, 2f, -8f), marker.MooredRotation);
            yield return HoldFor(1.5f, Key.W);
            Check(!sub.IsDocked && !sub.IsMoored && DiverController.Local.IsSeated, "under way at the chapel, at the helm");
            yield return QuitAndReload("under way", saved);
            if (!quitReady) yield break;

            // ---- 2. moored at the collar, the diver in the airlock with the water coming in
            yield return QuitLaunch("2");
            if (!quitReady) yield break;
            yield return QuitMoor();
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            AirlockValve valve = sub.GetComponentInChildren<AirlockValve>(true);
            SubDoorHandle handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == airlock.InnerDoor);
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            yield return IntoAirlock(sub, airlock.InnerDoor, handle);
            yield return Press(valve, "flood");
            yield return Wait(1.5f);
            Log($"  mid-lockout: the airlock {airlock.Phase} at {airlock.Level:0.00}");
            Check(airlock.Phase == AirlockPhase.Flooding, "moored, the diver in the airlock as it floods");
            yield return QuitAndReload("mid-lockout", saved);
            if (!quitReady) yield break;

            // ---- 3. moored, flooded and open, the diver on the quay with a piece in hand and one in the hold; this launch
            //         follows a reload, so it also shows the ruin rolled again
            yield return QuitLaunch("3");
            if (!quitReady) yield break;
            Check(ChapelLoot().Length >= 12, $"the launch after a reload rolls the ruin again ({ChapelLoot().Length} pieces at the chapel)");
            yield return QuitMoor();
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            GameSession session = GameSession.Instance;
            session.State.cargoHold.Add(new ScrapRecord("scrap_brass_gear", 40));   // a piece stowed earlier in the dive
            airlock = sub.GetComponentInChildren<SubAirlock>(true);
            valve = sub.GetComponentInChildren<AirlockValve>(true);
            handle = sub.GetComponentsInChildren<SubDoorHandle>(true).FirstOrDefault(h => h.Door == airlock.InnerDoor);
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            yield return IntoAirlock(sub, airlock.InnerDoor, handle);
            yield return Press(valve, "flood");
            float t;
            for (t = 0f; t < 16f && airlock.Phase != AirlockPhase.Flooded; t += Time.deltaTime) yield return null;
            yield return Press(airlock.OuterHatch, "open the hatch");
            yield return Wait(1.8f);
            Vector3 doorstep = sub.transform.TransformPoint(new Vector3(-3.75f, -0.8f, 0.3f));
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-2.3f, -0.8f, 0.3f)), 0.35f, 8f);
            yield return WalkTo(doorstep + (doorstep - sub.transform.position).normalized * 1.2f, 0.4f, 10f);
            DiverController d = DiverController.Local;
            if (!Check(d.CurrentInterior == null && d.IsWeighted, "out on the quay in lead boots")) yield break;
            GameConfig config = session.Config;
            ItemDefinition kind = config.Items.FirstOrDefault(i => i != null && !i.TwoHanded && i.WorldPrefab != null && i.Id.Contains("chalice"))
                ?? config.Items.FirstOrDefault(i => i != null && !i.TwoHanded && i.WorldPrefab != null);
            int small = config.IndexOfItem(kind);
            Vector3 at = d.Position + d.transform.forward * 1.1f + Vector3.up * 0.3f;
            session.ServerSpawnScrap(new CarriedItem(small, 30), at, Quaternion.identity);
            yield return Wait(1.2f);
            ScrapPickup piece = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Where(p => p != null && p.IsSpawned)
                .OrderBy(p => (p.transform.position - at).sqrMagnitude).FirstOrDefault();
            if (piece != null)
            {
                yield return LookAtPoint(piece.transform.position);
                yield return Tap(Key.E);
                yield return Wait(0.9f);
            }

            if (!Check(d.Inventory.Count == 1 && airlock.OuterHatch.TargetOpen && airlock.Phase == AirlockPhase.Flooded,
                    "moored, the hatch open on the flooded airlock, the diver outside with a piece in hand")) yield break;
            yield return QuitAndReload("a diver outside with scrap in hand", saved);
            if (!quitReady || !saved) yield break;

            // Milestone 3, pass 2: two more states, past the cycle's three dives. Giving the contract its dives back is test
            // setup, as the other scenarios' teleports are.
            session = GameSession.Instance;
            session.State.divesLeft = session.Config.DivesPerCycle;
            session.State.auditDay = false;
            Log("  setup: the contract's dives given back for two more states");

            // ---- 4. in the cradle's grip: the winch drawing her in when the session closes (R2-1: she was charged the trip home)
            yield return QuitLaunch("4");
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            RuinMarker far = RuinMarker.ForSelectedMap();
            PlaceSub(rb, far.MooredPosition + far.MooredRotation * new Vector3(6f, 2f, -8f), far.MooredRotation);   // far out: arms the recovery
            yield return Wait(1.0f);
            DockingPort port = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            PlaceSub(rb, port.DockedPosition + new Vector3(0.8f, -8f, 1.2f), port.DockedRotation);
            for (t = 0f; t < 8f && !sub.IsDocking; t += Time.deltaTime) yield return null;
            if (!Check(sub.IsDocking && !sub.IsDocked, "under the cradle, the winch draws her in")) yield break;
            yield return QuitAndReload("in the cradle's grip", saved, QuitOutcome.Home);
            if (!quitReady) yield break;

            // ---- 5. deep in the stale cabin at empty, under way at the chapel (R2-4: a fresh stale clock let her sail home free)
            GameSession.Instance.State.subAir = 0f;
            SubmarineVessel.Main.DebugSetAir(0f);
            yield return QuitLaunch("5");
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            rb = sub.GetComponent<Rigidbody>();
            far = RuinMarker.ForSelectedMap();
            PlaceSub(rb, far.MooredPosition + far.MooredRotation * new Vector3(6f, 2f, -8f), far.MooredRotation);
            yield return Wait(1.0f);
            d = DiverController.Local;
            d.DebugAdvanceBreath(BreathSource.Cabin, false, 190f);
            yield return Wait(1.0f);
            Log($"  deep in the stale cabin: {d.Breath.mode}, stale {d.Breath.stale:0} s, distress {d.Breath.distress:0.00}, " +
                $"the save's crew air left {GameSession.Instance.State.crewAirLeft:0} s");
            if (!Check(d.Breath.mode == BreathMode.Stale && GameSession.Instance.State.crewAirLeft < 40f, "at the chapel, three minutes into a stale cabin")) yield break;
            yield return QuitAndReload("deep in the stale cabin", saved, QuitOutcome.AirGaveOut);
            if (!quitReady) yield break;

            // ---- 6. a killed process under way (the milestone 3 follow-up, R1-4: the save was written only on transactions and a
            //         quit, so a killed process resumed on the fuel and air she launched with): the save is written at sea every
            //         10 s, and a kill writes nothing more
            SubmarineVessel.Main.DebugSetAir(1f);
            yield return QuitLaunch("6");
            if (!quitReady) yield break;
            sub = SubmarineVessel.Main;
            session = GameSession.Instance;
            float launchAir = session.State.subAir;
            rb = sub.GetComponent<Rigidbody>();
            far = RuinMarker.ForSelectedMap();
            PlaceSub(rb, far.MooredPosition + far.MooredRotation * new Vector3(6f, 2f, -8f), far.MooredRotation);
            // Past several of the saves at sea (the banks well below the launch's), then the kill late in the save's interval, so
            // the last save and the moment differ.
            for (t = 0f; t < 80f && !(t > 40f && Time.unscaledTime - session.LastSaveAt >= 7f); t += Time.deltaTime) yield return null;
            killedSave = ReadSave();
            Log($"  {t:0} s at sea: the banks {session.State.subAir:0.00} m3 (launched with {launchAir:0.00}); the save written " +
                $"{Time.unscaledTime - session.LastSaveAt:0.0} s ago holds {(killedSave != null ? killedSave.subAir : -1f):0.00} m3 and " +
                $"{(killedSave != null ? killedSave.subFuel : -1f):0.0} L (serialized in {session.LastSaveMilliseconds:0.00} ms on the main thread, " +
                $"written in {session.LastBackgroundWriteMilliseconds:0.00} ms on a worker)");
            if (!Check(killedSave != null && killedSave.expeditionStarted && killedSave.subAir < launchAir - 1.5f && killedSave.subAir - session.State.subAir > 0.4f,
                    "under way, the save written at sea holds the boat's air of a few seconds ago, not the launch's")) yield break;
            GameSession.DebugSkipClosingSave = true;
            yield return QuitAndReload("killed under way", saved, QuitOutcome.Killed);
        }

        private enum QuitOutcome { SailsHome, Home, AirGaveOut, Killed }

        /// <summary>The save as the last write left it on disk (state 6's kill).</summary>
        private ExpeditionState killedSave;

        private static ExpeditionState ReadSave()
        {
            string path = System.IO.Path.Combine(Application.persistentDataPath, "saves", SaveSystem.DefaultSlot + ".json");
            try
            {
                return System.IO.File.Exists(path) ? JsonUtility.FromJson<ExpeditionState>(System.IO.File.ReadAllText(path)) : null;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Playtest] could not read the save: " + e.Message);
                return null;
            }
        }

        /// <summary>Plots the chapel at the board if it isn't, sits at the helm and launches (the second hold when the first is
        /// a warning). Sets <see cref="quitReady"/>.</summary>
        private IEnumerator QuitLaunch(string label)
        {
            quitReady = false;
            GameSession session = GameSession.Instance;
            GameConfig config = session.Config;
            MapDefinition chapel = config.Maps.FirstOrDefault(m => m != null && m.Id == "map_chapel");
            GameObject site = GameObject.Find("OpenWater/SunkenChapel");
            chapelRoot = site != null ? site.transform : null;
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            if (!Check(chapel != null && chapelRoot != null && board != null, $"launch {label}: the chapel and the board are there")) yield break;
            if (session.SelectedMap != chapel)
            {
                yield return OpenTerminal(board);
                int index = 0;
                while (index < config.Maps.Count && config.Maps[index] != chapel) index++;
                yield return Tap(Key.Digit1 + index);
                yield return Wait(0.6f);
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
            }

            RuinMarker marker = RuinMarker.ForSelectedMap();
            if (!Check(marker != null && marker.HasCollar, $"launch {label}: the chapel is plotted")) yield break;
            SubmarineVessel sub = SubmarineVessel.Main;
            // Each reload burns the trip home now (D-134), so fill the tank first, or a later state runs dry on the way.
            StationTerminal pump = Terminal(TerminalKind.FuelPump);
            if (pump != null && sub.Fuel < sub.FuelCapacity - 1f)
            {
                yield return OpenTerminal(pump);
                yield return Tap(Key.Digit4);
                yield return Wait(1.2f);
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
            }

            DiverController.Local.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("quit sit " + label);
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            quitReady = Check(!sub.IsDocked && !sub.IsLaunching, $"launch {label}");
        }

        /// <summary>From the helm: the boat placed in the collar's window, the anchor dropped (C held). Sets
        /// <see cref="quitReady"/>.</summary>
        private IEnumerator QuitMoor()
        {
            SubmarineVessel sub = SubmarineVessel.Main;
            RuinMarker marker = RuinMarker.ForSelectedMap();
            PlaceSub(sub.GetComponent<Rigidbody>(), marker.MooredPosition + marker.MooredRotation * new Vector3(4f, 0f, 0f), marker.MooredRotation);
            yield return Wait(1.0f);
            yield return HoldFor(0.9f, Key.C);
            for (float t = 0f; t < 16f && !sub.IsMoored; t += Time.deltaTime) yield return null;
            quitReady = Check(sub.IsMoored, "moored at the collar");
        }

        /// <summary>
        /// Quits and opens the game again (in-process: the network shut down, the scene loaded again, a new solo session from
        /// the save), then checks the resumed state. Sets <see cref="quitReady"/>.
        /// </summary>
        private IEnumerator QuitAndReload(string label, bool saved, QuitOutcome outcome = QuitOutcome.SailsHome)
        {
            quitReady = false;
            ExpeditionState before = GameSession.Instance.SnapshotState();
            float fuel = SubmarineVessel.Main.Fuel, air = SubmarineVessel.Main.Air;
            // D-134: a session closed at sea sails home from the plotted ruin at the planned cruise.
            GameConfig config = GameSession.ActiveConfig;
            SubmarineStats stats = GameSession.Instance.Stats;
            float distance = config.FindMap(before.selectedMapId)?.DistanceMeters ?? 0f;
            float tripFuel = FuelModel.RoundTrip(config.SubmarineStats, stats, distance) * 0.5f;
            float tripAir = AirModel.BoatDraw(config, true) * AirModel.CruiseSeconds(stats, distance) / 60f;
            Log($"  quitting {label}: {SubState()}\n    {DiverState()}\n    money {before.money}, dives left {before.divesLeft}, hold {before.cargoHold.Count}");
            int toasts0 = toasts.Count;
            string scene = SceneManager.GetActiveScene().name;
            NetworkManager nm = NetworkManager.Singleton;
            nm.Shutdown();
            for (float t = 0f; t < 5f && nm != null && nm.ShutdownInProgress; t += Time.unscaledDeltaTime) yield return null;
            if (nm != null) Destroy(nm.gameObject);
            yield return null;
            yield return SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 30f;
            while ((GameSession.Instance == null || !GameSession.Instance.IsReady || SubmarineVessel.Main == null || DiverController.Local == null)
                   && Time.realtimeSinceStartup < until)
                yield return null;
            if (!Check(DiverController.Local != null, $"quit {label}: the game opens again")) yield break;
            yield return Wait(1.5f);

            SubmarineVessel sub = SubmarineVessel.Main;
            DiverController d = DiverController.Local;
            ExpeditionState after = GameSession.Instance.SnapshotState();
            SubAirlock airlock = sub.GetComponentInChildren<SubAirlock>(true);
            WaterWorld water = WaterWorld.Instance;
            int atSea = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Count(p => p != null && p.IsSpawned
                && !(water != null && water.TryGetPocket(p.transform.position, out AirPocketVolume pocket) && pocket.IsInterior));
            Log($"  reloaded: {SubState()}\n    {DiverState()}\n    money {after.money}, dives left {after.divesLeft}, audit day {after.auditDay}, hold {after.cargoHold.Count}, " +
                $"airlock {airlock.Phase}, pieces at sea {atSea}, toasts: {string.Join(" | ", toasts.Skip(toasts0))}");
            Check(sub.IsDocked && !sub.IsMoored && !sub.IsAnchoring && !after.expeditionStarted, $"{label}, reloaded: the boat is in the cradle and the dive is over");
            // As every expedition starts (PrefabBuilder): dry, the hatch shut, the inner door open to the cabin.
            Check(airlock.Phase == AirlockPhase.Dry && airlock.InnerDoor.TargetOpen && !airlock.OuterHatch.TargetOpen,
                $"{label}, reloaded: the airlock is dry, its hatch shut and its inner door open, as a new expedition starts");
            Check(d.Inventory.Count == 0 && !d.IsWeighted && !d.IsSeated && d.CurrentInterior == null, $"{label}, reloaded: the diver stands in the station, hands empty");
            Check(atSea == 0, $"{label}, reloaded: nothing lies at sea");
            if (saved)
            {
                Check(toasts.Skip(toasts0).Any(m => m.StartsWith("Last session ended at sea")), $"{label}, reloaded: the toast says the last session ended at sea");
                Check(after.divesLeft == before.divesLeft - 1, $"{label}, reloaded: the dive counts");
                Check(after.cargoHold.Count == before.cargoHold.Count, $"{label}, reloaded: the hold is kept");
                switch (outcome)
                {
                    case QuitOutcome.SailsHome:
                        Check(fuel - tripFuel > 5f, $"{label}: the tank covers the trip home ({fuel:0.0} L, the trip {tripFuel:0.0} L)");
                        Check(after.money == before.money, $"{label}, reloaded: with fuel for the trip home there is no fee (D-97, D-134)");
                        Check(Mathf.Abs(sub.Fuel - (fuel - tripFuel)) < 2f,
                            $"{label}, reloaded: the tank holds what it held at sea less the trip home ({fuel:0.0} - {tripFuel:0.0} L, now {sub.Fuel:0.0} L)");
                        Check(Mathf.Abs(sub.Air - Mathf.Max(0f, air - tripAir)) < 1f,
                            $"{label}, reloaded: the banks hold what they held at sea less the boat's air for the trip ({air:0.0} - {tripAir:0.0} m3, now {sub.Air:0.0} m3)");
                        Check(toasts.Skip(toasts0).Any(m => m.Contains("Sailed home")), $"{label}, reloaded: the toast says what the trip home burned");
                        break;
                    case QuitOutcome.Home:
                        // Pass 2, R2-1: the cradle had her, so there is no trip to sail and nothing to pay.
                        Check(after.money == before.money && Mathf.Abs(sub.Fuel - fuel) < 1f && Mathf.Abs(sub.Air - air) < 0.5f,
                            $"{label}, reloaded: no trip burned and no fee ({fuel:0.0} L, now {sub.Fuel:0.0} L; {air:0.0} m3, now {sub.Air:0.0} m3)");
                        Check(toasts.Skip(toasts0).Any(m => m.Contains("Back in the cradle")), $"{label}, reloaded: the toast says she is back in the cradle");
                        break;
                    case QuitOutcome.Killed:
                    {
                        // The milestone 3 follow-up, R1-4: no closing save, so the resume reads the last one written at sea.
                        float savedAir = killedSave != null ? killedSave.subAir : -1f, savedFuel = killedSave != null ? killedSave.subFuel : -1f;
                        Check(Mathf.Abs(sub.Air - Mathf.Max(0f, savedAir - tripAir)) < 0.25f,
                            $"{label}, reloaded: the banks are the last save at sea's less the trip home ({savedAir:0.00} - {tripAir:0.00} m3, now {sub.Air:0.00}; {air:0.00} at the kill)");
                        Check(Mathf.Abs(sub.Fuel - (savedFuel - tripFuel)) < 1f,
                            $"{label}, reloaded: the tank is the last save at sea's less the trip home ({savedFuel:0.0} - {tripFuel:0.0} L, now {sub.Fuel:0.0} L)");
                        Check(after.money == before.money, $"{label}, reloaded: with fuel for the trip home there is no fee");
                        Check(toasts.Skip(toasts0).Any(m => m.Contains("Sailed home")), $"{label}, reloaded: the toast says what the trip home burned");
                        break;
                    }
                    case QuitOutcome.AirGaveOut:
                        // Pass 2, R2-4: the crew's stale cabin was saved; the trip home outlasts it, so the tow brought her.
                        Check(after.money < before.money, $"{label}, reloaded: the air gave out on the way and the tow was charged ({before.money} -> {after.money})");
                        Check(sub.Fuel < fuel && fuel - sub.Fuel < tripFuel * 0.9f, $"{label}, reloaded: fuel burned only for the part she sailed ({fuel - sub.Fuel:0.0} of {tripFuel:0.0} L)");
                        Check(toasts.Skip(toasts0).Any(m => m.Contains("The air gave out on the way home")), $"{label}, reloaded: the toast says the air gave out");
                        break;
                }
            }

            quitReady = true;
        }
    }
}
#endif
