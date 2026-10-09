using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// A Company CRT (playtest pass C): a text-mode screen in VT323 (40 x 16 on the station terminals, 28 x 9 on the
    /// helm's dash CRT), amber phosphor on ABYSS, drawn by a UI
    /// Toolkit panel into a render texture that the screen mesh shows through the CrtScreen shader (curved glass,
    /// scanlines, vignette; flicker and colour fringing are Comfort toggles). Pages type on row by row at 120 characters
    /// a second (rows in parallel, so a full page settles in about half a second); a blinking cursor marks where the
    /// machine waits; power-up draws a boot line that opens into the picture.
    /// </summary>
    public sealed class CrtDisplay : MonoBehaviour
    {
        private static readonly Color Abyss = new Color32(11, 15, 16, 255);
        private static readonly Color Phosphor = new Color32(255, 192, 122, 255);
        private static readonly Color Dim = new Color32(138, 130, 114, 255);
        private static readonly Color Ok = new Color32(127, 168, 138, 255);
        private static readonly Color Warn = new Color32(224, 160, 48, 255);
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int PowerId = Shader.PropertyToID("_Power");
        private static readonly int BootId = Shader.PropertyToID("_BootLine");
        private static readonly int ScanId = Shader.PropertyToID("_ScanCount");

        [SerializeField] private Renderer screen;
        [SerializeField] private Vector2Int resolution = new Vector2Int(1024, 860);
        [SerializeField] private int columns = CrtPage.Columns;
        [SerializeField] private int rowCount = CrtPage.Rows;
        [SerializeField] private float typeRate = 120f;
        [SerializeField] private bool startPowered = true;

        private RenderTexture rt;
        private PanelSettings panel;
        private UIDocument doc;
        private Label[] rows;
        private VisualElement underlay;
        private Material material;
        private string[] target;
        private CrtStyle[] styles;
        private float[] reveal;
        private int[] shown;
        private int cursorRow = -1;
        private bool cursorOn;
        private int fontSize, rowHeight;
        private bool[] largeRow, coveredRow;
        private float power, bootLine, powerTarget;
        private bool built;

        public Renderer Screen => screen;
        public RenderTexture Texture => rt;
        public Material Material => material;
        public bool Powered => powerTarget > 0.5f;
        public int RowCount => rowCount;
        public Vector2Int Resolution => resolution;

        /// <summary>A full-screen layer behind the text, for graphics drawn on the same tube (the helm's sonar scope).</summary>
        public VisualElement Underlay
        {
            get
            {
                Build();
                return underlay;
            }
        }

        public void Configure(Renderer screenRenderer, Vector2Int size, int textColumns = CrtPage.Columns, int textRows = CrtPage.Rows)
        {
            screen = screenRenderer;
            resolution = size;
            columns = textColumns;
            rowCount = Mathf.Clamp(textRows, 1, CrtPage.Rows);
        }

        private void Start()
        {
            Build();
            if (startPowered) PowerOn(false);
        }

        private void Build()
        {
            if (built) return;
            built = true;
            if (screen == null) screen = GetComponent<Renderer>();
            UiRuntimeAssets assets = UiRuntimeAssets.Get();
            rt = new RenderTexture(resolution.x, resolution.y, 0, RenderTextureFormat.ARGB32)
            {
                name = "CRT " + name,
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            rt.Create();

            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.name = "CRT Panel " + name;
            panel.targetTexture = rt;
            if (assets != null) panel.themeStyleSheet = assets.theme;
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.scale = 1f;
            panel.clearColor = true;
            panel.colorClearValue = Abyss;
            // The terminal maps the mouse onto rows itself; the panel takes no pointer input.
            panel.SetScreenToPanelSpaceFunction(_ => new Vector2(float.NaN, float.NaN));

            var go = new GameObject("CRT Panel");
            go.transform.SetParent(transform, false);
            doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
            VisualElement root = doc.rootVisualElement;
            root.style.backgroundColor = Abyss;
            root.style.justifyContent = Justify.Center;
            root.style.alignItems = Align.Center;
            underlay = new VisualElement { pickingMode = PickingMode.Ignore };
            underlay.style.position = Position.Absolute;
            underlay.style.left = 0;
            underlay.style.top = 0;
            underlay.style.width = resolution.x;
            underlay.style.height = resolution.y;
            root.Add(underlay);

            rowCount = Mathf.Clamp(rowCount, 1, CrtPage.Rows);
            target = new string[rowCount];
            styles = new CrtStyle[rowCount];
            reveal = new float[rowCount];
            shown = new int[rowCount];
            int rowH = Mathf.FloorToInt(resolution.y * 0.9f / rowCount);
            int font = Mathf.Min(rowH, Mathf.FloorToInt(resolution.x * 0.94f / (columns * 0.4f)));
            fontSize = font;
            rowHeight = rowH;
            largeRow = new bool[rowCount];
            coveredRow = new bool[rowCount];
            var grid = new VisualElement();
            grid.style.width = Mathf.CeilToInt(columns * 0.4f * font) + font;
            root.Add(grid);
            rows = new Label[rowCount];
            for (int i = 0; i < rows.Length; i++)
            {
                var l = new Label(string.Empty);
                UiFonts.Use(l, UiFonts.Terminal);
                l.style.fontSize = font;
                l.style.height = rowH;
                l.style.paddingLeft = font * 0.25f;
                l.style.paddingRight = font * 0.25f;
                l.style.paddingTop = 0;
                l.style.paddingBottom = 0;
                l.style.marginTop = 0;
                l.style.marginBottom = 0;
                l.style.unityTextAlign = TextAnchor.MiddleLeft;
                l.style.whiteSpace = WhiteSpace.Pre;   // fixed-width text: keep every space
                l.style.color = Phosphor;
                grid.Add(l);
                rows[i] = l;
                target[i] = string.Empty;
            }

            if (assets != null && assets.crtMaterial != null && screen != null)
            {
                material = new Material(assets.crtMaterial) { name = "CRT " + name };
                material.SetTexture(MainTexId, rt);
                material.SetFloat(ScanId, rowCount * 15f);
                material.SetFloat(PowerId, 0f);
                material.SetFloat(BootId, 0f);
                screen.sharedMaterial = material;
            }
        }

        /// <summary>Show a page. typeOn types every row on from its first character (rows in parallel, staggered).</summary>
        public void Show(CrtPage page, int selectedOption, bool typeOn)
        {
            Build();
            int selectedLine = selectedOption >= 0 && selectedOption < page.Options.Count ? page.Options[selectedOption].Line : -1;
            cursorRow = -1;
            for (int i = 0; i < rowCount; i++)
            {
                string text = i < page.Lines.Count ? page.Lines[i].text : string.Empty;
                CrtStyle style = i < page.Lines.Count ? page.Lines[i].style : CrtStyle.Normal;
                if (i == selectedLine)
                {
                    style = CrtStyle.Inverse;
                    text = ">" + (text.Length > 1 ? text.Substring(1) : string.Empty);
                }

                if (text.EndsWith("_"))
                {
                    cursorRow = i;
                    text = text.Substring(0, text.Length - 1);
                }

                // Double-size rows (CrtPage.AddLarge) are twice as wide and tall and cover the row below them.
                bool big = page.IsLarge(i), covered = i > 0 && page.IsLarge(i - 1);
                if (big != largeRow[i] || covered != coveredRow[i])
                {
                    largeRow[i] = big;
                    coveredRow[i] = covered;
                    int scale = big ? 2 : 1;
                    rows[i].style.fontSize = fontSize * scale;
                    rows[i].style.height = rowHeight * scale;
                    rows[i].style.paddingLeft = fontSize * 0.25f * scale;
                    rows[i].style.display = covered ? DisplayStyle.None : DisplayStyle.Flex;
                }

                bool changed = text != target[i];
                target[i] = text;
                // Changed rows type on (or appear at once); unchanged rows carry on typing where they were.
                if (typeOn && changed) reveal[i] = -i * 1.6f;
                else if (changed) reveal[i] = text.Length;
                if (styles[i] != style || changed)
                {
                    styles[i] = style;
                    ApplyStyle(rows[i], style);
                }

                shown[i] = -1;
            }
        }

        private static void ApplyStyle(Label l, CrtStyle style)
        {
            l.style.backgroundColor = style == CrtStyle.Inverse ? Phosphor : new Color(0f, 0f, 0f, 0f);
            l.style.color = style switch
            {
                CrtStyle.Inverse => Abyss,
                CrtStyle.Dim => Dim,
                CrtStyle.Ok => Ok,
                CrtStyle.Warn => Warn,
                _ => Phosphor,
            };
        }

        public void PowerOn(bool boot)
        {
            Build();
            powerTarget = 1f;
            if (!boot) bootLine = 1f;
            if (!boot) power = 1f;
        }

        public void PowerOff()
        {
            powerTarget = 0f;
        }

        /// <summary>The text row under a point on the screen quad (UV 0..1, v up), or -1 outside the text grid.</summary>
        public int RowAt(Vector2 uv)
        {
            float top = 0.05f, bottom = 0.95f;
            float t = (1f - uv.y - top) / (bottom - top);
            if (t < 0f || t >= 1f) return -1;
            return Mathf.Clamp(Mathf.FloorToInt(t * rowCount), 0, rowCount - 1);
        }

        private void Update()
        {
            if (!built) return;
            float dt = Time.unscaledDeltaTime;
            for (int i = 0; i < rowCount; i++)
            {
                string t = target[i];
                if (reveal[i] < t.Length) reveal[i] += typeRate * dt;
                int n = Mathf.Clamp(Mathf.FloorToInt(reveal[i]), 0, t.Length);
                bool cursorHere = i == cursorRow && n >= t.Length;
                int key = n + (cursorHere && cursorOn ? 100000 : 0);
                if (key != shown[i])
                {
                    shown[i] = key;
                    rows[i].text = (n >= t.Length ? t : t.Substring(0, n)) + (cursorHere && cursorOn ? "_" : string.Empty);
                }
            }

            bool blink = Mathf.Repeat(Time.unscaledTime, 1f) < 0.5f;
            if (blink != cursorOn && cursorRow >= 0)
            {
                cursorOn = blink;
                shown[cursorRow] = -1;
            }

            // Boot: the picture opens from a line over ~0.35 s; power-off collapses it.
            if (material != null)
            {
                if (powerTarget > 0.5f)
                {
                    power = Mathf.MoveTowards(power, 1f, dt / 0.12f);
                    if (power >= 1f) bootLine = Mathf.MoveTowards(bootLine, 1f, dt / 0.35f);
                }
                else
                {
                    bootLine = Mathf.MoveTowards(bootLine, 0f, dt / 0.15f);
                    if (bootLine <= 0f) power = Mathf.MoveTowards(power, 0f, dt / 0.2f);
                }

                material.SetFloat(PowerId, power);
                material.SetFloat(BootId, bootLine);
            }
        }

        private void OnDestroy()
        {
            if (rt != null) rt.Release();
            if (panel != null) Destroy(panel);
            if (material != null) Destroy(material);
        }
    }
}
