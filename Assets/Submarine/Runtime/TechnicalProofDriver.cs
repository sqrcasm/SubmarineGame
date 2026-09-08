using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SubmarineGame.Technical
{
    // Opt-in development-build integration test; uses real input/RPC paths in separate processes.
    [DefaultExecutionOrder(100)]
    public sealed partial class TechnicalProofDriver : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        string role, reportPath, suite = "technical";
        readonly List<string> checks = new List<string>();
        readonly Stack<IEnumerator> routines = new Stack<IEnumerator>();
        float began;
        bool running, failed;
        TechnicalSession Session => TechnicalSession.Instance;
        TechnicalWorld World => TechnicalWorld.Instance;
        CrewMember Player => Session.LocalPlayer;

        void Start()
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-proofRole")
                {
                    string output = Path.Combine(Application.dataPath, "../proof-" + args[i + 1] + ".txt");
                    for (int j = 0; j < args.Length - 1; j++) if (args[j] == "-proofReport") output = args[j + 1];
                    for (int j = 0; j < args.Length - 1; j++) if (args[j] == "-proofSuite") suite = args[j + 1];
                    Begin(args[i + 1], output); return;
                }
        }
        public void Begin(string proofRole, string output)
        {
            if (running) return;
            role = proofRole; reportPath = output; began = Time.realtimeSinceStartup; running = true;
            World.TechnicalSandbox = suite != "expedition";
            Application.targetFrameRate = 60;
            checks.Clear(); routines.Push(suite == "expedition" ? ExpeditionProof() : suite == "stabilization" || suite == "airlock-disconnect" ? Stabilize() : Run()); Write("RUNNING");
        }
        void Update()
        {
            if (!running) return;
            try
            {
                if (Time.realtimeSinceStartup - began > 300) throw new Exception("Proof exceeded 300 seconds.");
                while (routines.Count > 0)
                {
                    var top = routines.Peek();
                    if (!top.MoveNext()) { routines.Pop(); continue; }
                    if (top.Current is IEnumerator child) { routines.Push(child); continue; }
                    return;
                }
                running = false; Write(failed ? "FAIL" : "PASS");
                if (!Application.isEditor) Application.Quit(failed ? 1 : 0);
            }
            catch (Exception e)
            { failed = true; running = false; checks.Add(e.ToString()); Write("FAIL"); Debug.LogError("Technical proof: " + e); if (!Application.isEditor) Application.Quit(1); }
        }
        void Check(bool condition, string description)
        { if (!condition) throw new Exception(description); checks.Add("PASS: " + description); Write("RUNNING"); Debug.Log("Proof " + role + ": " + description); }
        void Write(string status)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath)));
            // Checkpoints are monotonic. Readers may retry an incomplete snapshot; neither
            // peer holds an exclusive Windows file lock while the other publishes a report.
            using (var stream = new FileStream(reportPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
            using (var writer = new StreamWriter(stream))
                writer.Write(status + "\nRole=" + role + "\nSuite=" + suite + "\nUnity=" + Application.unityVersion + "\nGraphics=" + SystemInfo.graphicsDeviceType + "\nElapsed=" + (Time.realtimeSinceStartup - began).ToString("0.00") + "\n" + string.Join("\n", checks));
        }
        IEnumerator WaitFor(Func<bool> condition, float timeout, string description)
        { float until = Time.realtimeSinceStartup + timeout; while (!condition()) { if (Time.realtimeSinceStartup > until) throw new Exception("Timeout: " + description); yield return null; } }
        IEnumerator Delay(float duration)
        { float until = Time.realtimeSinceStartup + duration; while (Time.realtimeSinceStartup < until) yield return null; }
        IEnumerator WaitForPeerCheckpoint(string checkpoint)
        {
            // Test orchestration only: both processes must finish an assertion before the next
            // operation mutates its subject. Gameplay still uses the real NGO transport.
            string peerReport = Path.Combine(Path.GetDirectoryName(reportPath), (role == "host" ? "client" : "host") + "-player.txt");
            yield return WaitFor(() =>
            {
                try
                {
                    if (!File.Exists(peerReport)) return false;
                    string report;
                    using (var stream = new FileStream(peerReport, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream)) report = reader.ReadToEnd();
                    if (report.StartsWith("FAIL")) throw new Exception("Peer proof failed before checkpoint: " + checkpoint);
                    return report.Contains(checkpoint);
                }
                catch (IOException) { return false; }
            }, 60, "peer checkpoint: " + checkpoint);
        }
        void Stop() => Player.SubmitControls(Vector3.zero, Player.State.Yaw, Player.State.Pitch);
        void Use(Transform target)
        {
            Vector3 aim = target.position - (World.WorldPosition(Player.State) + Vector3.up * SimulationRules.EyeHeight);
            float worldYaw = Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
            float yaw = worldYaw - (Player.State.Frame == CrewFrame.Ocean ? 0 : World.Ship.Yaw);
            float pitch = -Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg;
            Player.SubmitControls(Vector3.zero, yaw, pitch); Player.RequestAction(0, yaw, pitch);
        }
        Transform Station(StationKind kind)
        { foreach (var s in FindObjectsByType<InteractionStation>()) if (s.Kind == kind) return s.transform; throw new Exception("Missing station " + kind); }
        IEnumerator Move(Vector3 target, float timeout = 22)
        {
            float until = Time.realtimeSinceStartup + timeout;
            while (Vector3.Distance(Player.State.Position, target) > .22f)
            {
                if (Time.realtimeSinceStartup > until) throw new Exception("Movement blocked: " + Player.State.Position + " -> " + target);
                Vector3 delta = target - Player.State.Position;
                float yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
                float pitch = Player.State.Frame == CrewFrame.Ocean ? -Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg : 0;
                // Reduce input near the destination to avoid overshooting while swimming.
                Player.SubmitControls(Vector3.forward * Mathf.Clamp(delta.magnitude, .15f, 1), yaw, pitch);
                yield return null;
            }
            Stop(); yield return Delay(.35f);
        }
        IEnumerator Cycle(bool outward)
        {
            var station = Station(outward ? StationKind.InnerAirlock : StationKind.OuterAirlock);
            float until = Time.realtimeSinceStartup + 15;
            while (Player.State.Frame != CrewFrame.Airlock)
            { if (Time.realtimeSinceStartup > until) throw new Exception("Could not reserve airlock from " + Player.State.Frame + " at " + Player.State.Position); Use(station); yield return Delay(.3f); }
            uint transition = Player.State.Transition;
            yield return Delay(.2f);
            Check((World.Lock.Phase == LockPhase.Flooding || World.Lock.Phase == LockPhase.Draining) && World.Lock.Occupant == Player.CrewId && Hatches(false, false), "Reserved airlock has both hatch colliders at closed positions during cycling");
            yield return WaitFor(() => Player.State.Frame == (outward ? CrewFrame.Ocean : CrewFrame.Cabin), 6, "airlock frame transfer");
            Check(Player.State.Transition > transition && Player.State.Velocity.magnitude < .05f, "Airlock atomically changes frame and clears velocity");
            yield return Delay(.2f);
            Check(outward ? Hatches(false, true) : Hatches(true, false), "Transferred crew observes the destination hatch open and the opposite hatch closed");
        }
        IEnumerator Run()
        {
            yield return WaitFor(() => Session != null && World != null, 8, "scene lifecycle initialization");
            if (role == "offline") Session.StartOffline();
            else Check(Session.StartNetwork(role == "host", "127.0.0.1", 7791), "Transport starts");
            yield return WaitFor(() => Player != null && Player.IsReady, 20, "local player spawn");
            Player.AutomatedInput = true;
            if (role != "offline") yield return WaitFor(() => World.Crew.Count == 2, 25, "two connected crew");
            Check(Player.State.Frame == CrewFrame.Cabin, "Player spawns in the vessel reference frame");
            Use(World.CargoVisual); yield return Delay(.3f);
            Check(Vector3.Distance(World.CargoVisual.position, World.WorldPosition(Player.State) + Vector3.up * SimulationRules.EyeHeight) > SimulationRules.InteractionRange && World.Cargo.Location == CargoLocation.Ocean && World.Cargo.Revision == 0, "Out-of-range pickup leaves cargo unclaimed");
            if (role == "client")
            {
                yield return WaitFor(() => World.Ship.Pilot != SimulationRules.Nobody, 20, "host takes helm");
                Vector3 anchor = Player.State.Position, startShip = World.Ship.Position;
                yield return Delay(1.5f);
                Check(Vector3.Distance(anchor, Player.State.Position) < .002f, "Stationary client's cabin position does not drift while vessel translates");
                yield return Move(anchor + Vector3.left * .7f, 5);
                Check(Vector3.Distance(anchor, Player.State.Position) > .4f && World.Ship.Pilot != SimulationRules.Nobody,
                    "Client walks inside while host pilots (local travel=" + Vector3.Distance(anchor, Player.State.Position).ToString("0.000") + "m)");
                yield return WaitFor(() => World.Ship.Pilot == SimulationRules.Nobody, 15, "host releases helm");
                Check(Vector3.Distance(startShip, World.Ship.Position) > 5 && World.Ship.Yaw > 10, "Client receives translated and rotated vessel state");
                yield return Delay(.5f);
                Vector3 displayedLocal = World.Vessel.InverseTransformPoint(Player.transform.position);
                Check(Vector3.Distance(displayedLocal, Player.State.Position) < .06f, "Client presentation resolves crew against the displayed vessel transform");
            }
            else
            {
                yield return Move(new Vector3(-.65f, .25f, 1.6f));
                Use(Station(StationKind.Helm));
                yield return WaitFor(() => World.Ship.Pilot == Player.CrewId, 3, "take helm");
                Vector3 startShip = World.Ship.Position;
                float end = Time.realtimeSinceStartup + 6;
                while (Time.realtimeSinceStartup < end)
                { Player.SubmitControls(new Vector3(Time.realtimeSinceStartup > end - 2.5f ? .5f : 0, 0, 1), 0, 0); yield return null; }
                Stop(); Player.RequestAction(2, 0, 0); yield return Delay(.3f); Player.RequestAction(0, 0, 0);
                yield return WaitFor(() => World.Ship.Pilot == SimulationRules.Nobody && World.Ship.Velocity.magnitude < .05f, 4, "station keeping");
                Check(Vector3.Distance(startShip, World.Ship.Position) > 5 && World.Ship.Yaw > 10, "Host moves and turns vessel, then releases into station keeping");
                if (role == "offline")
                {
                    var position = World.Ship.Position; Session.ToggleMenu(); yield return Delay(.4f);
                    Check(Time.timeScale == 0 && Vector3.Distance(position, World.Ship.Position) < .001f, "Offline menu pauses simulation without starting a transport");
                    Session.ToggleMenu(); Check(!Session.Manager.IsListening, "Offline simulation does not listen on a network socket");
                }
            }
            yield return Move(new Vector3(-.6f, .25f, -2.65f));
            yield return Cycle(true);
            Check(Vector3.Distance(World.WorldPosition(Player.State), World.Ship.Position) > 7, "Diver is outside the hull in world space");
            Vector3 casePosition = World.Cargo.Position;
            Vector3 approach = casePosition + new Vector3(role == "host" ? -1.2f : 1.2f, -.1f, 2f);
            yield return Move(approach);
            if (role != "offline")
            {
                yield return WaitFor(() => World.Crew.Count == 2 && World.Crew.TrueForAll(p => p.State.Frame == CrewFrame.Ocean && Vector3.Distance(p.State.Position, casePosition) < 3.1f), 30, "both divers approach shared case");
                Check(World.Crew.Count == 2, "Both real peers remain connected for cargo contention");
            }
            // Independent host/client requests compete against the one authoritative cargo state.
            float contestEnd = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < contestEnd) { Use(World.CargoVisual); yield return Delay(.25f); }
            yield return WaitFor(() => World.Cargo.Location == CargoLocation.Carried, 4, "pickup");
            Check(World.Cargo.Revision == 1 && World.FindCrew(World.Cargo.Carrier) != null, role == "offline" ? "Repeated pickups produce exactly one carrier and one cargo revision" : "Competing pickups produce exactly one carrier and one cargo revision");
            checks.Add("Cargo carrier=" + World.Cargo.Carrier);
            if (role != "offline") yield return WaitForPeerCheckpoint("PASS: Competing pickups produce exactly one carrier and one cargo revision");
            if (World.Cargo.Carrier == Player.CrewId)
            {
                Player.RequestAction(1, Player.State.Yaw, Player.State.Pitch);
                yield return WaitFor(() => World.Cargo.Location == CargoLocation.Ocean, 3, "drop");
                yield return Delay(.3f); Use(World.CargoVisual);
                yield return WaitFor(() => World.Cargo.Location == CargoLocation.Carried && World.Cargo.Carrier == Player.CrewId, 3, "re-pickup");
                Check(World.Cargo.Revision == 3, "Drop and re-pickup advance the single cargo state");
                Vector3 outside = World.Ship.Position + Quaternion.Euler(0, World.Ship.Yaw, 0) * new Vector3(-.6f, .25f, -9.1f);
                yield return Move(outside); yield return Cycle(false);
                yield return Move(new Vector3(.85f, .25f, -1.5f)); Use(Station(StationKind.CargoRack));
            }
            yield return WaitFor(() => World.Cargo.Location == CargoLocation.Stored, 45, "cargo stored by winning diver");
            Check(World.Cargo.Carrier == SimulationRules.Nobody && World.Cargo.Revision == 4, "Stored cargo has no carrier and agrees across the session");
            yield return Delay(1);
            Check(Vector3.Distance(World.CargoVisual.position, World.CargoMount.position) < .01f, "Stored cargo is visibly attached to the vessel rack");
            if (role == "host") { yield return Delay(2); Session.Manager.Shutdown(); yield return Delay(1); }
            else if (role == "client")
            { yield return WaitFor(() => !Session.Manager.IsConnectedClient, 12, "host disconnect"); Check(Session.MenuOpen, "Host departure ends the client session and exposes the menu"); }
            else { Player.AutomatedInput = false; }
        }
#endif
    }
}
