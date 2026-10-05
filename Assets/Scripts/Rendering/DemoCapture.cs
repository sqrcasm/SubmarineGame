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

            // Walk up to the fuel pump: the HUD prompt appears.
            StationTerminal pump = FindTerminal(TerminalKind.FuelPump);
            yield return Face(diver, pump.transform.position + pump.transform.forward * 1.4f, pump.transform.position + Vector3.up * 1.2f);
            yield return Shot("02_Prompt_FuelPump");

            GameUI.Instance.OpenTerminal(pump);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("03_Terminal_FuelPump");
            session.RequestBuyFuel(60f);
            yield return new WaitForSeconds(0.8f);
            yield return Shot("04_Terminal_FuelBought");
            CloseUi();

            foreach (TerminalKind kind in new[] { TerminalKind.Workshop, TerminalKind.Salvage, TerminalKind.Supplies, TerminalKind.ExpeditionBoard })
            {
                StationTerminal t = FindTerminal(kind);
                yield return Face(diver, t.transform.position + t.transform.forward * 1.5f, t.transform.position + Vector3.up * 1.2f);
                GameUI.Instance.OpenTerminal(t);
                yield return new WaitForSeconds(0.6f);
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
