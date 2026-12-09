#if UNITY_EDITOR || DEVELOPMENT_BUILD || SUBGAME_DEMO
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace SubGame.Playtest
{
    /// <summary>
    /// The diver's manual (D-157), through the real input path.
    /// <list type="bullet">
    /// <item><c>book</c>: the lectern by the gangway offers the book and E opens it at the title spread; solo, the world stops
    /// and the cursor comes free. D turns every spread in turn: each page is read for a key the bindings could not name,
    /// for type running into the folio and for its plate, and photographed into Docs/Screenshots/Manual. A, the arrows,
    /// Page Up/Down, Home, the wheel, a click on either page, a contents link and the pad's d-pad and shoulders turn it,
    /// and a second press or wheel tick while a leaf is still turning turns on from the spread it is bringing in;
    /// Escape, E (without opening it again at the lectern) and the pad's B close it, and it opens again where it was left.
    /// The pause plate's MANUAL row opens it over the plate and Escape comes back to the plate.</item>
    /// <item><c>coopbook</c>: with the development build joined as a second diver, the host reads the book and nothing
    /// stops: time runs, the crewmate keeps moving on the host and on their own machine.</item>
    /// </list>
    /// </summary>
    public partial class PlaytestBot
    {
        private IEnumerator BookScenario()
        {
            DiverController d = DiverController.Local;
            GameUI ui = GameUI.Instance;
            ManualLectern lectern = FindAnyObjectByType<ManualLectern>();
            if (!Check(ui != null && lectern != null, "the station has the manual's lectern and the UI is up")) yield break;
            SetGameView(1920, 1080);
            string shots = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Screenshots", "Manual");
            Directory.CreateDirectory(shots);
            VisualElement root = ui.GetComponent<UIDocument>().rootVisualElement;

            // ---- 1. The lectern: its reading side, the prompt, E.
            yield return WalkUpToLectern(lectern);
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            string prompt = it != null && it.HasTarget ? it.Prompt : "-";
            Check(prompt == "Read the diver's manual", $"looking at the open book on the lectern offers to read it (prompt '{prompt}')");
            yield return ShotTo(Path.Combine(shots, "manual_lectern.jpg"));
            yield return Tap(Key.E);
            yield return Wait(0.6f);
            Check(ui.BookOpen && ui.BookSpread == 0, $"E at the lectern opens the manual at the title spread (open {ui.BookOpen}, spread {ui.BookSpread})");
            Check(Time.timeScale == 0f && AudioListener.pause && UIState.InputBlocked && Cursor.lockState != CursorLockMode.Locked,
                $"solo, the open book stops the world like the pause plate and frees the cursor (timeScale {Time.timeScale}, listener paused {AudioListener.pause}, cursor {Cursor.lockState})");
            Vector3 still = d.Position;
            Hold(Key.W);
            yield return WaitRealtime(0.4f);
            Release(Key.W);
            yield return null;
            Check(Vector3.Distance(d.Position, still) < 0.05f, "W does not walk the diver while the book is open");

            // ---- 2. Every spread with D: the keys, the fit, the plate, a photograph.
            for (int i = 0; i < ManualContent.Spreads.Length; i++)
            {
                if (i > 0)
                {
                    yield return Tap(Key.D);
                    if (i == 3)
                    {
                        // The leaf mid-turn, folding over the spine.
                        yield return WaitRealtime(0.2f);
                        Check(ui.BookTurning, "a leaf is turning");
                        yield return ShotTo(Path.Combine(shots, "manual_turning.jpg"));
                    }

                    yield return BookSettled(ui);
                }

                Check(ui.BookSpread == i, $"D turns to spread {i} ({ManualContent.Spreads[i].Id}); showing {ui.BookSpread}");
                yield return WaitRealtime(0.35f);
                CheckSpread(root, i);
                yield return ShotTo(Path.Combine(shots, $"manual_{i:00}_{ManualContent.Spreads[i].Id}.jpg"));
            }

            int last = ManualContent.Spreads.Length - 1;
            yield return Tap(Key.D);
            yield return BookSettled(ui);
            Check(ui.BookSpread == last && !ui.BookTurning, "D on the last spread stays there");

            // ---- 3. The other ways to turn.
            yield return TurnCheck(ui, Key.A, last - 1, "A turns back");
            yield return TurnCheck(ui, Key.LeftArrow, last - 2, "the left arrow turns back");
            yield return TurnCheck(ui, Key.RightArrow, last - 1, "the right arrow turns on");
            yield return TurnCheck(ui, Key.PageUp, last - 2, "Page Up turns back");
            yield return TurnCheck(ui, Key.PageDown, last - 1, "Page Down turns on");
            yield return TurnCheck(ui, Key.Home, 0, "Home goes back to the title spread");
            yield return TurnCheck(ui, Key.A, 0, "A on the title spread stays there");

            // A second D while the first leaf is still turning (it takes 0.55 s) turns on again.
            yield return Tap(Key.D);
            yield return WaitRealtime(0.1f);
            bool midTurn = ui.BookTurning;
            yield return Tap(Key.D);
            yield return BookSettled(ui);
            Check(midTurn && ui.BookSpread == 2, $"D pressed again while the leaf turns turns on again (spread {ui.BookSpread}, want 2; pressed mid-turn {midTurn})");
            yield return TurnCheck(ui, Key.Home, 0, "and Home goes back");

            VisualElement bookEl = root.Q("Book");
            Rect b = bookEl != null ? bookEl.worldBound : Rect.zero;
            Vector2 centre = PanelToScreen(root, b.center);
            yield return Scroll(centre, -120f);
            yield return BookSettled(ui);
            Check(ui.BookSpread == 1, $"the wheel turns on (spread {ui.BookSpread})");
            yield return WaitRealtime(0.3f);
            yield return Scroll(centre, 120f);
            yield return BookSettled(ui);
            Check(ui.BookSpread == 0, $"and back (spread {ui.BookSpread})");
            yield return WaitRealtime(0.3f);
            // A spun wheel: its ticks come faster than a leaf turns (BookView takes one every 0.25 s).
            yield return Scroll(centre, -120f);
            yield return WaitRealtime(0.27f);
            midTurn = ui.BookTurning;
            yield return Scroll(centre, -120f);
            yield return BookSettled(ui);
            Check(midTurn && ui.BookSpread == 2, $"two wheel ticks while a leaf turns turn two spreads (spread {ui.BookSpread}, want 2; ticked mid-turn {midTurn})");
            yield return TurnCheck(ui, Key.Home, 0, "and Home goes back");
            yield return ClickScreen(PanelToScreen(root, new Vector2(b.xMin + b.width * 0.75f, b.center.y)));
            yield return BookSettled(ui);
            Check(ui.BookSpread == 1, $"a click on the right page turns on (spread {ui.BookSpread})");
            yield return ClickScreen(PanelToScreen(root, new Vector2(b.xMin + b.width * 0.25f, b.center.y)));
            yield return BookSettled(ui);
            Check(ui.BookSpread == 0, $"a click on the left page turns back (spread {ui.BookSpread})");

            // The contents: a click on "The Quota" turns straight to its chapter.
            int quota = ManualContent.IndexOf("quota");
            Label link = VisibleLabels(root).FirstOrDefault(l => l.text.Contains("spread:quota"));
            if (Check(link != null, "the contents page shows the link to The Quota"))
            {
                float em = link.resolvedStyle.fontSize;
                Rect r = link.worldBound;
                yield return ClickScreen(PanelToScreen(root, new Vector2(r.xMin + em * 2.4f, r.yMin + Mathf.Min(r.height * 0.5f, em * 0.7f))));
                yield return BookSettled(ui);
                Check(ui.BookSpread == quota, $"the contents link turns to The Quota (spread {ui.BookSpread}, want {quota})");
            }

            // ---- 4. Closing, and opening again where it was left.
            int leftAt = ui.BookSpread;
            yield return Tap(Key.Escape);
            yield return WaitRealtime(0.4f);
            Check(!ui.BookOpen && Time.timeScale > 0f && !AudioListener.pause && !UIState.InputBlocked && Cursor.lockState == CursorLockMode.Locked,
                $"Escape closes the book and the world runs again (timeScale {Time.timeScale}, cursor {Cursor.lockState})");
            Check(!ui.PauseOpen, "the same Escape does not open the pause plate");
            yield return Tap(Key.E);
            yield return Wait(0.5f);
            Check(ui.BookOpen && ui.BookSpread == leftAt, $"E opens it again at the spread it was left on ({ui.BookSpread}, want {leftAt})");
            yield return Tap(Key.E);
            yield return Wait(0.5f);
            Check(!ui.BookOpen && !UIState.InputBlocked, "E closes it, and the same press does not open it again at the lectern");

            // ---- 5. From the pause plate: RESUME, SETTINGS, MANUAL.
            yield return Tap(Key.Escape);
            yield return WaitRealtime(0.4f);
            for (int i = 0; i < 2; i++)
            {
                yield return Tap(Key.S);
                yield return WaitRealtime(0.2f);
            }

            yield return Tap(Key.Enter);
            yield return WaitRealtime(0.5f);
            Check(ui.BookOpen && ui.PauseOpen, "the pause plate's MANUAL row opens the book over the plate");
            yield return TurnCheck(ui, Key.D, leftAt + 1, "its pages turn as from the lectern");
            yield return ShotTo(Path.Combine(shots, "manual_from_pause.jpg"));
            yield return Tap(Key.Escape);
            yield return WaitRealtime(0.4f);
            Check(!ui.BookOpen && ui.PauseOpen && Time.timeScale == 0f, "Escape closes the book back to the pause plate, still paused");
            for (int i = 0; i < 3 && ui.PauseOpen; i++)
            {
                yield return Tap(Key.Escape);
                yield return WaitRealtime(0.3f);
            }

            Check(!ui.PauseOpen && Time.timeScale > 0f, "and Escape on the plate resumes");

            // ---- 6. The pad: the d-pad and shoulders turn, the hints and the keys switch to its buttons, B closes.
            pad = InputSystem.AddDevice<Gamepad>("PlaytestPad");
            yield return WaitRealtime(0.2f);
            yield return Tap(Key.E);
            yield return Wait(0.5f);
            int at = ui.BookSpread;
            yield return PadPress(GamepadButton.DpadRight);
            yield return BookSettled(ui);
            Check(ui.BookSpread == Mathf.Min(at + 1, last) && DeviceGlyphs.UsingGamepad, $"the pad's d-pad turns on, and the book now shows pad buttons (spread {ui.BookSpread})");
            Label hint = root.Q("Manual")?.Q<Label>(className: "hint");
            Check(hint != null && hint.text.Contains("D-PAD"), $"the book's hint names the d-pad ('{(hint != null ? hint.text : "-")}')");
            while (ui.BookSpread < last)
            {
                int before = ui.BookSpread;
                yield return PadPress(GamepadButton.RightShoulder);
                yield return BookSettled(ui);
                if (!Check(ui.BookSpread == before + 1, $"the right shoulder turns on (spread {ui.BookSpread})")) break;
            }

            yield return WaitRealtime(0.35f);
            CheckSpread(root, last);
            yield return ShotTo(Path.Combine(shots, $"manual_{last:00}_{ManualContent.Spreads[last].Id}_gamepad.jpg"));
            yield return PadPress(GamepadButton.LeftShoulder);
            yield return BookSettled(ui);
            Check(ui.BookSpread == last - 1, $"the left shoulder turns back (spread {ui.BookSpread})");
            yield return PadPress(GamepadButton.East);
            yield return WaitRealtime(0.4f);
            Check(!ui.BookOpen && Time.timeScale > 0f, "B closes the book");
            InputSystem.RemoveDevice(pad);
            pad = null;
            yield return Tap(Key.W);
            Check(!DeviceGlyphs.UsingGamepad, "a key press puts the keyboard's names back");
        }

        /// <summary>The host reads the manual with a second diver joined from the development build: in a crew the book
        /// stops nothing (D-157). Needs Builds/Win64 (PlayerBuilder.Build).</summary>
        private IEnumerator CoopBookScenario()
        {
            string root = Path.GetDirectoryName(Application.dataPath) ?? ".";
            string exe = Path.Combine(root, "Builds", "Win64", "SubmarineGame.exe");
            if (!Check(File.Exists(exe), "the development build to join as the second diver (Builds/Win64)")) yield break;
            SetGameView(1920, 1080);
            var transport = NetworkManager.Singleton.NetworkConfig.NetworkTransport as UnityTransport;
            ushort port = transport != null ? transport.ConnectionData.Port : (ushort)7777;
            coopLogPath = Path.Combine(root, "Docs", "Playtest", "Logs", "playtest_coopbook_client.log");
            string playerLog = Path.Combine(root, "Temp", "coopbook_client_player.log");
            if (File.Exists(coopLogPath)) File.Delete(coopLogPath);
            coopClient = Process.Start(new ProcessStartInfo(exe,
                $"-client -ip 127.0.0.1 -port {port} -coopclient -cooplog \"{coopLogPath}\" -screen-fullscreen 0 -screen-width 960 -screen-height 540 -logFile \"{playerLog}\"")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? root,
            });
            Log($"started the second diver's build (pid {(coopClient != null ? coopClient.Id : -1)}) for 127.0.0.1:{port}");
            DiverController remote = null;
            float t;
            for (t = 0f; t < 150f && remote == null; t += Time.unscaledDeltaTime)
            {
                remote = DiverController.All.FirstOrDefault(x => x != null && x.IsSpawned && !x.IsOwner);
                yield return null;
            }

            if (!Check(remote != null, $"the second diver joined over the network ({t:0} s)"))
            {
                StopCoopClient();
                yield break;
            }

            yield return Wait(4f);
            GameUI ui = GameUI.Instance;
            ManualLectern lectern = FindAnyObjectByType<ManualLectern>();
            if (!Check(ui != null && lectern != null, "the lectern and the UI are up")) yield break;
            yield return WalkUpToLectern(lectern);
            yield return Tap(Key.E);
            yield return Wait(0.6f);
            Check(ui.BookOpen && Time.timeScale == 1f && !AudioListener.pause,
                $"in a crew the host's book opens and the world keeps running (open {ui.BookOpen}, timeScale {Time.timeScale}, listener paused {AudioListener.pause})");
            float clock = Time.time;
            yield return WaitRealtime(1f);
            Check(Time.time - clock > 0.8f, $"game time runs while the host reads ({Time.time - clock:0.00} s in a second)");

            // The crewmate walks on: the host asks their machine to move them, and both machines see it.
            Vector3 spot = lectern.transform.TransformPoint(new Vector3(1.6f, 0f, 1.6f));
            spot.y = 0.02f;
            int mark = CoopMark();
            remote.DebugPlaceRemote(false, spot, spot + Vector3.forward);
            for (t = 0f; t < 6f && Vector3.Distance(Ground(remote.transform.position), Ground(spot)) > 0.4f; t += Time.unscaledDeltaTime) yield return null;
            Check(Vector3.Distance(Ground(remote.transform.position), Ground(spot)) <= 0.4f,
                $"the crewmate moves while the host reads: the host sees them at {Fmt(remote.transform.position)} ({t:0.0} s)");
            yield return WaitRealtime(1f);
            Check(CoopWorldPosition(mark, out Vector3 theirs) && Vector3.Distance(Ground(theirs), Ground(spot)) <= 0.5f,
                $"and on their own machine they stand there, unpaused ({Fmt(theirs)})");
            yield return TurnCheck(ui, Key.D, ui.BookSpread + 1, "the host's pages turn in a crew");
            yield return ShotTo(Path.Combine(root, "Docs", "Screenshots", "Manual", "manual_coop_host.jpg"));
            yield return Tap(Key.Escape);
            yield return WaitRealtime(0.4f);
            Check(!ui.BookOpen && Time.timeScale == 1f && !UIState.InputBlocked, "Escape closes it; time never stopped");
            Log("  the client's log:\n" + CoopLog());
            StopCoopClient();
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The point on the floor plane (PlaytestBot.Flat is a direction).</summary>
        private static Vector3 Ground(Vector3 v) => new Vector3(v.x, 0f, v.z);

        /// <summary>Stands on the lectern's reading side and looks at the open book.</summary>
        private IEnumerator WalkUpToLectern(ManualLectern lectern)
        {
            DiverController d = DiverController.Local;
            Transform lt = lectern.transform;
            Vector3 book = lt.TransformPoint(new Vector3(0f, 1.08f, 0.03f));
            Vector3 stand = lt.TransformPoint(new Vector3(0f, 0f, 0.95f));
            stand.y = 0.02f;
            d.DebugTeleportWorld(stand, book);
            yield return Wait(0.6f);
            yield return LookAtPoint(book);
            yield return Wait(0.3f);
        }

        private IEnumerator TurnCheck(GameUI ui, Key key, int expect, string what)
        {
            yield return Tap(key);
            yield return BookSettled(ui);
            Check(ui.BookSpread == expect, $"{what} (spread {ui.BookSpread}, want {expect})");
            yield return WaitRealtime(0.15f);
        }

        /// <summary>Waits for a turning leaf to come down (the book animates in real time, paused or not).</summary>
        private static IEnumerator BookSettled(GameUI ui)
        {
            yield return null;
            float until = Time.realtimeSinceStartup + 2f;
            while (ui.BookTurning && Time.realtimeSinceStartup < until) yield return null;
            yield return null;
            yield return null;
        }

        private static IEnumerator WaitRealtime(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        private IEnumerator PadPress(GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            for (int i = 0; i < 3; i++) yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return null;
        }

        /// <summary>A panel point (UI Toolkit, y down) as the mouse's screen position (pixels, y up).</summary>
        private static Vector2 PanelToScreen(VisualElement root, Vector2 p)
        {
            Rect panel = root.panel != null ? root.panel.visualTree.layout : root.layout;
            float sx = panel.width > 0f ? Screen.width / panel.width : 1f;
            float sy = panel.height > 0f ? Screen.height / panel.height : 1f;
            return new Vector2(p.x * sx, Screen.height - p.y * sy);
        }

        private IEnumerator ClickScreen(Vector2 at)
        {
            MouseDelta(Vector2.zero, at);
            yield return null;
            yield return null;
            MouseDelta(Vector2.zero, at, true);
            yield return null;
            yield return null;
            MouseDelta(Vector2.zero, at);
            yield return null;
            yield return null;
        }

        private IEnumerator Scroll(Vector2 at, float amount)
        {
            MouseDelta(Vector2.zero, at);
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at, scroll = new Vector2(0f, amount) });
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
            yield return null;
            yield return null;
        }

        private static bool Shown(VisualElement e)
        {
            for (VisualElement v = e; v != null; v = v.parent)
            {
                IResolvedStyle s = v.resolvedStyle;
                if (s.display == DisplayStyle.None || s.visibility == Visibility.Hidden || s.opacity <= 0.01f) return false;
            }

            return true;
        }

        private static List<Label> VisibleLabels(VisualElement root)
        {
            VisualElement book = root.Q("Book");
            if (book == null) return new List<Label>();
            return book.Query<Label>().ToList().Where(l => l.worldBound.width > 1f && l.worldBound.height > 1f && Shown(l)).ToList();
        }

        /// <summary>The spread on show, as the player sees it: the text page's blocks with every key named (BookView writes "?"
        /// for an action the controls asset lacks), the type clear of the folio, and the spread's own plate.</summary>
        private void CheckSpread(VisualElement root, int index)
        {
            ManualAssets a = ManualAssets.Get();
            VisualElement book = root.Q("Book");
            if (!Check(book != null && a != null, "the book is drawn")) return;
            Rect b = book.worldBound;
            float gutter = b.xMin + a.pageLeft.xMax / a.canvas.x * b.width;
            float top = b.yMin + a.pageLeft.yMin / a.canvas.y * b.height;
            float pageH = a.pageLeft.height / a.canvas.y * b.height;
            List<Label> text = VisibleLabels(root).Where(l => l.worldBound.center.x < gutter && !l.text.StartsWith("— ")).ToList();
            int unnamed = text.Count(l => l.text.Contains(">?</size>") || l.text.Contains("<size=90%></size>"));
            float bottom = text.Count > 0 ? text.Max(l => l.worldBound.yMax) : 0f;
            float limit = top + pageH * 0.89f;
            string id = ManualContent.Spreads[index].Id;
            Check(text.Count >= 3 && unnamed == 0, $"spread {index} ({id}): {text.Count} blocks of type, every key named by its binding ({unnamed} unnamed)");
            Check(bottom > top && bottom <= limit, $"spread {index} ({id}): the type ends above the folio ({bottom - top:0} of {pageH:0} px down the page, limit {limit - top:0})");
            // BookView shrinks a page's type until it clears the folio; a page shrunk far sets visibly smaller than its
            // neighbours, so its text wants cutting rather than more shrinking.
            Label body = text.FirstOrDefault(l => l.text.StartsWith("<align=\"justified\">"));
            float scale = body != null && book.layout.height > 0f ? body.resolvedStyle.fontSize / (book.layout.height * BookView.BodySize) : 0f;
            Check(scale >= 0.9f, $"spread {index} ({id}): the body type sets at {scale:0.00} of the book's size (0.90 or more, as on every spread)");
            Image plate = book.Query<Image>().ToList().FirstOrDefault(im => im.image != null && im.image.name.StartsWith("T_Manual_Plate_") && im.worldBound.width > 1f && Shown(im));
            string want = "T_Manual_Plate_" + ManualContent.Spreads[index].Plate + "_";
            Check(plate != null && plate.image.name.StartsWith(want), $"spread {index} ({id}): the right page shows its plate ({(plate != null ? plate.image.name : "none")})");
            string keys = string.Join(" | ", text.SelectMany(l => System.Text.RegularExpressions.Regex.Matches(l.text, @"<size=90%>([^<]*)</size>").Cast<System.Text.RegularExpressions.Match>())
                .Select(m => m.Groups[1].Value).Distinct());
            if (keys.Length > 0) Log($"  spread {index} keys: {keys}");
        }
    }
}
#endif
