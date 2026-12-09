using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SubGame.Core;
using UnityEngine;

namespace SubGame.Tests
{
    /// <summary>
    /// The diver's manual (D-157): every key it names is a placeholder for an action the controls asset really binds, on
    /// the keyboard and on a pad; no key is typed into the prose by hand; every link leads to a spread; every spread has
    /// its plate and the book its art. The book draws its key names from the bindings at run time (BookView), so a
    /// rebinding in SubGameControls.inputactions changes the book with it, and a renamed action fails here.
    /// </summary>
    public class ManualContentTests
    {
        private const string ControlsPath = "Assets/Settings/Input/SubGameControls.inputactions";
        private const string ManualFolder = "Assets/UI/Manual";

        [Serializable]
        private class ControlsFile
        {
            public MapJson[] maps;
        }

        [Serializable]
        private class MapJson
        {
            public string name;
            public ActionJson[] actions;
            public BindingJson[] bindings;
        }

        [Serializable]
        private class ActionJson
        {
            public string name;
        }

        [Serializable]
        private class BindingJson
        {
            public string name;
            public string path;
            public string action;
            public bool isComposite;
            public bool isPartOfComposite;
        }

        private static ControlsFile controls;

        private static ControlsFile Controls()
        {
            if (controls != null) return controls;
            Assert.IsTrue(File.Exists(ControlsPath), ControlsPath + " is missing");
            controls = JsonUtility.FromJson<ControlsFile>(File.ReadAllText(ControlsPath));
            Assert.IsNotNull(controls?.maps, "the controls asset has no maps");
            return controls;
        }

        /// <summary>The bindings of one action, composite parts included (they follow their composite in the list).</summary>
        private static List<BindingJson> BindingsOf(string path, out bool found)
        {
            found = false;
            var result = new List<BindingJson>();
            string[] parts = path.Split('/');
            if (parts.Length != 2) return result;
            MapJson map = Controls().maps.FirstOrDefault(m => m.name == parts[0]);
            if (map == null || map.actions == null || map.actions.All(a => a.name != parts[1])) return result;
            found = true;
            bool inComposite = false;
            foreach (BindingJson b in map.bindings ?? new BindingJson[0])
            {
                if (b.isPartOfComposite)
                {
                    if (inComposite) result.Add(b);
                    continue;
                }

                inComposite = b.action == parts[1] && b.isComposite;
                if (b.action == parts[1]) result.Add(b);
            }

            return result;
        }

        private static IEnumerable<(string spread, string text)> AllTexts() =>
            ManualContent.Spreads.SelectMany(s => ManualContent.Texts(s).Select(t => (s.Id, t)));

        private static IEnumerable<(string spread, ManualMarkup.Token token)> AllTokens() =>
            AllTexts().SelectMany(x => ManualMarkup.Parse(x.text).Select(t => (x.spread, t)));

