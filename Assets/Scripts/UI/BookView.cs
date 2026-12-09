using System;
using System.Collections.Generic;
using System.Text;
using SubGame.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace SubGame
{
    /// <summary>
    /// The diver's manual: an old leather-bound book opened over the darkened screen (D-157). Each spread sets a page of
    /// text (EB Garamond, justified, rubricated keys, place names in green) on the left and a sepia plate on the right.
    /// The keys are the player's real bindings on the device in hand, read from the controls asset through
    /// <see cref="DeviceGlyphs"/>. Pages turn with A/D, the arrow keys, Page Up/Down, the wheel, a click on either page
    /// or the pad's d-pad and shoulders; a turning leaf folds over the spine. Solo play pauses like the pause plate; in a
    /// crew the book is this player's alone and nothing stops (GameUI owns one per process).
    /// </summary>
    public sealed class BookView
    {
        private const float FlipSeconds = 0.55f;

        /// <summary>The body type's size as a fraction of the book's height (every other size and space on a page follows
        /// it); a page sets smaller only as far as it must to clear its folio.</summary>
        public const float BodySize = 0.0170f;
        private const float WheelGap = 0.25f;
        private static readonly Color Ink = new Color32(52, 33, 20, 255);
        private static readonly Color InkSoft = new Color32(92, 64, 40, 255);
        private const string Rubric = "#7a2a17";
        private const string Place = "#2f6a33";

        private readonly ManualAssets assets;
        private readonly VisualElement overlay, book;
        private readonly Image bookImage;
        private readonly PageView staticLeft, staticRight, leafFront, leafBack;
        private readonly PageView[] pages;
        private readonly VisualElement shadow;
        private readonly Label hint;
        private readonly float[] fit;
        private float bookHeight;
        private int spread;
        private int openedFrame = -1, closedFrame = -1;
        private bool pausedTime, pausedAudio;
        private float savedTimeScale = 1f;
        private float flipStart = -1f;
        private int flipFrom, flipTo;
        private float wheelAt;
        private bool hintsForGamepad;

        public bool IsOpen { get; private set; }
        public int Spread => spread;
        public int SpreadCount => ManualContent.Spreads.Length;
        public bool Turning => flipStart >= 0f;
        /// <summary>The book shut this frame: the E that closed it must not open it again at the lectern.</summary>
        public bool ClosedThisFrame => closedFrame == Time.frameCount;

        /// <summary>Raised after a spread has fully turned into view (the playtest bot listens).</summary>
        public static event Action<int> SpreadShown;

        public BookView(VisualElement parent)
        {
            assets = ManualAssets.Get();
            fit = new float[ManualContent.Spreads.Length * 2];
            for (int i = 0; i < fit.Length; i++) fit[i] = 1f;

            overlay = UiBuild.Div(parent, "sg-hidden");
            overlay.name = "Manual";
            Fill(overlay);
            overlay.pickingMode = PickingMode.Position;
            var vignette = new Image { image = assets != null ? assets.vignette : null, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            Fill(vignette);
            if (assets == null || assets.vignette == null) vignette.style.backgroundColor = new Color(0.03f, 0.025f, 0.02f, 0.92f);
            overlay.Add(vignette);

            book = new VisualElement { name = "Book", pickingMode = PickingMode.Ignore };
            book.style.position = Position.Absolute;
            overlay.Add(book);
            bookImage = new Image { image = assets != null ? assets.book : null, scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            Fill(bookImage);
            book.Add(bookImage);

            staticLeft = new PageView(this, book, true, false);
            staticRight = new PageView(this, book, false, false);
            shadow = new VisualElement { pickingMode = PickingMode.Ignore };
            shadow.style.position = Position.Absolute;
            shadow.style.backgroundImage = new StyleBackground(ShadowRamp());
            shadow.style.display = DisplayStyle.None;
            book.Add(shadow);
            leafFront = new PageView(this, book, false, true);
            leafBack = new PageView(this, book, true, true);
            pages = new[] { staticLeft, staticRight, leafFront, leafBack };

            hint = UiBuild.Text(overlay, string.Empty, "hint");
            hint.pickingMode = PickingMode.Ignore;
            hint.style.position = Position.Absolute;
            hint.style.left = 0;
            hint.style.right = 0;
            hint.style.bottom = Length.Percent(1.2f);
            hint.style.unityTextAlign = TextAnchor.MiddleCenter;
            hint.style.color = new Color(0.85f, 0.8f, 0.7f, 0.75f);

            overlay.RegisterCallback<GeometryChangedEvent>(_ => Layout());
            overlay.RegisterCallback<PointerDownEvent>(OnPointerDown);
            overlay.RegisterCallback<WheelEvent>(OnWheel);
        }

        private static void Fill(VisualElement e)
        {
            e.style.position = Position.Absolute;
            e.style.left = 0;
            e.style.top = 0;
            e.style.right = 0;
            e.style.bottom = 0;
        }

        // ------------------------------------------------------------------ open, close, turn

        public void Open(int at = -1)
        {
            if (IsOpen) return;
            IsOpen = true;
            openedFrame = Time.frameCount;
            if (at >= 0) spread = Mathf.Clamp(at, 0, SpreadCount - 1);
            flipStart = -1f;
            UiBuild.Show(overlay, true);
            UIState.PushBlock();
            // Solo play stops like the pause plate; when the plate already stopped it (the book opened from it), leave it.
            if (Solo() && Time.timeScale > 0f)
            {
                savedTimeScale = Time.timeScale;
                Time.timeScale = 0f;
                pausedTime = true;
                if (!AudioListener.pause)
                {
                    AudioListener.pause = true;
                    pausedAudio = true;
                }
            }

            ShowSpread(spread);
            RefreshHint();
            AudioDirector.PlayUI(SfxId.BookOpen, 1f, true);
            SpreadShown?.Invoke(spread);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            closedFrame = Time.frameCount;
            EndFlip();
            UiBuild.Show(overlay, false);
            UIState.PopBlock();
            if (pausedTime)
            {
                Time.timeScale = savedTimeScale <= 0f ? 1f : savedTimeScale;
                pausedTime = false;
            }

            if (pausedAudio)
            {
                AudioListener.pause = false;
                pausedAudio = false;
            }

            AudioDirector.PlayUI(SfxId.BookClose, 1f, true);
        }

        /// <summary>Turns one spread forward (+1) or back (-1) with the leaf animation. False at either end. A press
        /// while a leaf is still turning counts from the spread it is turning to, so quick presses and a spun wheel
        /// turn a spread each.</summary>
        public bool Turn(int direction)
        {
            int to = Target + (direction > 0 ? 1 : -1);
            return TurnTo(to);
        }

        /// <summary>The spread on show, or the one a turning leaf is bringing into view.</summary>
        private int Target => Turning ? flipTo : spread;

        /// <summary>Turns to a spread (the contents page's links): one leaf turns, whatever the distance.</summary>
        public bool TurnTo(int to)
        {
            if (!IsOpen || to < 0 || to >= SpreadCount || to == Target) return false;
            if (Turning) EndFlip();
            flipFrom = spread;
            flipTo = to;
            flipStart = Time.unscaledTime;
            bool forward = to > spread;
            // Under the turning leaf: forward, the next right page is already there; back, the previous left page.
            if (forward) staticRight.Show(to);
            else staticLeft.Show(to);
            PageView front = leafFront, back = leafBack;
            front.SetSide(!forward);
            back.SetSide(forward);
            front.Show(flipFrom);
            back.Show(to);
            front.SetVisible(true);
            back.SetVisible(true);
            ApplyFlip(0f);
            AudioDirector.PlayUI(SfxId.PageTurn, 1f, true);
            return true;
        }

        private void EndFlip()
        {
            if (!Turning) return;
            flipStart = -1f;
            spread = flipTo;
            leafFront.SetVisible(false);
            leafBack.SetVisible(false);
            shadow.style.display = DisplayStyle.None;
            ShowSpread(spread);
            SpreadShown?.Invoke(spread);
        }

        private void ShowSpread(int index)
        {
            staticLeft.Show(index);
            staticRight.Show(index);
        }

        /// <summary>The leaf at flip time t (0..1): it narrows toward the spine as its first face turns edge-on, then
        /// its back opens out on the other side; a shade crosses the page it uncovers.</summary>
        private void ApplyFlip(float t)
        {
            float e = t * t * (3f - 2f * t);
            float a = Mathf.Abs(Mathf.Cos(e * Mathf.PI));
            bool firstHalf = e < 0.5f;
            leafFront.SetVisible(firstHalf);
            leafBack.SetVisible(!firstHalf);
            PageView leaf = firstHalf ? leafFront : leafBack;
            leaf.SetFold(a, 0.42f * (1f - a));
            bool forward = flipTo > flipFrom;
            // The shade lies on the page being uncovered (first half) or covered (second half), against the leaf's edge.
            bool onRight = forward ? firstHalf : !firstHalf;
            Rect page = onRight ? assets.pageRight : assets.pageLeft;
            float pageW = page.width / assets.canvas.x * 100f;
            float x0 = page.xMin / assets.canvas.x * 100f;
            float edge = onRight ? x0 + pageW * a : x0 + pageW * (1f - a);
            float w = pageW * 0.12f * Mathf.Sin(e * Mathf.PI);
            shadow.style.display = w > 0.05f ? DisplayStyle.Flex : DisplayStyle.None;
            shadow.style.top = Length.Percent(page.yMin / assets.canvas.y * 100f);
            shadow.style.height = Length.Percent(page.height / assets.canvas.y * 100f);
            shadow.style.width = Length.Percent(w);
            shadow.style.left = Length.Percent(onRight ? edge : edge - w);
            shadow.style.scale = new Scale(new Vector3(onRight ? 1f : -1f, 1f, 1f));
            shadow.style.unityBackgroundImageTintColor = new Color(0f, 0f, 0f, 0.55f * Mathf.Sin(e * Mathf.PI));
        }

        // ------------------------------------------------------------------ input (GameUI calls Tick while open)

        public void Tick()
        {
            if (!IsOpen) return;
            if (Turning)
            {
                float t = (Time.unscaledTime - flipStart) / FlipSeconds;
                if (t >= 1f) EndFlip();
                else ApplyFlip(t);
            }

            foreach (PageView p in pages) p.TickFit();
            if (DeviceGlyphs.UsingGamepad != hintsForGamepad) RefreshHint();
            if (Time.frameCount == openedFrame) return;   // the press that opened the book does nothing else

            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            int dir = 0;
            bool close = false;
            if (kb != null)
            {
                if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame) dir = 1;
                if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame) dir = -1;
                if (kb.homeKey.wasPressedThisFrame) TurnTo(0);
                if (kb.eKey.wasPressedThisFrame) close = true;
            }

            if (pad != null)
            {
                if (pad.dpad.right.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame) dir = 1;
                if (pad.dpad.left.wasPressedThisFrame || pad.leftShoulder.wasPressedThisFrame) dir = -1;
                if (pad.buttonEast.wasPressedThisFrame) close = true;
            }

            if (close)
            {
                Close();
                return;
            }

            if (dir != 0) Turn(dir);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (!IsOpen || evt.button != 0 || Time.frameCount == openedFrame) return;
            // A press on a link is the link's (PointerUpLinkTagEvent turns to its chapter).
            if (evt.target is Label l && l.text != null && l.text.Contains("<link")) return;
            Vector2 p = book.WorldToLocal(evt.position);
            Rect r = book.contentRect;
            if (r.width <= 0f || p.y < 0f || p.y > r.height || p.x < 0f || p.x > r.width) return;
            Turn(p.x < r.width * 0.5f ? -1 : 1);
        }

        private void OnWheel(WheelEvent evt)
        {
            if (!IsOpen || Time.unscaledTime < wheelAt || Mathf.Abs(evt.delta.y) < 0.01f) return;
            wheelAt = Time.unscaledTime + WheelGap;
            Turn(evt.delta.y > 0f ? 1 : -1);
        }

        private void FollowLink(string id)
        {
            if (id == null || !id.StartsWith("spread:", StringComparison.Ordinal)) return;
            int to = ManualContent.IndexOf(id.Substring(7));
            if (to >= 0) TurnTo(to);
        }

        private void RefreshHint()
        {
            hintsForGamepad = DeviceGlyphs.UsingGamepad;
            hint.text = $"[{TurnGlyph}] TURN THE PAGE    [{CloseGlyph}] CLOSE THE BOOK";
            staticLeft.Refresh();
            staticRight.Refresh();
        }

        /// <summary>The book's own keys, as BookView reads them (the manual's {book:turn} and {book:close}).</summary>
        public static string TurnGlyph => DeviceGlyphs.UsingGamepad ? "D-PAD" : "A/D";
        public static string CloseGlyph => DeviceGlyphs.UsingGamepad ? DeviceGlyphs.Back : "ESC";

        private static bool Solo()
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm == null || !nm.IsListening || (nm.IsHost && nm.ConnectedClientsIds.Count <= 1);
        }

        // ------------------------------------------------------------------ layout

        private void Layout()
        {
            if (assets == null || assets.canvas.x <= 0f) return;
            Rect area = overlay.contentRect;
            if (area.width <= 0f || area.height <= 0f) return;
            float aspect = assets.canvas.x / assets.canvas.y;
            float maxW = area.width * 0.985f, maxH = area.height * 0.94f;
            float w = Mathf.Min(maxW, maxH * aspect);
            float h = w / aspect;
            book.style.width = w;
            book.style.height = h;
            book.style.left = (area.width - w) * 0.5f;
            book.style.top = (area.height * 0.965f - h) * 0.5f;
            if (Mathf.Abs(h - bookHeight) < 0.5f) return;
            bookHeight = h;
            foreach (PageView p in pages) p.ApplySize();
        }

        private static Texture2D shadowRamp;

        /// <summary>A soft horizontal ramp (dark at the leaf's edge, clear away from it) for the turning leaf's shade.</summary>
        private static Texture2D ShadowRamp()
        {
            if (shadowRamp != null) return shadowRamp;
            const int n = 64;
            shadowRamp = new Texture2D(n, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "BookShadowRamp", hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f);
                shadowRamp.SetPixel(i, 0, new Color(1f, 1f, 1f, Mathf.Pow(1f - t, 2.2f)));
            }

            shadowRamp.Apply();
            return shadowRamp;
        }

        // ------------------------------------------------------------------ text

        /// <summary>The manual's markup as rich text: keys from the bindings in rubric, places in green, links underlined.</summary>
        private string Rich(string text)
        {
            var sb = new StringBuilder(text.Length + 64);
            foreach (ManualMarkup.Token t in ManualMarkup.Parse(text))
            {
                switch (t.Kind)
                {
                    case ManualMarkup.Kind.Text:
                        sb.Append(t.Value);
                        break;
                    case ManualMarkup.Kind.Key:
                        sb.Append("<b><color=").Append(Rubric).Append("><size=90%>").Append(Glyph(t.Value)).Append("</size></color></b>");
                        break;
                    case ManualMarkup.Kind.Place:
                        sb.Append("<color=").Append(Place).Append('>').Append(t.Value).Append("</color>");
                        break;
                    case ManualMarkup.Kind.Link:
                        sb.Append("<link=\"spread:").Append(t.Target).Append("\"><color=").Append(Place).Append("><u>").Append(t.Value).Append("</u></color></link>");
                        break;
                }
            }

            return sb.ToString();
        }

        /// <summary>A placeholder's key names on the current device (ManualMarkup lists the forms).</summary>
        private string Glyph(string key)
        {
            switch (key)
            {
                case "ui:move": return DeviceGlyphs.Move;
                case "ui:confirm": return DeviceGlyphs.Confirm;
                case "ui:back": return DeviceGlyphs.Back;
                case "book:turn": return TurnGlyph;
                case "book:close": return CloseGlyph;
                case "move": return MoveGlyph();
                case "look":
                    return DeviceGlyphs.UsingGamepad ? DeviceGlyphs.For(Action("Player/Look")) : "MOUSE";
            }

            string path = ManualMarkup.ActionPath(key);
            InputAction action = path != null ? Action(path) : null;
            if (action == null) return "?";
            if (key.StartsWith("axis-:", StringComparison.Ordinal)) return DeviceGlyphs.Axis(action, true);
            if (key.StartsWith("axis:", StringComparison.Ordinal)) return DeviceGlyphs.Axis(action);
            return DeviceGlyphs.For(action);
        }

        /// <summary>Walking: the WASD composite's four keys on a keyboard ("W/A/S/D"), the stick on a pad.</summary>
        private string MoveGlyph()
        {
            InputAction move = Action("Player/Move");
            if (move == null) return "?";
            if (DeviceGlyphs.UsingGamepad) return DeviceGlyphs.For(move);
            string up = null, left = null, down = null, right = null;
            foreach (InputBinding b in move.bindings)
            {
                if (!b.isPartOfComposite || string.IsNullOrEmpty(b.effectivePath) || !b.effectivePath.StartsWith("<Keyboard>/", StringComparison.Ordinal)) continue;
                string k = b.effectivePath.Substring(11).ToUpperInvariant();
                switch (b.name)
                {
                    case "up": up ??= k; break;
                    case "left": left ??= k; break;
                    case "down": down ??= k; break;
                    case "right": right ??= k; break;
                }
            }

            return up != null && left != null && down != null && right != null ? up + "/" + left + "/" + down + "/" + right : DeviceGlyphs.For(move);
        }

        private readonly Dictionary<string, InputAction> actions = new Dictionary<string, InputAction>();
        private InputActionAsset actionsFrom;

        /// <summary>The local diver's own copy of an action (it carries any binding overrides), else the asset's.</summary>
        private InputAction Action(string path)
        {
            DiverController local = DiverController.Local;
            InputActionAsset asset = local != null && local.Controls != null && local.Controls.Actions != null ? local.Controls.Actions : assets != null ? assets.controls : null;
            if (asset == null) return null;
            if (asset != actionsFrom)
            {
                actions.Clear();
                actionsFrom = asset;
            }

            if (actions.TryGetValue(path, out InputAction a) && a != null) return a;
            a = asset.FindAction(path, false);
            actions[path] = a;
            return a;
        }

        private static string Roman(int n)
        {
            string[] r = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII" };
            return n >= 0 && n < r.Length ? r[n] : n.ToString();
        }

        // ------------------------------------------------------------------ one page

        /// <summary>
        /// One page of the book: the left (text) or right (plate) page of any spread. Four exist: the two lying open and
        /// the two faces of the turning leaf, which carry their own clean parchment and fold about the spine.
        /// </summary>
        private sealed class PageView
        {
            private readonly BookView owner;
            private readonly bool isLeaf;
            private readonly VisualElement root;
            private readonly Image paper;
            private readonly VisualElement content, darken;
            private readonly Image plate;
            private readonly Label folio;
            private readonly List<(Label label, float size)> sized = new List<(Label, float)>();
            private bool left;
            private int shown = -1;
            private int fitting;
            private Image divider;

            public PageView(BookView owner, VisualElement parent, bool left, bool isLeaf)
            {
                this.owner = owner;
                this.isLeaf = isLeaf;
                root = new VisualElement { pickingMode = PickingMode.Ignore };
                root.style.position = Position.Absolute;
                root.style.overflow = Overflow.Hidden;
                parent.Add(root);
                paper = new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
                Fill(paper);
                root.Add(paper);
                paper.style.display = isLeaf ? DisplayStyle.Flex : DisplayStyle.None;
                plate = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                plate.style.position = Position.Absolute;
                plate.style.left = Length.Percent(7.5f);
                plate.style.right = Length.Percent(7.5f);
                plate.style.top = Length.Percent(5.5f);
                plate.style.bottom = Length.Percent(8.5f);
                root.Add(plate);
                content = new VisualElement { pickingMode = PickingMode.Ignore };
                content.style.position = Position.Absolute;
                content.style.top = Length.Percent(7.2f);
                root.Add(content);
                folio = new Label { pickingMode = PickingMode.Ignore };
                folio.style.position = Position.Absolute;
                folio.style.left = 0;
                folio.style.right = 0;
                folio.style.bottom = Length.Percent(3.6f);
                folio.style.unityTextAlign = TextAnchor.MiddleCenter;
                folio.style.color = InkSoft;
                Font(folio, false);
                root.Add(folio);
                darken = new VisualElement { pickingMode = PickingMode.Ignore };
                Fill(darken);
                darken.style.display = isLeaf ? DisplayStyle.Flex : DisplayStyle.None;
                root.Add(darken);
                SetSide(left);
                if (isLeaf) SetVisible(false);
            }

            public void SetSide(bool isLeft)
            {
                left = isLeft;
                ManualAssets a = owner.assets;
                if (a == null) return;
                Rect r = isLeft ? a.pageLeft : a.pageRight;
                root.style.left = Length.Percent(r.xMin / a.canvas.x * 100f);
                root.style.top = Length.Percent(r.yMin / a.canvas.y * 100f);
                root.style.width = Length.Percent(r.width / a.canvas.x * 100f);
                root.style.height = Length.Percent(r.height / a.canvas.y * 100f);
                // Text keeps a wider margin at the gutter, where the page curves away.
                content.style.left = Length.Percent(isLeft ? 9.5f : 12f);
                content.style.right = Length.Percent(isLeft ? 12f : 9.5f);
                root.style.transformOrigin = new TransformOrigin(Length.Percent(isLeft ? 100f : 0f), Length.Percent(50f));
                paper.image = isLeft ? a.leafLeft : a.leafRight;
                shown = -1;
            }

            public void SetVisible(bool visible) => root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

            /// <summary>Folds the leaf about the spine: width fraction and how much it is shaded.</summary>
            public void SetFold(float width, float shade)
            {
                root.style.scale = new Scale(new Vector3(Mathf.Max(0.001f, width), 1f, 1f));
                darken.style.backgroundColor = new Color(0.08f, 0.05f, 0.02f, shade);
            }

            public void Show(int index)
            {
                if (index == shown) return;
                shown = index;
                Build();
            }

            /// <summary>Rebuilds the text (the device in hand changed, so the key names did).</summary>
            public void Refresh()
            {
                if (shown >= 0) Build();
            }

            private void Build()
            {
                content.Clear();
                sized.Clear();
                divider = null;
                ManualSpread s = ManualContent.Spreads[shown];
                folio.text = "— " + (shown * 2 + (left ? 1 : 2)) + " —";
                if (!left)
                {
                    content.style.display = DisplayStyle.None;
                    plate.style.display = DisplayStyle.Flex;
                    plate.image = owner.assets != null ? owner.assets.Plate(s.Plate) : null;
                    fitting = 0;
                    ApplySize();
                    return;
                }

                plate.style.display = DisplayStyle.None;
                content.style.display = DisplayStyle.Flex;
                bool title = string.IsNullOrEmpty(s.Numeral);
                if (!title) Add(Text("CHAPTER " + s.Numeral, true, BodySize * 0.78f, InkSoft, TextAnchor.UpperCenter, 3f), 0.9f);
                Add(Text(s.Title, true, BodySize * (title ? 3.4f : 2.1f), Ink, TextAnchor.UpperCenter, title ? 1.5f : 0.5f), title ? 0.7f : 0.45f);
                Add(Text("<i>" + s.Subtitle + "</i>", false, BodySize * (title ? 1.2f : 0.98f), InkSoft, TextAnchor.UpperCenter, 0f), title ? 2.4f : 1.5f);
                for (int i = 0; i < s.Paragraphs.Length; i++)
                {
                    string indent = i == 0 ? string.Empty : "<line-indent=1.6em>";
                    Add(Text("<align=\"justified\">" + indent + owner.Rich(s.Paragraphs[i]) + "</align>", false, BodySize, Ink, TextAnchor.UpperLeft, 0f), 0.6f);
                }

                if (s.List.Length > 0)
                {
                    divider = new Image { image = owner.assets != null ? owner.assets.divider : null, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                    divider.style.alignSelf = Align.Center;
                    divider.style.width = Length.Percent(62f);
                    content.Add(divider);
                    for (int i = 0; i < s.List.Length; i++)
                    {
                        string number = title ? Roman(i + 1) + ".  " : (i + 1) + ".  ";
                        Label item = Text("<line-indent=-1.2em><margin-left=1.2em>" + number + owner.Rich(s.List[i]), false, BodySize * 0.96f, Ink, TextAnchor.UpperLeft, 0f);
                        if (title) item.RegisterCallback<PointerUpLinkTagEvent>(e => owner.FollowLink(e.linkID));
                        Add(item, 0.4f);
                    }
                }

                fitting = 6;
                ApplySize();
            }

            private Label Text(string text, bool bold, float size, Color color, TextAnchor align, float spacing)
            {
                var l = new Label(text) { enableRichText = true };
                l.style.whiteSpace = WhiteSpace.Normal;
                l.style.unityTextGenerator = TextGeneratorType.Standard;
                l.style.color = color;
                l.style.unityTextAlign = align;
                l.style.letterSpacing = spacing;
                // No theme padding or margin: a page's spacing is all in its own units of body type (ApplySize), so it
                // sets the same at any size (the theme's few fixed pixels per block pushed long pages into the folio).
                l.style.marginLeft = 0;
                l.style.marginRight = 0;
                l.style.marginTop = 0;
                l.style.paddingLeft = 0;
                l.style.paddingRight = 0;
                l.style.paddingTop = 0;
                l.style.paddingBottom = 0;
                l.pickingMode = text.Contains("<link") ? PickingMode.Position : PickingMode.Ignore;
                Font(l, bold);
                sized.Add((l, size));
                return l;
            }

            /// <summary>Adds a block with space after it, in line heights of the body text.</summary>
            private void Add(Label l, float spaceAfter)
            {
                l.userData = spaceAfter;
                content.Add(l);
            }

            private void Font(Label l, bool bold)
            {
                ManualAssets a = owner.assets;
                FontAsset f = a == null ? null : bold ? a.serifBold : a.serif;
                if (f != null) l.style.unityFontDefinition = new StyleFontDefinition(f);
            }

            /// <summary>Type sizes follow the book's height (and the page's fit), so a page sets the same on any screen.</summary>
            public void ApplySize()
            {
                float h = owner.bookHeight;
                if (h <= 0f) return;
                float k = shown >= 0 ? owner.fit[shown * 2 + (left ? 0 : 1)] : 1f;
                float body = h * BodySize * k;
                foreach ((Label label, float size) in sized)
                {
                    label.style.fontSize = h * size * k;
                    float after = label.userData is float f ? f : 0f;
                    label.style.marginBottom = body * 1.25f * after;
                }

                if (divider != null)
                {
                    divider.style.height = h * BodySize * 1.5f * k;
                    divider.style.marginTop = body * 0.5f;
                    divider.style.marginBottom = body * 0.9f;
                }

                folio.style.fontSize = h * 0.0145f;
            }

            /// <summary>Shrinks a page's type a step at a time until its text clears the folio (rarely needed: the
            /// layout scales with the book, so a page that fits once fits everywhere).</summary>
            public void TickFit()
            {
                if (fitting <= 0 || shown < 0 || !left || root.resolvedStyle.display == DisplayStyle.None) return;
                float pageH = root.layout.height, used = content.layout.height;
                if (pageH <= 0f || float.IsNaN(used) || used <= 0f) return;
                float room = pageH * (1f - 0.072f - 0.115f);
                int slot = shown * 2;
                if (used > room && owner.fit[slot] > 0.7f)
                {
                    owner.fit[slot] *= 0.96f;
                    ApplySize();
                    fitting = 6;
                    return;
                }

                fitting--;
            }
        }
    }
}
