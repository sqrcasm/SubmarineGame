using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// The screen-space layer, cut to the minimum (playtest pass C, UI-002/004/005/006):
    /// - a reticle dot, the only always-on element (50% idle, 100% when something is in reach);
    /// - a label-tape tag (device glyph + VERB OBJECT) beside the object in reach, after an 80 ms dwell, one at a time;
    /// - one subtitle line for crew and device messages (toasts), never while a terminal has the camera;
    /// - the Assist mirror (off by default): hull, fuel, depth and the current alarm in plain text.
    /// Depth, speed, fuel, hull, course and funds live on the dashboard, terminals and receipts instead.
    /// </summary>
    public sealed class HudView
    {
        private const float Dwell = 0.08f, FadeIn = 0.1f, FadeOut = 0.15f;

        private readonly VisualElement root;
        private readonly VisualElement reticle;
        private readonly VisualElement tag;
        private readonly Label tagKey;
        private readonly Label tagLabel;
        private readonly VisualElement subtitle;
        private readonly Label subtitleText;
        private readonly VisualElement assist;
        private readonly Label assistHull, assistFuel, assistDepth, assistCourse, assistState;
        private readonly VisualElement assistHullKey, assistFuelKey, assistCourseKey, assistStateKey;
        private readonly Label assistAir, assistBottle;
        private readonly VisualElement assistAirKey, assistBottleKey;
        private int lastAir = int.MinValue, lastBottle = int.MinValue;
        private readonly CachedText bar = new CachedText(v => v.ToString("000") + " BAR");
        private readonly CachedText seconds = new CachedText(v => v.ToString("00") + " S");

        private DiverController cachedLocal;
        private DiverInteractor cachedInteractor;
        private InputAction interactAction;
        private string lastPrompt;
        private string lastTagText;
        private string lastKey;
        private float promptSince;
        private float tagAlpha;
        private float subtitleUntil;
        private int lastHull = int.MinValue, lastFuel = int.MinValue, lastDepth = int.MinValue;
        private long lastCourse = long.MinValue;
        private SubmarineVessel navSub;
        private SubNavigation nav;
        private string lastState;
        private InputAction releaseAction;
        private string lastClampKey;
        private string clampText;
        private readonly CachedText pct = new CachedText(v => v.ToString("000") + " %");
        private readonly CachedText liters = new CachedText(v => v.ToString("000") + " L");
        private readonly CachedText meters = new CachedText(v => v.ToString("000") + " M");

        public HudView(VisualElement parent)
        {
            root = UiBuild.Div(parent, "sg-layer");
            root.pickingMode = PickingMode.Ignore;

            reticle = UiBuild.Div(root, "reticle");
            tag = UiBuild.Div(root, "tag");
            tag.pickingMode = PickingMode.Ignore;
            tagKey = UiBuild.Text(tag, "E", "tag__key");
            tagLabel = UiBuild.Text(tag, string.Empty, "tag__label");

            subtitle = UiBuild.Div(root, "subtitle sg-hidden");
            subtitle.pickingMode = PickingMode.Ignore;
            subtitleText = UiBuild.Text(subtitle, string.Empty, "subtitle__text");

            assist = UiBuild.Div(root, "assist sg-hidden");
            assistHullKey = UiBuild.Text(assist, "HULL", "assist__key");
            assistHull = UiBuild.Text(assist, string.Empty, "assist__value");
            assistFuelKey = UiBuild.Text(assist, "FUEL", "assist__key");
            assistFuel = UiBuild.Text(assist, string.Empty, "assist__value");
            // Milestone 3: the banks (aboard and in the water at sea) and the bail-out bottle (while on it).
            assistAirKey = UiBuild.Text(assist, "AIR", "assist__key");
            assistAir = UiBuild.Text(assist, string.Empty, "assist__value");
            assistBottleKey = UiBuild.Text(assist, "BOTTLE", "assist__key");
            assistBottle = UiBuild.Text(assist, string.Empty, "assist__value assist__value--caution");
            UiBuild.Show(assistBottleKey, false);
            UiBuild.Show(assistBottle, false);
            UiBuild.Text(assist, "DEPTH", "assist__key");
            assistDepth = UiBuild.Text(assist, string.Empty, "assist__value");
            assistCourseKey = UiBuild.Text(assist, "COURSE", "assist__key");
            assistCourse = UiBuild.Text(assist, string.Empty, "assist__value");
            assistStateKey = UiBuild.Text(assist, "ALARM", "assist__key");
            assistState = UiBuild.Text(assist, string.Empty, "assist__value assist__value--caution");
            // Hidden until there is an alarm: the tick only toggles them when the alarm text changes, and "none" is the
            // starting value, so a first showing with no alarm left an empty ALARM key on the row.
            UiBuild.Show(assistStateKey, false);
            UiBuild.Show(assistState, false);

            Toast.Shown += OnToast;
        }

        public void Dispose()
        {
            Toast.Shown -= OnToast;
        }

        private void OnToast(string message, float seconds)
        {
            if (string.IsNullOrEmpty(message)) return;
            subtitleText.text = message;
            subtitleUntil = Time.unscaledTime + Mathf.Clamp(seconds, 2f, 7f);
        }

        /// <summary>"Use the fuel pump" becomes "USE FUEL PUMP": label tape carries a verb and an object, no articles.</summary>
        public static string TagText(string prompt)
        {
            if (string.IsNullOrEmpty(prompt)) return string.Empty;
            string s = " " + prompt.Trim() + " ";
            s = s.Replace(" the ", " ").Replace(" The ", " ").Replace(" a ", " ").Replace(" an ", " ");
            return s.Trim().ToUpperInvariant();
        }

        public void Tick(bool modalOpen, bool terminalFocused)
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            DiverController local = DiverController.Local;
            bool alive = local != null && !modalOpen && !terminalFocused;
            UiBuild.Show(reticle, alive);

            if (local != cachedLocal)
            {
                cachedLocal = local;
                cachedInteractor = local != null ? local.GetComponent<DiverInteractor>() : null;
                interactAction = local != null && local.Controls != null && local.Controls.Actions != null ? local.Controls.Actions.FindAction("Player/Interact") : null;
            }

            // Tag: dwell, then fade in beside the object; fade out when nothing is in reach.
            string prompt = alive && cachedInteractor != null ? cachedInteractor.Prompt : null;
            if (!ReferenceEquals(prompt, lastPrompt))
            {
                if (prompt == null || lastPrompt == null || TagText(prompt) != lastTagText) promptSince = now;
                lastPrompt = prompt;
            }

            bool want = prompt != null && now - promptSince >= Dwell;
            tagAlpha = Mathf.MoveTowards(tagAlpha, want ? 1f : 0f, dt / (want ? FadeIn : FadeOut));
            reticle.EnableInClassList("reticle--active", prompt != null);
            if (want)
            {
                string text = TagText(prompt);
                if (text != lastTagText)
                {
                    lastTagText = text;
                    tagLabel.text = text;
                }

                string key = DeviceGlyphs.For(interactAction);
                if (key != lastKey)
                {
                    lastKey = key;
                    tagKey.text = key;
                }
            }

            tag.style.opacity = tagAlpha;
            if (tagAlpha > 0f && local != null) PlaceTag(local);

            bool showSubtitle = subtitleUntil > now && !terminalFocused && !modalOpen;
            UiBuild.Show(subtitle, showSubtitle);
            if (showSubtitle) subtitle.style.opacity = Mathf.Clamp01((subtitleUntil - now) / 0.4f);

            TickAssist(local, modalOpen || terminalFocused);
        }

        /// <summary>Beside the object: right of its projected bounds, vertically centred on them; flipped left near the
        /// screen edge; at the reticle when the object fills the view.</summary>
        private void PlaceTag(DiverController local)
        {
            IPanel panel = root.panel;
            Camera cam = local.PlayerCamera;
            Component target = cachedInteractor != null ? cachedInteractor.TargetComponent : null;
            if (panel == null || cam == null) return;
            float pw = root.layout.width, ph = root.layout.height;
            float tw = tag.layout.width, th = tag.layout.height;
            if (float.IsNaN(pw) || pw <= 0f) return;
            Vector2 center = new Vector2(pw * 0.5f, ph * 0.5f);
            float left = center.x + 60f, top = center.y - th * 0.5f;
            if (target != null && TryBounds(target, out Bounds b))
            {
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                int seen = 0;
                Vector3 camPos = cam.transform.position, camFwd = cam.transform.forward;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    if (Vector3.Dot(c - camPos, camFwd) < 0.1f) continue;
                    Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, c, cam);
                    minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                    minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
                    seen++;
                }

                if (seen >= 4 && maxX - minX < pw * 0.6f)
                {
                    float midY = Mathf.Clamp((minY + maxY) * 0.5f, ph * 0.2f, ph * 0.8f);
                    left = maxX + 24f;
                    if (left + tw > pw - 40f) left = minX - 24f - tw;
                    top = midY - th * 0.5f;
                }
            }

            tag.style.left = Mathf.Clamp(left, 24f, Mathf.Max(24f, pw - tw - 24f));
            tag.style.top = Mathf.Clamp(top, 24f, Mathf.Max(24f, ph - th - 24f));
        }

        private static bool TryBounds(Component target, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any)
                {
                    bounds = r.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }

            if (!any)
            {
                Collider c = target.GetComponentInChildren<Collider>();
                if (c == null) return false;
                bounds = c.bounds;
                any = true;
            }

            return any;
        }

        /// <summary>The dash CRT's course in plain text (navigation aids, 2026-10), e.g. "040 &gt;&gt; · 0406 M · DIVE 036":
        /// bearing, which way to turn, range and the depth to go. Rebuilt only when a shown figure changes.</summary>
        private void TickAssistCourse(SubmarineVessel sub)
        {
            if (sub != navSub)
            {
                navSub = sub;
                nav = sub != null ? sub.GetComponent<SubNavigation>() : null;
            }

            bool show = nav != null && nav.HasCourse && !sub.IsDocked && !sub.IsLaunching;
            int bearing = show ? Mathf.RoundToInt(nav.CourseBearing) % 360 : 0;
            int turn = show ? (Mathf.Abs(nav.CourseOffBow) <= 5f ? 0 : nav.CourseOffBow < 0f ? 1 : 2) : 0;
            int range = show ? Mathf.Clamp(Mathf.RoundToInt(nav.CourseRange), 0, 9999) : 0;
            int go = show ? Mathf.Clamp(Mathf.RoundToInt(nav.DepthToGo), -999, 999) : 0;
            if (Mathf.Abs(go) <= 8) go = 0;
            long key = !show ? -1L : ((((long)bearing * 3 + turn) * 10000 + range) * 2000 + go + 1000) * 2 + (nav.Homeward ? 1 : 0);
            if (key == lastCourse) return;
            lastCourse = key;
            UiBuild.Show(assistCourseKey, show);
            UiBuild.Show(assistCourse, show);
            if (!show) return;
            string vertical = go == 0 ? "DEPTH OK" : (go > 0 ? "DIVE " : "RISE ") + Mathf.Abs(go).ToString("000");
            assistCourse.text = (nav.Homeward ? "HOME " : string.Empty) + bearing.ToString("000") + (turn == 0 ? " OK" : turn == 1 ? " <<" : " >>")
                                + " · " + range.ToString("0000") + " M · " + vertical;
        }

        /// <summary>The banks in bar, aboard or in the water while the boat is away, and the bottle's seconds while on it.</summary>
        private void TickAssistAir(DiverController local, SubmarineVessel sub, bool aboard)
        {
            bool showAir = sub != null && (aboard || !sub.IsDocked);
            UiBuild.Show(assistAirKey, showAir);
            UiBuild.Show(assistAir, showAir);
            if (showAir)
            {
                // Keyed on the reading and its alarm state together: the reading rounds to 0 while there is still air, so keyed
                // on the reading alone it stayed amber at empty (pass 1, R1-7).
                int a = Mathf.RoundToInt(sub.AirBar);
                int key = a * 4 + (sub.HasAir ? 0 : 2) + (sub.AirAtReserve ? 1 : 0);
                if (key != lastAir)
                {
                    lastAir = key;
                    assistAir.text = bar.Get(a);
                    assistAir.EnableInClassList("assist__value--caution", sub.AirAtReserve && sub.HasAir);
                    assistAir.EnableInClassList("assist__value--danger", !sub.HasAir);
                }
            }

            DiverBreath breath = local.Breath;
            bool bottle = breath.mode == BreathMode.Bottle || breath.mode == BreathMode.Drowning;
            UiBuild.Show(assistBottleKey, bottle);
            UiBuild.Show(assistBottle, bottle);
            if (!bottle) return;
            int s = Mathf.CeilToInt(breath.bottle);
            if (s == lastBottle) return;
            lastBottle = s;
            assistBottle.text = seconds.Get(s);
        }

        private void TickAssist(DiverController local, bool hidden)
        {
            bool on = GameSettings.AssistHud && local != null && !hidden;
            SubmarineVessel sub = SubmarineVessel.Main;
            bool aboard = on && sub != null && local.CurrentInterior != null && local.CurrentInterior == sub.Interior;
            // Swimming in the pool, or (milestone 3) walking the bottom in lead boots: in the water.
            bool swimming = on && (local.IsSwimming || local.IsUnderwater);
            UiBuild.Show(assist, aboard || swimming);
            if (!aboard && !swimming) return;
            UiBuild.Show(assistHullKey, aboard);
            UiBuild.Show(assistHull, aboard);
            UiBuild.Show(assistFuelKey, aboard);
            UiBuild.Show(assistFuel, aboard);
            TickAssistAir(local, sub, aboard);
            int depth;
            if (aboard)
            {
                int h = Mathf.RoundToInt(sub.Hull01 * 100f);
                if (h != lastHull)
                {
                    lastHull = h;
                    assistHull.text = pct.Get(h);
                    assistHull.EnableInClassList("assist__value--danger", h < 25);
                }

                int f = Mathf.RoundToInt(sub.Fuel);
                if (f != lastFuel)
                {
                    lastFuel = f;
                    assistFuel.text = liters.Get(f);
                }

                depth = Mathf.Max(0, Mathf.RoundToInt(sub.Depth));
            }
            else
            {
                depth = WaterWorld.Instance != null ? Mathf.Max(0, Mathf.RoundToInt(WaterWorld.Instance.DepthAt(local.CameraTransform.position))) : 0;
            }

            if (depth != lastDepth)
            {
                lastDepth = depth;
                assistDepth.text = meters.Get(depth);
            }

            TickAssistCourse(aboard ? sub : null);

            if (aboard && releaseAction == null && local.Controls != null && local.Controls.Actions != null)
                releaseAction = local.Controls.Actions.FindAction("Submarine/ReleaseClamps");
            string clampKey = aboard && sub.IsDocked ? DeviceGlyphs.For(releaseAction) : null;
            if (clampKey != lastClampKey)
            {
                lastClampKey = clampKey;
                clampText = clampKey != null ? "CLAMPED  HOLD " + clampKey : null;
            }

            BreathMode breath = local.Breath.mode;
            string state = breath == BreathMode.Drowning ? "NO AIR"
                : breath == BreathMode.Bottle ? "ON THE BOTTLE"
                : breath == BreathMode.Stale ? "CABIN AIR STALE"
                : !aboard ? (sub != null && !sub.IsDocked && sub.AirAtReserve ? "AIR RESERVE: RECALL" : null)
                : !sub.HasPower ? "NO FUEL"
                : sub.Hull01 < 0.25f ? "HULL CRITICAL"
                : sub.IsReleasePending ? "SEALING HATCH"
                : sub.IsLaunching ? "LOWERING"
                : sub.IsDocked ? clampText
                : sub.InRecoveryWindow ? "CRADLE: HOLD STILL"
                : sub.AirAtReserve ? "AIR RESERVE"
                : null;
            if (!ReferenceEquals(state, lastState))
            {
                lastState = state;
                assistState.text = state ?? string.Empty;
                UiBuild.Show(assistStateKey, state != null);
                UiBuild.Show(assistState, state != null);
            }
        }
    }
}
