using SubGame.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// In-game HUD: crosshair and interaction prompt, toasts, money and carried scrap, the submarine panel while aboard
    /// (depth, speed, fuel, hull, helm hints when seated), the course indicator while under way, and the diver's own
    /// depth while swimming. Updates only what changed; formatted numbers are cached.
    /// </summary>
    public sealed class HudView
    {
        private const int ToastSlots = 4;

        private readonly VisualElement root;
        private readonly VisualElement crosshair;
        private readonly VisualElement promptRow;
        private readonly Label promptText;
        private readonly Label[] toasts = new Label[ToastSlots];
        private readonly float[] toastUntil = new float[ToastSlots];
        private readonly VisualElement bottomLeft;
        private readonly Label money;
        private readonly Label hands;
        private readonly VisualElement subPanel;
        private readonly Label depth;
        private readonly Label speed;
        private readonly Label fuelLabel;
        private readonly Label hullLabel;
        private readonly VisualElement fuelFill;
        private readonly VisualElement hullFill;
        private readonly Label subStatus;
        private readonly VisualElement helmHints;
        private bool lastSeated;
        private readonly VisualElement nav;
        private readonly Label navName;
        private readonly Label navDistance;
        private readonly Label navArrow;
        private readonly VisualElement diverPanel;
        private readonly Label diverDepth;

        private readonly CachedText meters = new CachedText(v => v + " m");
        private readonly CachedText knots = new CachedText(v => (v / 10f).ToString("0.0") + " kn");
        private readonly CachedText liters = new CachedText(v => "FUEL  " + v + " L");
        private readonly CachedText hullPct = new CachedText(v => "HULL  " + v + "%");
        private readonly CachedText handsText = new CachedText(v => "HANDS  " + (v >> 16) + "/" + (v & 0xFFFF));
        private readonly CachedText moneyText = new CachedText(FormatMoney);

        private DiverController cachedLocal;
        private DiverInteractor cachedInteractor;
        private string lastPrompt;
        private int lastMoney = int.MinValue;
        private int lastHands = -1;
        private int lastDepth = int.MinValue;
        private int lastSpeed = int.MinValue;
        private int lastFuel = int.MinValue;
        private int lastHull = int.MinValue;
        private int lastNavDistance = int.MinValue;
        private int lastDiverDepth = int.MinValue;
        private string lastStatus;
        private MapDefinition lastNavMap;

        public HudView(VisualElement parent)
        {
            root = UiBuild.Div(parent, "sg-layer");
            root.pickingMode = PickingMode.Ignore;

            crosshair = UiBuild.Div(root, "hud-crosshair");
            promptRow = UiBuild.Div(root, "hud-prompt sg-hidden");   // hidden until a prompt exists (Tick only reacts to changes)
            UiBuild.Text(promptRow, "E", "keycap");
            promptText = UiBuild.Text(promptRow, string.Empty, "hud-prompt__text");

            VisualElement toastColumn = UiBuild.Div(root, "hud-toasts");
            for (int i = 0; i < ToastSlots; i++)
            {
                toasts[i] = UiBuild.Text(toastColumn, string.Empty, "toast sg-hidden");
            }

            bottomLeft = UiBuild.Div(root, "hud-corner hud-bl");
            UiBuild.Text(bottomLeft, "CREW FUNDS", "caption");
            money = UiBuild.Text(bottomLeft, string.Empty, "readout readout--money");
            hands = UiBuild.Text(bottomLeft, string.Empty, "hint mt-s");

            subPanel = UiBuild.Div(root, "hud-corner hud-br");
            VisualElement row = UiBuild.Div(subPanel, "row row--spread");
            VisualElement depthCol = UiBuild.Div(row);
            UiBuild.Text(depthCol, "DEPTH", "caption");
            depth = UiBuild.Text(depthCol, string.Empty, "readout");
            VisualElement speedCol = UiBuild.Div(row);
            UiBuild.Text(speedCol, "SPEED", "caption");
            speed = UiBuild.Text(speedCol, string.Empty, "readout");
            fuelLabel = UiBuild.Text(subPanel, string.Empty, "caption mt-m");
            UiBuild.Bar(subPanel, out fuelFill);
            hullLabel = UiBuild.Text(subPanel, string.Empty, "caption");
            UiBuild.Bar(subPanel, out hullFill);
            subStatus = UiBuild.Text(subPanel, string.Empty, "readout readout--small readout--alarm sg-hidden");
            helmHints = UiBuild.Div(subPanel, "mt-s");
            Hint(helmHints, "W / S", "throttle");
            Hint(helmHints, "A / D", "rudder");
            Hint(helmHints, "R / F", "dive planes");
            Hint(helmHints, "SPACE / CTRL", "ballast up / down");
            Hint(helmHints, "L", "headlights      Q  sonar");
            Hint(helmHints, "C (hold)", "release the clamps");
            Hint(helmHints, "E", "leave the helm");

            nav = UiBuild.Div(root, "hud-corner hud-tr");
            UiBuild.Text(nav, "COURSE", "caption");
            VisualElement navRow = UiBuild.Div(nav, "row");
            navName = UiBuild.Text(navRow, string.Empty, "readout readout--small");
            navArrow = UiBuild.Text(navRow, "▲", "nav-arrow");
            navDistance = UiBuild.Text(nav, string.Empty, "hint");

            diverPanel = UiBuild.Div(root, "hud-corner hud-tl");
            UiBuild.Text(diverPanel, "DIVER DEPTH", "caption");
            diverDepth = UiBuild.Text(diverPanel, string.Empty, "readout");

            Toast.Shown += OnToast;
        }

        public void Dispose()
        {
            Toast.Shown -= OnToast;
        }

        private static void Hint(VisualElement parent, string key, string action)
        {
            VisualElement r = UiBuild.Div(parent, "row");
            UiBuild.Text(r, key, "hint hint-key gap-s");
            UiBuild.Text(r, action, "hint");
        }

        private void OnToast(string message, float seconds)
        {
            // Newest at the bottom; shift older ones up, dropping the oldest.
            for (int i = 0; i < ToastSlots - 1; i++)
            {
                toasts[i].text = toasts[i + 1].text;
                toastUntil[i] = toastUntil[i + 1];
            }

            toasts[ToastSlots - 1].text = message;
            toastUntil[ToastSlots - 1] = Time.unscaledTime + seconds;
            for (int i = 0; i < ToastSlots; i++) UiBuild.Show(toasts[i], toastUntil[i] > Time.unscaledTime);
        }

        private static string FormatMoney(int value)
        {
            GameSession session = GameSession.Instance;
            return session != null ? session.FormatMoney(value) : "$" + value;
        }

        public void Tick(bool modalOpen)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < ToastSlots; i++)
            {
                bool visible = toastUntil[i] > now;
                if (toasts[i].ClassListContains("sg-hidden") == visible) UiBuild.Show(toasts[i], visible);
                if (visible) toasts[i].style.opacity = Mathf.Clamp01((toastUntil[i] - now) / 0.5f);
            }

            DiverController local = DiverController.Local;
            GameSession session = GameSession.Instance;
            bool alive = local != null && !modalOpen;
            UiBuild.Show(crosshair, alive);

            // Prompt
            if (local != cachedLocal)
            {
                cachedLocal = local;
                cachedInteractor = local != null ? local.GetComponent<DiverInteractor>() : null;
            }

            string prompt = alive && cachedInteractor != null ? cachedInteractor.Prompt : null;
            if (!ReferenceEquals(prompt, lastPrompt))
            {
                lastPrompt = prompt;
                if (prompt != null) promptText.text = prompt;
                UiBuild.Show(promptRow, prompt != null);
                crosshair.EnableInClassList("hud-crosshair--active", prompt != null);
            }

            // Money and hands
            bool ready = session != null && session.IsReady;
            // Funds and hands stay out of the way while a terminal shows its own funds, and at the helm, where the
            // corner sat on top of the speed gauge.
            UiBuild.Show(bottomLeft, ready && local != null && !modalOpen && !local.IsSeated);
            if (ready)
            {
                if (session.Money != lastMoney)
                {
                    lastMoney = session.Money;
                    money.text = moneyText.Get(lastMoney);
                }

                PlayerInventory inv = local != null ? local.Inventory : null;
                int packed = inv != null ? (inv.Count << 16) | inv.Capacity : 0;
                if (packed != lastHands)
                {
                    lastHands = packed;
                    hands.text = handsText.Get(packed);
                }
            }

            // Submarine panel
            SubmarineVessel sub = SubmarineVessel.Main;
            bool aboard = local != null && sub != null && local.CurrentInterior != null && local.CurrentInterior == sub.Interior;
            UiBuild.Show(subPanel, aboard);
            if (aboard) TickSubPanel(sub, local.IsSeated);

            // Course
            RuinMarker marker = sub != null && !sub.IsDocked ? RuinMarker.ForSelectedMap() : null;
            UiBuild.Show(nav, marker != null && local != null && !modalOpen);
            if (marker != null && local != null) TickNav(marker, local, sub);

            // Diver depth while swimming
            bool swimming = local != null && local.IsSwimming;
            UiBuild.Show(diverPanel, swimming);
            if (swimming && WaterWorld.Instance != null)
            {
                int d = Mathf.Max(0, Mathf.RoundToInt(WaterWorld.Instance.DepthAt(local.CameraTransform.position)));
                if (d != lastDiverDepth)
                {
                    lastDiverDepth = d;
                    diverDepth.text = meters.Get(d);
                }
            }
        }

        private void TickSubPanel(SubmarineVessel sub, bool seated)
        {
            if (seated != lastSeated)
            {
                // At the helm the panel moves to the top-left corner (dome frame), clear of the console's gauges.
                lastSeated = seated;
                subPanel.EnableInClassList("hud-br", !seated);
                subPanel.EnableInClassList("hud-tl", seated);
            }

            int d = Mathf.Max(0, Mathf.RoundToInt(sub.Depth));
            if (d != lastDepth)
            {
                lastDepth = d;
                depth.text = meters.Get(d);
            }

            int s = Mathf.RoundToInt(Mathf.Abs(sub.ForwardSpeed) * 1.944f * 10f);
            if (s != lastSpeed)
            {
                lastSpeed = s;
                speed.text = knots.Get(s);
            }

            int f = Mathf.RoundToInt(sub.Fuel);
            if (f != lastFuel)
            {
                lastFuel = f;
                fuelLabel.text = liters.Get(f);
                UiBuild.SetFill(fuelFill, sub.Fuel01);
            }

            int h = Mathf.RoundToInt(sub.Hull01 * 100f);
            if (h != lastHull)
            {
                lastHull = h;
                hullLabel.text = hullPct.Get(h);
                UiBuild.SetFill(hullFill, sub.Hull01);
            }

            string status = !sub.HasPower ? "NO FUEL: ENGINES DEAD"
                : sub.Hull01 < 0.25f ? "HULL CRITICAL"
                : sub.IsReleasePending ? "SEALING HATCH"
                : sub.IsLaunching ? "LOWERING FROM THE CRADLE"
                : sub.IsDocked && seated ? "CLAMPED: HOLD C TO RELEASE"
                : sub.InRecoveryWindow ? "IN THE CRADLE WINDOW: HOLD STILL"
                : null;
            if (!ReferenceEquals(status, lastStatus))
            {
                lastStatus = status;
                if (status != null) subStatus.text = status;
                UiBuild.Show(subStatus, status != null);
            }

            UiBuild.Show(helmHints, seated);
        }

        private void TickNav(RuinMarker marker, DiverController local, SubmarineVessel sub)
        {
            if (marker.Map != lastNavMap)
            {
                lastNavMap = marker.Map;
                navName.text = marker.Map != null ? marker.Map.DisplayName.ToUpperInvariant() : "RUIN";
            }

            Vector3 from = sub.transform.position;
            Vector3 to = marker.transform.position;
            int dist = Mathf.RoundToInt(Vector3.Distance(from, to));
            if (dist != lastNavDistance)
            {
                lastNavDistance = dist;
                navDistance.text = meters.Get(dist);
            }

            Vector3 fwd = local.CameraTransform.forward;
            Vector3 dir = to - local.CameraTransform.position;
            fwd.y = 0f;
            dir.y = 0f;
            float angle = Vector3.SignedAngle(fwd, dir, Vector3.up);
            navArrow.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
        }
    }
}
