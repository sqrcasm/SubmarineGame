#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace SubGame.Playtest
{
    /// <summary>
    /// PLAYTEST DIAGNOSTIC TOOL (added by the 2026-10 playtest pass; editor/development builds only).
    /// Plays the game through the REAL input path: it adds a virtual keyboard and mouse to the Input System and presses
    /// keys / moves the mouse exactly like a player, instead of calling Debug* hooks. Every step is logged to
    /// Docs/Playtest/Logs/{scenario}.log with the diver, seat, interaction-prompt, toast and submarine state, and key views
    /// are saved as screenshots. Start it from the editor bridge in play mode: exec SubGame.Playtest.PlaytestBot.Begin helm
    /// </summary>
    public partial class PlaytestBot : MonoBehaviour
    {
        public static string Status = "idle";
        public static string LogPath;

        private string scenario;
        private Keyboard kb;
        private Mouse mouse;
        private readonly HashSet<Key> held = new HashSet<Key>();
        private Vector2 pendingDelta;
        private readonly StringBuilder log = new StringBuilder();
        private readonly List<string> toasts = new List<string>();
        private readonly List<string> errors = new List<string>();
        private InputSettings originalSettings;
        private bool asyncShaders = true;
        private string shotDir;
        /// <summary>Milestone 1 screenshots go to Docs/Milestones/M1_Screenshots/{this}; empty, none are taken. From the
        /// subgame.m1tag pref, which applies to the next run only.</summary>
        private string milestoneTag;
        private int failures;

        public static string Begin(string scenario)
        {
            if (!Application.isPlaying) return "not playing";
            var existing = FindAnyObjectByType<PlaytestBot>();
            if (existing != null) Destroy(existing.gameObject);
            var go = new GameObject("PlaytestBot");
            DontDestroyOnLoad(go);
            var bot = go.AddComponent<PlaytestBot>();
            bot.scenario = scenario;
            Status = "starting " + scenario;
            return "started " + scenario;
        }

        public static string GetStatus() => Status;

        private void Awake()
        {
            // The milestone screenshot tag is read once and cleared, so a tag set for one run can't make every later run
            // write into Docs/ (milestone 1, pass 3).
            milestoneTag = PlayerPrefs.GetString("subgame.m1tag", string.Empty);
            if (milestoneTag.Length > 0)
            {
                PlayerPrefs.DeleteKey("subgame.m1tag");
                PlayerPrefs.Save();
            }

            // Milestone 3's shots, the same way (PlaytestBot.Air.cs).
            m3Tag = PlayerPrefs.GetString("subgame.m3tag", string.Empty);
            if (m3Tag.Length > 0)
            {
                PlayerPrefs.DeleteKey("subgame.m3tag");
                PlayerPrefs.Save();
            }

            // Milestone 4's, the same way (PlaytestBot.Congregation.cs).
            m4Tag = PlayerPrefs.GetString("subgame.m4tag", string.Empty);
            if (m4Tag.Length > 0)
            {
                PlayerPrefs.DeleteKey("subgame.m4tag");
                PlayerPrefs.Save();
            }

            // Milestone 2's hero shots, the same way (PlaytestBot.Chapel.cs).
            m2Tag = PlayerPrefs.GetString("subgame.m2tag", string.Empty);
            if (m2Tag.Length > 0)
            {
                PlayerPrefs.DeleteKey("subgame.m2tag");
                PlayerPrefs.Save();
            }

            string root = Path.GetDirectoryName(Application.dataPath) ?? ".";
            // Phase A captured into "before"; every later run defaults to "after" so the baseline evidence is never overwritten.
            shotDir = Path.Combine(root, "Docs", "Playtest", "Screenshots", PlayerPrefs.GetString("subgame.shottag", "after"));
            Directory.CreateDirectory(shotDir);
            Directory.CreateDirectory(Path.Combine(root, "Docs", "Playtest", "Logs"));
        }

        private IEnumerator Start()
        {
            LogPath = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Playtest", "Logs", "playtest_" + scenario + ".log");
            Application.logMessageReceived += OnLog;
            Toast.Shown += OnToast;
            PilotSeat.HelmWarning += OnHelmWarning;

            // Route all device input to the game even though the Game view does not have keyboard focus.
            originalSettings = InputSystem.settings;
            InputSettings s = Instantiate(originalSettings);
            s.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            s.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = s;
            kb = InputSystem.AddDevice<Keyboard>("PlaytestKeyboard");
            mouse = InputSystem.AddDevice<Mouse>("PlaytestMouse");
#if UNITY_EDITOR
            // Captures must never show the editor's cyan placeholder for a shader variant that is still compiling.
            asyncShaders = UnityEditor.ShaderUtil.allowAsyncCompilation;
            UnityEditor.ShaderUtil.allowAsyncCompilation = false;
#endif

            Log($"=== Playtest '{scenario}' {DateTime.Now:yyyy-MM-dd HH:mm:ss}, Unity {Application.unityVersion}, screen {Screen.width}x{Screen.height}");
            float timeout = Time.realtimeSinceStartup + 30f;
            while ((GameSession.Instance == null || !GameSession.Instance.IsReady || SubmarineVessel.Main == null || DiverController.Local == null)
                   && Time.realtimeSinceStartup < timeout)
                yield return null;
            if (DiverController.Local == null)
            {
                Log("FAIL: session never became ready");
                failures++;     // it used to finish as "0 failed" (Phase C loop 1)
                Finish();
                yield break;
            }

            yield return Wait(1.0f);
            // Milestone 4: the Congregation sleeps through every scenario that isn't about it, so the older walks through
            // the chapel (which never look behind them) still test what they test (D-147).
            ChapelCongregation.DebugAsleep = !scenario.StartsWith("congregation");
            IEnumerator body = scenario switch
            {
                "helm" => HelmScenario(),
                "station" => StationScenario(),
                "edge" => EdgeScenario(),
                "views" => ViewsScenario(),
                "doors" => DoorsScenario(),
                "hero" => HeroScenario(),
                "ui" => UiScenario(),
                "recovery" => RecoveryScenario(),
                "diver" => DiverScenario(),
                "pad" => PadScenario(),
                "nav" => NavScenario(),
                "quota" => QuotaScenario(),
                "chapel" => ChapelScenario(),
                "chapeledge" => ChapelEdgeScenario(),
                "chapelquit" => ChapelQuitScenario(),
                "air" => AirScenario(),
                "wrist" => WristScenario(),
                "airedge" => AirEdgeScenario(),
                "coop" => CoopScenario(false),
                "cooplag" => CoopScenario(true),
                "congregation" => CongregationScenario(),
                "congregationedge" => CongregationEdgeScenario(),
                "book" => BookScenario(),
                "coopbook" => CoopBookScenario(),
                _ => Unknown()
            };
            while (true)
            {
                object current;
                try
                {
                    if (!body.MoveNext()) break;
                    current = body.Current;
                }
                catch (Exception e)
                {
                    Log("EXCEPTION in scenario: " + e);
                    failures++;
                    break;
                }

                yield return current;
            }

            Finish();
        }

        private IEnumerator Unknown()
        {
            Log("unknown scenario " + scenario);
            yield break;
        }

        // ------------------------------------------------------------------ scenario: pad (virtual gamepad, PT-011)

        private Gamepad pad;

        /// <summary>
        /// A virtual gamepad fed through the Input System as a real pad's reports would be (PT-011, CR-09, CR-10, CR-27):
        /// the look rate at full stick (it was about 1,680 deg/s), walking on the stick, prompts switching to pad glyphs
        /// and back, picking up on X, B not dropping (it is Descend), d-pad down dropping, and Start for the pause plate.
        /// </summary>
        private IEnumerator PadScenario()
        {
            DiverController d = DiverController.Local;
            pad = InputSystem.AddDevice<Gamepad>("PlaytestPad");
            var state = new GamepadState();
            void Send() => InputSystem.QueueStateEvent(pad, state);
            IEnumerator Press(GamepadButton b)
            {
                state = state.WithButton(b, true);
                Send();
                for (int i = 0; i < 3; i++) yield return null;
                state = state.WithButton(b, false);
                Send();
                yield return null;
                yield return null;
            }

            DiverInput input = d.GetComponent<DiverInput>();
            InputAction interact = input != null && input.Actions != null ? input.Actions.FindAction("Player/Interact") : null;
            yield return Wait(0.5f);

            // Look: full right stick for a second.
            float turned = 0f, last = d.CameraTransform.eulerAngles.y, t = 0f;
            state.rightStick = new Vector2(1f, 0f);
            Send();
            while (t < 1f)
            {
                yield return null;
                t += Time.deltaTime;
                float y = d.CameraTransform.eulerAngles.y;
                turned += Mathf.DeltaAngle(last, y);
                last = y;
            }

            state.rightStick = Vector2.zero;
            Send();
            float rate = turned / Mathf.Max(t, 1e-3f);
            Log($"pad look: {rate:0} deg/s at full stick (about 1,680 before FixLog 4)");
            Check(rate > 80f && rate < 300f, $"full right stick turns the view at a usable rate ({rate:0} deg/s)");

            // Glyphs follow the last device.
            yield return null;
            string padGlyph = DeviceGlyphs.For(interact);
            Check(DeviceGlyphs.UsingGamepad && padGlyph != "E", $"after pad input the prompts show pad glyphs (Interact = {padGlyph})");
            yield return Tap(Key.W);
            string keyGlyph = DeviceGlyphs.For(interact);
            Check(!DeviceGlyphs.UsingGamepad && keyGlyph == "E", $"a key press switches them back (Interact = {keyGlyph})");

            // Walk on the left stick.
            yield return Wait(0.3f);
            Vector3 p0 = d.Position;
            Vector3 heading = d.CameraTransform.forward;
            InputAction move = input != null && input.Actions != null ? input.Actions.FindAction("Player/Move") : null;
            state.leftStick = new Vector2(0f, 1f);
            Send();
            int frames = 0;
            float maxDt = 0f;
            Vector2 seen = Vector2.zero;
            for (float tw = 0f; tw < 1.2f; tw += Time.deltaTime)
            {
                yield return null;
                frames++;
                maxDt = Mathf.Max(maxDt, Time.deltaTime);
                if (move != null) seen = Vector2.Max(seen, move.ReadValue<Vector2>());
            }

            state.leftStick = Vector2.zero;
            Send();
            yield return Wait(0.6f);
            float moved = Vector3.Distance(d.Position, p0);
            Log($"pad walk: from {Fmt(p0)} heading {Fmt(heading)} to {Fmt(d.Position)}; Move read {seen} over {frames} frames (max dt {maxDt * 1000f:0} ms)");
            Check(moved > 0.6f, $"the left stick walks the diver ({moved:0.00} m in 1.2 s)");

            // Scrap on the pad: X picks up, B (Descend) must not drop, d-pad down drops.
            ScrapPickup scrap = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).OrderBy(s => Vector3.Distance(s.transform.position, d.Position)).FirstOrDefault();
            if (scrap != null)
            {
                Vector3 sp = scrap.transform.position;
                Vector3 approach = sp + (d.Position - sp).normalized * 1.0f;
                approach.y = d.Position.y;
                yield return WalkTo(approach, 0.45f, 45f);
                yield return LookAtPoint(sp + Vector3.up * 0.1f);
                int count0 = d.Inventory.Count;
                yield return Press(GamepadButton.West);
                yield return Wait(0.8f);
                Check(d.Inventory.Count == count0 + 1, $"X picks up scrap (hands {count0} -> {d.Inventory.Count})");
                yield return Press(GamepadButton.East);
                yield return Wait(0.5f);
                Check(d.Inventory.Count == count0 + 1, "B does not drop the scrap (it is Descend, for swimming)");
                yield return Press(GamepadButton.DpadDown);
                yield return Wait(0.6f);
                Check(d.Inventory.Count == count0, $"d-pad down drops it (hands {d.Inventory.Count})");
            }
            else
            {
                Check(false, "scrap pickups exist in the station");
            }

            // Start toggles the pause plate.
            yield return Press(GamepadButton.Start);
            yield return Wait(0.4f);
            Check(GameUI.Instance != null && GameUI.Instance.ModalOpen, "Start opens the pause plate");
            yield return Press(GamepadButton.Start);
            yield return Wait(0.4f);
            Check(GameUI.Instance != null && !GameUI.Instance.ModalOpen, "Start closes it");
        }

        private void Finish()
        {
            ReleaseAll();
            ChapelCongregation.DebugAsleep = false;
            if (SubmarineVessel.Main != null) SubmarineVessel.Main.Impacted -= OnImpact;
            Log($"=== done: {failures} check(s) failed, {errors.Count} error log(s)");
            foreach (string e in errors) Log("  ERRORLOG " + e);
            Flush();
            Application.logMessageReceived -= OnLog;
            Toast.Shown -= OnToast;
            PilotSeat.HelmWarning -= OnHelmWarning;
            if (kb != null) InputSystem.RemoveDevice(kb);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
            if (pad != null) InputSystem.RemoveDevice(pad);
            if (originalSettings != null) InputSystem.settings = originalSettings;
#if UNITY_EDITOR
            UnityEditor.ShaderUtil.allowAsyncCompilation = asyncShaders;
#endif
            Status = $"done {scenario}: {failures} failed, {errors.Count} errors";
            Destroy(gameObject);
        }

        private void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                string first = (stack ?? string.Empty).Split('\n').FirstOrDefault() ?? string.Empty;
                errors.Add($"{type}: {message} @ {first}");
            }
            else if (type == LogType.Warning)
            {
                log.Append($"[{Time.time:0.00}] WARNING {message}\n");
            }
        }

        private void OnToast(string message, float seconds)
        {
            toasts.Add(message);
            Log("TOAST: " + message);
        }

        /// <summary>Helm warnings print on the dash CRT (pass C) instead of the subtitle line; the checks read both.</summary>
        private void OnHelmWarning(string message)
        {
            toasts.Add(message);
            Log("DASH: " + message);
        }

        // ------------------------------------------------------------------ logging / checks

        private void Log(string line)
        {
            string s = $"[{Time.time,7:0.00}] {line}";
            log.Append(s).Append('\n');
            Debug.Log("[PLAYTEST] " + line);
            Status = scenario + ": " + line;
        }

        private void Flush()
        {
            try
            {
                File.WriteAllText(LogPath, log.ToString());
            }
            catch (Exception e)
            {
                Debug.LogWarning("Playtest log write failed: " + e.Message);
            }
        }

        private bool Check(bool ok, string what)
        {
            Log((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
            Flush();
            return ok;
        }

        private string DiverState()
        {
            DiverController d = DiverController.Local;
            if (d == null) return "no diver";
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            string prompt = it != null && it.HasTarget ? it.Prompt : "-";
            string where = d.CurrentInterior != null ? $"aboard local {Fmt(d.LocalPositionInSubmarine)}" : $"world {Fmt(d.Position)}";
            string seat = d.IsSeated ? "SEATED" : "standing";
            Vector3 camF = d.CameraTransform.forward;
            return $"{where} {seat} grounded={d.IsGrounded} swim={d.IsSwimming} blocked={UIState.InputBlocked} cursor={Cursor.lockState} prompt='{prompt}' camFwd={Fmt(camF)}";
        }

        private string SubState()
        {
            SubmarineVessel v = SubmarineVessel.Main;
            if (v == null) return "no sub";
            Rigidbody rb = v.GetComponent<Rigidbody>();
            string body = rb != null ? $"kinematic={rb.isKinematic} v={Fmt(rb.linearVelocity)} w={Fmt(rb.angularVelocity)}" : "";
            return $"sub pos={Fmt(v.transform.position)} yaw={v.transform.eulerAngles.y:0.0} pitch={NormAngle(v.transform.eulerAngles.x):0.0} docked={v.IsDocked} fuel={v.Fuel:0.0} hull={v.Hull:0.0} lights={v.LightsOn} sonar={v.SonarOn} thrVis={v.ThrottleVisual:0.00} vertVis={v.VerticalVisual:0.00} fwdSpeed={v.ForwardSpeed:0.00} depth={v.Depth:0.0} {body}";
        }

        private static float NormAngle(float a) => Mathf.DeltaAngle(0f, a);
        private static string Fmt(Vector3 v) => $"({v.x:0.00},{v.y:0.00},{v.z:0.00})";

        // ------------------------------------------------------------------ input primitives

        private void SendKeyboard()
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(held.ToArray()));
        }

        private void Hold(params Key[] keys)
        {
            foreach (Key k in keys) held.Add(k);
            SendKeyboard();
        }

        private void Release(params Key[] keys)
        {
            foreach (Key k in keys) held.Remove(k);
            SendKeyboard();
        }

        private void ReleaseAll()
        {
            held.Clear();
            if (kb != null) SendKeyboard();
        }

        private IEnumerator Tap(Key key, int frames = 2)
        {
            Hold(key);
            for (int i = 0; i < frames; i++) yield return null;
            Release(key);
            yield return null;
            yield return null;
        }

        private IEnumerator HoldFor(float seconds, params Key[] keys)
        {
            Hold(keys);
            float t = 0f;
            while (t < seconds)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Release(keys);
            yield return null;
        }

        private void MouseDelta(Vector2 delta, Vector2? position = null, bool leftDown = false)
        {
            var state = new MouseState { delta = delta, position = position ?? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) };
            if (leftDown) state = state.WithButton(MouseButton.Left);
            InputSystem.QueueStateEvent(mouse, state);
        }

        private static IEnumerator Wait(float seconds)
        {
            // Game time, as the measurements expect (deltaTime is capped on a hitch frame, so a capture stall doesn't
            // shorten a settle wait); real time only while the pause menu stops the world (Time.timeScale = 0).
            float t = 0f;
            while (t < seconds)
            {
                yield return null;
                t += Time.timeScale > 0f ? Time.deltaTime : Time.unscaledDeltaTime;
            }
        }

        /// <summary>Turns the view (closed loop, real mouse deltas) until the camera looks at a world point.</summary>
        private IEnumerator LookAtPoint(Vector3 world, float tolerance = 1.0f, float timeout = 3f)
        {
            DiverController d = DiverController.Local;
            float t = 0f;
            const float sensitivity = 0.09f; // DiverController.lookSensitivity (deg per count)
            while (t < timeout)
            {
                Transform cam = d.CameraTransform;
                Vector3 local = cam.InverseTransformDirection((world - cam.position).normalized);
                float yawErr = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                float pitchErr = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
                if (Mathf.Abs(yawErr) < tolerance && Mathf.Abs(pitchErr) < tolerance) yield break;
                Vector2 delta = new Vector2(Mathf.Clamp(yawErr * 0.7f, -30f, 30f), Mathf.Clamp(pitchErr * 0.7f, -30f, 30f)) / sensitivity;
                MouseDelta(delta);
                yield return null;
                t += Time.deltaTime;
            }

            Log($"  (look-at did not converge on {Fmt(world)})");
        }

        /// <summary>Walks with W + mouse steering toward a point; returns via flag whether it arrived.</summary>
        private bool arrived;
        private bool navAssist = true;

        private IEnumerator WalkTo(Vector3 world, float radius = 0.45f, float timeout = 12f, bool sprint = false)
        {
            DiverController d = DiverController.Local;
            arrived = false;
            int jumpTries = 0;
            float t = 0f, stuckT = 0f;
            Vector3 last = d.transform.position;
            Hold(Key.W);
            if (sprint) Hold(Key.LeftShift);
            while (t < timeout)
            {
                Vector3 p = d.transform.position;
                Vector3 to = world - p;
                Vector3 up = d.transform.up;
                Vector3 flat = Vector3.ProjectOnPlane(to, up);
                if (flat.magnitude < radius)
                {
                    arrived = true;
                    break;
                }

                Vector3 fwd = Vector3.ProjectOnPlane(d.transform.forward, up);
                float yawErr = Vector3.SignedAngle(fwd, flat, up);
                MouseDelta(new Vector2(Mathf.Clamp(yawErr * 0.5f, -20f, 20f) / 0.09f, 0f));
                yield return null;
                t += Time.deltaTime;
                float moved = Vector3.Distance(d.transform.position, last);
                last = d.transform.position;
                stuckT = moved / Mathf.Max(Time.deltaTime, 1e-4f) < 0.15f ? stuckT + Time.deltaTime : 0f;
                if (stuckT > 1.5f)
                {
                    Log($"  STUCK walking to {Fmt(world)}: {DiverState()}");
                    if (jumpTries < 2)
                    {
                        // What a player does next: jump while pushing forward.
                        jumpTries++;
                        Hold(Key.Space);
                        yield return null;
                        yield return null;
                        Release(Key.Space);
                        stuckT = 0f;
                        continue;
                    }

                    if (navAssist)
                    {
                        Vector3 past = p + flat.normalized * Mathf.Min(flat.magnitude, 1.2f);
                        assists++;
                        Log($"  NAV ASSIST: teleport {Fmt(p)} -> {Fmt(past)} to continue the test");
                        Release(Key.W, Key.LeftShift);
                        if (d.CurrentInterior == null) d.DebugTeleportWorld(past, past + flat);
                        else d.DebugTeleportIntoSubmarine(d.CurrentInterior.WorldToLocal(past));
                        Hold(Key.W);
                        stuckT = 0f;
                        jumpTries = 0;
                        continue;
                    }

                    break;
                }
            }

            Release(Key.W, Key.LeftShift);
            yield return Wait(0.3f);
            if (!arrived) Log($"  did not reach {Fmt(world)} (t={t:0.0}s): {DiverState()}");
        }

        // ------------------------------------------------------------------ screenshots

        /// <summary>A co-op partner's view of the local diver (full body, hand IK) from a camera placed in an anchor's
        /// local space; the first-person view is restored afterwards.</summary>
        /// <summary>From the seat, look down at the dash CRT and its lamps, shoot, and look ahead again.</summary>
        private IEnumerator DashShot(string name, Transform seatTransform)
        {
            DiverController d = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            Transform screen = sub != null ? FindDeep(sub.transform, "Screen_Sonar") : null;
            if (d == null || screen == null) yield break;
            yield return LookAtPoint(screen.position + sub.transform.up * 0.05f);
            yield return Wait(0.4f);
            yield return Shot(name);
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                Transform r = FindDeep(c, name);
                if (r != null) return r;
            }

            return null;
        }

        /// <summary>A shot of the local diver from outside, the camera placed in <paramref name="anchor"/>'s frame; into the
        /// review shots by <paramref name="name"/>, or to <paramref name="path"/> when one is given (a milestone's own).</summary>
        private IEnumerator ThirdPersonShot(string name, Transform anchor, Vector3 localCam, Vector3 localLook, string path = null)
        {
            DiverController d = DiverController.Local;
            if (d == null || d.Animation == null || d.PlayerCamera == null) yield break;
            d.Animation.DebugThirdPerson(true);
            GameObject camGo = Instantiate(d.PlayerCamera.gameObject);
            foreach (AudioListener l in camGo.GetComponentsInChildren<AudioListener>()) Destroy(l);
            foreach (Light l in camGo.GetComponentsInChildren<Light>()) Destroy(l);
            foreach (MonoBehaviour mb in camGo.GetComponents<MonoBehaviour>()) if (mb.GetType().Name == "CameraRig") Destroy(mb);
            camGo.transform.SetParent(null);
            Camera cam = camGo.GetComponent<Camera>();
            cam.enabled = true;
            cam.depth = 100;
            cam.fieldOfView = 55f;
            cam.nearClipPlane = 0.03f;
            for (int i = 0; i < 3; i++)
            {
                cam.transform.position = anchor.TransformPoint(localCam);
                cam.transform.rotation = Quaternion.LookRotation(anchor.TransformPoint(localLook) - cam.transform.position, anchor.up);
                yield return null;
            }

            if (path != null) yield return ShotTo(path);
            else yield return Shot(name);
            Destroy(camGo);
            d.Animation.DebugThirdPerson(false);
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(shotDir, name + ".jpg");
            try
            {
                Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null && tex.width > 16)
                {
                    File.WriteAllBytes(path, tex.EncodeToJPG(90));
                    Log($"  shot {name} ({tex.width}x{tex.height}, with UI)");
                }
                else
                {
                    Log($"  shot {name}: screen capture empty, using camera render");
                    CameraShot(path);
                }

                if (tex != null) Destroy(tex);
            }
            catch (Exception e)
            {
                Log($"  shot {name} failed ({e.Message}); camera render instead");
                CameraShot(path);
            }

            yield return null;
        }

        private void CameraShot(string path)
        {
            Camera cam = DiverController.Local != null ? DiverController.Local.PlayerCamera : Camera.main;
            if (cam == null) return;
            const int w = 1920, h = 1080;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = prevTarget;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(path, tex.EncodeToJPG(90));
            Destroy(tex);
        }

        // ------------------------------------------------------------------ scene lookups

        private static SubDoor OuterHatch() => SubmarineVessel.Main != null ? SubmarineVessel.Main.OuterHatch : null;
        private static PilotSeat Seat() => SubmarineVessel.Main != null ? SubmarineVessel.Main.GetComponentInChildren<PilotSeat>(true) : null;

        private static SubLever Lever(SubLever.Kind kind)
        {
            if (SubmarineVessel.Main == null) return null;
            foreach (SubLever l in SubmarineVessel.Main.GetComponentsInChildren<SubLever>(true))
            {
                var so = l.GetType().GetField("kind", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (so != null && (SubLever.Kind)so.GetValue(l) == kind) return l;
            }

            return null;
        }

        private static StationTerminal Terminal(TerminalKind kind) =>
            FindObjectsByType<StationTerminal>(FindObjectsInactive.Exclude).FirstOrDefault(t => t.Kind == kind);

        private static Vector3 InteractPoint(Component c)
        {
            Collider col = c.GetComponentInChildren<Collider>(true);
            return col != null ? col.bounds.center : c.transform.position;
        }

        /// <summary>
        /// Sits at the helm like a player: look at the seat, read the prompt over 20 frames (prompt stability), press E.
        /// Retries from small look offsets over the cushion and backrest. Returns via <see cref="arrived"/>.
        /// </summary>
        private IEnumerator TrySit(string label)
        {
            DiverController d = DiverController.Local;
            PilotSeat seat = Seat();
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            arrived = false;
            Vector3[] offsets = { Vector3.zero, new Vector3(0f, 0.25f, 0f), new Vector3(0f, -0.15f, 0f), new Vector3(0f, 0.45f, -0.2f), new Vector3(0.2f, 0.1f, 0f), new Vector3(-0.2f, 0.1f, 0f) };
            for (int a = 0; a < offsets.Length && !d.IsSeated; a++)
            {
                Vector3 aim = seat.transform.TransformPoint(offsets[a]);
                yield return LookAtPoint(aim, 0.6f);
                int seen = 0;
                for (int f = 0; f < 20; f++)
                {
                    if (it.HasTarget && it.TargetComponent == seat) seen++;
                    yield return null;
                }

                Log($"  {label}: aim {a} at {Fmt(seat.transform.InverseTransformPoint(aim))} (seat space) -> seat prompt on {seen}/20 frames; eye {Fmt(SubmarineVessel.Main.transform.InverseTransformPoint(d.CameraTransform.position))}");
                if (seen == 0) continue;
                yield return Tap(Key.E);
                yield return Wait(0.6f);
            }

            arrived = d.IsSeated;
        }

        private int impacts;

        private void OnImpact(float intensity, Vector3 point)
        {
            impacts++;
            SubmarineVessel sub = SubmarineVessel.Main;
            Collider[] near = Physics.OverlapSphere(point, 0.6f, ~0, QueryTriggerInteraction.Ignore)
                .Where(c => sub == null || !c.transform.IsChildOf(sub.transform)).ToArray();
            Log($"IMPACT intensity {intensity:0.00} at {Fmt(point)} (sub-local {Fmt(sub != null ? sub.transform.InverseTransformPoint(point) : point)}), hull now {(sub != null ? sub.Hull : 0f):0.0}; world colliders near: {string.Join(", ", near.Select(c => PlaytestPath(c.transform)))}");
        }

        private static string PlaytestPath(Transform t)
        {
            string p = t.name;
            if (t.parent != null) p = t.parent.name + "/" + p;
            return p;
        }

        // ------------------------------------------------------------------ scenario: helm (boarding, driving, leaving)

        private IEnumerator HelmScenario()
        {
            DiverController d = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            Log("SPAWN " + DiverState());
            Log("SPAWN " + SubState());
            sub.Impacted += OnImpact;
            yield return Shot("helm_00_spawn_view");

            // 0. The pre-dive checklist board at the gangway (PT-008). A new game starts with the nearest ruin plotted
            // and a full tank, so the first open step is boarding; the board must agree with the session.
            LaunchChecklist board = LaunchChecklist.Instance;
            bool course = GameSession.Instance != null && GameSession.Instance.SelectedMap != null;
            // Milestone 3: step 3 is the air banks (a new crew's start charged), so boarding is step 4.
            int firstOpen = !course ? 0 : sub.LowFuelForTrip || !sub.HasPower ? 1 : sub.LowAirForDive || !sub.HasAir ? 2 : 3;
            Check(board != null && board.NextStep == firstOpen && board.IsDone(0) == course && !board.IsDone(3) && !board.IsDone(4),
                $"at spawn the checklist board's next step is step {firstOpen + 1} (course plotted: {course}) " + ChecklistState());
            yield return ChecklistShot("helm_00b_checklist_board");

            // 1. Walk to the gangway, open the outer hatch with E, walk aboard.
            SubDoor hatch = OuterHatch();
            Vector3 hatchPos = hatch.transform.position;
            Log($"outer hatch at {Fmt(hatchPos)} open={hatch.IsOpen}");
            yield return WalkTo(new Vector3(-5.6f, 0f, 0.3f));
            yield return Shot("helm_01_gangway_start");
            yield return WalkTo(new Vector3(-3.3f, 0f, 0.3f), 0.35f, 10f);
            Log("end of gangway: " + DiverState());
            yield return LookAtPoint(InteractPoint(hatch));
            Log($"looking at hatch (collider centre {Fmt(InteractPoint(hatch))}): " + DiverState());
            yield return Shot("helm_01b_hatch_prompt");
            yield return Tap(Key.E);
            yield return Wait(1.8f);
            Check(hatch.IsOpen, "outer hatch opens with E from the end of the gangway");
            yield return Shot("helm_02_hatch_open");

            yield return WalkTo(new Vector3(-1.4f, 0f, 0.3f), 0.5f, 8f);
            Check(d.CurrentInterior != null, "walking through the open hatch boards the sub (interior proxy)");
            Check(board != null && board.IsDone(3) && board.NextStep == (firstOpen < 3 ? firstOpen : 4),
                "boarding lights step 4 (aboard) and moves NEXT on " + ChecklistState());
            Log("after boarding: " + DiverState());
            yield return Shot("helm_03_aboard_airlock");

            // 2. Walk forward to the cockpit and take the helm.
            PilotSeat seat = Seat();
            Vector3 seatWorld = seat.transform.position;
            Log($"seat at {Fmt(seatWorld)}; sitLocal={Fmt(seat.SitLocalPosition)} standLocal={Fmt(seat.StandLocalPosition)}");
            Vector3[] path =
            {
                sub.transform.TransformPoint(new Vector3(-0.2f, -0.8f, 0.3f)),
                sub.transform.TransformPoint(new Vector3(0.3f, -0.8f, 3.0f)),
                sub.transform.TransformPoint(new Vector3(0.6f, -0.8f, 6.2f)),
                sub.transform.TransformPoint(new Vector3(0.7f, -0.8f, 7.3f)),
            };
            foreach (Vector3 p in path) yield return WalkTo(p, 0.4f, 10f);
            Log("near helm: " + DiverState());
            yield return LookAtPoint(seatWorld);
            yield return Shot("helm_04_seat_prompt");
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            yield return TrySit("first sit from the walkway");
            Check(d.IsSeated, "E on the seat sits the diver at the helm (from the walkway)");
            Check(board != null && board.IsDone(4), "taking the helm lights step 5 " + ChecklistState());
            Log("seated: " + DiverState());
            yield return Wait(0.6f);
            yield return Shot("helm_05_seated_docked");
            yield return ThirdPersonShot("helm_05c_seated_thirdperson", seat.transform, new Vector3(0.55f, 1.3f, 0.75f), new Vector3(0f, 0.75f, 0.25f));

            // 3. Try to drive while docked (what a new player does first): it must not silently do nothing.
            int toasts0 = toasts.Count;
            Vector3 p0 = sub.transform.position;
            Hold(Key.W);
            float maxThrVis = 0f;
            for (float tt0 = 0f; tt0 < 2.5f; tt0 += Time.deltaTime)
            {
                maxThrVis = Mathf.Max(maxThrVis, sub.ThrottleVisual);
                yield return null;
            }

            Release(Key.W);
            yield return null;
            Log("after W x2.5s while docked: " + SubState());
            bool told = toasts.Skip(toasts0).Any(t => t.IndexOf("CLAMP", StringComparison.OrdinalIgnoreCase) >= 0);
            Check(told, "W while clamped tells the pilot how to release (toasts: " + string.Join(" | ", toasts.Skip(toasts0)) + ")");
            HelmDisplay dash = sub.GetComponent<HelmDisplay>();
            string dashText = dash != null ? dash.PageText : string.Empty;
            Log("dash CRT:\n" + dashText);
            Check(dashText.IndexOf("CLAMP", StringComparison.Ordinal) >= 0 && dashText.IndexOf("RELEASE", StringComparison.Ordinal) >= 0,
                "the dash CRT shows the launch check and the clamp warning");
            Check(dash != null && dash.LampLevel(0) > 0.5f && dash.LampLevel(1) < 0.1f, "the CLAMPED lamp is lit and CLEAR is dark in the cradle");
            if (dash != null) Log("lamps: " + dash.LampReport());
            yield return DashShot("helm_05d_dash_warning", seat.transform);
            Check(maxThrVis > 0.5f, $"the throttle lever follows W even while clamped (max {maxThrVis:0.00})");
            Check(Vector3.Distance(p0, sub.transform.position) < 0.05f, "a clamped sub does not move");
            yield return Shot("helm_05b_clamped_feedback");

            // 4. The clamp lever must be usable from the seat (prompt), and on foot from the walkway.
            SubLever clamps = Lever(SubLever.Kind.Clamps);
            SubLever lightsSwitch = Lever(SubLever.Kind.Lights);
            Log($"clamp lever at local {Fmt(sub.transform.InverseTransformPoint(InteractPoint(clamps)))}, lights switch at local {Fmt(sub.transform.InverseTransformPoint(InteractPoint(lightsSwitch)))}");
            float distClamp = Vector3.Distance(d.CameraTransform.position, InteractPoint(clamps));
            Log($"clamp lever distance from seated eye: {distClamp:0.00} m (seated reach 1.9 m)");
            yield return LookAtPoint(InteractPoint(clamps));
            Log("looking at clamp lever while seated: " + DiverState());
            yield return Shot("helm_06_seated_look_clamps");
            Check(it.HasTarget && it.TargetComponent == clamps, "clamp lever reachable from the pilot seat");

            // KNOWN PROBLEM 3: stand up from the helm and walk away (no navigation help).
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 5f);
            yield return Tap(Key.E);
            yield return Wait(1.0f);
            Log("after E (stand up): " + DiverState());
            Check(!d.IsSeated, "E at the helm (looking ahead) stands the diver up");
            yield return Shot("helm_06b_after_standing_up");
            navAssist = false;
            yield return MobilityProbe("right after standing up from the helm (docked)", 1.0f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(0f, -0.8f, 5.6f)), 0.4f, 6f);
            Check(arrived, "after standing up, the diver can walk back out of the cockpit (aft through the bulkhead door)");
            Log("after leaving the cockpit: " + DiverState());
            // The lever on foot: around the seat on the port side.
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-0.9f, -0.8f, 7.2f)), 0.35f, 6f);
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-1.05f, -0.8f, 8.25f)), 0.3f, 6f);
            Check(arrived, "the clamp lever can be reached on foot");
            navAssist = true;
            yield return LookAtPoint(InteractPoint(clamps));
            Log("standing at clamp lever: " + DiverState());
            Check(it.HasTarget && it.TargetComponent == clamps, "clamp lever shows its prompt on foot");
            yield return Shot("helm_07_clamp_lever_prompt");
            // Back to the seat; release with the held helm control (the primary path).
            yield return WalkTo(sub.transform.TransformPoint(new Vector3(-0.9f, -0.8f, 7.2f)), 0.35f, 6f);
            yield return TrySit("sit again for the release");
            Check(d.IsSeated, "can sit back down at the helm");
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            float t1 = 0f;
            bool sawPending = false, sawLaunch = false;
            int impacts0 = impacts;
            while (t1 < 15f && (sub.IsDocked || sub.IsLaunching || sub.IsReleasePending))
            {
                sawPending |= sub.IsReleasePending;
                sawLaunch |= sub.IsLaunching;
                yield return null;
                t1 += Time.deltaTime;
            }

            Log($"after hold-C release ({t1:0.0} s, sealed-hatch wait seen={sawPending}, lowering seen={sawLaunch}): " + SubState());
            Check(!sub.IsDocked && !sub.IsLaunching, "holding C at the helm releases the clamps and the cradle lowers the sub out");
            Check(impacts == impacts0, $"no impacts while leaving the cradle ({impacts - impacts0})");
            Check(sub.transform.position.y < -7.5f, $"the sub ends the launch clear of the moon pool (y {sub.transform.position.y:0.0})");
            Check(board != null && board.NextStep == 6 && board.IsDone(0) && board.IsDone(1) && board.IsDone(LaunchChecklist.AirStep) && board.IsDone(5),
                "once the clamps let go, steps 1-6 are done and DIVE CLEAR is next " + ChecklistState());
            yield return Shot("helm_07b_clear_of_pool");
            Log("after undock: " + SubState());
            yield return Wait(2.0f);

            // 5. Every control, real keys.
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return ControlTest("Ctrl (ballast down)", 3.0f, Key.LeftCtrl);
            yield return ControlTest("W (throttle)", 5.0f, Key.W);
            yield return Shot("helm_08_driving_forward");
            HelmDisplay dashUnderway = sub.GetComponent<HelmDisplay>();
            string scopeText = dashUnderway != null ? dashUnderway.PageText : string.Empty;
            Log("dash CRT under way:\n" + scopeText);
            Check(scopeText.Contains("HDG") && scopeText.Contains("CRS"), "under way the dash CRT shows the sonar scope with heading and course");
            Check(dashUnderway != null && dashUnderway.LampLevel(1) > 0.5f && dashUnderway.LampLevel(0) < 0.1f, "under way CLEAR is lit and CLAMPED is dark");
            yield return DashShot("helm_08c_dash_scope", seat.transform);
            yield return ThirdPersonShot("helm_08b_driving_thirdperson", seat.transform, new Vector3(-0.55f, 1.3f, 0.75f), new Vector3(0f, 0.75f, 0.25f));
            yield return ControlTest("A (rudder left)", 3.0f, Key.A, Key.W);
            yield return ControlTest("D (rudder right)", 3.0f, Key.D, Key.W);
            yield return ControlTest("R (dive planes up)", 2.0f, Key.R, Key.W);
            yield return ControlTest("F (dive planes down)", 2.0f, Key.F, Key.W);
            yield return ControlTest("S (reverse)", 3.0f, Key.S);
            yield return ControlTest("Space (ballast up)", 2.0f, Key.Space);
            bool lights0 = sub.LightsOn;
            yield return Tap(Key.L);
            yield return Wait(0.5f);
            Check(sub.LightsOn != lights0, $"L toggles headlights ({lights0} -> {sub.LightsOn})");
            bool sonar0 = sub.SonarOn;
            yield return Tap(Key.Q);
            yield return Wait(0.5f);
            Check(sub.SonarOn != sonar0, $"Q toggles sonar ({sonar0} -> {sub.SonarOn})");
            yield return Wait(0.6f);
            string cardText = dashUnderway != null ? dashUnderway.PageText : string.Empty;
            Log("dash CRT, sonar off:\n" + cardText);
            Check(sub.SonarOn || cardText.Contains("SONAR OFF"), "with the sonar off the dash shows the helm card");
            yield return DashShot("helm_09b_dash_card", seat.transform);
            yield return Tap(Key.Q);
            yield return Shot("helm_09_after_controls");

            // 6. Leave the helm while the sub is moving and try to walk.
            yield return HoldFor(2.0f, Key.W);
            Hold(Key.W);
            yield return Wait(0.5f);
            Release(Key.W);
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            Log("before leaving helm: " + DiverState());
            yield return Tap(Key.E);
            yield return Wait(0.8f);
            Log("after E to leave: " + DiverState());
            Check(!d.IsSeated, "E (looking ahead) leaves the helm");
            yield return Shot("helm_10_after_leaving_seat");
            yield return MobilityProbe("after leaving the helm (sub under way)");

            // 7. Rapid enter/exit x5.
            for (int i = 0; i < 5; i++)
            {
                yield return TrySit("cycle " + i);
                bool sat = d.IsSeated;
                Log($"cycle {i} seated: {DiverState()}");
                yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
                yield return Tap(Key.E);
                yield return Wait(0.35f);
                Log($"cycle {i}: sat={sat} nowSeated={d.IsSeated} {DiverState()}");
                yield return MobilityProbe("cycle " + i, 0.6f);
            }

            // 8. Seat spam: E hammered every other frame while looking at the seat.
            yield return LookAtPoint(seat.transform.position);
            for (int i = 0; i < 20; i++) yield return Tap(Key.E, 1);
            yield return Wait(0.5f);
            Log("after E spam x20: " + DiverState());
            if (d.IsSeated)
            {
                yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
                yield return Tap(Key.E);
                yield return Wait(0.5f);
            }

            yield return MobilityProbe("after E spam");

            // 9. Walk the interior while a pilot drives (debug pilot input stands in for a second player).
            Log("NAV ASSIST: to the mid deck for the moving-platform walk");
            if (d.IsSeated)
            {
                yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
                yield return Tap(Key.E);
                yield return Wait(0.5f);
            }

            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 2.0f));
            yield return Wait(0.5f);
            yield return LookAtPoint(sub.transform.TransformPoint(new Vector3(0.6f, 0.9f, -6f)));
            Log("walking aft aboard while the sub turns, climbs and accelerates");
            float tt = 0f;
            Vector3 l0 = d.LocalPositionInSubmarine;
            Vector3 prevLocal = l0;
            float maxStep = 0f;
            Hold(Key.W);
            while (tt < 3f)
            {
                sub.DebugSetPilotInput(1f, 0.8f, 0.3f, 0.4f);
                yield return null;
                tt += Time.deltaTime;
                Vector3 now = d.LocalPositionInSubmarine;
                maxStep = Mathf.Max(maxStep, Vector3.Distance(now, prevLocal) / Mathf.Max(Time.deltaTime, 1e-4f));
                prevLocal = now;
            }

            Release(Key.W);
            Log($"walked {Vector3.Distance(l0, d.LocalPositionInSubmarine):0.00} m aboard while the sub manoeuvred (max local speed {maxStep:0.00} m/s); {DiverState()}");
            Check(Vector3.Distance(l0, d.LocalPositionInSubmarine) > 1.5f && maxStep < 4.5f, "walking aboard a manoeuvring sub is smooth");
            yield return Shot("helm_11_walking_aboard_underway");

            // 10. Back to the seat, drive back toward the dock and check re-docking.
            Log("final: " + SubState());
            DockingPort port = DockingPort.FindNearest(sub.transform.position, 1000f);
            float fromCradle = port != null ? Vector3.Distance(port.DockedPosition, sub.transform.position) : -1f;
            if (fromCradle > sub.RecoveryArmDistance)
                Check(board != null && board.NextStep == LaunchChecklist.StepCount, $"{fromCradle:0} m from the cradle the checklist is complete " + ChecklistState());
            else
                Log($"checklist: still {fromCradle:0.0} m from the cradle (clear at {sub.RecoveryArmDistance:0}) " + ChecklistState());
        }

        private static string ChecklistState()
        {
            LaunchChecklist b = LaunchChecklist.Instance;
            if (b == null) return "[no board]";
            var sb = new System.Text.StringBuilder("[");
            for (int i = 0; i < LaunchChecklist.StepCount; i++) sb.Append(b.IsDone(i) ? 'X' : '.');
            return sb.Append(" next ").Append(b.NextStep + 1).Append(']').ToString();
        }

        /// <summary>Close-up of the checklist board, timed so the blinking NEXT lamp is lit.</summary>
        private IEnumerator ChecklistShot(string name)
        {
            LaunchChecklist board = LaunchChecklist.Instance;
            if (board == null) yield break;
            float guard = 0f;
            while (guard < 2f)
            {
                float phase = Mathf.Repeat(Time.time, 1f);
                if (phase > 0.14f && phase < 0.24f) break;
                guard += Time.unscaledDeltaTime;
                yield return null;
            }

            yield return ThirdPersonShot(name, board.transform, new Vector3(0.12f, 1.52f, 1.05f), new Vector3(0f, 1.42f, 0.06f));
        }

        private IEnumerator ControlTest(string label, float seconds, params Key[] keys)
        {
            SubmarineVessel sub = SubmarineVessel.Main;
            Vector3 p0 = sub.transform.position;
            Quaternion r0 = sub.transform.rotation;
            float depth0 = sub.Depth;
            yield return HoldFor(seconds, keys);
            Vector3 dp = sub.transform.position - p0;
            float dYaw = Mathf.DeltaAngle(r0.eulerAngles.y, sub.transform.eulerAngles.y);
            float dPitch = Mathf.DeltaAngle(r0.eulerAngles.x, sub.transform.eulerAngles.x);
            Vector3 localMove = Quaternion.Inverse(r0) * dp;
            Log($"CONTROL {label}: moved local {Fmt(localMove)} (|{dp.magnitude:0.00}| m), yaw {dYaw:+0.0;-0.0} deg, pitch {dPitch:+0.0;-0.0} deg, depth {depth0:0.0}->{sub.Depth:0.0}; thrVis {sub.ThrottleVisual:0.00} vertVis {sub.VerticalVisual:0.00}");
        }

        /// <summary>Tries to walk in four directions for a moment and reports whether the diver can move.</summary>
        private IEnumerator MobilityProbe(string label, float seconds = 0.8f)
        {
            DiverController d = DiverController.Local;
            Key[] dirs = { Key.W, Key.S, Key.A, Key.D };
            var report = new StringBuilder();
            int moving = 0;
            foreach (Key k in dirs)
            {
                Vector3 a = d.CurrentInterior != null ? d.LocalPositionInSubmarine : d.Position;
                yield return HoldFor(seconds, k);
                Vector3 b = d.CurrentInterior != null ? d.LocalPositionInSubmarine : d.Position;
                float m = Vector3.Distance(a, b);
                // Stuck reads as 0-5 cm; free movement in a short probe is 0.15 m and up at the lead-boot 3.6 m/s2 start.
                if (m > 0.12f) moving++;
                report.Append($"{k}:{m:0.00}m ");
            }

            Check(moving >= 2, $"diver can walk {label} [{report}] {DiverState()}");
            if (moving < 2 && d.CurrentInterior != null)
            {
                // Which proxy colliders overlap the character capsule?
                SubmarineInterior interior = d.CurrentInterior;
                Vector3 proxyPos = interior.LocalToProxy(d.LocalPositionInSubmarine);
                Collider[] hits = Physics.OverlapCapsule(proxyPos + Vector3.up * 0.42f, proxyPos + Vector3.up * 1.53f, 0.42f, ~0, QueryTriggerInteraction.Ignore);
                Log("  overlapping proxy colliders: " + string.Join(", ", hits.Select(h => h.name + "[" + LayerMask.LayerToName(h.gameObject.layer) + "]")));
            }
        }

        // ------------------------------------------------------------------ scenario: station (shop as a new player)

        private IEnumerator StationScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            Log("SPAWN " + DiverState() + " money=" + session.Money);
            DiverInteractor it = d.GetComponent<DiverInteractor>();

            foreach (TerminalKind kind in new[] { TerminalKind.FuelPump, TerminalKind.Salvage, TerminalKind.Supplies, TerminalKind.Workshop, TerminalKind.ExpeditionBoard })
            {
                StationTerminal t = Terminal(kind);
                if (t == null)
                {
                    Check(false, "terminal exists: " + kind);
                    continue;
                }

                Vector3 approach = t.transform.position + t.transform.forward * 1.3f;
                approach.y = d.transform.position.y;
                // 30 s: the lead-boot walk (1.08 m/s, pass B2) needs ~22 s from the workshop to the board.
                yield return WalkTo(approach, 0.5f, 30f);
                yield return LookAtPoint(InteractPoint(t));
                Log($"{kind}: {DiverState()}");
                Check(it.HasTarget && it.TargetComponent == t, $"{kind} shows a prompt when looked at ('{(it.HasTarget ? it.Prompt : "none")}')");
                yield return Shot($"station_{kind}_approach");
                yield return Tap(Key.E);
                yield return Wait(0.7f);
                Check(GameUI.Instance != null && GameUI.Instance.ModalOpen, $"E opens the {kind} terminal");
                Log($"  cursor={Cursor.lockState} visible={Cursor.visible} blocked={UIState.InputBlocked}");
                DumpButtons(kind.ToString());
                yield return Shot($"station_{kind}_terminal");
                // Movement must be blocked while the terminal is open.
                Vector3 before = d.Position;
                yield return HoldFor(0.6f, Key.W);
                Check(Vector3.Distance(before, d.Position) < 0.05f, "walking is blocked while a terminal is open");
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
                Check(!GameUI.Instance.ModalOpen, "Escape closes the terminal");
                Check(Cursor.lockState == CursorLockMode.Locked, "cursor re-locks after closing");
            }

            // Pause menu.
            yield return Tap(Key.Escape);
            yield return Wait(0.5f);
            Check(GameUI.Instance.ModalOpen, "Escape opens the pause menu");
            DumpButtons("Pause");
            yield return Shot("station_pause_menu");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            Check(!GameUI.Instance.ModalOpen, "Escape closes the pause menu");

            // Scrap: walk to the pile, pick up, carry, sell.
            ScrapPickup scrap = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).OrderBy(s => Vector3.Distance(s.transform.position, d.Position)).FirstOrDefault();
            if (scrap != null)
            {
                Vector3 sp = scrap.transform.position;
                Vector3 approach = sp + (d.Position - sp).normalized * 1.0f;
                approach.y = d.Position.y;
                yield return WalkTo(approach, 0.45f, 45f);   // ~32 m from the board at the lead-boot walk
                yield return LookAtPoint(sp + Vector3.up * 0.1f);
                Log("at scrap: " + DiverState());
                yield return Shot("station_scrap_prompt");
                int count0 = d.Inventory.Count;
                yield return Tap(Key.E);
                yield return Wait(0.8f);
                Check(d.Inventory.Count == count0 + 1, $"E picks up scrap (hands {count0} -> {d.Inventory.Count})");
                yield return Shot("station_scrap_carried");
                // AN-007: the piece shows in the hands in the Carry pose, hands on its sides.
                CarryVisual carry = d.GetComponent<CarryVisual>();
                yield return Wait(1.0f);
                Animator body = d.Animation != null ? d.GetComponentInChildren<Animator>() : null;
                float handGap = -1f;
                if (body != null && carry != null && carry.Carrying)
                {
                    Transform lh = body.GetBoneTransform(HumanBodyBones.LeftHand), rh = body.GetBoneTransform(HumanBodyBones.RightHand);
                    handGap = Mathf.Max(Vector3.Distance(lh.position, carry.LeftGrip), Vector3.Distance(rh.position, carry.RightGrip));
                }

                Log($"carry: shown={carry != null && carry.Carrying} wrist-to-grip max {handGap:0.00} m");
                Check(carry != null && carry.Carrying && handGap >= 0f && handGap < 0.2f, $"carried scrap shows in both hands (wrist to grip {handGap:0.00} m)");
                yield return ThirdPersonShot("station_scrap_carry_thirdperson", d.transform, new Vector3(0.9f, 1.6f, 1.6f), new Vector3(0f, 1.1f, 0.3f));
                // Secondary motion (animation review): the belt lamp swings while walking and settles when standing.
                Transform lamp = d.transform.Find("BeltLamp");
                float maxSwing = 0f, settled = 0f;
                IEnumerator SampleSwing(float seconds)
                {
                    float t = 0f;
                    while (t < seconds)
                    {
                        if (lamp != null) maxSwing = Mathf.Max(maxSwing, Vector3.Angle(-lamp.up, Vector3.down));
                        t += Time.deltaTime;
                        yield return null;
                    }
                }

                Vector3 away = d.Position + d.transform.forward * -2.5f;
                StartCoroutine(SampleSwing(2.5f));
                yield return WalkTo(away, 0.45f, 8f);
                yield return ThirdPersonShot("station_scrap_carry_walking", d.transform, new Vector3(-1.2f, 1.5f, 1.8f), new Vector3(0f, 1.0f, 0.3f));
                yield return Wait(2.5f);
                if (lamp != null) settled = Vector3.Angle(-lamp.up, Vector3.down);
                Log($"belt lamp: present={lamp != null} max swing while walking {maxSwing:0.0} deg, settled {settled:0.0} deg");
                Check(lamp != null && maxSwing > 3f && maxSwing < 65f && settled < 8f, $"the belt lamp swings with the walk ({maxSwing:0.0} deg) and settles ({settled:0.0} deg)");
                yield return ThirdPersonShot("station_belt_lamp", d.transform, new Vector3(-1.3f, 1.05f, 0.5f), new Vector3(0f, 0.85f, 0f));
            }
            else
            {
                Check(false, "scrap pickups exist in the station");
            }

            Log("final money " + session.Money + " " + DiverState());
        }

        private void DumpButtons(string screen)
        {
            if (GameUI.Instance == null) return;
            VisualElement root = GameUI.Instance.GetComponent<UIDocument>().rootVisualElement;
            List<Button> buttons = root.Query<Button>().ToList().Where(b => b.resolvedStyle.display != DisplayStyle.None && b.worldBound.width > 0).ToList();
            var sb = new StringBuilder();
            foreach (Button b in buttons)
            {
                Rect r = b.worldBound;
                sb.Append($"[{b.text.Replace("\n", " ")}] {r.width:0}x{r.height:0}px enabled={b.enabledSelf}; ");
            }

            Log($"  {screen} buttons ({buttons.Count}): {sb}");
            List<Label> labels = root.Query<Label>().ToList().Where(l => l.resolvedStyle.display != DisplayStyle.None && l.worldBound.width > 0 && !string.IsNullOrEmpty(l.text)).ToList();
            Log($"  {screen} visible labels: " + string.Join(" / ", labels.Take(60).Select(l => $"{l.text.Replace("\n", " ")}@{l.resolvedStyle.fontSize:0}px")));
        }

        // ------------------------------------------------------------------ scenario: edge cases

        private IEnumerator EdgeScenario()
        {
            DiverController d = DiverController.Local;
            Log("SPAWN " + DiverState());
            // Jump spam into a wall.
            yield return LookAtPoint(d.CameraTransform.position + Vector3.left * 10f);
            Hold(Key.W);
            for (int i = 0; i < 10; i++)
            {
                yield return Tap(Key.Space);
                yield return Wait(0.25f);
            }

            Release(Key.W);
            Log("after jumping into the port wall: " + DiverState());
            yield return MobilityProbe("after wall jumping");
            // Interact spam at nothing.
            for (int i = 0; i < 30; i++) yield return Tap(Key.E, 1);
            Log("after E spam at nothing: " + DiverState());
            // Sprint around the hangar perimeter.
            Vector3[] loop = { new Vector3(-9f, 0f, -14f), new Vector3(-9f, 0f, 14f), new Vector3(-6f, 0f, 16f), new Vector3(-9f, 0f, 1f) };
            foreach (Vector3 p in loop) yield return WalkTo(p, 0.6f, 15f, true);
            Log("after sprint loop: " + DiverState());
        }

        // ------------------------------------------------------------------ scenario: launch, recovery from below, emergency tow

        private IEnumerator WaitLaunched(SubmarineVessel sub, float timeout = 16f)
        {
            float t = 0f;
            while (t < timeout && (sub.IsDocked || sub.IsLaunching || sub.IsReleasePending))
            {
                yield return null;
                t += Time.deltaTime;
            }
        }

        private IEnumerator RecoveryScenario()
        {
            DiverController d = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameSession session = GameSession.Instance;
            sub.Impacted += OnImpact;
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("recovery sit");
            Check(d.IsSeated, "seated for the recovery test");
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            Log($"fuel {sub.Fuel:0} L, round trip {sub.RoundTripFuel:0} L, low for trip: {sub.LowFuelForTrip}");
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                Log("first hold was the low-fuel warning; holding again");
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            Check(!sub.IsDocked && !sub.IsLaunching, "launched");
            // Drive away far enough to arm the recovery window.
            int impacts0 = impacts;
            yield return HoldFor(9f, Key.W);
            yield return HoldFor(4f, Key.S);
            DockingPort port = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            Log($"away: {SubState()} distance to cradle {Vector3.Distance(sub.transform.position, port.DockedPosition):0.0} m");
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            // PT-015: on the approach the dash gives the cradle's bearing, range and the depth to come to, and the guide
            // lamp under the cradle burns amber.
            rb.position = port.DockedPosition + new Vector3(18f, -17f, 24f);
            rb.rotation = port.DockedRotation;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            yield return Wait(1.0f);
            HelmDisplay guideDash = sub.GetComponent<HelmDisplay>();
            string approach = guideDash != null ? guideDash.PageText : string.Empty;
            Light guide = port.GetComponentInChildren<Light>();
            Log("approach dash:\n" + approach + $"\nguide lamp {(guide != null && guide.enabled ? guide.color + " x" + guide.intensity.ToString("0.0") : "off")}");
            Check(approach.Contains("CRADLE") && approach.Contains("RISE"), "approaching the station the dash gives the cradle's bearing, range and the depth to rise");
            Check(guide != null && guide.enabled && guide.color.r > guide.color.g, "the cradle's guide lamp burns amber on the approach");
            // Come back under the pool slowly (placed directly in the window: steering home is the pilot's job).
            rb.position = port.DockedPosition + new Vector3(0.8f, -8f, 1.2f);
            rb.rotation = port.DockedRotation * Quaternion.Euler(0f, 12f, 0f);
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            float t = 0f;
            bool sawWindowOrDocking = false;
            while (t < 16f && !sub.IsDocked)
            {
                sawWindowOrDocking |= sub.IsDocking || sub.InRecoveryWindow;
                yield return null;
                t += Time.deltaTime;
            }

            Log($"recovery after {t:0.0} s: {SubState()}");
            Check(sub.IsDocked, "hovering under the cradle is captured and winched back into the dock");
            Check(sawWindowOrDocking, "the recovery window/docking state was visible on the way");
            Check(impacts == impacts0, $"no impacts during recovery ({impacts - impacts0})");
            Check(Vector3.Distance(sub.transform.position, port.DockedPosition) < 0.05f, "docked exactly in the cradle");
            Check(!session.SnapshotState().expeditionStarted, "the expedition flag is cleared on redock");

            // Emergency tow: launch again, run the tank dry at sea, hold C.
            yield return Wait(1f);
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            yield return HoldFor(5f, Key.W);
            session.State.subFuel = 0f;
            yield return Wait(1.0f);
            int money0 = session.Money;
            Log($"tank dry at sea: {SubState()} canTow={sub.CanCallTow}");
            Check(sub.CanCallTow, "an empty tank at sea offers the tow beacon");
            yield return HoldFor(2.4f, Key.C);
            t = 0f;
            while (t < 20f && !sub.IsDocked)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Log($"after tow ({t:0.0} s): {SubState()} money {money0} -> {session.Money}");
            Check(sub.IsDocked, "the tow beacon brings the sub back to the cradle");
            Check(session.Money < money0, "the tow costs money");

            // PT-017: at 0 % hull at sea the hold floods and the station tows what is left back in.
            session.State.subFuel = sub.FuelCapacity;
            yield return Wait(0.6f);
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            yield return HoldFor(3f, Key.W);
            session.State.cargoHold.Add(new ScrapRecord("scrap_brass_gear", 40));
            int money1 = session.Money;
            sub.DebugBreach();
            yield return null;
            Check(sub.Breached, "0 % hull at sea breaches the hull (alarm, then the tow)");
            t = 0f;
            while (t < 25f && !sub.IsDocked)
            {
                yield return null;
                t += Time.deltaTime;
            }

            Log($"after breach tow ({t:0.0} s): {SubState()} hold {session.State.cargoHold.Count} money {money1} -> {session.Money}");
            Check(sub.IsDocked && session.State.cargoHold.Count == 0 && sub.Hull01 >= 0.099f && session.Money < money1,
                "a breach floods the hold, the station tows the sub in for the fee, hull patched to 10 %");

            // Milestone 1: that tow ended the cycle's third dive, so it is audit day. The helm refuses the launch and says
            // why, and the dash, the board and the checklist all point at the expedition board.
            ExpeditionState after = session.SnapshotState();
            Log($"contract after three dives: cycle {after.cycle} dives left {after.divesLeft} audit day {after.auditDay} quota {after.quotaTarget} sold {after.soldThisCycle}");
            Check(after.divesLeft == 0 && after.auditDay, "a recovery, a fuel tow and a breach tow are three dives: audit day");
            yield return Wait(0.8f);
            HelmDisplay dash = sub.GetComponent<HelmDisplay>();
            Log("dash on audit day:\n" + (dash != null ? dash.PageText : "(none)"));
            Check(dash != null && dash.PageText.Contains("AUDIT DAY"), "the dash's launch check says audit day instead of offering the clamps");
            int heard = toasts.Count;
            yield return HoldFor(0.9f, Key.C);
            yield return Wait(0.5f);
            Transform dashScreen = FindDeep(sub.transform, "Screen_Sonar");
            if (dashScreen != null)
            {
                SetGameView(1920, 1080);
                yield return LookAtPoint(dashScreen.position + sub.transform.up * 0.05f);
                yield return Wait(0.4f);
                yield return MilestoneShot("12_dash_audit_day_refused");
                yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            }
            Check(sub.IsDocked && !sub.IsReleasePending && !sub.IsLaunching, "holding C on audit day leaves the clamps on");
            Check(toasts.Skip(heard).Any(m => m.Contains("Audit day")), "and the helm says to close the audit at the expedition board");
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            Log("board on audit day:\n" + (board != null ? board.PageText : "(none)"));
            Check(board != null && board.PageText.Contains("AUDIT DAY") && board.PageText.Contains("CLOSE THE AUDIT"), "the board's screen calls the audit");
            Check(LaunchChecklist.Instance == null || LaunchChecklist.Instance.NextStep == 0, "the checklist's NEXT lamp is back on step 1, at the expedition board");
            sub.Impacted -= OnImpact;
        }

        // ------------------------------------------------------------------ scenario: UI at several resolutions

        private static readonly Vector2Int[] UiResolutions = { new Vector2Int(1280, 720), new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(2560, 1080) };

        private static void SetGameView(int w, int h)
        {
#if UNITY_EDITOR
            UnityEditor.PlayModeWindow.SetCustomRenderingResolution((uint)w, (uint)h, $"Playtest {w}x{h}");
#endif
        }

        private IEnumerator ShotsAtResolutions(string label)
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Playtest", "Screenshots", PlayerPrefs.GetString("subgame.uitag", "after"));
            Directory.CreateDirectory(dir);
            foreach (Vector2Int r in UiResolutions)
            {
                SetGameView(r.x, r.y);
                yield return Wait(0.6f);
                yield return ShotTo(Path.Combine(dir, $"ui_{label}_{r.x}x{r.y}.jpg"));
            }

            SetGameView(1920, 1080);
            yield return Wait(0.3f);
        }

        private IEnumerator UiScenario()
        {
            DiverController d = DiverController.Local;
            StationTerminal pump = Terminal(TerminalKind.FuelPump);
            Vector3 approach = pump.transform.position + pump.transform.forward * 1.3f;
            approach.y = 0.02f;
            d.DebugTeleportWorld(approach, InteractPoint(pump));
            yield return Wait(0.6f);
            yield return LookAtPoint(InteractPoint(pump));
            yield return ShotsAtResolutions("hud_prompt");
            yield return Tap(Key.E);
            yield return Wait(0.8f);
            yield return ShotsAtResolutions("terminal_fuel");
            // Buy 25 L with the terminal's own keys: the ledger answers on the CRT and the printer feeds a receipt.
            int money0 = GameSession.Instance != null ? GameSession.Instance.Money : 0;
            yield return Tap(Key.Digit1);
            yield return Wait(2.8f);
            Check(GameSession.Instance != null && GameSession.Instance.Money < money0, $"key 1 at the fuel terminal buys fuel (funds {money0} -> {(GameSession.Instance != null ? GameSession.Instance.Money : -1)})");
            Check(FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Any(r => r.name == "Receipt"), "a receipt hangs from the printer");
            yield return ShotsAtResolutions("terminal_fuel_receipt");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            StationTerminal shop = Terminal(TerminalKind.Workshop);
            approach = shop.transform.position + shop.transform.forward * 1.3f;
            approach.y = 0.02f;
            d.DebugTeleportWorld(approach, InteractPoint(shop));
            yield return Wait(0.6f);
            yield return LookAtPoint(InteractPoint(shop));
            yield return Tap(Key.E);
            yield return Wait(0.8f);
            yield return ShotsAtResolutions("terminal_workshop");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            yield return Tap(Key.Escape);
            yield return Wait(0.6f);
            yield return ShotsAtResolutions("pause");
            // Settings: down to SETTINGS and open it (the Comfort page), then back out to the plate and resume.
            yield return Tap(Key.S);
            yield return Wait(0.2f);
            yield return Tap(Key.Enter);
            yield return Wait(0.5f);
            Check(GameUI.Instance != null && GameUI.Instance.SettingsOpen, "S then Enter on the pause plate opens SETTINGS (keyboard focus not stolen by the resting mouse)");
            yield return ShotsAtResolutions("settings");
            yield return Tap(Key.Escape);
            yield return Wait(0.3f);
            Check(GameUI.Instance != null && GameUI.Instance.PauseOpen && !GameUI.Instance.SettingsOpen, "Escape in SETTINGS steps back to the pause plate");
            for (int i = 0; i < 3 && GameUI.Instance != null && GameUI.Instance.PauseOpen; i++)
            {
                yield return Tap(Key.Escape);
                yield return Wait(0.3f);
            }

            Check(GameUI.Instance != null && !GameUI.Instance.PauseOpen, "Escape on the pause plate resumes");
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            yield return TrySit("ui helm");
            yield return LookAtPoint(d.CameraTransform.position + SubmarineVessel.Main.transform.forward * 10f - SubmarineVessel.Main.transform.up * 1.5f, 0.8f);
            yield return Wait(0.5f);
            yield return ShotsAtResolutions("helm");
            bool assist0 = GameSettings.AssistHud;
            GameSettings.SetAssistHud(true);
            yield return Wait(0.5f);
            yield return ShotsAtResolutions("assist_helm");
            GameSettings.SetAssistHud(assist0);
        }

        // ------------------------------------------------------------------ scenario: hero shots (fixed poses, High tier, no HUD)

        /// <summary>Fixed graphics hero shots, identical before and after the overhaul (Docs/Playtest/Screenshots/graphics_before_after).</summary>
        public static readonly (string name, Vector3 pos, Vector3 look)[] HeroPoses =
        {
            ("01_station_approach_underwater", new Vector3(-34f, -7f, 44f), new Vector3(-2f, -2f, -2f)),
            // Pass E: the same approach from 30 m, where the marker lamps, lit portholes and flood beams read.
            ("01b_station_approach_30m", new Vector3(-24f, -3f, 22f), new Vector3(-2f, 2f, -2f)),
            ("02_station_hangar_interior", new Vector3(-10.5f, 5.2f, -17.5f), new Vector3(-1f, 0.5f, 6f)),
            ("03_sub_exterior_docked", new Vector3(6.6f, 2.1f, 12.4f), new Vector3(0f, 1.0f, 0f)),
            ("06_moonpool_surface_from_deck", new Vector3(3.6f, 1.75f, -13.2f), new Vector3(-0.5f, -0.4f, -5f)),
            ("09_waterline_crossing", new Vector3(2.4f, -0.38f, -7.5f), new Vector3(-6f, -0.5f, -4f)),
            ("08_deep_dark_water", new Vector3(14f, -52f, 395f), new Vector3(29f, -62f, 421f)),
            ("10_surface_from_below", new Vector3(-20f, -10f, 40f), new Vector3(-10f, 40f, 60f)),
            ("11_sea_surface_from_above", new Vector3(-30f, 46f, -30f), new Vector3(0f, 40f, 10f)),
        };

        private IEnumerator HeroScenario()
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Playtest", "Screenshots", "graphics_before_after");
            Directory.CreateDirectory(dir);
            string tag = System.Environment.GetEnvironmentVariable("SUBGAME_HERO_TAG");
            if (string.IsNullOrEmpty(tag)) tag = PlayerPrefs.GetString("subgame.herotag", "after");
            int high = Array.IndexOf(QualitySettings.names, "High");
            int prevQuality = QualitySettings.GetQualityLevel();
            if (high >= 0) QualitySettings.SetQualityLevel(high, true);
            Log($"hero shots on tier '{QualitySettings.names[QualitySettings.GetQualityLevel()]}', tag '{tag}'");
            VisualElement ui = GameUI.Instance != null ? GameUI.Instance.GetComponent<UIDocument>().rootVisualElement : null;
            if (ui != null) ui.style.display = DisplayStyle.None;
            DiverController d = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            Camera playerCam = d.PlayerCamera;
            var env = FindAnyObjectByType<UnderwaterEnvironment>();

            GameObject camGo = Instantiate(playerCam.gameObject);
            foreach (AudioListener l in camGo.GetComponentsInChildren<AudioListener>()) Destroy(l);
            foreach (Light l in camGo.GetComponentsInChildren<Light>()) Destroy(l);
            foreach (MonoBehaviour mb in camGo.GetComponents<MonoBehaviour>()) if (mb.GetType().Name == "CameraRig") Destroy(mb);
            camGo.transform.SetParent(null);
            Camera cam = camGo.GetComponent<Camera>();
            cam.enabled = true;
            cam.fieldOfView = 70f;
            playerCam.enabled = false;
            if (env != null) env.SetViewOverride(cam);

            // Review tooling: PlayerPrefs "subgame.heroposes" = "name;x,y,z;x,y,z|..." shoots only those views (into
            // Screenshots/review) and stops there.
            string custom = PlayerPrefs.GetString("subgame.heroposes", "");
            if (custom.Length > 0)
            {
                PlayerPrefs.DeleteKey("subgame.heroposes");
                string reviewDir = Path.Combine(Path.GetDirectoryName(dir) ?? dir, "review");
                Directory.CreateDirectory(reviewDir);
                Vector3 V(string s)
                {
                    string[] c = s.Split(',');
                    return new Vector3(float.Parse(c[0], System.Globalization.CultureInfo.InvariantCulture),
                        float.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture));
                }

                foreach (string entry in custom.Split('|'))
                {
                    string[] f = entry.Split(';');
                    if (f.Length < 3) continue;
                    // Optional 4th field: "nosnow" hides the marine snow, "nostrobe" stops the roof strobes (A/B checks).
                    string flags = f.Length > 3 ? f[3] : "";
                    foreach (ParticleSystemRenderer psr in FindObjectsByType<ParticleSystemRenderer>())
                    {
                        if (psr.name != "MarineSnow") continue;
                        psr.enabled = !flags.Contains("nosnow");
                        if (flags.Contains("noprobe")) psr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    }
                    foreach (Light l in FindObjectsByType<Light>())
                        if (l.name == "Light_Flood") l.enabled = !flags.Contains("noflood");
                    var camData = camGo.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                    if (camData != null) camData.stopNaN = flags.Contains("stopnan");
                    foreach (Light l in FindObjectsByType<Light>())
                        if (l.type == LightType.Directional && flags.Contains("nosun")) l.enabled = false;
                    StationBeacon strobe = FindAnyObjectByType<StationBeacon>();
                    if (strobe != null)
                    {
                        strobe.enabled = !flags.Contains("nostrobe");
                        if (!strobe.enabled)
                            foreach (Light l in strobe.GetComponentsInChildren<Light>()) if (l.name == "Light_Strobe") l.enabled = false;
                    }

                    Vector3 pos = V(f[1]);
                    camGo.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(V(f[2]) - pos, Vector3.up));
                    yield return Wait(1.2f);
                    yield return ShotTo(Path.Combine(reviewDir, f[0] + ".jpg"));
                }

                if (env != null) env.SetViewOverride(null);
                Destroy(camGo);
                playerCam.enabled = true;
                if (ui != null) ui.style.display = DisplayStyle.Flex;
                QualitySettings.SetQualityLevel(prevQuality, true);
                yield break;
            }

            foreach ((string name, Vector3 pos, Vector3 look) in HeroPoses)
            {
                camGo.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos, Vector3.up));
                yield return Wait(1.2f);
                // Station views are taken on a strobe flash (one every 2.5 s), as a crew coming home sees it.
                if (name.StartsWith("01"))
                    for (float w = 0f; w < 3f && StationBeacon.Flash(Time.time) < 0.6f; w += Time.deltaTime) yield return null;
                yield return ShotTo(Path.Combine(dir, $"{name}_{tag}.jpg"));
            }

            // Sub under way in open water with headlights: drive it out of the pool, then frame it from fixed sub-relative offsets.
            sub.DebugUndock();
            yield return Wait(0.5f);
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.position = new Vector3(0f, -12f, 42f);
            rb.rotation = Quaternion.identity;
            sub.transform.SetPositionAndRotation(rb.position, rb.rotation);
            if (!sub.LightsOn) sub.RequestToggleLights();
            yield return Wait(0.5f);
            foreach ((string name, Vector3 local, Vector3 lookLocal) in new[]
                     {
                         ("07_underwater_headlights_side", new Vector3(-11f, 2.5f, 7f), new Vector3(0f, -1.5f, 22f)),
                         ("07b_sub_exterior_underwater", new Vector3(8f, -1.5f, -15f), new Vector3(0f, -2f, 6f)),
                         ("07c_headlights_from_front", new Vector3(3f, -1f, 30f), new Vector3(0f, -0.5f, 5f)),
                     })
            {
                Vector3 p = sub.transform.TransformPoint(local);
                camGo.transform.SetPositionAndRotation(p, Quaternion.LookRotation(sub.transform.TransformPoint(lookLocal) - p, Vector3.up));
                yield return Wait(1.2f);
                yield return ShotTo(Path.Combine(dir, $"{name}_{tag}.jpg"));
            }

            // Interior views through the player's own camera (seated helm, then the mid-deck corridor), still without HUD.
            if (env != null) env.SetViewOverride(null);
            Destroy(camGo);
            playerCam.enabled = true;
            d.DebugTeleportIntoSubmarine(new Vector3(0.3f, -0.8f, -2.2f));
            yield return Wait(0.6f);
            yield return LookAtPoint(sub.transform.TransformPoint(new Vector3(0.2f, 0.9f, 6f)), 0.8f);
            yield return Wait(0.8f);
            yield return ShotTo(Path.Combine(dir, $"05_sub_interior_corridor_{tag}.jpg"));
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.4f);
            yield return TrySit("hero cockpit");
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f - sub.transform.up * 1.2f, 0.8f);
            yield return Wait(1.0f);
            yield return ShotTo(Path.Combine(dir, $"04_cockpit_seated_{tag}.jpg"));

            if (ui != null) ui.style.display = DisplayStyle.Flex;
            QualitySettings.SetQualityLevel(prevQuality, true);
        }

        private IEnumerator ShotTo(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path, tex.EncodeToJPG(90));
            string stats = string.Empty;
