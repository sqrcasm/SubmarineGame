using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame
{
    /// <summary>
    /// The dashboard as the HUD (playtest pass C, UI-002 and UI-006). The dash CRT shows, in the Company's text mode:
    /// the launch check while the boat sits in the cradle (fuel against the round trip, hull, the plotted course, the
    /// release hold and the helm's controls in the current device's glyphs); the sonar scope under way, with heading,
    /// range, real returns from the sweep, the course bug and the steering arc; the helm card when the sonar is switched
    /// off; and the emergency page when the tank runs dry at sea. Under way the course rides on the top rows (the bottom
    /// ones sit below a pilot's view out of the window), with the target's depth and the echo sounder lower down
    /// (SubNavigation works them out). Helm warnings print on its bottom rows. Beside it four annunciator lamps (CLAMPED,
    /// CLEAR, HULL, FUEL) warm and cool like filament lamps, blink at caution (1 Hz) or danger (3 Hz) rates and self-test
    /// when someone takes the helm. Nothing here is screen-space; the Assist HUD mirrors the critical values.
    /// </summary>
    public sealed class HelmDisplay : MonoBehaviour
    {
        private enum Mode
        {
            None,
            Launch,
            Scope,
            Card,
            Emergency,
            Moored,
        }

        private const int Width = 28;
        private const int Rows = 9;
        private const int Bins = 120;
        private const float BinDegrees = 360f / Bins;
        private static readonly float[] Tilts = { 0f, 14f, 32f };
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        // Lamp emission (linear HDR): CAUTION amber, OK green, DANGER red, after the UIResearch tokens.
        private static readonly Color Caution = new Color(1f, 0.5f, 0.09f) * 3f;
        private static readonly Color Okay = new Color(0.3f, 0.85f, 0.42f) * 2.4f;
        private static readonly Color Danger = new Color(1f, 0.13f, 0.06f) * 3.6f;

        [SerializeField] private CrtDisplay crt;
        [SerializeField] private Renderer lampClamped;
        [SerializeField] private Renderer lampClear;
        [SerializeField] private Renderer lampHull;
        [SerializeField] private Renderer lampFuel;
        [Tooltip("The reserve lamp in the air gauge's face (milestone 3): steady below the reserve line, fast at empty.")]
        [SerializeField] private Renderer lampAirReserve;
        [SerializeField] private float textInterval = 0.2f;
        [SerializeField] private float warningSeconds = 4f;
        [SerializeField] private float lampTestSeconds = 1.2f;

        private SubmarineVessel vessel;
        private InteriorCulling culling;
        private SubInstruments instruments;
        private SubNavigation nav;
        private PilotSeat seat;
        private SonarScope scope;
        private readonly CrtPage page = new CrtPage();
        private Mode mode;
        private float textTimer;
        private string warning;
        private float warningUntil;
        private bool wasOccupied;
        private float lampTestUntil;
        private MaterialPropertyBlock block;
        private readonly float[] lampLevel = new float[5];
        private readonly float[] lampShown = { -1f, -1f, -1f, -1f, -1f };
        private readonly float[] returnRange = new float[Bins * 3];
        private readonly float[] returnBearing = new float[Bins * 3];
        private readonly float[] returnTime = new float[Bins * 3];
        private int lastBin = -1;
        private InputAction throttle, yaw, pitch, vertical, lights, sonar, exit, release;
        private readonly List<(string glyph, string label)> controls = new List<(string, string)>(8);

        /// <summary>The page last sent to the dash CRT, one line per row (for the playtest bot and validators).</summary>
        public string PageText
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach ((string text, CrtStyle _) in page.Lines) sb.Append(text).Append('\n');
                return sb.ToString();
            }
        }

        /// <summary>Current lamp levels 0..1: CLAMPED, CLEAR, HULL, FUEL, and the air gauge's reserve lamp (milestone 3).</summary>
        public float LampLevel(int index) => index >= 0 && index < lampLevel.Length ? lampLevel[index] : 0f;

        /// <summary>The lamps' renderers and the emission each one is being driven with (playtest diagnostics).</summary>
        public string LampReport()
        {
            var sb = new System.Text.StringBuilder();
            var probe = new MaterialPropertyBlock();
            foreach (Renderer r in new[] { lampClamped, lampClear, lampHull, lampFuel, lampAirReserve })
            {
                if (r == null)
                {
                    sb.Append("null; ");
                    continue;
                }

                r.GetPropertyBlock(probe);
                sb.Append($"{r.name} on={r.enabled && r.gameObject.activeInHierarchy} mat={(r.sharedMaterial != null ? r.sharedMaterial.name : "none")} " +
                          $"kw={(r.sharedMaterial != null && r.sharedMaterial.IsKeywordEnabled("_EMISSION"))} mpb={r.HasPropertyBlock()} e={probe.GetColor(EmissionId)}; ");
            }

            return sb.ToString();
        }

        public void Configure(CrtDisplay display, Renderer clamped, Renderer clear, Renderer hull, Renderer fuel, Renderer airReserve = null)
        {
            crt = display;
            lampClamped = clamped;
            lampClear = clear;
            lampHull = hull;
            lampFuel = fuel;
            lampAirReserve = airReserve;
        }

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            culling = GetComponentInParent<InteriorCulling>();
            instruments = GetComponent<SubInstruments>();
            // Sub prefabs built before the navigation aids lack it.
            nav = GetComponent<SubNavigation>();
            if (nav == null) nav = gameObject.AddComponent<SubNavigation>();
            if (vessel != null) seat = vessel.GetComponentInChildren<PilotSeat>(true);
            block = new MaterialPropertyBlock();
            for (int i = 0; i < returnRange.Length; i++) returnRange[i] = -1f;
        }

        private void OnEnable() => PilotSeat.HelmWarning += OnHelmWarning;
        private void OnDisable() => PilotSeat.HelmWarning -= OnHelmWarning;

        private void Start()
        {
            if (crt == null) return;
            scope = new SonarScope();
            crt.Underlay.Add(scope);
            scope.style.display = UnityEngine.UIElements.DisplayStyle.None;
        }

        private void OnHelmWarning(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            warning = message;
            warningUntil = Time.time + warningSeconds;
            textTimer = 0f;
        }

        private void Update()
        {
            if (vessel == null || !vessel.IsSpawned) return;
            bool visible = culling == null || culling.InteriorVisible;
            bool occupied = seat != null && seat.IsOccupied;
            if (occupied && !wasOccupied) lampTestUntil = Time.time + lampTestSeconds;
            wasOccupied = occupied;
            TickLamps(Time.deltaTime, visible);
            if (!visible || crt == null || scope == null) return;

            // At a collar the moored page comes first, dry tank or not: the anchor comes up before the tow beacon (R1-1),
            // and the page counts the divers outside.
            Mode next = vessel.IsHeldByCollar ? Mode.Moored
                : !vessel.HasPower && !vessel.IsDocked && !vessel.IsLaunching && !vessel.IsDocking ? Mode.Emergency
                : vessel.IsDocked || vessel.IsLaunching ? Mode.Launch
                : instruments != null && instruments.SonarActive ? Mode.Scope
                : Mode.Card;
            bool changed = next != mode;
            if (changed)
            {
                mode = next;
                textTimer = 0f;
                lastBin = -1;
                scope.style.display = mode == Mode.Scope ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
            }

            textTimer -= Time.deltaTime;
            if (textTimer <= 0f)
            {
                textTimer = textInterval;
                BuildPage();
                crt.Show(page, -1, changed);
            }

            if (mode == Mode.Scope) TickScope();
        }

        // ------------------------------------------------------------------ text pages (28 x 9)

        private void BuildPage()
        {
            page.Clear();
            switch (mode)
            {
                case Mode.Launch: LaunchPage(); break;
                case Mode.Scope: ScopePage(); break;
                case Mode.Card: CardPage(); break;
                case Mode.Emergency: EmergencyPage(); break;
                case Mode.Moored: MooredPage(); break;
            }

            if (warning != null && Time.time < warningUntil)
            {
                List<string> lines = CrtPage.Wrap(warning, Width - 2, 2);
                SetRow(Rows - lines.Count - 1, string.Empty, CrtStyle.Normal);
                for (int i = 0; i < lines.Count; i++) SetRow(Rows - lines.Count + i, " " + lines[i], CrtStyle.Warn);
            }
            else
            {
                warning = null;
            }
        }

        private void SetRow(int row, string text, CrtStyle style)
        {
            if (row < 0) return;
            while (page.Lines.Count <= row) page.Blank();
            page.Lines[row] = (text, style);
        }

        private void LaunchPage()
        {
            string state = vessel.IsLaunching ? "LOWERING " : vessel.IsReleasePending ? "SEALING " : "CLAMPED ";
            page.Add(Pad(" LAUNCH CHECK", state), CrtStyle.Inverse);
            float trip = vessel.RoundTripFuel;
            string fuel = " FUEL " + L(vessel.Fuel) + " L";
            if (!vessel.HasPower) page.Add(" TANK EMPTY. BUY FUEL.", CrtStyle.Warn);
            else if (trip <= 0f) page.Add(fuel);
            else page.Add(Pad(fuel, "TRIP " + L(trip) + " L "), vessel.LowFuelForTrip ? CrtStyle.Warn : CrtStyle.Normal);
            // Milestone 3: the banks against what the plotted dive needs (the way out, a few minutes on site, the reserve).
            float need = vessel.DiveAirNeed;
            string air = " AIR " + L(vessel.AirBar) + " BAR";
            if (!vessel.HasAir) page.Add(" BANKS EMPTY. CHARGE AT PUMP.", CrtStyle.Warn);
            else if (need <= 0f) page.Add(air);
            else page.Add(Pad(air, "NEED " + L(vessel.DiveAirNeedBar) + " BAR "), vessel.LowAirForDive ? CrtStyle.Warn : CrtStyle.Normal);
            MapDefinition map = GameSession.Instance != null ? GameSession.Instance.SelectedMap : null;
            if (map != null) page.Add(" CRS " + Fit(map.DisplayName.ToUpperInvariant(), Width - 5));
            else page.Add(" NO COURSE. SEE THE BOARD.", CrtStyle.Warn);
            if (vessel.IsLaunching)
            {
                page.Add(" CRADLE LOWERING_");
            }
            else if (vessel.IsReleasePending)
            {
                page.Add(" SEALING THE HATCH_");
            }
            else if (GameSession.Instance != null && GameSession.Instance.State != null && GameSession.Instance.State.auditDay)
            {
                // No launch until the audit closes: the dash says where to go instead of offering the clamps.
                page.Add(" AUDIT DAY. SEE THE BOARD.", CrtStyle.Warn);
            }
            else
            {
                float hold = seat != null ? seat.ReleaseProgress : 0f;
                string glyph = DeviceGlyphs.For(Action(ref release, "Submarine/ReleaseClamps"));
                page.Add(hold > 0.01f ? " RELEASE " + CrtPage.Bar(hold, 14) : " HOLD " + glyph + "  RELEASE CLAMPS_");
            }

            ControlRows(5);
        }

        private void ScopePage()
        {
            float range = Mathf.Max(10f, vessel.Stats.sonarRange);
            // The bank without its unit here (the dial carries it): "AIR 046 BAR" ran into the sonar's "120 M" and read as
            // "BAR 120 M".
            page.Add(Pad(" HDG " + D3(Heading()) + "  " + AirShort(), L(range) + " M "), AirStyle());
            // The course rides up top: the bottom rows sit below the pilot's view out of the window (2026-10 playtest).
            page.Add(CourseRow(nav.Homeward ? " HOME " : " CRS "));
            for (int i = 0; i < 5; i++) page.Blank();
            if (vessel.InRecoveryWindow) page.Add(" CRADLE: HOLD STILL", CrtStyle.Warn);
            else if (InCollarWindow()) page.Add(CollarRow(), CrtStyle.Warn);
            else page.Add(CradleRow() ?? CollarRow() ?? DepthRow() ?? string.Empty);
            page.Add(EchoRow(), nav.Proximity > 0f ? CrtStyle.Warn : CrtStyle.Normal);
        }

        // ------------------------------------------------------------------ the collar (milestone 2)

        private bool InCollarWindow() => vessel.InCollarWindow;

        /// <summary>Near a ruin's mooring collar: in its window, the anchor control; otherwise bearing and range to the
        /// moored spot and what to fix, e.g. " COLLAR 245 018M RISE 02M", " COLLAR: TURN TO 005", " COLLAR: TOO FAST".</summary>
        private string CollarRow()
        {
            if (vessel.IsHeldByCollar) return null;
            RuinMarker c = vessel.CollarInReach;
            if (c == null) return null;
            if (vessel.InCollarWindow)
            {
                float hold = seat != null ? seat.ReleaseProgress : 0f;
                return hold > 0.01f ? " ANCHOR " + CrtPage.Bar(hold, 14) : " COLLAR: HOLD " + DeviceGlyphs.For(Action(ref release, "Submarine/ReleaseClamps")) + " ANCHOR";
            }

            // The window's own rule picks the row (MooringRules, as the anchor asks it); the row only says it in figures.
            switch (vessel.CollarFault(c))
            {
                case MooringFault.Position:
                case MooringFault.TooHigh:
                case MooringFault.TooLow:
                {
                    float excess = MooringRules.HeightExcess(c.Window, c.CollarOffset(vessel.transform.position));
                    string vertical = excess > 0f ? "DIVE " + L2(excess) + "M" : excess < 0f ? "RISE " + L2(-excess) + "M" : "DEPTH OK";
                    Vector3 d = c.MooredPosition - vessel.transform.position;
                    return " COLLAR " + D3(Bearing(new Vector3(d.x, 0f, d.z))) + " " + L(new Vector2(d.x, d.z).magnitude) + "M " + vertical;
                }
                case MooringFault.Heading: return " COLLAR: TURN TO " + D3(Bearing(c.MooredRotation * Vector3.forward));
                default: return " COLLAR: TOO FAST. HOLD STILL";
            }
        }

        private void MooredPage()
        {
            RuinMarker c = vessel.Collar;
            SubmarineVessel.AnchorState a = vessel.Anchor;
            string state = a == SubmarineVessel.AnchorState.Dropping ? " ANCHORING"
                : a == SubmarineVessel.AnchorState.Sealing ? " SEALING"
                : a == SubmarineVessel.AnchorState.Lifting ? " WEIGHING ANCHOR"
                : " MOORED";
            string where = c != null && c.Map != null ? c.Map.DisplayName.ToUpperInvariant().Replace("THE ", string.Empty) : "COLLAR";
            page.Add(Pad(state, Fit(where, 12) + " "), CrtStyle.Inverse);
            page.Add(FuelHullRow());
            SubAirlock airlock = vessel.Interior != null ? vessel.Interior.Airlock : null;
            if (airlock != null)
            {
                AirlockPhase p = airlock.Phase;
                string level = Mathf.RoundToInt(airlock.Level * 100f).ToString("000") + " % ";
                string phase = p == AirlockPhase.Flooding ? "FLOODING" : p == AirlockPhase.Draining ? "DRAINING" : p == AirlockPhase.Flooded ? "FLOODED" : "DRY";
                page.Add(Pad(" AIRLOCK " + phase, p == AirlockPhase.Flooding || p == AirlockPhase.Draining ? level : string.Empty), p == AirlockPhase.Dry ? CrtStyle.Normal : CrtStyle.Warn);
                bool inner = airlock.InnerDoor != null && airlock.InnerDoor.TargetOpen, outer = airlock.OuterHatch != null && airlock.OuterHatch.TargetOpen;
                page.Add(Pad(" INNER DOOR " + (inner ? "OPEN" : "SHUT"), "HATCH " + (outer ? "OPEN " : "SHUT ")));
            }

            int outside = vessel.DiversOutside;
            page.Add(" DIVERS OUT " + outside, outside > 0 ? CrtStyle.Warn : CrtStyle.Normal);
            page.Add(AirRow(), AirStyle());
            switch (a)
            {
                case SubmarineVessel.AnchorState.Dropping: page.Add(" ANCHOR DOWN. MAKING FAST_"); break;
                case SubmarineVessel.AnchorState.Sealing:
                    // It waits for anyone standing in the doorway (the interlock won't shut a door on a diver).
                    page.Add(" SEALING THE HATCH_");
                    page.Add(" KEEP THE DOORWAY CLEAR", CrtStyle.Dim);
                    break;
                case SubmarineVessel.AnchorState.Lifting: page.Add(" ANCHOR COMING UP_"); break;
                default:
                    float hold = seat != null ? seat.ReleaseProgress : 0f;
                    string glyph = DeviceGlyphs.For(Action(ref release, "Submarine/ReleaseClamps"));
                    page.Add(hold > 0.01f ? " LIFT " + CrtPage.Bar(hold, 14) : " HOLD " + glyph + "  LIFT ANCHOR_");
                    break;
            }

            ControlRows(8);
        }

        // ------------------------------------------------------------------ the way there and home (PT-015)

        private const float CradleGuideRadius = 60f;

        /// <summary>Close to the cradle on the way back: bearing, distance and how far to rise or dive into the capture
        /// window (3-14 m under the cradle), e.g. " CRADLE 012 018M RISE 04M".</summary>
        private string CradleRow()
        {
            if (vessel.IsDocked || vessel.IsDocking || !vessel.RecoveryArmed) return null;
            DockingPort port = DockingPort.FindNearest(vessel.transform.position, CradleGuideRadius + vessel.RecoveryMaxDepth);
            if (port == null) return null;
            Vector3 d = port.DockedPosition - vessel.transform.position;
            float horizontal = new Vector2(d.x, d.z).magnitude;
            if (horizontal > CradleGuideRadius) return null;
            float below = d.y;
            string vertical = below < vessel.RecoveryMinDepth ? "DIVE " + L2(vessel.RecoveryMinDepth - below) + "M"
                : below > vessel.RecoveryMaxDepth ? "RISE " + L2(below - vessel.RecoveryMaxDepth) + "M"
                : horizontal > vessel.RecoveryRadius ? "DEPTH OK" : "OVERHEAD";
            return " CRADLE " + D3(Bearing(new Vector3(d.x, 0f, d.z))) + " " + L(horizontal) + "M " + vertical;
        }

        private static string L2(float value) => Mathf.Clamp(Mathf.CeilToInt(value), 0, 99).ToString("00");

        /// <summary>The target's depth against the boat's, e.g. " TGT DEPTH 060      DIVE 036 M".</summary>
        private string DepthRow()
        {
            if (!nav.HasCourse) return null;
            float go = nav.DepthToGo;
            string vertical = Mathf.Abs(go) <= 8f ? "DEPTH OK " : (go > 0f ? "DIVE " : "RISE ") + L(Mathf.Abs(go)) + " M ";
            return Pad((nav.Homeward ? " HOME DEPTH " : " TGT DEPTH ") + L(nav.TargetDepth), vertical);
        }

        /// <summary>The echo sounder: water under the keel, and ahead when something solid is in reach, e.g.
        /// " BOTTOM 012 M   AHEAD 018 M".</summary>
        private string EchoRow()
        {
            string bottom = BottomText();
            return nav.AheadClearance < 40f ? Pad(bottom, "AHEAD " + L(nav.AheadClearance) + " M ") : bottom;
        }

        private string BottomText() => float.IsInfinity(nav.BottomClearance) ? " BOTTOM --- M" : " BOTTOM " + L(nav.BottomClearance) + " M";

        /// <summary>Which way to put the rudder for the course: "&lt;&lt;" or "&gt;&gt;", "OK" within 5 degrees.</summary>
        private string Steer() => Mathf.Abs(nav.CourseOffBow) <= 5f ? "OK" : nav.CourseOffBow < 0f ? "<<" : ">>";

        private void CardPage()
        {
            // Short, as on the scope: with its unit the bank's reading ran into "SONAR OFF" and lost the R.
            page.Add(Pad(" HELM  " + AirShort(), "SONAR OFF "), CrtStyle.Inverse);
            page.Add(FuelHullRow());
            string head = " HDG " + D3(Heading()) + (nav.Homeward ? " HOME " : " CRS ");
            page.Add(nav.HasCourse ? Pad(head + D3(nav.CourseBearing) + " " + Steer(), Range(nav.CourseRange)) : head + "---");
            page.Add(CollarRow() ?? DepthRow() ?? string.Empty, InCollarWindow() ? CrtStyle.Warn : CrtStyle.Normal);
            page.Add(Pad(" " + DeviceGlyphs.For(Action(ref sonar, "Submarine/Sonar")) + "  SONAR ON", BottomText().TrimStart() + " "));
            ControlRows(5);
        }

        private void EmergencyPage()
        {
            page.Add(Pad(" MAIN POWER LOST", string.Empty), CrtStyle.Inverse);
            page.Blank();
            page.Add(" TANK DRY. ENGINES DEAD.", CrtStyle.Warn);
            page.Add(" HDG " + D3(Heading()) + "   DEPTH " + L(vessel.Depth) + " M");
            page.Add(AirRow(), AirStyle());
            float hold = seat != null ? seat.TowProgress : 0f;
            string glyph = DeviceGlyphs.For(Action(ref release, "Submarine/ReleaseClamps"));
            page.Add(hold > 0.01f ? " BEACON " + CrtPage.Bar(hold, 14) : " HOLD " + glyph + "  FIRE TOW BEACON_");
            page.Add(" THE STATION CHARGES FOR", CrtStyle.Dim);
            page.Add(" THE HAUL.", CrtStyle.Dim);
        }

        /// <summary>The banks at sea (milestone 3): " AIR 150 BAR", " AIR 046 BAR  RESERVE", " AIR BANKS EMPTY".</summary>
        private string AirRow() => !vessel.HasAir ? " AIR BANKS EMPTY" : vessel.AirAtReserve ? Pad(" AIR " + L(vessel.AirBar) + " BAR", "RESERVE ") : " AIR " + L(vessel.AirBar) + " BAR";

        /// <summary>The banks without their unit, for a row shared with another reading: "AIR 150", "AIR EMPTY".</summary>
        private string AirShort() => vessel.HasAir ? "AIR " + L(vessel.AirBar) : "AIR EMPTY";

        private CrtStyle AirStyle() => !vessel.HasAir || vessel.AirAtReserve ? CrtStyle.Warn : CrtStyle.Normal;

        private string FuelHullRow()
        {
            float cap = Mathf.Max(1f, vessel.FuelCapacity);
            return Pad(" FUEL " + L(vessel.Fuel) + "/" + L(cap) + " L", "HULL " + Mathf.RoundToInt(vessel.Hull01 * 100f).ToString("000") + "% ");
        }

        private string CourseRow(string head) => nav.HasCourse ? Pad(head + D3(nav.CourseBearing), Range(nav.CourseRange)) : head + "---";

        private static string Range(float metres) => Mathf.Clamp(Mathf.RoundToInt(metres), 0, 9999).ToString("0000") + " M ";

        /// <summary>The helm's controls in the current device's glyphs, flowed two or three to a row from the given row.</summary>
        private void ControlRows(int firstRow)
        {
            controls.Clear();
            AddControl(DeviceGlyphs.Axis(Action(ref throttle, "Submarine/Throttle")), "THRUST");
            AddControl(DeviceGlyphs.Axis(Action(ref yaw, "Submarine/Yaw"), true), "RUDDER");
            AddControl(DeviceGlyphs.Axis(Action(ref pitch, "Submarine/Pitch")), "PLANES");
            AddControl(DeviceGlyphs.Axis(Action(ref vertical, "Submarine/Vertical")), "BALLAST");
            AddControl(DeviceGlyphs.For(Action(ref lights, "Submarine/Lights")), "LAMPS");
            if (mode != Mode.Card) AddControl(DeviceGlyphs.For(Action(ref sonar, "Submarine/Sonar")), "SONAR");
            AddControl(DeviceGlyphs.For(Action(ref exit, "Submarine/Exit")), "LEAVE");
            while (page.Lines.Count < firstRow) page.Blank();
            string row = " ";
            foreach ((string glyph, string label) in controls)
            {
                string item = glyph + " " + label;
                if (row.Length > 1 && row.Length + 2 + item.Length > Width)
                {
                    if (page.Lines.Count >= Rows) return;
                    page.Add(row, CrtStyle.Dim);
                    row = " ";
                }

                row += (row.Length > 1 ? "  " : string.Empty) + item;
            }

            if (row.Length > 1 && page.Lines.Count < Rows) page.Add(row, CrtStyle.Dim);
        }

        private void AddControl(string glyph, string label)
        {
            int last = controls.Count - 1;
            if (last >= 0 && controls[last].glyph == glyph)
            {
                controls[last] = (glyph, controls[last].label + "/" + label);
                return;
            }

            controls.Add((glyph, label));
        }

        private static InputAction Action(ref InputAction cached, string path)
        {
            if (cached != null) return cached;
            DiverController local = DiverController.Local;
            InputActionAsset asset = local != null && local.Controls != null ? local.Controls.Actions : null;
            if (asset != null) cached = asset.FindAction(path, false);
            return cached;
        }

        // ------------------------------------------------------------------ sonar scope

        private void TickScope()
        {
            float range = Mathf.Max(10f, vessel.Stats.sonarRange);
            float heading = Heading();
            float phase = instruments != null ? instruments.PingPhase : 0f;
            float interval = instruments != null ? instruments.PingInterval : 3.2f;
            float sweep = phase * 360f;
            float now = Time.time;

            // Sound the bins the sweep crossed since the last frame (all of them after a gap, at most one revolution).
            int bin = Mathf.Clamp(Mathf.FloorToInt(sweep / BinDegrees), 0, Bins - 1);
            int steps = lastBin < 0 ? 1 : (bin - lastBin + Bins) % Bins;
            for (int s = steps - 1; s >= 0; s--) Sound((bin - s + Bins) % Bins, heading, range, now);
            lastBin = bin;

            scope.Returns.Clear();
            float persistence = interval * 0.97f;
            for (int i = 0; i < returnRange.Length; i++)
            {
                if (returnRange[i] < 0f) continue;
                float strength = 1f - (now - returnTime[i]) / persistence;
                if (strength <= 0f) continue;
                scope.Returns.Add(new SonarScope.Return { Bearing = returnBearing[i], Range01 = returnRange[i], Strength = strength * strength });
            }

            scope.Heading = heading;
            scope.Sweep = sweep;
            scope.Transmitting = true;
            scope.Ping = instruments != null ? Mathf.Clamp01(1f - instruments.SincePing / 0.4f) : 0f;
            if (nav.HasCourse)
            {
                float bearing = nav.CourseBearing;
                scope.CourseBearing = bearing;
                scope.CourseRange01 = nav.CourseRange / range;
                // The ruin answers when the sweep crosses it, then fades like any return.
                float since = Mathf.Repeat(sweep - Mathf.Repeat(bearing - heading, 360f), 360f) / 360f * interval;
                float fade = Mathf.Clamp01(1f - since / persistence);
                scope.CourseStrength = fade * fade;
            }
            else
            {
                scope.CourseBearing = float.NaN;
            }

            scope.Refresh();
        }

        /// <summary>One bearing of the sweep: a fan of three rays (level, 14 and 32 degrees down) out to the sonar range
        /// against the world and anything alive; each hit is plotted at its horizontal range.</summary>
        private void Sound(int bin, float heading, float range, float now)
        {
            float bearing = heading + (bin + 0.5f) * BinDegrees;
            float a = bearing * Mathf.Deg2Rad;
            var flat = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            Vector3 origin = vessel.transform.position;
            const int mask = (1 << GameLayers.Default) | (1 << GameLayers.Monster);
            for (int t = 0; t < Tilts.Length; t++)
            {
                int i = bin * Tilts.Length + t;
                float tilt = Tilts[t] * Mathf.Deg2Rad;
                Vector3 dir = flat * Mathf.Cos(tilt) + Vector3.down * Mathf.Sin(tilt);
                if (Physics.Raycast(origin, dir, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore))
                {
                    returnRange[i] = hit.distance * Mathf.Cos(tilt) / range;
                    returnBearing[i] = bearing;
                    returnTime[i] = now;
                }
                else
                {
                    returnRange[i] = -1f;
                }
            }
        }

        // ------------------------------------------------------------------ annunciator lamps

        private void TickLamps(float dt, bool visible)
        {
            float t = Time.time;
            bool docked = vessel.IsDocked, launching = vessel.IsLaunching, docking = vessel.IsDocking;
            // Moored at a collar the boat is made fast as in the cradle: CLAMPED steady, blinking while the anchor runs.
            bool held = vessel.IsHeldByCollar;
            float clamped = (docked && !launching && !vessel.IsReleasePending) || vessel.IsMoored ? 1f
                : docked || launching || docking || held ? Blink(t, 1f) : 0f;
            float clear = !docked && !launching && !docking && !held ? (vessel.InRecoveryWindow || InCollarWindow() ? Blink(t, 1f) : 1f) : 0f;
            float hull = vessel.Hull01 < 0.25f ? Blink(t, 3f) : vessel.Hull01 < 0.5f ? 1f : 0f;
            float fuel = !vessel.HasPower ? Blink(t, 1f) : vessel.Fuel01 < 0.2f || (docked && vessel.LowFuelForTrip) ? 1f : 0f;
            // Milestone 3: the air gauge's reserve lamp, steady below the reserve line and fast (danger rate) once empty.
            float airLamp = !vessel.HasAir ? Blink(t, 3f) : vessel.AirAtReserve || (docked && vessel.LowAirForDive) ? 1f : 0f;
            if (t < lampTestUntil) clamped = clear = hull = fuel = airLamp = 1f;
            Lamp(0, lampClamped, clamped, Caution, dt, visible);
            Lamp(1, lampClear, clear, Okay, dt, visible);
            Lamp(2, lampHull, hull, Danger, dt, visible);
            Lamp(3, lampFuel, fuel, Caution, dt, visible);
            Lamp(4, lampAirReserve, airLamp, Danger, dt, visible);
        }

        private static float Blink(float time, float hz) => Mathf.Repeat(time * hz, 1f) < 0.5f ? 1f : 0f;

        /// <summary>Filament response: warms in about 100 ms, cools in about 300 ms (UIResearch principle 9).</summary>
        private void Lamp(int i, Renderer lamp, float target, Color color, float dt, bool visible)
        {
            float rate = target > lampLevel[i] ? dt / 0.1f : dt / 0.3f;
            lampLevel[i] = Mathf.MoveTowards(lampLevel[i], target, rate);
            if (!visible || lamp == null || Mathf.Abs(lampLevel[i] - lampShown[i]) < 0.003f) return;
            lampShown[i] = lampLevel[i];
            float glow = lampLevel[i] * lampLevel[i];
            lamp.GetPropertyBlock(block);
            block.SetColor(EmissionId, color * glow);
            lamp.SetPropertyBlock(block);
        }

        // ------------------------------------------------------------------ helpers

        private float Heading() => Bearing(vessel.transform.forward);

        /// <summary>Degrees clockwise from world +Z (the charts' north), 0..360.</summary>
        private static float Bearing(Vector3 d) => Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);

        private static string D3(float degrees) => (Mathf.RoundToInt(degrees) % 360).ToString("000");

        private static string L(float value) => Mathf.Max(0, Mathf.RoundToInt(value)).ToString("000");

        private static string Fit(string s, int width) => s.Length <= width ? s : s.Substring(0, width);

        /// <summary>Left text, then the right text flush with the last column.</summary>
        private static string Pad(string left, string right)
        {
            int room = Width - right.Length;
            if (left.Length > room - 1) left = left.Substring(0, Mathf.Max(0, room - 1));
            return left + new string(' ', Mathf.Max(1, room - left.Length)) + right;
        }
    }
}
