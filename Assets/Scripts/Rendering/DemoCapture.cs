using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Scripted walkthrough for builds, launched with <c>-democapture</c>: drives the real game code (terminals, the economy,
    /// boarding, the helm, undocking, diving) and saves full-screen screenshots including the UI to Screenshots/ next to
    /// the executable. A smoke test of the whole loop and the source of the documentation shots. Off without the flag.
    /// </summary>
    public class DemoCapture : MonoBehaviour
    {
        private string folder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-democapture")) return;
            Core.RuntimeFlags.DisablePersistence = true;   // before any session can load or write a real save (CR-35)
            var go = new GameObject("DemoCapture");
            DontDestroyOnLoad(go);
            go.AddComponent<DemoCapture>();
        }

        private IEnumerator Start()
        {
            Core.RuntimeFlags.DisablePersistence = true;
            folder = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Screenshots");
            Directory.CreateDirectory(folder);
            float timeout = Time.realtimeSinceStartup + 30f;
            while ((GameSession.Instance == null || !GameSession.Instance.IsReady || SubmarineVessel.Main == null || DiverController.Local == null)
                   && Time.realtimeSinceStartup < timeout)
                yield return null;
            DiverController diver = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameSession session = GameSession.Instance;
            if (diver == null || sub == null || session == null)
            {
                Debug.LogError("[DemoCapture] session did not start");
                Application.Quit(1);
                yield break;
            }

            yield return new WaitForSeconds(2.5f);
            yield return Shot("01_Spawn_Hangar");

            // The station's wall: signage over the services, the notices and memorial by the dock.
            yield return Face(diver, new Vector3(-9.3f, 0.02f, 2.7f), new Vector3(-12f, 1.45f, 2.7f));
            yield return Shot("01b_Station_Notices");
            yield return Face(diver, new Vector3(-5.2f, 0.02f, -2.2f), new Vector3(-12f, 2.2f, -5.2f));
            yield return Shot("01c_Station_Signage");

            // Walk up to the fuel pump: the HUD prompt appears.
            StationTerminal pump = FindTerminal(TerminalKind.FuelPump);
            yield return Face(diver, pump.transform.position + pump.transform.forward * 1.4f, pump.transform.position + Vector3.up * 1.2f);
            yield return Shot("02_Prompt_FuelPump");

            pump.OpenFor(diver);
            yield return new WaitForSeconds(0.9f);
            yield return Shot("03_Terminal_FuelPump");
            session.RequestBuyFuel(60f, session.Quotes.FuelPricePerLiter);
            yield return new WaitForSeconds(0.8f);
            yield return Shot("04_Terminal_FuelBought");
            CloseUi();

            foreach (TerminalKind kind in new[] { TerminalKind.Workshop, TerminalKind.Salvage, TerminalKind.Supplies, TerminalKind.ExpeditionBoard })
            {
                StationTerminal t = FindTerminal(kind);
                yield return Face(diver, t.transform.position + t.transform.forward * 1.5f, t.transform.position + Vector3.up * 1.2f);
                t.OpenFor(diver);
                yield return new WaitForSeconds(0.9f);
                yield return Shot("05_Terminal_" + kind);
                CloseUi();
            }

            // Board: take the helm.
            diver.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 7.4f));
            yield return new WaitForSeconds(0.5f);
            PilotSeat seat = sub.GetComponentInChildren<PilotSeat>();
            seat.Interact(diver);
            yield return new WaitForSeconds(1.5f);
            yield return Shot("06_Helm_Docked");
            // Lets the needle positions in the shot be checked against the real values.
            Debug.Log($"[DemoCapture] helm gauges: depth {sub.Depth:0.0} m, fuel {sub.Fuel01:P0}, hull {sub.Hull01:P0}, speed {sub.ForwardSpeed:0.0} m/s");
            if (System.Environment.GetCommandLineArgs().Contains("-diaglights"))
            {
                // Diagnostic: the same view with single cockpit lights switched off, to find the source of a glare.
                foreach (string lightName in new[] { "Light_Cockpit", "Light_Instruments" })
                {
                    Light l = sub.GetComponentsInChildren<Light>(true).FirstOrDefault(x => x.name == lightName);
                    if (l == null) continue;
                    bool was = l.enabled;
                    l.enabled = false;
                    yield return new WaitForSeconds(0.3f);
                    yield return Shot("06_Diag_No" + lightName);
                    l.enabled = was;
                }
            }

            sub.RequestUndock();
            // Same as pressing L at the helm: open water is only lit by the sub's own lamps.
            if (!sub.LightsOn) sub.RequestToggleLights();
            float t0 = Time.time;
            while (Time.time - t0 < 6f)
            {
                sub.ServerSetPilotInput(new PilotInput(0f, 0f, 0f, -1f));
                yield return null;
            }

            yield return Shot("07_Helm_Diving");
            t0 = Time.time;
            while (Time.time - t0 < 14f)
            {
                sub.ServerSetPilotInput(new PilotInput(1f, Time.time - t0 > 9f ? 0.4f : 0f, 0f, 0f));
                yield return null;
            }

            yield return Shot("08_Helm_OpenWater");
            // From outside: the headlight beams in the murk, then the sub over the seabed.
            yield return ExteriorShot("10_Exterior_Headlights", sub, new Vector3(-12f, 2f, 5f), new Vector3(0f, -1.5f, 20f));
            yield return ExteriorShot("11_Exterior_Seabed", sub, new Vector3(7f, -1f, -16f), new Vector3(0f, -3f, 8f));
            seat.RequestStandUp();
            yield return new WaitForSeconds(1f);
            yield return Shot("09_Aboard_Underway");

            Debug.Log("[DemoCapture] done, screenshots in " + folder);
            Application.Quit();
        }

        private static StationTerminal FindTerminal(TerminalKind kind) =>
            FindObjectsByType<StationTerminal>(FindObjectsInactive.Exclude).First(t => t.Kind == kind);

        private static void CloseUi()
        {
            // Same path as pressing Escape with a terminal open.
            if (GameUI.Instance != null) GameUI.Instance.CloseAll();
        }

        private static IEnumerator Face(DiverController diver, Vector3 standAt, Vector3 lookAt)
        {
            diver.DebugTeleportWorld(standAt, lookAt);
            yield return new WaitForSeconds(0.8f);
        }

        /// <summary>A shot from a temporary camera placed relative to the moving sub (the environment follows it).</summary>
        private IEnumerator ExteriorShot(string name, SubmarineVessel sub, Vector3 local, Vector3 lookAtLocal)
        {
            Camera playerCam = DiverController.Local != null ? DiverController.Local.PlayerCamera : null;
            if (playerCam == null) yield break;
            GameObject go = Instantiate(playerCam.gameObject);
            foreach (AudioListener l in go.GetComponentsInChildren<AudioListener>()) Destroy(l);
            foreach (Light l in go.GetComponentsInChildren<Light>()) Destroy(l);
            CameraRig rig = go.GetComponent<CameraRig>();
            if (rig != null) Destroy(rig);
            go.transform.SetParent(null);
            Camera cam = go.GetComponent<Camera>();
            cam.enabled = true;
            playerCam.enabled = false;
            Core.IEnvironmentProbe env = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).OfType<Core.IEnvironmentProbe>().FirstOrDefault();
            env?.SetViewOverride(cam);
            float t = 0f;
            while (t < 1.5f)
            {
                Vector3 p = sub.transform.TransformPoint(local);
                go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(sub.transform.TransformPoint(lookAtLocal) - p));
                t += Time.deltaTime;
                yield return null;
            }

            yield return Shot(name);
            env?.SetViewOverride(null);
            playerCam.enabled = true;
            Destroy(go);
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(folder, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return null;
            yield return null;
            Debug.Log("[DemoCapture] " + path);
        }
    }
}
