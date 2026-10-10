using System;
using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubGame
{
    public enum TerminalKind
    {
        FuelPump,
        Salvage,
        Supplies,
        Workshop,
        ExpeditionBoard,
    }

    /// <summary>
    /// A station service point with its Company terminal (playtest pass C, UI-001/007/008). Using it eases the camera
    /// onto the terminal's CRT (40 x 16 text mode); keys 1-9, W/S + E, the mouse or the pad pick an option; Esc or B
    /// hangs up. Every paid transaction prints a thermal receipt from the printer beside the keys. While nobody uses
    /// it, the screen shows its idle page.
    /// </summary>
    public class StationTerminal : MonoBehaviour, IInteractable
    {
        [SerializeField] private TerminalKind kind;
        [SerializeField] private string displayName = "Fuel Pump";
        [SerializeField] private string eyebrow = "HADAL REST STATION";
        [SerializeField, TextArea] private string flavor;
        [SerializeField] private string prompt = "Use the fuel pump";
        [Tooltip("Optional status lamp that breathes while the terminal is usable.")]
        [SerializeField] private Light statusLamp;
        [SerializeField] private CrtDisplay crt;
        [SerializeField] private ReceiptPrinter printer;
        [SerializeField] private int terminalNumber = 7;

        public static StationTerminal Focused { get; private set; }

        private static readonly System.Collections.Generic.List<StationTerminal> All = new System.Collections.Generic.List<StationTerminal>();

        /// <summary>Server check for a client's transaction (CR-14): is there a terminal of this kind within reach of the
        /// point? True when the scene has none of that kind (tests and tools run without the station).</summary>
        public static bool AnyWithin(TerminalKind kind, Vector3 point, float reach)
        {
            bool any = false;
            for (int i = 0; i < All.Count; i++)
            {
                StationTerminal t = All[i];
                if (t == null || t.kind != kind) continue;
                any = true;
                if ((t.transform.position - point).sqrMagnitude <= reach * reach) return true;
            }

            return !any;
        }

        private float lampBase;
        private int selected;
        private string status;
        private CrtStyle statusStyle;
        private int openedFrame;
        private CrtPage page;
        private float stateDirtyAt = -1f;
        private string armed;
        private float armedAt = -10f;
        private int lastRunIndex = -1;
        private float lastRunAt = -10f;

        /// <summary>The same option run again sooner than this is a double-click, not a second request (pass 2).</summary>
        private const float RepeatGuard = 0.3f;
        /// <summary>A confirming press must come this long after the arming one, and within the window (pass 2: a
        /// double-click armed and confirmed the audit in about 150 ms and fired the crew).</summary>
        private const float ConfirmMinGap = 0.5f, ConfirmWindow = 4f;

        public TerminalKind Kind => kind;
        public string DisplayName => displayName;
        public string Eyebrow => eyebrow;
        public string Flavor => flavor;
        public CrtDisplay Crt => crt;
        public ReceiptPrinter Printer => printer;

        /// <summary>The page last sent to the screen, one line per row (for the playtest bot).</summary>
        public string PageText
        {
            get
            {
                if (page == null) return string.Empty;
                var sb = new System.Text.StringBuilder();
                foreach ((string text, CrtStyle _) in page.Lines) sb.Append(text).Append('\n');
                return sb.ToString();
            }
        }

        public void Configure(TerminalKind newKind, string newName, string newEyebrow, string newFlavor, string newPrompt, Light lamp)
        {
            kind = newKind;
            displayName = newName;
            eyebrow = newEyebrow;
            flavor = newFlavor;
            prompt = newPrompt;
            statusLamp = lamp;
        }

        public void SetHardware(CrtDisplay display, ReceiptPrinter receiptPrinter, int number)
        {
            crt = display;
            printer = receiptPrinter;
            terminalNumber = number;
        }

        private void Awake()
        {
            if (statusLamp != null) lampBase = statusLamp.intensity;
        }

        private void OnEnable()
        {
            GameSession.StateChanged += OnStateChanged;
            GameSession.AuditClosed += OnAuditClosed;
            GameSession.AuditDue += OnAuditDue;
            GameSession.SlipPrinted += OnSlip;
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
            GameSession.StateChanged -= OnStateChanged;
            GameSession.AuditClosed -= OnAuditClosed;
            GameSession.AuditDue -= OnAuditDue;
            GameSession.SlipPrinted -= OnSlip;
            if (Focused == this) End();
        }

        private void Start() => Render(false);

        private void OnStateChanged() => stateDirtyAt = Time.unscaledTime;

        public string GetPrompt(DiverController diver) => GameUI.Instance != null && !GameUI.Instance.ModalOpen ? prompt : null;

        public void Interact(DiverController diver)
        {
            if (GameUI.Instance == null || Focused != null) return;
            if (crt == null)
            {
                Debug.LogWarning($"[AGENT] terminal {name} has no CRT");
                return;
            }

            if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.Interact);
            Begin(diver);
        }

        // ------------------------------------------------------------------ session

        /// <summary>Capture and test tools: open this terminal for a diver as if they had pressed Interact.</summary>
        public void OpenFor(DiverController diver)
        {
            if (Focused == null && crt != null && diver != null) Begin(diver);
        }

        private void Begin(DiverController diver)
        {
            Focused = this;
            openedFrame = Time.frameCount;
            status = "AWAITING SELECTION";
            statusStyle = CrtStyle.Normal;
            armed = null;
            lastRunIndex = -1;
            UIState.PushBlock();
            GameSession.TransactionCompleted += OnResult;
            Camera cam = diver.PlayerCamera;
            if (CameraRig.Local != null && cam != null)
            {
                Pose view = ViewPose(cam.fieldOfView);
                CameraRig.Local.Focus(view.position, view.rotation, 0.4f);
            }

            crt.PowerOn(false);
            selected = 0;
            Render(true);
            int first = FirstEnabled();
            if (first != selected)
            {
                selected = first;
                Render(true);
            }

            AudioDirector.PlayOneShot(SfxId.UiOpen, crt.transform.position, 0.8f);
        }

        /// <summary>Hang up: the camera eases back, input returns, the screen goes to its idle page.</summary>
        public void End()
        {
            if (Focused != this) return;
            Focused = null;
            GameSession.TransactionCompleted -= OnResult;
            UIState.PopBlock();
            if (CameraRig.Local != null) CameraRig.Local.Unfocus(0.3f);
            AudioDirector.PlayUI(SfxId.UiClose);
            Render(false);
        }

        /// <summary>Where the camera sits while using the terminal: square to the screen, close enough that the CRT fills
        /// about 72% of the view height.</summary>
        public Pose ViewPose(float verticalFov)
        {
            Renderer screen = crt.Screen;
            Bounds b = screen.bounds;
            // The screen faces the way its kiosk faces (the printer sits on the kiosk root).
            Vector3 normal = printer != null ? printer.transform.forward : transform.forward;
            normal.y = 0f;
            normal.Normalize();
            float h = Vector3.ProjectOnPlane(b.size, normal).y;
            if (h < 0.05f) h = 0.42f;
            float d = h * 0.5f / Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad) / 0.72f;
            Vector3 pos = b.center + normal * d;
            return new Pose(pos, Quaternion.LookRotation(-normal, Vector3.up));
        }

        private void Update()
        {
            if (statusLamp != null) statusLamp.intensity = lampBase * (0.75f + 0.25f * Mathf.Sin(Time.time * 1.6f + transform.position.x));
            if (stateDirtyAt > 0f && Time.unscaledTime - stateDirtyAt > 0.05f)
            {
                stateDirtyAt = -1f;
                Render(false);
            }

            if (Focused != this || Time.frameCount == openedFrame || page == null) return;
            HandleInput();
        }

        private void HandleInput()
        {
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            int move = 0;
            bool run = false;
            if (kb != null)
            {
                if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) move = -1;
                if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) move = 1;
                if (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) run = true;
                for (int k = 0; k < 9 && k < page.Options.Count; k++)
                {
                    if (kb[Key.Digit1 + k].wasPressedThisFrame || kb[Key.Numpad1 + k].wasPressedThisFrame)
                    {
                        selected = k;
                        run = true;
                    }
                }
            }

            if (pad != null)
            {
                if (pad.dpad.up.wasPressedThisFrame) move = -1;
                if (pad.dpad.down.wasPressedThisFrame) move = 1;
                if (pad.buttonSouth.wasPressedThisFrame) run = true;
                if (pad.buttonEast.wasPressedThisFrame)
                {
                    End();
                    return;
                }
            }

            // The mouse: hovering a row selects it, a click runs it.
            Mouse mouse = Mouse.current;
            if (mouse != null && crt.Screen != null && CameraRig.Local != null)
            {
                Camera cam = CameraRig.Local.GetComponent<Camera>();
                Collider col = crt.Screen.GetComponent<Collider>();
                if (cam != null && col != null)
                {
                    Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                    if (col.Raycast(ray, out RaycastHit hit, 5f))
                    {
                        int row = crt.RowAt(hit.textureCoord);
                        int option = page.Options.FindIndex(o => o.Line == row);
                        if (option >= 0 && option != selected && mouse.delta.ReadValue().sqrMagnitude > 0.5f)
                        {
                            selected = option;
                            AudioDirector.PlayUI(SfxId.UiHover, 0.4f);
                            Render(false);
                        }

                        if (option >= 0 && mouse.leftButton.wasPressedThisFrame)
                        {
                            selected = option;
                            run = true;
                        }
                    }
                }
            }

            if (move != 0 && page.Options.Count > 0)
            {
                selected = (selected + move + page.Options.Count) % page.Options.Count;
                AudioDirector.PlayUI(SfxId.UiHover, 0.5f);
                Render(false);
            }

            if (run && selected >= 0 && selected < page.Options.Count)
            {
                // A double-click (or a bounced key) runs the same option twice in a few frames: once is what was meant.
                if (selected == lastRunIndex && Time.unscaledTime - lastRunAt < RepeatGuard) return;
                lastRunIndex = selected;
                lastRunAt = Time.unscaledTime;
                Run(page.Options[selected]);
            }
        }

        private int FirstEnabled()
        {
            if (page == null) return 0;
            for (int i = 0; i < page.Options.Count; i++)
            {
                if (page.Options[i].Enabled) return i;
            }

            return 0;
        }

        private void Run(CrtPage.Option option)
        {
            if (!option.Enabled)
            {
                AudioDirector.PlayUI(SfxId.UiDeny);
                status = "NOT AVAILABLE";
                statusStyle = CrtStyle.Warn;
                Render(false);
                return;
            }

            AudioDirector.PlayOneShot(SfxId.UiClick, crt.transform.position, 0.9f);
            status = "PROCESSING_";
            statusStyle = CrtStyle.Normal;
            option.Run?.Invoke();
            Render(false);
        }

        private void OnResult(TransactionResult result)
        {
            if (Focused != this) return;
            GameSession session = GameSession.Instance;
            if (result.Success)
            {
                if (result.MoneyDelta < 0) status = "PAID " + CrtPage.Money(-result.MoneyDelta) + "   BALANCE " + CrtPage.Money(session != null ? session.Money : 0);
                else if (result.MoneyDelta > 0) status = "PAID OUT " + CrtPage.Money(result.MoneyDelta) + "   BALANCE " + CrtPage.Money(session != null ? session.Money : 0);
                else status = string.IsNullOrEmpty(result.Message) ? "DONE" : result.Message.ToUpperInvariant();
                statusStyle = CrtStyle.Ok;
                // The kiosk's relay closes on the sale (UI-007: the machine acts, not just the number). The slip comes from
                // the server to every peer (OnSlip).
                AudioDirector.PlayOneShot(SfxId.LeverClunk, crt.transform.position, 0.45f);
            }
            else
            {
                status = string.IsNullOrEmpty(result.Message) ? "REFUSED" : result.Message.ToUpperInvariant();
                statusStyle = CrtStyle.Warn;
            }

            Render(false);
        }

        private const string Rule = "--------------------------";

        /// <summary>The slip's head: the station, this terminal, the time and the number of the crew member it is for.</summary>
        private void ReceiptHeader(List<string> lines, int crewNumber)
        {
            lines.Add("HADAL REST STATION");
            lines.Add(Pad(displayName.ToUpperInvariant(), "TERM " + terminalNumber.ToString("00")));
            lines.Add(Pad(DateTime.Now.ToString("dd MMM  HH:mm").ToUpperInvariant(), "CREW " + crewNumber));
            lines.Add(Rule);
        }

        /// <summary>Every peer's copy of this terminal prints the same slip for a paid transaction (Pass 1, M-1).</summary>
        private void OnSlip(GameSession.Slip slip)
        {
            if (slip.Kind != kind || printer == null) return;
            printer.Print(ReceiptLines(slip));
        }

        private string[] ReceiptLines(in GameSession.Slip slip)
        {
            bool payout = slip.MoneyDelta > 0;
            var lines = new List<string>(14);
            ReceiptHeader(lines, slip.CrewNumber);
            lines.Add(Pad(string.IsNullOrEmpty(slip.Label) ? "TRANSACTION" : slip.Label, CrtPage.Money(Mathf.Abs(slip.MoneyDelta)).TrimStart('0')));
            lines.Add(Rule);
            lines.Add(Pad(payout ? "PAID OUT" : "TOTAL", CrtPage.Money(Mathf.Abs(slip.MoneyDelta))));
            lines.Add(Pad("BALANCE", CrtPage.Money(slip.Balance)));
            if (slip.RatePercent >= 0)
            {
                // A sale says who bought it and how far it got the crew toward the quota (milestone 1).
                lines.Add(Pad(slip.CompanyRate ? "COMPANY RATE" : "MARTA'S RATE", slip.RatePercent + "%"));
                lines.Add(Pad("SOLD THIS CYCLE", CrtPage.Money(slip.Sold)));
                lines.Add(Pad("QUOTA", CrtPage.Money(slip.Quota)));
            }

            lines.Add(Rule);
            lines.Add(payout ? "WEIGHED TWICE, PAID ONCE" : "CREW LOSS NOT REFUNDABLE");
            lines.Add("KEEP THIS SLIP");
            return lines.ToArray();
        }

        // ------------------------------------------------------------------ the audit (milestone 1)

        /// <summary>
        /// Two-step confirmation for an option that can't be undone (closing the audit short fires the crew): the first
        /// press arms it and warns on the status line, a second press within 4 s goes through.
        /// </summary>
        internal bool Confirm(string what, string warning)
        {
            float now = Time.unscaledTime;
            if (armed == what && now - armedAt < ConfirmMinGap)
            {
                // The arming click again: still armed, and the warning goes back up over the PROCESSING_ that Run just
                // wrote (pass 3: the screen said PROCESSING_ while nothing had been sent).
                status = warning;
                statusStyle = CrtStyle.Warn;
                return false;
            }

            if (armed == what && now - armedAt <= ConfirmWindow)
            {
                armed = null;
                return true;
            }

            armed = what;
            armedAt = now;
            status = warning;
            statusStyle = CrtStyle.Warn;
            AudioDirector.PlayUI(SfxId.UiDeny);
            return false;
        }

        /// <summary>Every peer's expedition board prints the same audit slip; the one in use also shows the verdict on its
        /// status line. A missed quota's slip is the termination notice.</summary>
        private void OnAuditClosed(AuditResult audit)
        {
            if (kind != TerminalKind.ExpeditionBoard) return;
            if (printer != null) printer.Print(AuditSlip(audit));
            Vector3 at = crt != null ? crt.transform.position : transform.position;
            AudioDirector.PlayOneShot(audit.Met ? SfxId.Register : SfxId.Alarm, at, audit.Met ? 0.9f : 0.7f);
            if (Focused != this) return;
            status = !audit.Met ? "CONTRACT TERMINATED. NEW LEDGER OPENED."
                : audit.Overtime > 0 ? "QUOTA MET. OVERTIME " + CrtPage.Money(audit.Overtime)
                : "QUOTA MET.";
            statusStyle = audit.Met ? CrtStyle.Ok : CrtStyle.Warn;
            Render(false);
        }

        /// <summary>The moment the cycle's last dive is in, every peer's board prints the notice (Pass 2, R-6): before,
        /// nothing marked it, and a crew walking off the gangway learned only at the board, the dash or the checklist.</summary>
        private void OnAuditDue(int cycle, int quota, int sold)
        {
            if (kind != TerminalKind.ExpeditionBoard) return;
            GameConfig config = GameSession.ActiveConfig;
            var lines = new List<string>(14);
            ReceiptHeader(lines, GameSession.CrewNumber(Unity.Netcode.NetworkManager.ServerClientId));
            lines.Add(Pad("AUDIT DUE", "CYCLE " + cycle.ToString("00")));
            lines.Add(Pad("QUOTA", CrtPage.Money(quota)));
            lines.Add(Pad("SOLD THIS CYCLE", CrtPage.Money(sold)));
            lines.Add(sold >= quota ? "QUOTA MET" : Pad("SHORT", CrtPage.Money(quota - sold)));
            lines.Add(Rule);
            lines.Add("THE EXCHANGE PAYS " + TerminalPages.Percent(config != null ? config.CompanyRate : 1f));
            lines.Add("UNTIL THE AUDIT CLOSES.");
            lines.Add("NO LAUNCHES BEFORE THEN.");
            lines.Add("REPORT TO THIS BOARD.");
            if (printer != null) printer.Print(lines.ToArray());
            AudioDirector.PlayOneShot(SfxId.Register, crt != null ? crt.transform.position : transform.position, 0.7f);
        }

        private string[] AuditSlip(in AuditResult a)
        {
            GameConfig config = GameSession.ActiveConfig;
            var lines = new List<string>(20);
            // The audit is the whole crew's, so every peer's slip carries the same number: the host's (Pass 1, C-5).
            ReceiptHeader(lines, GameSession.CrewNumber(Unity.Netcode.NetworkManager.ServerClientId));
            lines.Add(Pad("QUOTA AUDIT", "CYCLE " + a.Cycle.ToString("00")));
            lines.Add(Pad("QUOTA", CrtPage.Money(a.Quota)));
            lines.Add(Pad("SOLD THIS CYCLE", CrtPage.Money(a.Sold)));
            if (a.Met)
            {
                lines.Add(Pad("OVER QUOTA", CrtPage.Money(a.Sold - a.Quota)));
                lines.Add(Pad("OVERTIME " + TerminalPages.Percent(config != null ? config.OvertimeRate : 0f), CrtPage.Money(a.Overtime)));
                lines.Add(Rule);
                lines.Add("QUOTA MET");
                lines.Add(Pad("NEXT QUOTA", CrtPage.Money(a.NextQuota)));
                lines.Add(a.NextDives == 1 ? "DUE AFTER 1 DIVE" : "DUE AFTER " + a.NextDives + " DIVES");
                lines.Add(Rule);
                lines.Add("THE COMPANY IS SATISFIED");
            }
            else
            {
                lines.Add(Pad("SHORTFALL", CrtPage.Money(a.Quota - a.Sold)));
                lines.Add(Rule);
                // The notice in RUST, paper's danger ink (Pass 2, R-5): it looked like any other slip.
                lines.Add(ReceiptPrinter.Danger + "NOTICE OF TERMINATION");
                lines.Add(ReceiptPrinter.Danger + "CONTRACT VOID AS OF TODAY");
                lines.Add("VESSEL, STORES AND CARGO");
                lines.Add("REVERT TO THE COMPANY");
                lines.Add(Rule);
                lines.Add("NEW CREW LEDGER OPENED");
                // A new ledger starts on the default difficulty (D-80): the slip says so, so a crew that chose another notices.
                DifficultyDefinition fresh = GameSession.Instance != null ? GameSession.Instance.Difficulty : null;
                if (fresh != null) lines.Add(Pad("DIFFICULTY", fresh.DisplayName.ToUpperInvariant()));
            }

            lines.Add("KEEP THIS SLIP");
            return lines.ToArray();
        }

        private static string Pad(string left, string right)
        {
            const int width = 26;
            if (left.Length + right.Length + 1 > width) left = left.Substring(0, Mathf.Max(0, width - right.Length - 1));
            return left + new string(' ', Mathf.Max(1, width - left.Length - right.Length)) + right;
        }

        // ------------------------------------------------------------------ pages

        private void Render(bool typeOn)
        {
            if (crt == null) return;
            GameSession session = GameSession.Instance;
            bool live = Focused == this;
            page = new CrtPage();
            page.Header(eyebrow, displayName.ToUpperInvariant());
            if (session == null || !session.IsReady)
            {
                page.Blank();
                page.Add(" CONNECTING TO THE STATION LEDGER_");
                crt.Show(page, -1, typeOn);
                return;
            }

            if (!live && (kind == TerminalKind.ExpeditionBoard || kind == TerminalKind.Salvage))
            {
                // The contract's two screens are read from across the hangar when nobody is at them: the board's contract
                // and the exchange's two rates, in double-size type (milestone 1, pass 2).
                bool board = kind == TerminalKind.ExpeditionBoard, audit = session.State.auditDay;
                if (board) TerminalPages.ExpeditionIdle(page, session);
                else TerminalPages.SalvageIdle(page, session);
                page.Blank();
                page.Add(board && audit ? " STEP UP TO CLOSE THE AUDIT_" : " STEP UP TO USE THIS TERMINAL_", board && audit ? CrtStyle.Warn : CrtStyle.Dim);
                crt.Show(page, -1, typeOn);
                return;
            }

            switch (kind)
            {
                case TerminalKind.FuelPump: TerminalPages.Fuel(page, session); break;
                case TerminalKind.Salvage: TerminalPages.Salvage(page, session); break;
                case TerminalKind.Supplies: TerminalPages.Supplies(page, session); break;
                case TerminalKind.Workshop: TerminalPages.Workshop(page, session); break;
                case TerminalKind.ExpeditionBoard: TerminalPages.Expedition(page, session, this); break;
            }

            if (!live)
            {
                // Idle: no options, an invitation instead.
                page.Options.Clear();
                while (page.Lines.Count > 7) page.Lines.RemoveAt(page.Lines.Count - 1);
                page.Blank();
                page.Add(" STEP UP TO USE THIS TERMINAL_", CrtStyle.Dim);
                crt.Show(page, -1, typeOn);
                return;
            }

            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, page.Options.Count - 1));
            string detail = selected < page.Options.Count ? page.Options[selected].Detail : null;
            var wrapped = CrtPage.Wrap(detail, CrtPage.Columns - 2, 2);
            while (page.Lines.Count < CrtPage.Rows - 2 - wrapped.Count) page.Blank();
            foreach (string w in wrapped) page.Add(" " + w, CrtStyle.Dim);
            page.Add(" " + status, statusStyle);
            page.Footer($" [{DeviceGlyphs.Move}] SELECT  [{DeviceGlyphs.Confirm}] CONFIRM  [{DeviceGlyphs.Back}] EXIT");
            selected = Mathf.Clamp(selected, 0, Mathf.Max(0, page.Options.Count - 1));
            crt.Show(page, page.Options.Count > 0 ? selected : -1, typeOn);
        }

        internal static bool SubDocked => SubmarineVessel.Main != null && SubmarineVessel.Main.IsDocked;
    }
}