        [Test]
        public void EveryKeyIsAnActionBoundOnTheKeyboardAndThePad()
        {
            var problems = new List<string>();
            int keys = 0;
            foreach ((string spread, ManualMarkup.Token t) in AllTokens().Where(x => x.token.Kind == ManualMarkup.Kind.Key))
            {
                keys++;
                if (ManualMarkup.UiKeys.Contains(t.Value)) continue;
                string path = ManualMarkup.ActionPath(t.Value);
                if (path == null)
                {
                    problems.Add($"{spread}: {{{t.Value}}} is neither an action nor one of the book's own keys");
                    continue;
                }

                List<BindingJson> bindings = BindingsOf(path, out bool found);
                if (!found)
                {
                    problems.Add($"{spread}: {{{t.Value}}} names no action in the controls asset");
                    continue;
                }

                bool keyboard = bindings.Any(b => b.path != null && (b.path.StartsWith("<Keyboard>") || b.path.StartsWith("<Mouse>")));
                bool pad = bindings.Any(b => b.path != null && b.path.StartsWith("<Gamepad>"));
                if (!keyboard || !pad) problems.Add($"{spread}: {path} is not bound on {(keyboard ? "a pad" : "the keyboard")}");
                if (t.Value.StartsWith("axis"))
                {
                    bool positive = bindings.Any(b => b.isPartOfComposite && b.name == "positive");
                    bool negative = bindings.Any(b => b.isPartOfComposite && b.name == "negative");
                    if (!positive || !negative) problems.Add($"{spread}: {path} has no positive/negative axis for {{{t.Value}}}");
                }
            }

            Assert.Greater(keys, 30, "the manual names the controls");
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void TheWalkingAndLookingKeysAreTheirActions()
        {
            BindingsOf("Player/Move", out bool move);
            BindingsOf("Player/Look", out bool look);
            Assert.IsTrue(move && look, "{move} and {look} read Player/Move and Player/Look");
        }

        /// <summary>A key spelt out in the prose would go stale with the bindings and lie to a pad player.</summary>
        [Test]
        public void NoKeyIsWrittenByHand()
        {
            var problems = new List<string>();
            // "press E", "hold Shift", "press the F key": a verb of pressing followed by a key's name. A placeholder starts
            // with a brace, and "the hold keeps it" or "a lamp holds a figure" are no presses.
            var pressed = new Regex(@"\b(?i:press(es)?|hold(s)?|tap(s)?|click(s)?)\s+(the\s+)?[A-Z0-9][A-Za-z0-9]{0,8}\b");
            var named = new Regex(@"\b(Shift|Ctrl|Control|Alt|Spacebar|Space bar|Esc|Escape|Enter|Tab|LMB|RMB|Mouse ?\d|F\d{1,2})\b");
            var lettered = new Regex(@"\b(key|button)s?\s+[A-Z0-9]\b|\b[A-Z0-9]\s+(key|button)\b|\[[A-Za-z0-9]{1,6}\]");
            foreach ((string spread, string text) in AllTexts())
            {
                string prose = string.Concat(ManualMarkup.Parse(text).Where(t => t.Kind != ManualMarkup.Kind.Key).Select(t => t.Value));
                if (pressed.IsMatch(text)) problems.Add($"{spread}: '{pressed.Match(text).Value}' names a key by hand: {text}");
                if (named.IsMatch(prose)) problems.Add($"{spread}: names the key '{named.Match(prose).Value}' by hand: {text}");
                if (lettered.IsMatch(prose)) problems.Add($"{spread}: spells a key out ('{lettered.Match(prose).Value}'): {text}");
            }

            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void LinksLeadToSpreadsAndTheContentsListsEveryChapter()
        {
            var ids = new HashSet<string>(ManualContent.Spreads.Select(s => s.Id));
            Assert.AreEqual(ManualContent.Spreads.Length, ids.Count, "spread ids are unique");
            var broken = AllTokens().Where(x => x.token.Kind == ManualMarkup.Kind.Link && !ids.Contains(x.token.Target))
                .Select(x => $"{x.spread}: [[{x.token.Value}|{x.token.Target}]]").ToList();
            Assert.IsEmpty(broken, "links to no spread:\n" + string.Join("\n", broken));
            ManualSpread title = ManualContent.Spreads[0];
            var listed = title.List.SelectMany(ManualMarkup.Parse).Where(t => t.Kind == ManualMarkup.Kind.Link).Select(t => t.Target).ToList();
            CollectionAssert.AreEqual(ManualContent.Spreads.Skip(1).Select(s => s.Id).ToList(), listed, "the contents page links every chapter, in order");
        }

        [Test]
        public void ChaptersAreNumberedAndOneTopicEach()
        {
            string[] roman = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" };
            Assert.AreEqual(string.Empty, ManualContent.Spreads[0].Numeral, "the title spread has no chapter number");
            for (int i = 1; i < ManualContent.Spreads.Length; i++)
            {
                ManualSpread s = ManualContent.Spreads[i];
                Assert.AreEqual(roman[i - 1], s.Numeral, $"{s.Id} is chapter {roman[i - 1]}");
                Assert.IsFalse(string.IsNullOrWhiteSpace(s.Title) || string.IsNullOrWhiteSpace(s.Subtitle), $"{s.Id} has a title and a subtitle");
                Assert.IsTrue(s.Paragraphs.Length > 0 && s.Paragraphs.All(p => !string.IsNullOrWhiteSpace(p)), $"{s.Id} has text");
            }
        }

        [Test]
        public void EverySpreadHasItsPlateAndTheBookItsArt()
        {
            string plates = Path.Combine(ManualFolder, "Plates");
            var numbers = new HashSet<string>();
            foreach (ManualSpread s in ManualContent.Spreads)
            {
                Assert.IsTrue(Regex.IsMatch(s.Plate ?? string.Empty, @"^\d\d$"), $"{s.Id}: plate number '{s.Plate}'");
                Assert.IsTrue(numbers.Add(s.Plate), $"{s.Id}: plate {s.Plate} is used twice");
                bool exists = Directory.Exists(plates) && Directory.GetFiles(plates, $"T_Manual_Plate_{s.Plate}_*.png").Length == 1;
                Assert.IsTrue(exists, $"{s.Id}: no T_Manual_Plate_{s.Plate}_*.png in {plates} (build_manual_plates.py)");
            }

            foreach (string art in new[] { "T_Manual_Book.png", "T_Manual_LeafLeft.png", "T_Manual_LeafRight.png", "T_Manual_Vignette.png", "T_Manual_Divider.png", "T_Manual_Book.layout.json" })
                Assert.IsTrue(File.Exists(Path.Combine(ManualFolder, art)), art + " is missing (make_manual.py)");
        }
    }
}