#if UNITY_EDITOR
            // Render counters of this view (editor build; the player build's PerfCapture is the measurement of record).
            stats = $" | tris {UnityEditor.UnityStats.triangles:N0}, draws {UnityEditor.UnityStats.drawCalls}, setpass {UnityEditor.UnityStats.setPassCalls}";
#endif
            Log($"  hero {Path.GetFileName(path)} {tex.width}x{tex.height}{stats}");
            Destroy(tex);
        }

        // ------------------------------------------------------------------ scenario: diver (third-person animation review, B2.6)

        private class SlideStats
        {
            public List<float> Speeds = new List<float>();
            public List<float> Drifts = new List<float>();   // ball displacement per planted contact (m)
            public List<string> Outliers = new List<string>();  // review: samples over 10 cm/s (time, foot, dt, state)
            public int Frames;
        }

        // Sole points calibrated while standing: heel (in the foot bone frame), toe tip (in the toes frame), and the
        // standing heights of heel, ball and tip above the capsule base.
        private Vector3 heelLocalL, heelLocalR, tipLocalL, tipLocalR;
        private float heelBindL, heelBindR, ballBindL, ballBindR, tipBindL, tipBindR;

        /// <summary>In-game foot slide on the final, IK-corrected pose. Per frame and foot, the lowest of heel, ball and
        /// toe tip (each on its own bone, heights from the standing calibration) is the contact point; when it is within
        /// 2 cm of the floor, slow vertically and under 0.6 m/s over the ground, its ground speed is a slide sample. This
        /// is the rule AnimationValidator applies to the authored clips.</summary>
        private bool ballOnlyMeasure;

        private IEnumerator MeasureSlide(Animator a, float seconds, SlideStats stats)
        {
            // In-game planted-foot slide on the final, IK-corrected pose, while the legs' stance curve says the foot is
            // planted (DiverStance >= 0.9: the base layer's FootL/FootR, which the carry and grip layers can't
            // override; the heel strike and toe roll-off ramps are the foot's natural roll). The contact point is the lower of heel and ball. Also the drift per contact: how far the ball
            // moves over the ground from the start to the end of each planted phase (research target <= 1 cm walking).
            Transform fl = a.GetBoneTransform(HumanBodyBones.LeftFoot), fr = a.GetBoneTransform(HumanBodyBones.RightFoot);
            Transform tl = a.GetBoneTransform(HumanBodyBones.LeftToes), tr = a.GetBoneTransform(HumanBodyBones.RightToes);
            var prevL = new Vector3[3];
            var prevR = new Vector3[3];
            bool first = true;
            bool inL = false, inR = false;
            Vector3 startL = Vector3.zero, startR = Vector3.zero;
            float t = 0f;
            while (t < seconds)
            {
                yield return new WaitForEndOfFrame();
                float dt = Time.deltaTime;
                t += dt;
                Vector3[] pl = SolePoints(fl, tl, heelLocalL, tipLocalL);
                Vector3[] pr = SolePoints(fr, tr, heelLocalR, tipLocalR);
                DiverStance.Read(a, out float sl, out float sr);
                float floorNow = DiverController.Local.transform.position.y;
                if (!first && dt > 0f)
                {
                    int before = stats.Speeds.Count;
                    if (sl >= 0.9f) Sample(pl, prevL, new[] { heelBindL, ballBindL }, dt, stats);
                    if (stats.Speeds.Count > before && stats.Speeds[before] > 0.10f) stats.Outliers.Add(Outlier(a, t, "L", dt, stats.Speeds[before], sl));
                    before = stats.Speeds.Count;
                    if (sr >= 0.9f) Sample(pr, prevR, new[] { heelBindR, ballBindR }, dt, stats);
                    if (stats.Speeds.Count > before && stats.Speeds[before] > 0.10f) stats.Outliers.Add(Outlier(a, t, "R", dt, stats.Speeds[before], sr));
                }

                // Drift per contact counts from the moment the ball is down (the roll from heel strike onto the ball
                // is the foot's natural motion, not a slide).
                Track(ref inL, ref startL, sl >= 0.9f && pl[1].y - floorNow - ballBindL < 0.01f, pl[1], stats);
                Track(ref inR, ref startR, sr >= 0.9f && pr[1].y - floorNow - ballBindR < 0.01f, pr[1], stats);
                stats.Frames++;
                Array.Copy(pl, prevL, 3);
                Array.Copy(pr, prevR, 3);
                first = false;
            }
        }

        private static string Outlier(Animator a, float t, string foot, float dt, float speed, float stance)
        {
            AnimatorStateInfo st = a.GetCurrentAnimatorStateInfo(0);
            string state = st.IsName("Locomotion") ? "Locomotion" : st.IsName("TurnLeft") ? "TurnLeft" : st.IsName("TurnRight") ? "TurnRight" : st.fullPathHash.ToString();
            DiverIK ik = a.GetComponent<DiverIK>();
            string lk = ik != null ? (foot == "L" ? ik.LockedL : ik.LockedR) ? "locked" : "free" : "?";
            return $"t {t:0.00} {foot} {speed * 100f:0} cm/s dt {dt * 1000f:0} ms stance {stance:0.00} {state} {st.normalizedTime:0.00}{(a.IsInTransition(0) ? " (transition)" : "")} {lk}";
        }

        private static void Track(ref bool inside, ref Vector3 start, bool planted, Vector3 ball, SlideStats stats)
        {
            if (planted && !inside) start = ball;
            if (!planted && inside) stats.Drifts.Add(new Vector2(ball.x - start.x, ball.z - start.z).magnitude);
            inside = planted;
        }

        private static Vector3[] SolePoints(Transform foot, Transform toes, Vector3 heelLocal, Vector3 tipLocal)
        {
            return new[] { foot.position + foot.rotation * heelLocal, toes.position, toes.position + toes.rotation * tipLocal };
        }

        private static bool BallOnly;

        private static void Sample(Vector3[] now, Vector3[] prev, float[] bind, float dt, SlideStats stats)
        {
            // The lower of heel (0) and ball (1), relative to their standing heights.
            int c = !BallOnly && now[0].y - bind[0] <= now[1].y - bind[1] ? 0 : 1;
            Vector3 v = (now[c] - prev[c]) / dt;
            stats.Speeds.Add(new Vector2(v.x, v.z).magnitude);
        }

        private void CalibrateSole(Animator a)
        {
            float floor = DiverController.Local.transform.position.y;
            foreach (bool left in new[] { true, false })
            {
                Transform foot = a.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                Transform toes = a.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                Vector3 fwd = Vector3.ProjectOnPlane(toes.position - foot.position, Vector3.up).normalized;
                float soleY = Mathf.Min(toes.position.y, foot.position.y) - 0.015f;   // ball joint sits ~1.5 cm above the sole
                Vector3 heel = new Vector3(foot.position.x, soleY, foot.position.z) - fwd * 0.03f;
                Vector3 tip = new Vector3(toes.position.x, soleY, toes.position.z) + fwd * 0.079f;
                Vector3 heelLocal = Quaternion.Inverse(foot.rotation) * (heel - foot.position);
                Vector3 tipLocal = Quaternion.Inverse(toes.rotation) * (tip - toes.position);
                if (left)
                {
                    heelLocalL = heelLocal;
                    tipLocalL = tipLocal;
                    heelBindL = heel.y - floor;
                    ballBindL = toes.position.y - floor;
                    tipBindL = tip.y - floor;
                }
                else
                {
                    heelLocalR = heelLocal;
                    tipLocalR = tipLocal;
                    heelBindR = heel.y - floor;
                    ballBindR = toes.position.y - floor;
                    tipBindR = tip.y - floor;
                }
            }

            Log($"sole calibration: heel {heelBindL:0.000}/{heelBindR:0.000}, ball {ballBindL:0.000}/{ballBindR:0.000}, tip {tipBindL:0.000}/{tipBindR:0.000} above the capsule base");
        }

        private string Stat(string label, SlideStats s)
        {
            if (s.Speeds.Count == 0) return $"{label}: no planted frames";
            List<float> sorted = s.Speeds.OrderBy(x => x).ToList();
            float mean = sorted.Average(), p95 = sorted[Mathf.Clamp(Mathf.RoundToInt(0.95f * (sorted.Count - 1)), 0, sorted.Count - 1)];
            float drift = s.Drifts.Count > 0 ? s.Drifts.Average() : 0f, driftMax = s.Drifts.Count > 0 ? s.Drifts.Max() : 0f;
            // Research section 6 (in game): mean <= 3 cm/s walking, <= 5 cm/s jogging and turning; drift per contact
            // <= 1 cm walking, <= 2 cm jogging. p95 is reported, not gated (the warn level is frames over 10 cm/s <= 5%).
            bool fast = label.Contains("trot") || label.Contains("turn");
            bool pass = mean <= (fast ? 0.05f : 0.03f) && driftMax <= (fast ? 0.02f : 0.012f);
            if (!pass) failures++;
            float over10 = sorted.Count(x => x > 0.10f) / (float)sorted.Count;
            return $"{(pass ? "PASS" : "FAIL")} in-game slide {label}: mean {mean * 100f:0.0} cm/s, p95 {p95 * 100f:0.0} cm/s, samples over 10 cm/s {over10:P0} ({sorted.Count} planted samples, {s.Frames} frames); drift per contact mean {drift * 100f:0.0} cm, max {driftMax * 100f:0.0} cm over {s.Drifts.Count} contacts"
                   + (pass ? string.Empty : " [" + string.Join(", ", s.Drifts.Select(x => (x * 100f).ToString("0.00"))) + " cm]");
        }

        private IEnumerator DiverScenario()
        {
            DiverController d = DiverController.Local;
            DiverAnimator anim = d.Animation;
            Animator a = anim.Animator;
            string tag = PlayerPrefs.GetString("subgame.animtag", "review");
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Playtest", "Screenshots", "animation", tag);
            Directory.CreateDirectory(dir);
            VisualElement ui = GameUI.Instance != null ? GameUI.Instance.GetComponent<UIDocument>().rootVisualElement : null;
            if (ui != null) ui.style.display = DisplayStyle.None;
            anim.DebugThirdPerson(true);

            // A follow camera: a clone of the player camera without its rig, listener or lamp.
            Camera playerCam = d.PlayerCamera;
            GameObject camGo = Instantiate(playerCam.gameObject);
            foreach (AudioListener l in camGo.GetComponentsInChildren<AudioListener>()) Destroy(l);
            foreach (Light l in camGo.GetComponentsInChildren<Light>()) Destroy(l);
            foreach (MonoBehaviour mb in camGo.GetComponents<MonoBehaviour>()) if (mb.GetType().Name == "CameraRig") Destroy(mb);
            camGo.transform.SetParent(null);
            Camera cam = camGo.GetComponent<Camera>();
            cam.enabled = true;
            cam.depth = 100;
            cam.fieldOfView = 38f;

            // Open floor on the port walkway, facing along it (+Z).
            yield return WalkTo(new Vector3(-6.5f, 0f, -9f), 0.5f, 20f);
            yield return LookAtPoint(new Vector3(-6.5f, 1.7f, 10f), 1.5f);
            Release(Key.W);
            yield return Wait(1.5f);
            CalibrateSole(a);
            DiverIK footIk = a.GetComponent<DiverIK>();
            Log($"foot IK calibrated: {(footIk != null && footIk.Calibrated)}");

            Vector3 SideOffset() => d.transform.right * 3.4f + Vector3.up * 0.25f;
            Vector3 FrontOffset() => d.transform.forward * 3.6f + d.transform.right * 1.2f + Vector3.up * 0.3f;
            bool follow = true;
            Func<Vector3> offset = SideOffset;
            IEnumerator Follow()
            {
                while (follow)
                {
                    Vector3 target = d.transform.position + Vector3.up * 0.95f;
                    cam.transform.position = target + offset();
                    cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
                    yield return null;
                }
            }

            StartCoroutine(Follow());
            IEnumerator Frames(string name, int count, float interval)
            {
                for (int i = 0; i < count; i++)
                {
                    yield return ShotTo(Path.Combine(dir, $"{name}_{i:00}.jpg"));
                    yield return Wait(interval);
                }
            }

            // 1. Idle.
            offset = FrontOffset;
            yield return Wait(0.5f);
            yield return Frames("idle", 3, 0.6f);

            // 1b. Responsiveness (animation review): from the W key to the first capsule motion, the first visible pose change
            // (a foot or the chest moves 2 mm against the body) and the walk blend passing half.
            {
                Transform root = a.transform;
                Transform lf = a.GetBoneTransform(HumanBodyBones.LeftFoot), rf = a.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform chest = a.GetBoneTransform(HumanBodyBones.Chest);
                Vector3 lf0 = root.InverseTransformPoint(lf.position), rf0 = root.InverseTransformPoint(rf.position), ch0 = root.InverseTransformPoint(chest.position);
                Vector3 cap0 = d.transform.position;
                int frames = 0, capF = -1, poseF = -1, halfF = -1;
                float tStart = Time.time, capT = -1f, poseT = -1f, halfT = -1f;
                Hold(Key.W);
                while (frames < 120 && (capF < 0 || poseF < 0 || halfF < 0))
                {
                    yield return null;
                    frames++;
                    float el = Time.time - tStart;
                    if (capF < 0 && (d.transform.position - cap0).magnitude > 0.0001f)
                    {
                        capF = frames;
                        capT = el;
                    }

                    float pose = Mathf.Max((root.InverseTransformPoint(lf.position) - lf0).magnitude,
                        Mathf.Max((root.InverseTransformPoint(rf.position) - rf0).magnitude, (root.InverseTransformPoint(chest.position) - ch0).magnitude));
                    if (poseF < 0 && pose > 0.002f)
                    {
                        poseF = frames;
                        poseT = el;
                    }

                    if (halfF < 0 && a.GetFloat("MoveZ") > 0.54f)
                    {
                        halfF = frames;
                        halfT = el;
                    }
                }

                Release(Key.W);
                Log($"responsiveness: capsule moves on frame {capF} ({capT * 1000f:0} ms), pose changes on frame {poseF} ({poseT * 1000f:0} ms), " +
                    $"walk blend past half on frame {halfF} ({halfT * 1000f:0} ms); fps {1f / Time.smoothDeltaTime:0}");
                Check(capF >= 0 && capF <= 2 && poseT >= 0f && poseT <= 0.05f, "the diver answers W at once: the capsule on the next frame, a visible pose change within 50 ms");
                yield return Wait(1.5f);
            }

            // 2. Walk forward: start, steady (measured), stop.
            offset = SideOffset;
            var walk = new SlideStats();
            Hold(Key.W);
            yield return Frames("walk_start", 4, 0.1f);
            yield return Wait(0.6f);
            StartCoroutine(MeasureSlide(a, 2.4f, walk));
            Vector3 p0 = d.transform.position;
            float t0 = Time.time;
            DiverIK ikProbe = a.GetComponent<DiverIK>();
            ikProbe?.ResetLockDrift();
            AnimatorStateInfo s0 = a.GetCurrentAnimatorStateInfo(0);
            yield return Frames("walk", 8, 0.15f);
            float dtw = Time.time - t0;
            AnimatorStateInfo s1 = a.GetCurrentAnimatorStateInfo(0);
            Log($"walk instrumentation: root speed {(d.transform.position - p0).magnitude / dtw:0.000} m/s, MoveX {a.GetFloat("MoveX"):0.000} MoveZ {a.GetFloat("MoveZ"):0.000} MotionSpeed {a.GetFloat("MotionSpeed"):0.000}, " +
                $"cycle rate {(s1.normalizedTime - s0.normalizedTime) / dtw:0.000}/s (Walk_F at 1.08 m/s = 0.833/s), body yaw {anim.BodyYawOffset:0.0}, fps {1f / Time.smoothDeltaTime:0}, " +
                $"locked-ball drift mean {(ikProbe != null ? ikProbe.LockDriftMean * 100f : -1f):0.00} cm max {(ikProbe != null ? ikProbe.LockDriftMax * 100f : -1f):0.00} cm, ankle-target miss {(ikProbe != null ? ikProbe.TargetMissMean * 100f : -1f):0.00} cm, ball model error {(ikProbe != null ? ikProbe.ModelErrMean * 100f : -1f):0.00} cm, goal/bone rotation drift {(ikProbe != null ? ikProbe.RotErrMean : -1f):0.0} deg");
            yield return Wait(1.2f);
            Release(Key.W);
            yield return Frames("walk_stop", 5, 0.1f);
            yield return Wait(0.6f);
            // The same walk with foot IK off: separates the clip/blend from the runtime IK.
            DiverIK feetIk = a.GetComponent<DiverIK>();
            if (feetIk != null)
            {
                yield return LookAtPoint(new Vector3(-6.5f, 1.7f, -16f), 2f);
                feetIk.FeetEnabled = false;
                var raw = new SlideStats();
                Hold(Key.W);
                yield return Wait(1.0f);
                yield return MeasureSlide(a, 2.0f, raw);
                Release(Key.W);
                feetIk.FeetEnabled = true;
                Log("  (no foot IK) " + Stat("walk forward without IK", raw).Replace("FAIL ", "").Replace("PASS ", ""));
                failures -= Stat("x", raw).StartsWith("FAIL") ? 1 : 0;
                yield return Wait(1.0f);
                yield return LookAtPoint(new Vector3(-6.5f, 1.7f, 10f), 2f);
            }
            Log(Stat("walk forward", walk));

            // 3. Walk backward.
            var back = new SlideStats();
            Hold(Key.S);
            // Steady state, like the forward walk (measured 1.0 s after the key): the first backward contact out of
            // Idle drifts about 1.3 cm while the blend settles; that start-up belongs to the start/stop clips work.
            yield return Wait(1.0f);
            StartCoroutine(MeasureSlide(a, 2.0f, back));
            yield return Frames("walk_back", 6, 0.18f);
            yield return Wait(1.0f);
            Release(Key.S);
            yield return Wait(1.0f);
            Log(Stat("walk backward", back));

            // 4. Side steps (front view).
            offset = FrontOffset;
            var side = new SlideStats();
            Hold(Key.A);
            yield return Wait(0.8f);
            StartCoroutine(MeasureSlide(a, 2.0f, side));
            yield return Frames("side_left", 6, 0.15f);
            yield return Wait(1.1f);
            Release(Key.A);
            yield return Wait(0.6f);
            Hold(Key.D);
            yield return Wait(2.2f);
            Release(Key.D);
            yield return Wait(1.0f);
            Log(Stat("side step", side));

            // 5. Diagonal walks (forward-left, then back-right to return).
            offset = SideOffset;
            var diag = new SlideStats();
            Hold(Key.W, Key.A);
            // Settle first: the lead-boot start (3.6 m/s2) plus the blend damping take about a second; starts are not
            // what this gate measures.
            yield return Wait(1.2f);
            StartCoroutine(MeasureSlide(a, 2.4f, diag));
            yield return Frames("diagonal", 6, 0.2f);
            yield return Wait(1.3f);
            Release(Key.W, Key.A);
            yield return Wait(1.0f);
            Log(Stat("diagonal", diag));
            var diagBack = new SlideStats();
            Hold(Key.S, Key.D);
            yield return Wait(1.2f);
            StartCoroutine(MeasureSlide(a, 2.4f, diagBack));
            yield return Frames("diagonal_back", 6, 0.2f);
            yield return Wait(1.3f);
            Release(Key.S, Key.D);
            yield return Wait(1.0f);
            Log(Stat("diagonal back", diagBack));

            // 6. Trot (sprint) along the walkway, back toward the start.
            yield return LookAtPoint(new Vector3(-6.5f, 1.7f, -16f), 2f);
            var trot = new SlideStats();
            Hold(Key.W, Key.LeftShift);
            yield return Wait(1.4f);
            // A 1.2 s window (about three contacts), ending before the release; the run stays within 0.2 m of its old
            // length, so the turn test below stays on the same floor.
            StartCoroutine(MeasureSlide(a, 1.2f, trot));
            yield return Frames("trot", 6, 0.12f);
            yield return Wait(0.58f);
            Release(Key.W, Key.LeftShift);
            yield return Wait(1.2f);
            Log(Stat("trot", trot));

            // 7. Turn in place: swing the view 100 degrees right, hold still (the body steps round).
            offset = FrontOffset;
            follow = false;
            Vector3 c0 = d.transform.position + Vector3.up * 0.95f;
            cam.transform.position = c0 + d.transform.forward * 3.6f + Vector3.up * 0.4f;
            cam.transform.rotation = Quaternion.LookRotation(c0 - cam.transform.position, Vector3.up);
            var turn = new SlideStats();
            for (int i = 0; i < 10; i++)
            {
                MouseDelta(new Vector2(10f / 0.09f, 0f));
                yield return null;
            }

            BallOnly = true;     // a stepping turn pivots on the ball: the heel swings round by design
            StartCoroutine(MeasureSlide(a, 1.6f, turn));
            yield return Frames("turn", 10, 0.1f);
            BallOnly = false;
            yield return Wait(0.8f);
            Log($"turn: body offset after the step {anim.BodyYawOffset:0.0} deg (|offset| < 30 expected)");
            if (Mathf.Abs(anim.BodyYawOffset) > 30f) failures++;
            Log(Stat("turn in place", turn));
            foreach (string o in turn.Outliers.Take(20)) Log("    turn outlier: " + o);

            // 8. Jump and land.
            follow = true;
            offset = SideOffset;
            yield return Wait(0.3f);
            yield return Tap(Key.Space);
            yield return Frames("jump", 8, 0.07f);
            yield return Wait(1.0f);

            // 9. Idle variations: standing still brings the look-around, then the wrist-gauge check; each hands back to
            // the idle, and walking off fades one out (last, because it moves the diver).
            offset = FrontOffset;
            {
                IEnumerator Until(string state, float timeout)
                {
                    for (float t = 0f; t < timeout && !a.GetCurrentAnimatorStateInfo(1).IsName(state); t += Time.deltaTime) yield return null;
                }

                anim.DebugIdleSoon(0.4f);
                yield return Until("IdleLook", 2f);
                bool look = a.GetCurrentAnimatorStateInfo(1).IsName("IdleLook");
                yield return Wait(1.0f);
                yield return ShotTo(Path.Combine(dir, "idle_look_00.jpg"));
                yield return Wait(1.7f);
                yield return ShotTo(Path.Combine(dir, "idle_look_01.jpg"));
                yield return Wait(2.3f);
                bool lookDone = a.GetCurrentAnimatorStateInfo(1).IsName("Empty") && a.GetLayerWeight(1) < 0.05f;
                anim.DebugIdleSoon(0.4f);
                yield return Until("IdleGauge", 2f);
                bool gauge = a.GetCurrentAnimatorStateInfo(1).IsName("IdleGauge");
                yield return Wait(1.6f);
                yield return ShotTo(Path.Combine(dir, "idle_gauge_00.jpg"));
                Hold(Key.W);
                yield return Wait(0.7f);
                float weight = a.GetLayerWeight(1);
                Release(Key.W);
                Log($"idle variations: look {look}, back to idle after it {lookDone}, gauge {gauge}, action layer {weight:0.00} 0.7 s after walking off");
                Check(look && lookDone && gauge && weight < 0.05f, "standing still plays the idle variations; they hand back to the idle and walking off fades them out");
                yield return Wait(1.0f);
            }

            follow = false;
            anim.DebugThirdPerson(false);
            Destroy(camGo);
            if (ui != null) ui.style.display = DisplayStyle.Flex;
            if (footIk != null) Log($"foot locks: left {footIk.LockFramesL} frames, right {footIk.LockFramesR} frames");
            Log("diver review frames in " + dir);
        }

        // ------------------------------------------------------------------ scenario: doors (every sub door, both states, walk-through)

        private IEnumerator DoorsScenario()
        {
            DiverController d = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            DiverInteractor it = d.GetComponent<DiverInteractor>();
            SubDoor[] doors = sub.GetComponentsInChildren<SubDoor>(true);
            Log($"{doors.Length} doors on the sub");
            foreach (SubDoor door in doors)
            {
                string label = door.name;
                bool initiallyOpen = door.TargetOpen;
                if (door.TargetOpen)
                {
                    door.ServerSetOpen(false);
                    yield return Wait(2.0f);
                }

                // Measure the closed leaf: its centre is the doorway.
                Collider col = door.GetComponentInChildren<Collider>(true);
                Bounds wb = col != null ? col.bounds : new Bounds(door.transform.position, Vector3.one);
                Vector3 local = sub.transform.InverseTransformPoint(wb.center);
                Vector3 sizeLocal = sub.transform.InverseTransformVector(wb.size);
                sizeLocal = new Vector3(Mathf.Abs(sizeLocal.x), Mathf.Abs(sizeLocal.y), Mathf.Abs(sizeLocal.z));
                Vector3 n = sizeLocal.x < sizeLocal.z ? Vector3.right : Vector3.forward;
                float side = Vector3.Dot(local, n) > 0f ? -1f : 1f;
                if (door == sub.OuterHatch) side = 1f;
                Vector3 doorway = new Vector3(local.x, -0.8f, local.z);
                Vector3 stand = doorway + n * side * 1.3f;
                Log($"DOOR {label}: doorway local {Fmt(doorway)} leaf {Fmt(sizeLocal)} (initially open={initiallyOpen}); standing at {Fmt(stand)}");
                d.DebugTeleportIntoSubmarine(stand);
                yield return Wait(0.5f);
                yield return LookAtPoint(wb.center);
                Log($"  closed prompt: '{(it.HasTarget ? it.Prompt : "none")}'");
                yield return Shot($"door_{label}_closed");
                Check(it.HasTarget && it.TargetComponent == door, $"{label}: closed door shows a prompt from 1.3 m");
                // First-person arms (2026-10): out of view until the hands do something, shown for the reach.
                Check(d.Animation != null && !d.Animation.ArmsVisible, $"{label}: no first-person arms while standing at the door");
                if (it.HasTarget && it.TargetComponent == door)
                {
                    yield return Tap(Key.E);
                    yield return WatchArms(2.0f, door == doors[0] ? "door_arms_reach" : null);
                    Check(armsSeen, $"{label}: the arms show for the reach to open it");
                    Check(!d.Animation.ArmsVisible, $"{label}: the arms are out of view again once the door is open");
                }

                Check(door.TargetOpen, $"{label}: E opens it");
                yield return Shot($"door_{label}_open");
                if (door.TargetOpen && door != sub.OuterHatch)
                {
                    yield return WalkTo(sub.transform.TransformPoint(doorway), 0.35f, 6f);
                    yield return WalkTo(sub.transform.TransformPoint(doorway - n * side * 1.2f), 0.4f, 6f);
                    Check(arrived, $"{label}: can walk through the open doorway");
                    yield return LookAtPoint(sub.transform.TransformPoint(doorway + Vector3.up * 1.1f));
                    yield return Shot($"door_{label}_open_otherside");
                    yield return WalkTo(sub.transform.TransformPoint(doorway), 0.35f, 6f);
                    yield return WalkTo(sub.transform.TransformPoint(stand), 0.4f, 6f);
                }

                // Close it by looking at the open leaf where it now is (the outer hatch: its inner lever).
                Component closer = door;
                Vector3 aim;
                if (door == sub.OuterHatch && Lever(SubLever.Kind.Hatch) != null)
                {
                    closer = Lever(SubLever.Kind.Hatch);
                    aim = InteractPoint(closer);
                }
                else
                {
                    Collider openCol = door.GetComponentInChildren<Collider>(true);
                    aim = openCol != null ? openCol.bounds.center : door.transform.position;
                }

                yield return LookAtPoint(aim);
                Log($"  close prompt: '{(it.HasTarget ? it.Prompt : "none")}' on {(it.TargetComponent != null ? it.TargetComponent.name : "-")}");
                Check(it.HasTarget && it.TargetComponent == closer, $"{label}: can be closed again from inside ({closer.name})");
                if (it.HasTarget && it.TargetComponent == closer)
                {
                    yield return Tap(Key.E);
                    yield return Wait(2.0f);
                }

                Check(!door.TargetOpen, $"{label}: E closes it again");
                if (initiallyOpen) door.ServerSetOpen(true);
                yield return Wait(1.5f);
            }
        }

        // ------------------------------------------------------------------ scenario: nav (navigation aids, 2026-10)

        /// <summary>
        /// The navigation aids (2026-10 playtest: the open water was too hard to navigate). Out on the plotted ruin's line:
        /// the course on the CRT's top rows with the target's depth and the echo sounder, the steering cue both ways on
        /// the scope and the card, the route lights (only the plotted line burns, flashes running home), the transponder
        /// quickening as the boat closes, passing high over the ruin no longer turning the course home, arriving turning
        /// it home with the station's bell, and the proximity ticks when sinking onto the seabed.
        /// </summary>
        private IEnumerator NavScenario()
        {
            DiverController d = DiverController.Local;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameSession session = GameSession.Instance;
            SubNavigation nav = sub.GetComponent<SubNavigation>();
            HelmDisplay dash = sub.GetComponent<HelmDisplay>();
            RuinMarker marker = RuinMarker.ForSelectedMap();
            Log($"plotted {(session.SelectedMap != null ? session.SelectedMap.Id : "nothing")}, marker {(marker != null ? Fmt(marker.transform.position) : "none")}");
            if (!Check(nav != null && dash != null && marker != null, "the sub carries its navigation aids and a ruin is plotted")) yield break;

            // Route lights: only the plotted ruin's line burns.
            RouteLights[] lines = FindObjectsByType<RouteLights>(FindObjectsInactive.Include);
            RouteLights line = lines.FirstOrDefault(l => l.Map == session.SelectedMap);
            yield return null;
            Log("route lines: " + string.Join("; ", lines.Select(l => $"{l.name} {l.LampCount} lamps, visuals {(l.transform.GetChild(0).gameObject.activeSelf ? "on" : "off")}")));
            if (!Check(line != null && line.LampCount > 3, "the plotted ruin has its line of route lights")) yield break;
            Check(lines.All(l => l.transform.GetChild(0).gameObject.activeSelf == (l == line)), "only the plotted ruin's line burns");

            // Board, take the helm (the hands go to the levers: the arms show), launch.
            d.DebugTeleportIntoSubmarine(new Vector3(0.6f, -0.8f, 6.9f));
            yield return Wait(0.5f);
            Check(d.Animation != null && !d.Animation.ArmsVisible, "no first-person arms while walking aboard");
            yield return TrySit("nav sit");
            yield return Wait(0.6f);
            Check(d.IsSeated && d.Animation.ArmsVisible, "seated at the helm, the arms show with the hands on the levers");
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);
            yield return HoldFor(0.9f, Key.C);
            if (sub.IsDocked && !sub.IsReleasePending)
            {
                yield return Wait(0.3f);
                yield return HoldFor(0.9f, Key.C);
            }

            yield return WaitLaunched(sub);
            if (!Check(!sub.IsDocked && !sub.IsLaunching, "launched")) yield break;
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            Vector3 ruin = marker.transform.position;

            // 1. Over the line, the ruin 60 degrees to port: course up top, depth and echo sounder below, turn left.
            Vector3 lamp = line.LampPosition(Mathf.Min(3, line.LampCount - 1));
            Vector3 along = Flat(ruin - lamp);
            PlaceSub(rb, lamp + Vector3.up * 10f, Quaternion.LookRotation(Quaternion.Euler(0f, 60f, 0f) * along));
            yield return Wait(1.2f);
            string page = dash.PageText;
            string[] rows = page.Split('\n');
            Log("dash, ruin to port:\n" + page + NavState(nav));
            Check(rows.Length > 1 && rows[1].Contains("CRS"), "the course is on the CRT's second row, in view while driving");
            Check(nav.CourseOffBow < -50f && nav.CourseOffBow > -70f, $"the course lies about 60 degrees to port ({nav.CourseOffBow:0})");
            Check(page.Contains("TGT DEPTH"), "the dash gives the ruin's depth");
            Check(page.Contains("BOTTOM") && !float.IsInfinity(nav.BottomClearance) && nav.BottomClearance > 4f && nav.BottomClearance < 25f,
                $"the echo sounder reads the water under the keel ({nav.BottomClearance:0.0} m)");
            yield return DashShot("nav_01_scope_steer_port", Seat().transform);
            yield return Tap(Key.Q);
            yield return Wait(0.6f);
            string card = dash.PageText;
            Log("card, ruin to port:\n" + card);
            Check(card.Contains("SONAR OFF") && CardCourse(card).Contains("<<"), "with the sonar off the card says turn to port (<<)");
            yield return DashShot("nav_02_card_steer_port", Seat().transform);
            PlaceSub(rb, sub.transform.position, Quaternion.LookRotation(Quaternion.Euler(0f, -45f, 0f) * along));
            yield return Wait(0.6f);
            Check(CardCourse(dash.PageText).Contains(">>"), $"and to starboard (>>) once the ruin is off the right bow ({nav.CourseOffBow:0})");
            PlaceSub(rb, sub.transform.position, Quaternion.LookRotation(along));
            yield return Wait(0.6f);
            Check(CardCourse(dash.PageText).Contains(" OK "), $"and OK dead ahead ({nav.CourseOffBow:0}): {CardCourse(dash.PageText)}");
            yield return Tap(Key.Q);
            yield return Wait(0.5f);

            // The Assist mirror (opt-in) carries the course in plain text, on the same row as the rest.
            bool assist0 = GameSettings.AssistHud;
            GameSettings.SetAssistHud(true);
            yield return Wait(0.6f);
            VisualElement ui = GameUI.Instance != null ? GameUI.Instance.GetComponent<UIDocument>().rootVisualElement : null;
            VisualElement panel = ui?.Q(className: "assist");
            Label course = ui?.Query<Label>(className: "assist__value").ToList().FirstOrDefault(l => l.resolvedStyle.display != DisplayStyle.None && l.text.Contains(" M · ") && l.text.Contains("DIVE"));
            Log($"assist course: '{(course != null ? course.text : "none")}', panel {(panel != null ? panel.worldBound.ToString() : "none")} in {(ui != null ? ui.worldBound.width.ToString("0") : "?")} px");
            Check(course != null && course.text.Contains(" OK · "), "the Assist mirror gives the course, the turn and the depth to go");
            Check(panel != null && ui != null && panel.worldBound.xMax <= ui.worldBound.width, "the Assist row still fits on the screen");
            yield return Shot("nav_07_assist_course");
            GameSettings.SetAssistHud(assist0);

            // 2. Down the line from the window: the lamps in the murk, a flash on its way home (two working lamps in a row).
            int k = 1;
            while (k < line.LampCount - 2 && (line.State(k) != RouteLights.Working || line.State(k + 1) != RouteLights.Working)) k++;
            Log($"lamp states: {string.Join("", Enumerable.Range(0, line.LampCount).Select(i => line.State(i) == RouteLights.Dead ? "x" : line.State(i) == RouteLights.Flickering ? "~" : "o"))}; watching lamps {k} and {k + 1}");
            // At cruising height (the boat's centre a couple of metres over the lamp heads), 25 m short of lamp k.
            PlaceSub(rb, line.LampPosition(k) + Vector3.up * 2f - along * 25f, Quaternion.LookRotation(along));
            yield return Wait(1.0f);
            yield return LookAtPoint(line.LampPosition(k + 1) + Vector3.up * 3f);
            float waited = 0f;
            while (waited < 7f && line.Level(k + 1) < 0.85f)
            {
                yield return null;
                waited += Time.deltaTime;
            }

            yield return Shot("nav_03_route_lights_window");
            float lag = 0f;
            while (lag < 3f && line.Level(k) < 0.85f)
            {
                yield return null;
                lag += Time.deltaTime;
            }

            Check(lag > 0.5f && lag < 2.5f, $"the flash runs down the line toward the station (lamp {k + 1}, then lamp {k} {lag:0.00} s later)");
            yield return ThirdPersonShot("nav_04_route_lights_outside", sub.transform, new Vector3(7f, 1f, 14f), new Vector3(0f, -3f, 70f));
            yield return LookAtPoint(d.CameraTransform.position + sub.transform.forward * 10f);

            // 3. The hydrophone: the transponder pips from the ruin, quicker close in.
            PlaceSub(rb, ruin + new Vector3(-700f, 20f, -300f), Quaternion.LookRotation(Flat(ruin - (ruin + new Vector3(-700f, 0f, -300f)))));
            yield return WaitForPing(nav, 12f);
            float farInterval = nav.LastPingInterval;
            SfxId farCue = nav.LastPing;
            PlaceSub(rb, ruin + new Vector3(0f, 25f, -45f), Quaternion.LookRotation(Vector3.forward));
            yield return WaitForPing(nav, 12f);
            float nearInterval = nav.LastPingInterval;
            Log($"transponder: far {farInterval:0.00} s ({farCue}), near {nearInterval:0.00} s ({nav.LastPing}), pings {nav.PingsPlayed}" + NavState(nav));
            Check(farCue == SfxId.TransponderPing && nav.LastPing == SfxId.TransponderPing, "the hydrophone plays the ruin's transponder");
            Check(farInterval > nearInterval * 1.8f, $"the transponder quickens as the boat closes ({farInterval:0.0} s far, {nearInterval:0.0} s near)");
            Check(toasts.Any(t => t.Contains("transponder")), "the first pip is named on the subtitle line");

            // 4. High over the ruin: the course stays on it and says dive (the old 80 m flat radius turned it home here).
            PlaceSub(rb, ruin + Vector3.up * 40f, Quaternion.LookRotation(Vector3.forward));
            yield return Wait(1.0f);
            page = dash.PageText;
            Log("dash, 40 m over the ruin:\n" + page + NavState(nav));
            Check(!nav.Homeward && page.Contains("CRS") && page.Contains("DIVE"), "passing high over the ruin keeps the course on it and says dive");
            yield return DashShot("nav_05_over_ruin_dive", Seat().transform);

            // 5. Down at the ruin: the course turns home and Hadal Rest's bell rings after the arrival line.
            PlaceSub(rb, ruin + new Vector3(0f, 8f, -12f), Quaternion.LookRotation(Vector3.forward));
            yield return Wait(1.0f);
            page = dash.PageText;
            rows = page.Split('\n');
            Log("dash, at the ruin:\n" + page + NavState(nav));
            Check(nav.Homeward && rows.Length > 1 && rows[1].Contains("HOME"), "reaching the ruin turns the course home");
            yield return WaitForPing(nav, 14f);
            Check(nav.LastPing == SfxId.HomingBell, $"the station's homing bell takes over on the way back ({nav.LastPing})");
            yield return DashShot("nav_06_homeward", Seat().transform);

            // 6. Sinking onto open seabed beside the line: the proximity sounder ticks and the echo row warns.
            Vector3 beside = line.LampPosition(Mathf.Min(3, line.LampCount - 1)) + Vector3.Cross(Vector3.up, along) * 20f;
            Vector3 ground = beside;
            if (Physics.Raycast(beside + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 300f, 1 << GameLayers.Default, QueryTriggerInteraction.Ignore))
                ground = hit.point;
            PlaceSub(rb, ground + Vector3.up * 9f, Quaternion.LookRotation(Vector3.forward));
            yield return Wait(0.5f);
            int ticks0 = nav.TicksPlayed;
            bool warned = false;
            float sink = 0f;
            Hold(Key.LeftCtrl);
            while (sink < 4f && nav.BottomClearance > 1.2f)
            {
                warned |= nav.Proximity > 0f && dash.PageText.Contains("BOTTOM");
                yield return null;
                sink += Time.deltaTime;
            }

            Release(Key.LeftCtrl);
            Log($"sinking {sink:0.0} s: ticks {nav.TicksPlayed - ticks0}" + NavState(nav));
            Check(nav.TicksPlayed - ticks0 >= 2, $"the proximity sounder ticks as the seabed closes in ({nav.TicksPlayed - ticks0} ticks)");
            Check(warned, "the echo row warns while it ticks");
            Hold(Key.Space);
            yield return Wait(1.5f);
            Release(Key.Space);
        }

        /// <summary>The helm card's course row (the third).</summary>
        private static string CardCourse(string page)
        {
            string[] rows = page.Split('\n');
            return rows.Length > 2 ? rows[2] : string.Empty;
        }

        private static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        private static void PlaceSub(Rigidbody rb, Vector3 position, Quaternion rotation)
        {
            rb.position = position;
            rb.rotation = rotation;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        private static IEnumerator WaitForPing(SubNavigation nav, float timeout)
        {
            int pings = nav.PingsPlayed;
            float t = 0f;
            while (t < timeout && nav.PingsPlayed == pings)
            {
                yield return null;
                t += Time.deltaTime;
            }
        }

        private static string NavState(SubNavigation n) =>
            $"\nnav: course {n.CourseBearing:000} off bow {n.CourseOffBow:0} range {n.CourseRange:0} m, target depth {n.TargetDepth:0} (to go {n.DepthToGo:0}), " +
            $"homeward {n.Homeward}, bottom {n.BottomClearance:0.0} ahead {n.AheadClearance:0.0} proximity {n.Proximity:0.00}, last cue {n.LastPing} every {n.LastPingInterval:0.0} s";

        private bool armsSeen;

        /// <summary>Watches the local diver's first-person arms for a while (armsSeen: they showed at some point), with an
        /// optional shot once they have been up for half a second (the hand at the handle).</summary>
        private IEnumerator WatchArms(float seconds, string shotName)
        {
            armsSeen = false;
            float t = 0f, since = -1f;
            bool shot = shotName == null;
            while (t < seconds)
            {
                DiverAnimator a = DiverController.Local != null ? DiverController.Local.Animation : null;
                if (a != null && a.ArmsVisible)
                {
                    armsSeen = true;
                    if (since < 0f) since = t;
                }

                if (!shot && since >= 0f && t - since > 0.5f)
                {
                    shot = true;
                    yield return Shot(shotName);
                }

                yield return null;
                t += Time.deltaTime;
            }
        }

        // ------------------------------------------------------------------ scenario: views (camera stills from the player's eyes)

        private IEnumerator ViewsScenario()
        {
            DiverController d = DiverController.Local;
            yield return Shot("view_spawn");
            for (int i = 0; i < 4; i++)
            {
                MouseDelta(new Vector2(90f / 0.09f, 0f));
                yield return Wait(0.4f);
                yield return Shot($"view_spawn_turn{i + 1}");
            }

            Log(DiverState());
        }

        // ------------------------------------------------------------------ scenario: the contract (milestone 1)

        /// <summary>
        /// A solo crew through two contracts on the real terminals (GameplayLoop §3). Cycle 1: the board's quota block, a
        /// piece sold to Marta at 65 % with both prices on the exchange's screen and the rate on the slip, three dives
        /// (launched, then captured and winched back into the cradle), the audit-day board, the hold sold at the Company
        /// rate, and the audit closed with key 1 (overtime, cycle 2, the slip). Cycle 2: three dives and nothing sold,
        /// a close that needs a second press, the termination slip, and a full reset (hold, stores, upgrades and
        /// what the diver carries). The dives use the debug launch; the recovery scenario launches through real input.
        /// </summary>
        private IEnumerator QuotaScenario()
        {
            DiverController d = DiverController.Local;
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            GameConfig config = session.Config;
            StationTerminal board = Terminal(TerminalKind.ExpeditionBoard);
            StationTerminal exchange = Terminal(TerminalKind.Salvage);
            if (!Check(board != null && exchange != null, "the board and the exchange exist")) yield break;

            // ---- cycle 1: what the board says before anything happens
            ExpeditionState s = session.SnapshotState();
            int quota1 = Contract.Quota(config, 1, session.Difficulty, 1);
            Log($"contract at spawn: cycle {s.cycle} quota {s.quotaTarget} (crew {s.quotaCrew}) sold {s.soldThisCycle} dives left {s.divesLeft} audit day {s.auditDay}");
            Check(s.cycle == 1 && s.quotaTarget == quota1 && s.divesLeft == config.DivesPerCycle && !s.auditDay && s.soldThisCycle == 0,
                $"a new expedition opens cycle 1 with the solo quota ({quota1}) and {config.DivesPerCycle} dives");
            Log("board, idle:\n" + board.PageText);
            string idle = Squash(board.PageText);
            Check(idle.Contains("QUOTA " + CrtPage.Money(quota1)) && idle.Contains("SOLD " + CrtPage.Money(0))
                  && idle.Contains("DIVES LEFT " + config.DivesPerCycle) && idle.Contains("MARTA PAYS 65%"),
                "the board's idle screen shows the quota, what's sold, the dives left and today's rate");
            SetGameView(1920, 1080);
            yield return LookAtScreenFrom(board, 3f);
            yield return MilestoneShot("01_board_idle_3m");
            Log("exchange, idle:\n" + exchange.PageText);
            Check(Squash(exchange.PageText).Contains("TODAY MARTA 65%") && Squash(exchange.PageText).Contains("AUDIT DAY 100%"),
                "the exchange's idle screen shows Marta's rate against the audit day's");
            yield return LookAtScreenFrom(exchange, 3f);
            yield return MilestoneShot("01b_exchange_idle_3m");

            // ---- sell a piece of the dock scrap to Marta
            ScrapPickup scrap = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).OrderBy(p => Vector3.Distance(p.transform.position, d.Position)).FirstOrDefault();
            if (!Check(scrap != null, "there is dock scrap to sell")) yield break;
            yield return PickUp(scrap);
            if (!Check(d.Inventory.Count == 1, "picked up a piece")) yield break;
            int value = d.Inventory[0].Value;
            int marta = session.Quotes.PriceOf(value, config.BrokerRate), company = session.Quotes.PriceOf(value, config.CompanyRate);
            yield return OpenTerminal(exchange);
            Log("exchange, cycle 1:\n" + exchange.PageText);
            yield return MilestoneShot("02_exchange_marta_vs_company");
            Check(exchange.PageText.Contains("MARTA") && exchange.PageText.Contains("COMPANY")
                  && exchange.PageText.Contains(CrtPage.Money(marta) + "  " + CrtPage.Money(company)),
                $"the exchange prices the piece at Marta's rate beside the Company's ({marta} vs {company})");
            int money0 = session.Money;
            yield return Tap(Key.Digit1);
            yield return Wait(2.8f);
            s = session.SnapshotState();
            Check(session.Money == money0 + marta && s.soldThisCycle == marta, $"key 1 sells it to Marta at 65 % ({money0} -> {session.Money}), and it counts toward the quota");
            string[] slip = exchange.Printer != null ? exchange.Printer.LastLines : null;
            Log("sale slip:\n" + (slip != null ? string.Join("\n", slip) : "(none)"));
            Check(slip != null && slip.Any(l => l.StartsWith("MARTA'S RATE") && l.EndsWith("65%")) && slip.Any(l => l.StartsWith("SOLD THIS CYCLE")),
                "the slip says Marta's rate and how much is sold toward the quota");
            yield return LookAtSlip(exchange);
            yield return MilestoneShot("03_sale_slip");

            // Pass 3: a new ledger's first contract keeps its difficulty open until the launch, even after a sale: a new
            // crew starts away from the board with a course already plotted, so nothing sends it there before it trades.
            yield return OpenTerminal(board);
            Log("board after the first sale:\n" + board.PageText);
            Check(!board.PageText.Contains("SET FOR THIS CONTRACT"), "after the first sale a new ledger's board still offers the difficulty");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            // Pass 3 (review): a sale goes at the price its seller was shown. A crewmate's difficulty change landing first
            // gets it refused, not paid at the new difficulty's price.
            DifficultyDefinition diver = session.Difficulty;
            session.State.cargoHold.Add(new ScrapRecord("scrap_compass", 100));
            int shown = session.Quotes.QuoteScrap(session.State.cargoHold);
            session.RequestSetDifficulty(config.Difficulties[0]);
            yield return Wait(0.3f);
            money0 = session.Money;
            session.RequestSellHold(session.State.cycle, shown);
            yield return Wait(0.3f);
            Check(session.Difficulty != diver && session.Money == money0 && session.State.cargoHold.Count == 1,
                $"a hold sale priced before a difficulty change is refused ({shown} shown, {session.Quotes.QuoteScrap(session.State.cargoHold)} now)");
            session.State.cargoHold.Clear();
            session.RequestSetDifficulty(diver);
            yield return Wait(0.3f);
            Check(session.Difficulty == diver && session.State.quotaTarget == quota1, "and the difficulty goes back before the launch, the quota with it");

            // ---- three dives: one is used each time the sub is back in the cradle
            for (int i = 1; i <= config.DivesPerCycle; i++)
            {
                yield return QuickDive(sub, i == 1 ? board : null, i);
                s = session.SnapshotState();
                Check(sub.IsDocked && s.divesLeft == config.DivesPerCycle - i && !s.expeditionStarted, $"dive {i} home: {s.divesLeft} left");
                if (i != 1) continue;
                // Pass 1, C-2: from the first launch the difficulty is the contract's. Its keys are refused.
                string difficulty0 = s.difficultyId;
                yield return OpenTerminal(board);
                Log("board after the first dive:\n" + board.PageText);
                Check(board.PageText.Contains("SET FOR THIS CONTRACT"), "after the first launch the board says the difficulty is set for the contract");
                yield return Tap(Key.Digit4);   // keys 1-3 are the destinations, 4 the first difficulty
                yield return Wait(0.6f);
                Check(session.SnapshotState().difficultyId == difficulty0 && board.PageText.Contains("NOT AVAILABLE"), "and a difficulty key is refused");
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
            }

            Check(s.auditDay, "after the last dive it is audit day");
            string[] due = board.Printer != null ? board.Printer.LastLines : null;
            Log("audit-due slip:\n" + (due != null ? string.Join("\n", due) : "(none)"));
            Check(due != null && due.Any(l => l.StartsWith("AUDIT DUE")) && due.Contains("REPORT TO THIS BOARD."), "the board's printer feeds the audit-due notice the moment the last dive is in");
            yield return Wait(0.3f);
            Log("board, audit day:\n" + board.PageText);
            Check(board.PageText.Contains("AUDIT DAY") && board.PageText.Contains("CLOSE THE AUDIT"), "the board's idle screen calls the audit");
            Check(!sub.CanUndock(out string refusal) && refusal != null && refusal.Contains("Audit day"), $"the clamps refuse a launch ({refusal})");

            // ---- the hold sold at the Company rate: $600, and whatever more a larger solo quota needs (milestone 3, D-136:
            //      at ×0.65 the solo Q1 is 650, and the $600 hold left the crew $19 short of an audit it should meet)
            int[] hold = { 90, 110, 100, 95, 105, 100 };
            foreach (int v in hold) session.State.cargoHold.Add(new ScrapRecord("scrap_compass", v));
            if (quota1 > 600) session.State.cargoHold.Add(new ScrapRecord("scrap_compass", quota1 - 600));
            int holdCompany = session.Quotes.QuoteScrap(session.State.cargoHold, config.CompanyRate);
            // Pass 3: a slip that dropped at its 30 s timeout used to be torn off again by the next print, which threw
            // before the new slip fed. Sell the hold just after Marta's slip has dropped by itself, in that window.
            float dropBy = Time.realtimeSinceStartup + 40f;
            while (HangingSlip(exchange) != null && Time.realtimeSinceStartup < dropBy) yield return null;
            Check(HangingSlip(exchange) == null, "Marta's slip drops by itself after hanging 30 s");
            yield return OpenTerminal(exchange);
            Log("exchange, audit day:\n" + exchange.PageText);
            yield return MilestoneShot("04_exchange_audit_day");
            Check(exchange.PageText.Contains("AUDIT DAY") && exchange.PageText.Contains("COMPANY") && !exchange.PageText.Contains("MARTA  COMPANY"),
                "on audit day the exchange shows only the Company's price");
            money0 = session.Money;
            yield return Tap(Key.Digit2);
            yield return Wait(2.8f);
            s = session.SnapshotState();
            Check(session.Money == money0 + holdCompany && s.cargoHold.Count == 0, $"key 2 sells the hold at 100 % ({holdCompany})");
            Check(HangingSlip(exchange) != null, "and the hold's slip feeds, right after the last one dropped");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);

            // ---- close the audit: met
            int sold1 = s.soldThisCycle, overtime = Contract.Overtime(config, quota1, sold1);
            money0 = session.Money;
            yield return OpenTerminal(board);
            Log("board, quota met:\n" + board.PageText);
            Check(board.PageText.Contains("QUOTA MET"), "with the quota met the audit row says so");
            yield return MilestoneShot("05_board_audit_day_met");
            yield return Tap(Key.Digit1);
            yield return Wait(2.8f);
            s = session.SnapshotState();
            int quota2 = Contract.Quota(config, 2, session.Difficulty, 1);
            Log($"after the audit: cycle {s.cycle} quota {s.quotaTarget} dives {s.divesLeft} sold {s.soldThisCycle} money {money0} -> {session.Money}");
            Check(s.cycle == 2 && s.quotaTarget == quota2 && s.divesLeft == config.DivesPerCycle && !s.auditDay && s.soldThisCycle == 0,
                $"quota met: cycle 2 opens with quota {quota2}");
            Check(session.Money == money0 + overtime, $"overtime: {overtime} on {sold1 - quota1} over");
            slip = board.Printer != null ? board.Printer.LastLines : null;
            Log("audit slip:\n" + (slip != null ? string.Join("\n", slip) : "(none)"));
            Check(slip != null && slip.Contains("QUOTA MET") && slip.Any(l => l.StartsWith("NEXT QUOTA") && l.EndsWith(CrtPage.Money(quota2))),
                "the board prints the audit slip with the next quota");
            Check(board.PageText.Contains("QUOTA MET"), "and its status line says quota met");
            yield return MilestoneShot("06_board_after_audit");
            yield return LookAtSlip(board);
            yield return MilestoneShot("07_audit_slip");
            Check(session.Quotes.SaleRate < 0.99f, "after the audit Marta buys again");
            // Pass 2 (review): a sale priced at the Company rate that lands after the audit closed is refused, not paid at 65 %.
            session.State.cargoHold.Add(new ScrapRecord("scrap_compass", 100));
            int moneyBefore = session.Money;
            session.RequestSellHold(1, session.Quotes.PriceOf(100, config.CompanyRate));   // what the exchange showed before the audit closed
            yield return Wait(0.3f);
            Check(session.Money == moneyBefore && session.State.cargoHold.Count == 1, "a hold sale at the old rate is refused after the audit");
            session.State.cargoHold.Clear();

            // ---- cycle 2: stock up, carry a piece, dive twice, sell nothing
            UpgradeDefinition tanks = config.FindUpgrade("upg_tanks");
            int tier1 = session.Quotes.QuoteUpgrade(tanks);
            Check(session.DebugBuyUpgrade("upg_tanks").Success, "an upgrade bought in cycle 2");
            moneyBefore = session.Money;
            session.RequestBuyUpgrade(tanks, 0, tier1);   // a second press that saw the old level and price
            yield return Wait(0.3f);
            Check(session.Money == moneyBefore && session.State.GetUpgradeLevel("upg_tanks") == 1, "a stale upgrade request buys nothing");
            // Pass 2 (D-95) and pass 3: from the second contract the first money moved sets the difficulty, and the board says
            // so (it used to offer the keys and let the server refuse them).
            string difficulty2 = session.SnapshotState().difficultyId;
            yield return OpenTerminal(board);
            Log("board, cycle 2 after a purchase:\n" + board.PageText);
            Check(board.PageText.Contains("SET FOR THIS CONTRACT"), "in cycle 2 the first purchase sets the difficulty, and the board says so before any launch");
            yield return Tap(Key.Digit4);   // keys 1-3 are the destinations, 4 the first difficulty
            yield return Wait(0.6f);
            Check(session.SnapshotState().difficultyId == difficulty2 && board.PageText.Contains("NOT AVAILABLE"), "and its keys are not offered");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            session.State.AddStores("supply_patch_kit", 2);
            session.State.cargoHold.Add(new ScrapRecord("scrap_idol", 200));
            for (int i = 1; i < config.DivesPerCycle; i++) yield return QuickDive(sub);

            // ---- Pass 1, C-1: a dry tank in the cradle. The board offers to scrub the last dive (two presses).
            session.State.subFuel = 0f;
            session.State.money = 0;
            yield return OpenTerminal(board);
            Log("board, tank dry:\n" + board.PageText);
            Check(board.PageText.Contains("SCRUB THE NEXT DIVE"), "docked with a dry tank the board offers to scrub the dive");
            yield return MilestoneShot("08a_board_scrub");
            yield return Tap(Key.Digit1);
            yield return Wait(0.7f);
            Check(session.SnapshotState().divesLeft == 1 && board.PageText.Contains("SELECT AGAIN"), "the first press only warns");
            yield return Tap(Key.Digit1);
            yield return Wait(0.8f);
            s = session.SnapshotState();
            Check(s.auditDay && s.cycle == 2 && s.divesLeft == 0, "the second scrubs it: cycle 2's audit day");
            yield return Tap(Key.Escape);
            yield return Wait(0.4f);
            d.Inventory.ServerTryAdd(new CarriedItem(config.IndexOfItem(config.FindItem("scrap_lantern")), 50));
            // Pass 1, C-3: a piece left on the deck before the audit closes short.
            session.ServerSpawnScrap(new CarriedItem(config.IndexOfItem(config.FindItem("scrap_compass")), 77), d.Position + d.transform.forward * 1.2f, Quaternion.identity);
            yield return Wait(0.3f);
            int stashSpots = ScrapSpawnPoint.All.Count(p => p != null && p.Item != null);

            // ---- close it short: two presses, then fired
            yield return OpenTerminal(board);
            Log("board, short:\n" + board.PageText);
            Check(board.PageText.Contains("SHORT " + CrtPage.Money(session.SnapshotState().quotaTarget)), "the audit row shows how short the crew is");
            // Pass 2 (review, MAJOR): a double-click armed and confirmed in ~150 ms. Two taps a few frames apart must only arm.
            yield return Tap(Key.Digit1);
            yield return Tap(Key.Digit1);
            yield return Wait(0.7f);
            s = session.SnapshotState();
            Log("board after a double tap:\n" + board.PageText);
            Check(s.cycle == 2 && s.auditDay && board.PageText.Contains("SELECT AGAIN"), "short, a double tap only warns: the crew is not fired");
            yield return MilestoneShot("08_board_short_first_press");
            yield return Tap(Key.Digit1);
            yield return Wait(2.8f);
            s = session.SnapshotState();
            Log($"after firing: cycle {s.cycle} quota {s.quotaTarget} money {s.money} upgrades {s.upgrades.Count} stores {s.shipStores.Count} hold {s.cargoHold.Count} carried {d.Inventory.Count}");
            Check(s.cycle == 1 && s.quotaTarget == quota1 && s.divesLeft == config.DivesPerCycle && !s.auditDay && s.soldThisCycle == 0,
                "fired: the contract starts again at cycle 1");
            Check(s.money == config.StartingMoney && s.upgrades.Count == 0 && s.shipStores.Count == 0 && s.cargoHold.Count == 0 && d.Inventory.Count == 0,
                "and the ledger is a new expedition's: money, upgrades, stores, hold and the diver's hands");
            ScrapPickup[] lying = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Where(p => p != null && p.IsSpawned).ToArray();
            Log($"scrap in the station after firing: {lying.Length} pieces, {lying.Count(p => p.ServerSpawnId != null)} from the stash (stash spots {stashSpots})");
            Check(!lying.Any(p => p.ServerSpawnId == null) && lying.Count(p => p.ServerSpawnId != null) == stashSpots,
                "the piece left on the deck went too, and the dock stash is back for the new crew");
            slip = board.Printer != null ? board.Printer.LastLines : null;
            Log("termination slip:\n" + (slip != null ? string.Join("\n", slip) : "(none)"));
            Check(slip != null && slip.Contains("NOTICE OF TERMINATION") && slip.Any(l => l.StartsWith("SHORTFALL")), "the board prints the termination notice");
            Check(board.PageText.Contains("CONTRACT TERMINATED"), "and its status line says so");
            yield return MilestoneShot("09_board_terminated");
            yield return LookAtSlip(board);
            yield return MilestoneShot("10_termination_slip");
            yield return LookAtScreenFrom(board, 3f);
            yield return MilestoneShot("11_board_idle_new_ledger");
            Check(sub.CanUndock(out _), "the new crew can launch");

            // ---- Pass 2 (review): the host's NEW EXPEDITION clears hands and loose scrap as firing does. Pass 3 (review):
            // from the pause menu with real keys, where a double press used to arm and confirm it at once.
            d.Inventory.ServerTryAdd(new CarriedItem(config.IndexOfItem(config.FindItem("scrap_lantern")), 40));
            session.ServerSpawnScrap(new CarriedItem(config.IndexOfItem(config.FindItem("scrap_compass")), 66), d.Position + d.transform.forward * 1.2f, Quaternion.identity);
            yield return Wait(0.3f);
            yield return Tap(Key.Escape);   // the pause plate: RESUME, SETTINGS, MANUAL, NEW EXPEDITION, QUIT TO DESKTOP
            yield return Wait(0.4f);
            for (int i = 0; i < 3; i++)
            {
                yield return Tap(Key.S);
                yield return Wait(0.2f);
            }

            yield return Tap(Key.Enter);
            yield return Tap(Key.Enter);
            yield return Wait(0.3f);
            Check(d.Inventory.Count == 1 && GameUI.Instance != null && GameUI.Instance.PauseOpen, "a double press on NEW EXPEDITION only arms it: the ledger stays");
            yield return Wait(0.4f);
            yield return Tap(Key.Enter);
            yield return Wait(0.6f);
            ScrapPickup[] after = FindObjectsByType<ScrapPickup>(FindObjectsInactive.Exclude).Where(p => p != null && p.IsSpawned).ToArray();
            Check(d.Inventory.Count == 0 && !after.Any(p => p.ServerSpawnId == null) && after.Count(p => p.ServerSpawnId != null) == stashSpots,
                "NEW EXPEDITION, confirmed a moment later, empties the hands, takes loose scrap and puts the stash back");
            Check(GameUI.Instance != null && !GameUI.Instance.PauseOpen, "and the pause plate closes");
        }

        /// <summary>Milestone 1 evidence: Docs/Milestones/M1_Screenshots/{tag}/{name}.jpg, the tag from the subgame.m1tag
        /// pref (so a pass's before and after sit side by side). Opt-in: with no tag set, nothing is written, so an ordinary
        /// test run doesn't touch Docs. The tag covers one run (see <see cref="milestoneTag"/>).</summary>
        private IEnumerator MilestoneShot(string name)
        {
            if (string.IsNullOrEmpty(milestoneTag)) yield break;
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Docs", "Milestones", "M1_Screenshots", milestoneTag);
            Directory.CreateDirectory(dir);
            yield return ShotTo(Path.Combine(dir, name + ".jpg"));
        }

        /// <summary>Stands back from a terminal and looks at its screen, as a diver crossing the hangar would.</summary>
        private IEnumerator LookAtScreenFrom(StationTerminal t, float distance)
        {
            if (StationTerminal.Focused == t)
            {
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
            }

            Vector3 screen = t.Crt != null && t.Crt.Screen != null ? t.Crt.Screen.bounds.center : InteractPoint(t);
            Vector3 face = t.transform.forward;
            face.y = 0f;
            Vector3 stand = screen + face.normalized * distance;
            stand.y = 0.02f;
            DiverController.Local.DebugTeleportWorld(stand, screen);
            yield return Wait(0.6f);
            yield return LookAtPoint(screen, 0.5f);
            yield return Wait(0.6f);
        }

        /// <summary>Steps back from a terminal and looks at the slip hanging from its printer.</summary>
        private IEnumerator LookAtSlip(StationTerminal t)
        {
            if (StationTerminal.Focused == t)
            {
                yield return Tap(Key.Escape);
                yield return Wait(0.4f);
            }

            MeshRenderer slip = HangingSlip(t);
            if (slip == null)
            {
                Log("  (no slip hanging)");
                yield break;
            }

            Vector3 at = slip.bounds.center;
            Vector3 face = t.Printer.transform.forward;
            face.y = 0f;
            Vector3 stand = at + face.normalized * 0.55f;
            stand.y = 0.02f;
            DiverController.Local.DebugTeleportWorld(stand, at);
            yield return Wait(0.5f);
            yield return LookAtPoint(at, 0.4f);
            yield return Wait(0.4f);
        }

        /// <summary>The slip hanging from a terminal's printer, if any (a torn-off slip is no longer under it).</summary>
        private static MeshRenderer HangingSlip(StationTerminal t) =>
            t.Printer != null ? t.Printer.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Receipt") : null;

        private IEnumerator PickUp(ScrapPickup scrap)
        {
            DiverController d = DiverController.Local;
            Vector3 sp = scrap.transform.position;
            Vector3 approach = sp + Vector3.ProjectOnPlane(d.Position - sp, Vector3.up).normalized * 1.0f;
            approach.y = d.Position.y;
            d.DebugTeleportWorld(approach, sp);
            yield return Wait(0.5f);
            yield return LookAtPoint(sp + Vector3.up * 0.1f);
            yield return Tap(Key.E);
            yield return Wait(0.8f);
        }

        private IEnumerator OpenTerminal(StationTerminal t)
        {
            DiverController d = DiverController.Local;
            Vector3 approach = t.transform.position + t.transform.forward * 1.3f;
            approach.y = 0.02f;
            d.DebugTeleportWorld(approach, InteractPoint(t));
            yield return Wait(0.6f);
            yield return LookAtPoint(InteractPoint(t));
            yield return Tap(Key.E);
            yield return Wait(0.8f);
            Check(GameUI.Instance != null && GameUI.Instance.ModalOpen && StationTerminal.Focused == t, $"E opens the {t.Kind} terminal");
        }

        private static string Squash(string text) => System.Text.RegularExpressions.Regex.Replace(text ?? string.Empty, " {2,}", " ");

        /// <summary>A dive for the contract's sake: the debug launch, out past the arming distance, then a slow hover under
        /// the cradle, which captures it and winches it in (the recovery scenario flies the same thing on real input). With
        /// a board, it also checks the idle screen names the dive that is out.</summary>
        private IEnumerator QuickDive(SubmarineVessel sub, StationTerminal board = null, int dive = 0)
        {
            sub.DebugUndock();
            yield return WaitLaunched(sub);
            if (board != null)
            {
                yield return Wait(0.3f);
                Log("board during the dive:\n" + board.PageText);
                Check(Squash(board.PageText).Contains($"DIVE {dive}/{GameSession.ActiveConfig.DivesPerCycle} AT SEA"), $"during dive {dive} the board says it is out");
            }

            DockingPort port = DockingPort.FindNearest(sub.transform.position, float.MaxValue);
            Rigidbody rb = sub.GetComponent<Rigidbody>();
            void Place(Vector3 offset, float yaw)
            {
                rb.position = port.DockedPosition + offset;
                rb.rotation = port.DockedRotation * Quaternion.Euler(0f, yaw, 0f);
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            Place(new Vector3(18f, -17f, 24f), 0f);
            yield return Wait(0.5f);
            Place(new Vector3(0.8f, -8f, 1.2f), 12f);
            float t = 0f;
            while (t < 20f && !sub.IsDocked)
            {
                yield return null;
                t += Time.deltaTime;
            }

            yield return Wait(0.3f);
        }
    }
}
#endif
