using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SubGame.Tests
{
    /// <summary>
    /// End-to-end checks of the RestStation_Start scene through the probe interfaces: spawn with starting money, the
    /// economy, the submarine (undock, dive, drive, fuel burn) and walking inside it while it moves (no jitter/slide).
    /// Any error logged during a test fails it (Unity Test Framework default).
    /// </summary>
    public class StationSceneTests
    {
        private const string SceneName = "RestStation_Start";

        private readonly List<string> errors = new List<string>();

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning) return;
            if ((stackTrace != null && stackTrace.Contains("Tripolygon.UModelerX")) || message.Contains("UModeler X")) return;
            errors.Add(type + ": " + message);
        }

        private ISessionProbe session;
        private ISubmarineProbe sub;
        private IPlayerProbe player;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            // Strict log policy: every error/exception/assert fails the test, except the UModeler X Mini Hub (a
            // third-party editor plugin in this project) which pops an install dialog in batch mode at random times.
            errors.Clear();
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += OnLog;

            RuntimeFlags.DisablePersistence = true;
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            float timeout = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < timeout)
            {
                session ??= Find<ISessionProbe>();
                sub ??= Find<ISubmarineProbe>();
                player ??= Find<IPlayerProbe>(p => p.IsLocalPlayer);
                if (session != null && session.IsReady && sub != null && player != null) break;
                yield return null;
            }

            Assert.IsNotNull(session, "GameSession never spawned");
            Assert.IsTrue(session.IsReady, "session not ready");
            Assert.IsNotNull(sub, "submarine never spawned");
            Assert.IsNotNull(player, "local player never spawned");
            // Let physics and animation settle for a moment.
            for (int i = 0; i < 20; i++) yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            LogAssert.ignoreFailingMessages = false;
            string logged = string.Join(" | ", errors);
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                nm.Shutdown();
                float until = Time.realtimeSinceStartup + 3f;
                while (nm != null && nm.ShutdownInProgress && Time.realtimeSinceStartup < until) yield return null;
                if (nm != null) Object.Destroy(nm.gameObject);
            }

            yield return null;
            yield return null;

            session = null;
            sub = null;
            player = null;
            RuntimeFlags.DisablePersistence = false;
            yield return null;
            Assert.IsEmpty(logged, "errors were logged during the test");
        }

        private static T Find<T>(System.Func<T, bool> predicate = null) where T : class
        {
            return Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude)
                .OfType<T>()
                .FirstOrDefault(t => predicate == null || predicate(t));
        }

        // ------------------------------------------------------------------ tests

        [UnityTest]
        public IEnumerator Spawn_PlayerHasStartingMoneyAndSubIsDocked()
        {
            Assert.AreEqual(600, session.Money, "starting money");
            Assert.IsTrue(sub.IsDocked, "sub should start docked");
            Assert.Greater(sub.Fuel, 0f, "sub should have some fuel");
            Assert.Less(Mathf.Abs(player.Position.y), 0.5f, "player should stand on the deck");
            Assert.IsFalse(player.IsInsideSubmarine);
            yield return Capture("Station_Overview", new Vector3(-10.5f, 5.2f, -17.5f), new Vector3(1.2f, -3.2f, 7f));
            yield return Capture("Station_Dock", new Vector3(-8.2f, 1.75f, 3.4f), new Vector3(1f, -0.12f, -0.35f));
            yield return Capture("Station_Services", new Vector3(-4.2f, 1.75f, -12f), new Vector3(-0.9f, -0.15f, 1f));
            yield return Capture("Station_Bow", new Vector3(3.2f, 3.2f, 15.2f), new Vector3(-0.45f, -0.25f, -1f));
            yield return CaptureInSub("Sub_Cockpit", new Vector3(0f, 0.5f, 8.25f), new Vector3(0f, -0.32f, 1f));
            yield return CaptureInSub("Sub_MidDeck", new Vector3(0.9f, 0.85f, -1.2f), new Vector3(-0.2f, -0.15f, 1f));
            yield return CaptureInSub("Sub_Cargo", new Vector3(0.6f, 0.9f, -1.8f), new Vector3(-0.1f, -0.2f, -1f));
        }

        [UnityTest]
        public IEnumerator Economy_BuyFuel_SellScrap_BuyUpgrade()
        {
            int money = session.Money;
            float fuel = session.SnapshotState().subFuel;

            TransactionResult fuelResult = session.DebugBuyFuel(40f);
            Assert.IsTrue(fuelResult.Success, fuelResult.Message);
            Assert.AreEqual(money + fuelResult.MoneyDelta, session.Money);
            Assert.AreEqual(fuel + 40f, session.SnapshotState().subFuel, 0.01f);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(fuel + 40f, sub.Fuel, 0.5f, "vessel should see the fuel bought at the pump");

            int before = session.Money;
            int soldBefore = session.SnapshotState().soldThisCycle;
            TransactionResult sold = session.DebugSellScrap(3, 40);
            Assert.IsTrue(sold.Success, sold.Message);
            // Milestone 1: off audit day the exchange is Marta's, at 65 % (Diver's scrap x1): 3 x 26. It was 3 x 40.
            Assert.AreEqual(before + 78, session.Money, "Marta pays 65 % on Diver");
            Assert.AreEqual(soldBefore + 78, session.SnapshotState().soldThisCycle, "the sale counts toward the quota at the price paid");

            before = session.Money;
            TransactionResult upgrade = session.DebugBuyUpgrade("upg_tanks");
            Assert.IsTrue(upgrade.Success, upgrade.Message);
            Assert.AreEqual(1, session.SnapshotState().GetUpgradeLevel("upg_tanks"));
            Assert.Less(session.Money, before);
        }

        [UnityTest]
        public IEnumerator Submarine_UndockDiveAndDrive_BurnsFuel()
        {
            session.DebugBuyFuel(60f);
            yield return new WaitForSeconds(0.3f);
            float fuel0 = sub.Fuel;
            Vector3 start = sub.Position;

            sub.DebugUndock();
            yield return null;
            Assert.IsFalse(sub.IsDocked, "clamps should release");

            yield return Drive(0f, 0f, 0f, -1f, 7f);
            Assert.Less(sub.Position.y, start.y - 4f, "sub should dive out of the moon pool");
            yield return Drive(1f, 0f, 0f, 0f, 8f);
            Vector3 end = sub.Position;
            Assert.Greater(end.z - start.z, 8f, "sub should travel forward under the station");
            Assert.Less(sub.Velocity.magnitude, 9f, "speed should stay near the limit");
            Assert.Less(sub.Fuel, fuel0 - 1f, "fuel should burn while driving");
            yield return Capture("Sub_OpenWater", end + new Vector3(-9f, 3f, -14f), new Vector3(0.5f, -0.12f, 1f));
            yield return Capture("Station_FromBelow", new Vector3(-20f, -16f, 30f), new Vector3(0.45f, 0.3f, -1f));
        }

        [UnityTest]
        public IEnumerator Interior_PlayerAboardMovingSub_DoesNotSlideOrJitter()
        {
            session.DebugBuyFuel(60f);
            player.DebugTeleportIntoSubmarine(new Vector3(0.8f, -0.8f, 1.6f));
            for (int i = 0; i < 30; i++) yield return null;
            Assert.IsTrue(player.IsInsideSubmarine, "player should be aboard");

            sub.DebugUndock();
            yield return Drive(0f, 0f, 0f, -1f, 3f);

            // Idle aboard while the sub turns and accelerates: the body must stay put relative to the hull.
            Vector3 local0 = player.LocalPositionInSubmarine;
            float dist0 = Vector3.Distance(player.Position, sub.Position);
            float maxDrift = 0f;
            float maxDistError = 0f;
            float t = 0f;
            while (t < 3f)
            {
                sub.DebugSetPilotInput(1f, 1f, 0f, -0.5f);
                yield return null;
                t += Time.deltaTime;
                maxDrift = Mathf.Max(maxDrift, Vector3.Distance(player.LocalPositionInSubmarine, local0));
                maxDistError = Mathf.Max(maxDistError, Mathf.Abs(Vector3.Distance(player.Position, sub.Position) - dist0));
            }

            Assert.Less(maxDrift, 0.02f, "idle diver slid inside the moving sub");
            Assert.Less(maxDistError, 0.02f, "diver's world pose drifted from the hull (jitter)");

            // Walk forward: smooth, bounded per-frame steps in sub space.
            player.DebugSetMoveInput(new Vector2(0f, 1f));
            Vector3 prev = player.LocalPositionInSubmarine;
            float maxStep = 0f;
            t = 0f;
            while (t < 1.5f)
            {
                sub.DebugSetPilotInput(1f, -0.5f, 0f, 0f);
                yield return null;
                t += Time.deltaTime;
                Vector3 now = player.LocalPositionInSubmarine;
                maxStep = Mathf.Max(maxStep, Vector3.Distance(now, prev) / Mathf.Max(Time.deltaTime, 0.001f));
                prev = now;
            }

            player.DebugSetMoveInput(Vector2.zero);
            Assert.Greater(Vector3.Distance(player.LocalPositionInSubmarine, local0), 0.5f, "diver should walk inside the sub");
            Assert.Less(maxStep, 4.5f, "walking speed inside the sub spiked (jitter)");
            yield return CaptureInSub("Sub_Interior_Moving", new Vector3(-0.3f, 0.75f, 0.2f), new Vector3(0.1f, -0.1f, 1f));
        }

        /// <summary>
        /// Handling numbers for the feel review, logged as "[AGENT] feel ..." lines, plus a broad design envelope:
        /// - Diver on deck: start-up time, top walking speed, stop time.
        /// - Sub: time to 50%/90% of full-throttle speed, coast-down time and distance, full-rudder yaw rate and turning
        ///   circle, ballast dive rate.
        /// </summary>
        [UnityTest]
        public IEnumerator Feel_SubmarineAndDiverHandlingMetrics()
        {
            // ---- diver: walk forward on the deck for 1.6 s, then release
            var trail = new List<(float t, Vector3 p)>();
            float clock = 0f;
            player.DebugSetMoveInput(new Vector2(0f, 1f));
            while (clock < 1.6f)
            {
                yield return null;
                clock += Time.deltaTime;
                trail.Add((clock, player.Position));
            }

            float releaseAt = clock;
            Vector3 releasePos = player.Position;
            player.DebugSetMoveInput(Vector2.zero);
            while (clock < releaseAt + 1f)
            {
                yield return null;
                clock += Time.deltaTime;
                trail.Add((clock, player.Position));
            }

            float walkTop = 0f;
            for (int i = 0; i < trail.Count; i++)
                if (trail[i].t > 1.0f && trail[i].t <= releaseAt) walkTop = Mathf.Max(walkTop, PlanarSpeed(trail, i));
            float walkUp = FirstTime(trail, i => trail[i].t <= releaseAt && PlanarSpeed(trail, i) >= 0.9f * walkTop);
            float walkStop = FirstTime(trail, i => trail[i].t > releaseAt && PlanarSpeed(trail, i) < 0.05f * walkTop) - releaseAt;
            Vector3 rest = player.Position;
            float walkSlide = new Vector2(rest.x - releasePos.x, rest.z - releasePos.z).magnitude;
            Debug.Log($"[AGENT] feel diver: walk {walkTop:0.00} m/s, 90% after {walkUp:0.00} s, stops {walkStop:0.00} s / {walkSlide:0.00} m after release");

            // ---- sub: undock and sink clear of the station. The seabed is about 24 m down and boulders reach about 10 m up
            // from it, so the speed and turning runs happen near -9 m, and the dive test comes last.
            session.DebugBuyFuel(200f);
            yield return new WaitForSeconds(0.3f);
            // The cradle now lowers the released sub 9 m (to about -8 m) before handing it over, which is where the
            // speed and turning runs happen; an extra dive here took it down among the seabed boulders.
            sub.DebugUndock();
            yield return Drive(0f, 0f, 0f, 0f, 3f);
            float hull0 = sub.Hull;
            Debug.Log($"[AGENT] feel sub runs start at y {sub.Position.y:0.0}");

            // Acceleration: full throttle from (near) rest for 25 s.
            var run = new List<(float t, float v)>();
            clock = 0f;
            while (clock < 25f)
            {
                sub.DebugSetPilotInput(1f, 0f, 0f, 0f);
                yield return null;
                clock += Time.deltaTime;
                run.Add((clock, sub.Velocity.magnitude));
            }

            float top = run[run.Count - 1].v;
            float t50 = -1f, t90 = -1f;
            foreach ((float t, float v) r in run)
            {
                if (t50 < 0f && r.v >= 0.5f * top) t50 = r.t;
                if (t90 < 0f && r.v >= 0.9f * top) t90 = r.t;
            }

            // Coast-down: throttle to zero.
            Vector3 coastFrom = sub.Position;
            float coast10 = -1f;
            clock = 0f;
            while (clock < 30f && coast10 < 0f)
            {
                sub.DebugSetPilotInput(0f, 0f, 0f, 0f);
                yield return null;
                clock += Time.deltaTime;
                if (sub.Velocity.magnitude < 0.1f * top) coast10 = clock;
            }

            float coastDist = Vector3.Distance(sub.Position, coastFrom);
            Debug.Log($"[AGENT] feel sub speed: top {top:0.00} m/s, 50% after {t50:0.0} s, 90% after {t90:0.0} s; coast to 10% in {coast10:0.0} s over {coastDist:0.0} m");

            // Turning: full throttle and full rudder; steady yaw rate over the last 8 s of 22 s.
            clock = 0f;
            float yawStart = 0f, speedSum = 0f;
            int speedSamples = 0;
            while (clock < 22f)
            {
                sub.DebugSetPilotInput(1f, 1f, 0f, 0f);
                yield return null;
                clock += Time.deltaTime;
                if (clock >= 14f)
                {
                    if (speedSamples == 0) yawStart = sub.Rotation.eulerAngles.y;
                    speedSum += sub.Velocity.magnitude;
                    speedSamples++;
                }
            }

            float yawRate = Mathf.Abs(Mathf.DeltaAngle(yawStart, sub.Rotation.eulerAngles.y)) / 8f;
            float turnSpeed = speedSum / Mathf.Max(1, speedSamples);
            float circle = yawRate > 0.01f ? 2f * turnSpeed / (yawRate * Mathf.Deg2Rad) : float.PositiveInfinity;
            Debug.Log($"[AGENT] feel sub turn: {yawRate:0.0} deg/s at {turnSpeed:0.00} m/s, turning circle {circle:0} m");
            yield return Drive(0f, 0f, 0f, 0f, 4f);

            // Dive: full ballast for 3 s from a hover, then let go and measure how far it keeps sinking.
            float y0 = sub.Position.y, diveTop = 0f, dive90 = -1f;
            clock = 0f;
            var dives = new List<(float t, float v)>();
            while (clock < 3f)
            {
                sub.DebugSetPilotInput(0f, 0f, 0f, -1f);
                yield return null;
                clock += Time.deltaTime;
                dives.Add((clock, -sub.Velocity.y));
                diveTop = Mathf.Max(diveTop, -sub.Velocity.y);
            }

            foreach ((float t, float v) d in dives)
                if (dive90 < 0f && d.v >= 0.9f * diveTop) dive90 = d.t;
            float yRelease = sub.Position.y;
            clock = 0f;
            while (clock < 10f && (clock < 0.5f || Mathf.Abs(sub.Velocity.y) > 0.05f))
            {
                sub.DebugSetPilotInput(0f, 0f, 0f, 0f);
                yield return null;
                clock += Time.deltaTime;
            }

            float overshoot = yRelease - sub.Position.y;
            Debug.Log($"[AGENT] feel sub dive: {diveTop:0.00} m/s, 90% after {dive90:0.0} s, sank {y0 - yRelease:0.0} m in 3 s, then {overshoot:0.0} m more in {clock:0.0} s after release");
            Debug.Log($"[AGENT] feel sub hull before/after runs: {hull0:0.0} / {sub.Hull:0.0}, fuel {sub.Fuel:0.0}, end y {sub.Position.y:0.0}");

            // Design envelope: heavy and deliberate, but never sluggish to the point of frustration. The walk is the lead-
            // boot clip's own speed since pass B2 (1.08 m/s at 100 steps/min, D-18); the old 1.2-2.2 range predates it.
            Assert.That(walkTop, Is.InRange(0.95f, 1.3f), "diver walking speed");
            Assert.Less(walkUp, 0.5f, "diver takes too long to reach walking speed");
            Assert.Less(walkStop, 0.45f, "diver slides too long after releasing the stick");
            Assert.That(t90, Is.InRange(3f, 16f), "sub time to 90% speed");
            Assert.Less(coastDist, 45f, "sub coasts too far");
            Assert.Less(circle, 70f, "sub turning circle too wide");
            Assert.That(diveTop, Is.InRange(0.6f, 3f), "sub dive rate");
            Assert.Less(overshoot, 5f, "sub keeps sinking too far after the ballast control is released");
            Assert.AreEqual(hull0, sub.Hull, 0.01f, "the handling runs hit something; the numbers are not clean");
        }

        private static float PlanarSpeed(List<(float t, Vector3 p)> trail, int i)
        {
            // Speed over a ~0.1 s window ending at sample i (frame-to-frame deltas are too noisy).
            int j = i;
            while (j > 0 && trail[i].t - trail[j].t < 0.1f) j--;
            float dt = trail[i].t - trail[j].t;
            if (dt <= 1e-4f) return 0f;
            Vector3 d = trail[i].p - trail[j].p;
            return new Vector2(d.x, d.z).magnitude / dt;
        }

        private static float FirstTime(List<(float t, Vector3 p)> trail, System.Func<int, bool> condition)
        {
            for (int i = 0; i < trail.Count; i++)
                if (condition(i)) return trail[i].t;
            return float.NaN;
        }

        private IEnumerator Drive(float throttle, float yaw, float pitch, float vertical, float seconds)
        {
            float t = 0f;
            while (t < seconds)
            {
                sub.DebugSetPilotInput(throttle, yaw, pitch, vertical);
                yield return null;
                t += Time.deltaTime;
            }
        }

        // ------------------------------------------------------------------ screenshots

        /// <summary>Renders a 1600x900 shot from a temporary camera (environment follows it) into Docs/Screenshots/PlayTests.</summary>
        private static IEnumerator Capture(string name, Vector3 position, Vector3 forward)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            Camera template = Camera.allCameras.FirstOrDefault(c => c.enabled);
            GameObject temp = template != null ? Object.Instantiate(template.gameObject) : new GameObject("ShotCam", typeof(Camera));
            foreach (AudioListener l in temp.GetComponentsInChildren<AudioListener>()) Object.DestroyImmediate(l);
            foreach (MonoBehaviour mb in temp.GetComponents<MonoBehaviour>())
            {
                if (mb.GetType().Name == "CameraRig") Object.DestroyImmediate(mb);
            }

            Camera cam = temp.GetComponent<Camera>();
            temp.transform.SetParent(null);
            temp.transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward.normalized, Vector3.up));
            cam.fieldOfView = 70f;
            IEnvironmentProbe env = Find<IEnvironmentProbe>();
            env?.SetViewOverride(cam);
            yield return null;
            yield return null;

            const int w = 1600, h = 900;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            string dir = Path.Combine(Application.dataPath, "..", "Docs", "Screenshots", "PlayTests");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
            env?.SetViewOverride(null);
            Object.Destroy(temp);
            yield return null;
        }

        private IEnumerator CaptureInSub(string name, Vector3 local, Vector3 localForward)
        {
            yield return Capture(name, sub.Position + sub.Rotation * local, sub.Rotation * localForward);
        }
    }
}
