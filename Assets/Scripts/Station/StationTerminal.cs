using System;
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
        private string pendingLabel;
        private bool pendingReceipt;
        private CrtPage page;
        private float stateDirtyAt = -1f;

        public TerminalKind Kind => kind;
        public string DisplayName => displayName;
        public string Eyebrow => eyebrow;
        public string Flavor => flavor;
        public CrtDisplay Crt => crt;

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
            All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
            GameSession.StateChanged -= OnStateChanged;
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
            pendingLabel = null;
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

            if (run && selected >= 0 && selected < page.Options.Count) Run(page.Options[selected]);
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
                // The kiosk's relay closes on the sale (UI-007: the machine acts, not just the number).
                AudioDirector.PlayOneShot(SfxId.LeverClunk, crt.transform.position, 0.45f);
                if (pendingReceipt && result.MoneyDelta != 0 && printer != null) printer.Print(ReceiptLines(result, session));
            }
            else
            {
                status = string.IsNullOrEmpty(result.Message) ? "REFUSED" : result.Message.ToUpperInvariant();
                statusStyle = CrtStyle.Warn;
            }

            pendingLabel = null;
            pendingReceipt = false;
            Render(false);
        }

        private string[] ReceiptLines(TransactionResult result, GameSession session)
        {
            DateTime now = DateTime.Now;
            int crew = 4471 + (Unity.Netcode.NetworkManager.Singleton != null ? (int)Unity.Netcode.NetworkManager.Singleton.LocalClientId : 0);
            bool payout = result.MoneyDelta > 0;
            int money = session != null ? session.Money : 0;
            return new[]
            {
                "HADAL REST STATION",
                Pad(displayName.ToUpperInvariant(), "TERM " + terminalNumber.ToString("00")),
                Pad(now.ToString("dd MMM  HH:mm").ToUpperInvariant(), "CREW " + crew),
                "--------------------------",
                Pad(pendingLabel ?? "TRANSACTION", payout ? CrtPage.Money(result.MoneyDelta).TrimStart('0') : CrtPage.Money(-result.MoneyDelta).TrimStart('0')),
                "--------------------------",
                Pad(payout ? "PAID OUT" : "TOTAL", CrtPage.Money(Mathf.Abs(result.MoneyDelta))),
                Pad("BALANCE", CrtPage.Money(money)),
                "--------------------------",
                payout ? "WEIGHED TWICE, PAID ONCE" : "CREW LOSS NOT REFUNDABLE",
                "KEEP THIS SLIP",
            };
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

            switch (kind)
            {
                case TerminalKind.FuelPump: TerminalPages.Fuel(page, session, this); break;
                case TerminalKind.Salvage: TerminalPages.Salvage(page, session, this); break;
                case TerminalKind.Supplies: TerminalPages.Supplies(page, session, this); break;
                case TerminalKind.Workshop: TerminalPages.Workshop(page, session, this); break;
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

        /// <summary>Records what the next transaction is for (the receipt's line item).</summary>
        internal void Pending(string label, bool receipt)
        {
            pendingLabel = label;
            pendingReceipt = receipt;
        }

        internal static bool SubDocked => SubmarineVessel.Main != null && SubmarineVessel.Main.IsDocked;
    }
}
