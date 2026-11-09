using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace SubGame
{
    /// <summary>
    /// The thermal printer on a Company terminal (playtest pass C, UI-007). Print() renders the slip (VT323, ink on
    /// thermal paper) into a texture and feeds it out of the slot in stepper increments over about two seconds, with
    /// the stepper ticking. The slip hangs from the slot until the next print or 30 s, then tears off and drops.
    /// </summary>
    public sealed class ReceiptPrinter : MonoBehaviour
    {
        private static readonly Color Paper = new Color32(220, 213, 195, 255);
        private static readonly Color Ink = new Color32(42, 39, 36, 255);
        /// <summary>Danger printed on paper (UIResearch §8.6 RUST, 5.7:1 on PAPER): a line that starts with
        /// <see cref="Danger"/> prints in it, without the mark.</summary>
        private static readonly Color Rust = new Color32(142, 42, 28, 255);
        public const char Danger = '!';
        private const int PixelWidth = 340;
        private const float PaperWidth = 0.1f;

        [SerializeField] private Transform slot;

        private PanelSettings panel;
        private UIDocument doc;
        private VisualElement column;
        private GameObject current;
        private Coroutine feeding;

        public void Configure(Transform slotTransform) => slot = slotTransform;

        /// <summary>The text of the last slip printed, as printed (for the playtest bot).</summary>
        public string[] LastLines { get; private set; }

        public void Print(string[] lines)
        {
            var printed = new string[lines.Length];
            for (int i = 0; i < lines.Length; i++) printed[i] = lines[i].Length > 0 && lines[i][0] == Danger ? lines[i].Substring(1) : lines[i];
            LastLines = printed;
            if (slot == null) slot = transform;
            TearOffCurrent();
            if (feeding != null) StopCoroutine(feeding);
            feeding = StartCoroutine(Feed(lines));
        }

        /// <summary>Drops the hanging slip, once. (Milestone 1, pass 3: a slip torn off at the 30 s timeout stayed current,
        /// so a print in the 25 s before it was destroyed tore it off again; the second Rigidbody failed and the new slip
        /// never fed. The audit's own slip went missing that way when the audit closed 32 to 57 s after the audit-due
        /// notice.)</summary>
        private void TearOffCurrent()
        {
            if (current == null) return;
            TearOff(current);
            current = null;
        }

        private void EnsurePanel()
        {
            if (panel != null) return;
            UiRuntimeAssets assets = UiRuntimeAssets.Get();
            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.name = "Receipt Panel " + name;
            if (assets != null) panel.themeStyleSheet = assets.theme;
            panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            panel.clearColor = true;
            panel.colorClearValue = Paper;
            panel.SetScreenToPanelSpaceFunction(_ => new Vector2(float.NaN, float.NaN));
            // Built inactive: the document only runs while a slip is being printed, always with a target texture
            // (a panel without one would draw on the screen).
            var go = new GameObject("Receipt Panel");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            doc = go.AddComponent<UIDocument>();
            doc.panelSettings = panel;
        }

        private IEnumerator Feed(string[] lines)
        {
            EnsurePanel();
            const int lineH = 28;
            int pixelHeight = 18 + lines.Length * lineH + 30;
            var rt = new RenderTexture(PixelWidth, pixelHeight, 0, RenderTextureFormat.ARGB32) { name = "Receipt", useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            rt.Create();
            panel.targetTexture = rt;
            doc.gameObject.SetActive(true);
            VisualElement root = doc.rootVisualElement;
            root.Clear();
            root.style.backgroundColor = Paper;
            column = new VisualElement();
            column.style.paddingLeft = 14;
            column.style.paddingTop = 18;
            root.Add(column);
            foreach (string line in lines)
            {
                bool danger = line.Length > 0 && line[0] == Danger;
                var l = new Label(danger ? line.Substring(1) : line);
                UiFonts.Use(l, UiFonts.Terminal);
                l.style.fontSize = 26;
                l.style.height = lineH;
                l.style.color = danger ? Rust : Ink;
                l.style.whiteSpace = WhiteSpace.Pre;   // fixed-width text: keep every space
                l.style.unityTextAlign = TextAnchor.MiddleLeft;
                l.style.paddingLeft = 0;
                l.style.paddingTop = 0;
                l.style.paddingBottom = 0;
                l.style.marginTop = 0;
                l.style.marginBottom = 0;
                column.Add(l);
            }

            yield return null;
            yield return null;
            yield return null;
            // The slip's picture is final: stop the panel (the texture keeps it); the next print gets a new texture.
            doc.gameObject.SetActive(false);

            float length = PaperWidth * pixelHeight / PixelWidth;
            GameObject slip = BuildSlip(rt, out Mesh mesh, out Material mat);
            current = slip;
            const int steps = 14;
            for (int s = 1; s <= steps; s++)
            {
                SetExtension(mesh, length, s / (float)steps);
                AudioDirector.PlayOneShot(SfxId.UiHover, slot.position, 0.35f);
                yield return new WaitForSeconds(2f / steps);
            }

            feeding = null;
            yield return new WaitForSeconds(30f);
            if (current == slip) TearOffCurrent();
        }

        private GameObject BuildSlip(RenderTexture rt, out Mesh mesh, out Material mat)
        {
            var go = new GameObject("Receipt");
            go.transform.SetParent(slot, false);
            Bounds sb = slot.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.zero);
            go.transform.localPosition = sb.center + new Vector3(0f, 0f, 0.002f);
            // Hang straight down from the slot, leaning a little away from the printer face.
            Vector3 face = transform.forward;   // the kiosk root faces the player; the slot mesh carries no orientation
            face.y = 0f;
            face.Normalize();
            go.transform.rotation = Quaternion.AngleAxis(-8f, Vector3.Cross(Vector3.up, face)) * Quaternion.LookRotation(face, Vector3.up);
            mesh = new Mesh { name = "Receipt" };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            UiRuntimeAssets assets = UiRuntimeAssets.Get();
            mat = assets != null && assets.receiptMaterial != null ? new Material(assets.receiptMaterial) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.SetTexture("_BaseMap", rt);
            mat.mainTexture = rt;
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.AddComponent<SlipCleanup>().Init(rt, mat, mesh);
            return go;
        }

        /// <summary>The slip as fed so far: a quad from the slot down, showing the top part of the printed texture.</summary>
        private static void SetExtension(Mesh mesh, float length, float t)
        {
            float h = length * t, w = PaperWidth * 0.5f;
            mesh.Clear();
            mesh.vertices = new[] { new Vector3(-w, 0f, 0f), new Vector3(w, 0f, 0f), new Vector3(w, -h, 0f), new Vector3(-w, -h, 0f) };
            // Seen from the front (+Z toward the viewer) local +X is on the viewer's left: the text's left edge goes there.
            mesh.uv = new[] { new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f - t), new Vector2(1f, 1f - t) };
            mesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
        }

        private static void TearOff(GameObject slip)
        {
            if (slip == null) return;
            slip.transform.SetParent(null, true);
            MeshFilter mf = slip.GetComponent<MeshFilter>();
            var box = slip.AddComponent<BoxCollider>();
            if (mf != null && mf.sharedMesh != null)
            {
                Bounds b = mf.sharedMesh.bounds;
                box.center = b.center;
                box.size = new Vector3(Mathf.Max(0.01f, b.size.x), Mathf.Max(0.01f, b.size.y), 0.002f);
            }

            var rb = slip.AddComponent<Rigidbody>();
            rb.mass = 0.005f;
            rb.linearDamping = 4f;
            rb.angularDamping = 2f;
            rb.AddTorque(Random.insideUnitSphere * 0.0002f, ForceMode.Impulse);
            Destroy(slip, 25f);
        }

        private void OnDestroy()
        {
            if (panel != null) Destroy(panel);
        }

        /// <summary>Releases a slip's texture, material and mesh with it.</summary>
        private sealed class SlipCleanup : MonoBehaviour
        {
            private RenderTexture rt;
            private Material mat;
            private Mesh mesh;

            public void Init(RenderTexture texture, Material material, Mesh m)
            {
                rt = texture;
                mat = material;
                mesh = m;
            }

            private void OnDestroy()
            {
                if (rt != null) rt.Release();
                if (mat != null) Destroy(mat);
                if (mesh != null) Destroy(mesh);
            }
        }
    }
}
