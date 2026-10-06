using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor.SceneManagement;

namespace SubGame.Tests
{
    /// <summary>
    /// The static scene scan and the animation gates as tests (FixPlan B7): a BLOCKER or MAJOR finding in the station
    /// scene, or a clip failing its gates, fails the suite. The validators compile into the editor assembly, so they are
    /// reached through reflection, the same way the PlayMode suite reaches the playtest bot.
    /// </summary>
    public class ValidationTests
    {
        private const string Scene = "Assets/Scenes/RestStation_Start.unity";

        private static string Run(string typeName)
        {
            Type t = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(typeName, false)).FirstOrDefault(x => x != null);
            Assert.IsNotNull(t, typeName + " is not compiled");
            MethodInfo run = t.GetMethod("Run", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(run, typeName + ".Run not found");
            return (string)run.Invoke(null, null);
        }

        [Test]
        public void StationScene_HasNoBlockerOrMajorFindings()
        {
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            string summary = Run("SubGame.EditorTools.Validation.SceneValidator");
            Match m = Regex.Match(summary, @"BLOCKER (\d+), MAJOR (\d+)");
            Assert.IsTrue(m.Success, "unexpected scan summary: " + summary);
            Assert.AreEqual(0, int.Parse(m.Groups[1].Value), summary + " (Docs/Playtest/Logs/static_scan.md)");
            Assert.AreEqual(0, int.Parse(m.Groups[2].Value), summary + " (Docs/Playtest/Logs/static_scan.md)");
        }

        [Test]
        public void DiverClips_PassTheAnimationGates()
        {
            string summary = Run("SubGame.EditorTools.Validation.AnimationValidator");
            Match m = Regex.Match(summary, @"(\d+) failing");
            Assert.IsTrue(m.Success, "unexpected gate summary: " + summary);
            Assert.AreEqual(0, int.Parse(m.Groups[1].Value), summary + " (Docs/Playtest/Logs/animation_gates.md)");
        }
    }
}
