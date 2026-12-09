using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace SubGame.Tests
{
    /// <summary>
    /// Regression tests that play the real game through the Input System (virtual keyboard and mouse), via the
    /// PlaytestBot scenarios. Added after the 2026-10 playtest: every earlier test drove the sub with Debug* hooks and
    /// teleports, so a helm that trapped the player and a sub that could not be undocked both passed CI (CR-34).
    /// Each scenario logs its checks to Docs/Playtest/Logs/playtest_{scenario}.log; any FAIL or error log fails the test.
    /// </summary>
    public class InputDrivenPlaytests
    {
        private const string SceneName = "RestStation_Start";
        private static readonly List<string> Errors = new List<string>();

        private static void OnLog(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Log || type == LogType.Warning) return;
            if ((stackTrace != null && stackTrace.Contains("Tripolygon.UModelerX")) || message.Contains("UModeler X")) return;
            Errors.Add(type + ": " + message);
        }

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Errors.Clear();
            LogAssert.ignoreFailingMessages = true;
            Application.logMessageReceived += OnLog;
            RuntimeFlags.DisablePersistence = true;
            yield return SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            float timeout = Time.realtimeSinceStartup + 25f;
            while (Time.realtimeSinceStartup < timeout)
            {
                ISessionProbe session = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).OfType<ISessionProbe>().FirstOrDefault();
                IPlayerProbe player = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).OfType<IPlayerProbe>().FirstOrDefault(p => p.IsLocalPlayer);
                if (session != null && session.IsReady && player != null) break;
                yield return null;
            }

            for (int i = 0; i < 20; i++) yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            LogAssert.ignoreFailingMessages = false;
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                nm.Shutdown();
                float until = Time.realtimeSinceStartup + 3f;
                while (nm != null && nm.ShutdownInProgress && Time.realtimeSinceStartup < until) yield return null;
                if (nm != null) UnityEngine.Object.Destroy(nm.gameObject);
            }

            yield return null;
            RuntimeFlags.DisablePersistence = false;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator Helm_BoardSitReleaseDriveLeave_ThroughRealInput() => Run("helm", 420f);

        [UnityTest, Timeout(400000)]
        public IEnumerator Launch_RecoveryFromBelow_AndEmergencyTow_ThroughRealInput() => Run("recovery", 240f);

        [UnityTest, Timeout(400000)]
        public IEnumerator Doors_OpenWalkThroughClose_ThroughRealInput() => Run("doors", 240f);

        [UnityTest, Timeout(300000)]
        public IEnumerator Gamepad_LookWalkPickUpDropPause_ThroughVirtualPad() => Run("pad", 180f);

        [UnityTest, Timeout(400000)]
        public IEnumerator Navigation_CourseSteeringHydrophoneRouteLights_ThroughRealInput() => Run("nav", 240f);

        [UnityTest, Timeout(400000)]
        public IEnumerator Contract_SellDiveAuditOvertimeAndFiring_ThroughRealInput() => Run("quota", 300f);

        /// <summary>Milestone 2's whole solo dive to the Sunken Chapel (about 13 minutes of game time).</summary>
        [UnityTest, Timeout(1500000)]
        public IEnumerator Chapel_WholeDive_MoorLockOutWalkCarryHome_ThroughRealInput() => Run("chapel", 1300f);

        /// <summary>Milestone 2's edge cases (improvement pass 1): the valve spammed, the hatch under way, off the quay into
        /// the berth and back, the shelf's lip, scrap set down facing the boat, the bell's hole, the hatch's doorway, a dry
        /// tank at the collar, and the dock clearing the ruin (about 13 minutes).</summary>
        [UnityTest, Timeout(1500000)]
        public IEnumerator Chapel_EdgeCases_BerthShelfHatchDropTowAndDock_ThroughRealInput() => Run("chapeledge", 1300f);

        /// <summary>Milestone 2's quit and reload (improvement pass 2): under way, mid-lockout, and moored with a diver outside
        /// holding scrap. Persistence is off in this suite, so each reload is a new expedition and only the reset is checked;
        /// the bot run with a save checks the resume too.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator Chapel_QuitAndReload_UnderWayLockoutAndOutside_ThroughRealInput() => Run("chapelquit", 700f);

        /// <summary>Milestone 3's air banks over two chapel dives: the charge at the pump and the checklist, the draws, the
        /// recall horn at the reserve and a minute later, the bail-out bottle on the wrist gauge, the stale cabin, the boat
        /// sailing at empty, the blackout, the station's tow and waking in the station, and drowning (about 16 minutes).</summary>
        [UnityTest, Timeout(1800000)]
        public IEnumerator Air_RecallBottleStaleCabinBlackoutAndTow_ThroughRealInput() => Run("air", 1500f);

        /// <summary>Milestone 3's edge cases (improvement pass 1): the pump at its edges, a launch at empty, the airlock at
        /// empty mid-cycle, the recall with nobody in the water, a blackout on the quay with a piece in hand and the tow with the
        /// hatch open, a blackout at the helm, and a quit at empty on the bottle (about 8 minutes).</summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator Air_EdgeCases_PumpLaunchAirlockRecallBlackoutsAndQuit_ThroughRealInput() => Run("airedge", 900f);

        /// <summary>Milestone 4: the Congregation on real input. The lamp holds a live figure and it comes for the diver when
        /// looked away from; it stops dead in the beam; a struck flare holds it; outside the chapel nobody is its quarry; an
        /// unlit figure in reach takes the diver, and the tow brings the boat home with every figure stone again.</summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator Congregation_LampAndFlareHoldTheFigures_ATakeAndTheTow_ThroughRealInput() => Run("congregation", 900f);

        /// <summary>Milestone 4's edge cases (improvement pass 1): the pouch's refusals, pace and refills, the wake and its bell,
        /// a kneeler rising, a figure behind the rood screen lit through its tracery, two figures (a held one can't be
        /// shoved), a flare's reach and its last light, and the pouch's flares over a quit at sea (about 6 minutes).</summary>
        [UnityTest, Timeout(1200000)]
        public IEnumerator Congregation_EdgeCases_PouchWakeScreenShoveFlareAndQuit_ThroughRealInput() => Run("congregationedge", 900f);

        /// <summary>The diver's manual (D-157): the lectern opens it and stops a solo game; every spread is read for keys
        /// the bindings can't name and type that runs into the folio; the keys, the wheel, clicks, a contents link and the
        /// pad turn it; Escape, E and B close it; the pause plate's MANUAL row opens it over the plate (about 2 minutes).</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator Manual_LecternOpensTurnsEverySpreadAndCloses_ThroughRealInput() => Run("book", 240f);

        private static IEnumerator Run(string scenario, float seconds)
        {
            Type bot = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("SubGame.Playtest.PlaytestBot", false)).FirstOrDefault(t => t != null);
            Assert.IsNotNull(bot, "PlaytestBot not compiled (editor or development builds only)");
            MethodInfo begin = bot.GetMethod("Begin", BindingFlags.Public | BindingFlags.Static);
            MethodInfo status = bot.GetMethod("GetStatus", BindingFlags.Public | BindingFlags.Static);
            Assert.AreEqual("started " + scenario, (string)begin.Invoke(null, new object[] { scenario }));
            float until = Time.realtimeSinceStartup + seconds;
            string s = string.Empty;
            while (Time.realtimeSinceStartup < until)
            {
                s = (string)status.Invoke(null, null);
                if (s.StartsWith("done " + scenario, StringComparison.Ordinal)) break;
                yield return null;
            }

            Assert.That(s, Does.StartWith("done " + scenario), "scenario timed out: " + s);
            Assert.That(s, Does.Contain(": 0 failed, 0 errors"), "playtest checks failed, see Docs/Playtest/Logs/playtest_" + scenario + ".log: " + s);
            Assert.IsEmpty(string.Join(" | ", Errors), "errors were logged during the scenario");
        }
    }
}
