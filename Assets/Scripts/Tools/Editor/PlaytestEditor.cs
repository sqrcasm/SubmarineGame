using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SubGame.EditorTools
{
    /// <summary>
    /// PLAYTEST DIAGNOSTIC TOOL (2026-10 playtest pass). Editor helpers the agent calls through the AgentBridge:
    /// fixed Game view resolutions for comparable screenshots, and physics queries for "why is the player stuck here".
    /// </summary>
    public static class PlaytestEditor
    {
        public static string SetGameViewResolution(int width, int height)
        {
            PlayModeWindow.SetViewType(PlayModeWindow.PlayModeViewTypes.GameView);
            PlayModeWindow.SetCustomRenderingResolution((uint)width, (uint)height, $"Playtest {width}x{height}");
            PlayModeWindow.GetRenderingResolution(out uint w, out uint h);
            return $"game view {w}x{h}";
        }

        /// <summary>Lists colliders overlapping a sphere (world space), including triggers.</summary>
        public static string Overlap(float x, float y, float z, float radius)
        {
            Collider[] hits = Physics.OverlapSphere(new Vector3(x, y, z), radius, ~0, QueryTriggerInteraction.Collide);
            var sb = new StringBuilder();
            foreach (Collider c in hits.OrderBy(c => c.name))
            {
                sb.Append(Path(c.transform)).Append(" [").Append(c.GetType().Name).Append(", layer ").Append(LayerMask.LayerToName(c.gameObject.layer))
                    .Append(c.isTrigger ? ", trigger" : string.Empty).Append(c.enabled ? string.Empty : ", DISABLED").Append("] bounds ")
                    .Append(c.bounds.min.ToString("F2")).Append("..").Append(c.bounds.max.ToString("F2")).Append('\n');
            }

            return hits.Length + " hits\n" + sb;
        }

        /// <summary>Raycast (world space) and report what it hits.</summary>
        public static string Ray(float x, float y, float z, float dx, float dy, float dz, float distance)
        {
            RaycastHit[] hits = Physics.RaycastAll(new Vector3(x, y, z), new Vector3(dx, dy, dz).normalized, distance, ~0, QueryTriggerInteraction.Collide);
            return string.Join("\n", hits.OrderBy(h => h.distance).Select(h => $"{h.distance:0.00} m: {Path(h.collider.transform)} [{LayerMask.LayerToName(h.collider.gameObject.layer)}{(h.collider.isTrigger ? ", trigger" : "")}] at {h.point.ToString("F2")} n {h.normal.ToString("F2")}"));
        }

        public static string Path(Transform t)
        {
            string p = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }

            return p;
        }
    
        /// <summary>
        /// Edit-mode close-up: renders the open scene from a temporary camera at (px,py,pz) looking at (tx,ty,tz) into
        /// Docs/Playtest/Screenshots/{folder}/{name}.png (1600x900, 60 deg FOV). Used to verify static-scan findings.
        /// </summary>
        public static string ShotAt(string folder, string name, float px, float py, float pz, float tx, float ty, float tz, float fov)
        {
            var go = new GameObject("PlaytestShotCam") { hideFlags = HideFlags.HideAndDontSave };
            bool asyncShaders = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;   // no cyan placeholders for variants still compiling
            try
            {
                var cam = go.AddComponent<Camera>();
                go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = true;
                cam.fieldOfView = fov;
                cam.nearClipPlane = 0.02f;
                cam.farClipPlane = 600f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.02f, 0.05f, 0.07f);
                go.transform.position = new Vector3(px, py, pz);
                go.transform.rotation = Quaternion.LookRotation(new Vector3(tx, ty, tz) - go.transform.position, Vector3.up);
                const int w = 1600, h = 900;
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                cam.targetTexture = null;
                string dir = System.IO.Path.Combine("Docs", "Playtest", "Screenshots", folder);
                System.IO.Directory.CreateDirectory(dir);
                string file = System.IO.Path.Combine(dir, name + ".jpg");
                System.IO.File.WriteAllBytes(file, tex.EncodeToJPG(90));
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
                return file;
            }
            finally
            {
                Object.DestroyImmediate(go);
                ShaderUtil.allowAsyncCompilation = asyncShaders;
            }
        }

        /// <summary>
        /// <see cref="ShotAt"/> under a temporary work light: a grey ambient and a directional light down the view, so
        /// geometry far from any scene light (the chapel, 100 m down) can be checked in edit mode. Not the game's look.
        /// </summary>
        public static string ShotLitAt(string folder, string name, float px, float py, float pz, float tx, float ty, float tz, float fov)
        {
            Color ambient = RenderSettings.ambientLight;
            UnityEngine.Rendering.AmbientMode mode = RenderSettings.ambientMode;
            var lightGo = new GameObject("PlaytestWorkLight") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.45f, 0.47f, 0.5f);
                var l = lightGo.AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.1f;
                l.shadows = LightShadows.Soft;
                lightGo.transform.rotation = Quaternion.LookRotation(new Vector3(tx - px, ty - py - 12f, tz - pz).normalized + new Vector3(0.3f, 0f, 0.2f));
                return ShotAt(folder, name, px, py, pz, tx, ty, tz, fov);
            }
            finally
            {
                Object.DestroyImmediate(lightGo);
                RenderSettings.ambientLight = ambient;
                RenderSettings.ambientMode = mode;
            }
        }

        /// <summary>World-space vertices and UVs of the meshes whose path contains the filter, with each object's axes and
        /// lossy scale: tells which way a screen's U runs for a viewer.</summary>
        public static string UvProbe(string filter)
        {
            var sb = new StringBuilder();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!Path(mf.transform).Contains(filter) || mf.sharedMesh == null) continue;
                    Transform t = mf.transform;
                    Mesh m = mf.sharedMesh;
                    sb.AppendLine($"{Path(t)} scale={t.lossyScale:F2} right={t.right:F2} up={t.up:F2} fwd={t.forward:F2} readable={m.isReadable}");
                    if (m.vertexCount > 8) continue;
                    Vector3[] v = m.vertices;
                    Vector2[] uv = m.uv;
                    Vector3[] n = m.normals;
                    for (int i = 0; i < v.Length; i++)
                        sb.AppendLine($"   v{i} world={t.TransformPoint(v[i]):F3} uv={(i < uv.Length ? uv[i] : Vector2.zero):F2} n={(i < n.Length ? t.TransformDirection(n[i]) : Vector3.zero):F2}");
                }
            }

            return sb.ToString();
        }

        /// <summary>Moves a named object in the open scene and saves it (small layout fixes without a scene rebuild).</summary>
        public static string MoveObject(string name, float x, float y, float z)
        {
            GameObject go = GameObject.Find(name);
            if (go == null) return "not found: " + name;
            go.transform.position = new Vector3(x, y, z);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(go.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(go.scene);
            return name + " -> " + go.transform.position;
        }

        /// <summary>Sets a string PlayerPref (e.g. subgame.herotag for the hero shots' file suffix).</summary>
        public static string SetPref(string key, string value)
        {
            PlayerPrefs.SetString(key, value);
            PlayerPrefs.Save();
            return key + "=" + value;
        }

        /// <summary>A material's shader, enabled keywords and a few key properties (by asset name in Assets/Art/Materials).</summary>
        public static string MatInfo(string name)
        {
            Material m = ArtImportPostprocessor.LoadLibraryMaterial(name);
            if (m == null) return "no material " + name;
            string kws = string.Join(",", m.enabledKeywords.Select(k => k.name));
            return $"{m.name} shader={m.shader.name} keywords=[{kws}] shaderKeywords=[{string.Join(",", m.shaderKeywords)}] " +
                   $"isEmission={m.IsKeywordEnabled("_EMISSION")} emission={m.GetColor("_EmissionColor")} emap={m.GetTexture("_EmissionMap")} gi={m.globalIlluminationFlags}";
        }

        /// <summary>Components on every transform of an asset (e.g. whether an FBX import made an LODGroup).</summary>
        public static string AssetComponents(string assetPath)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (go == null) return "no asset " + assetPath;
            var sb = new StringBuilder();
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                string comps = string.Join(",", t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name));
                sb.AppendLine(Path(t) + " [" + comps + "]");
                if (t.TryGetComponent(out LODGroup g))
                    sb.AppendLine("  LODs: " + string.Join(" | ", g.GetLODs().Select(l => $"{l.screenRelativeTransitionHeight:0.###}:{l.renderers.Length}")));
            }

            return sb.ToString();
        }

        /// <summary>Key settings of every light whose path contains the filter (which light paints what).</summary>
        public static string Lights(string filter)
        {
            var sb = new StringBuilder();
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
            {
                if (!Path(l.transform).Contains(filter)) continue;
                sb.AppendLine($"{Path(l.transform)} {l.type} {l.lightmapBakeType} int={l.intensity:0.##} col={l.color} range={l.range:0.#} " +
                              $"angle={l.spotAngle:0} shadows={l.shadows} mask={l.cullingMask} layers={l.renderingLayerMask} " +
                              $"cookie={(l.cookie != null ? l.cookie.name : "-")} pos={l.transform.position:F1} rot={l.transform.eulerAngles:F0} on={l.isActiveAndEnabled}");
            }

            return sb.ToString();
        }

        /// <summary>Lists the open scene's hierarchy down to a depth, with child counts and components.</summary>
        public static string Hierarchy(int depth, string filter)
        {
            var sb = new StringBuilder();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            foreach (GameObject root in scene.GetRootGameObjects()) Dump(root.transform, 0, depth, filter, sb);
            return sb.ToString();
        }

        private static void Dump(Transform t, int level, int depth, string filter, StringBuilder sb)
        {
            if (level > depth) return;
            string comps = string.Join(",", t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name));
            if (string.IsNullOrEmpty(filter) || filter == "*" || Path(t).Contains(filter))
                sb.Append(new string(' ', level * 2)).Append(t.name).Append(" [").Append(t.childCount).Append("] ").Append(comps)
                  .Append(" @").Append(t.position.ToString("F2")).AppendLine();
            foreach (Transform c in t) Dump(c, level + 1, depth, filter, sb);
        }
    }
}
