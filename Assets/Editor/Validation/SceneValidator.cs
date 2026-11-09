using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame.EditorTools.Validation
{
    /// <summary>
    /// Static scan of the open scene (added by the 2026-10 playtest pass, kept as a regression tool).
    /// Flags: floating objects and floating mesh islands, heavy interpenetration, door/hatch fit (closed gaps, hinge
    /// position, open-state clipping), collider problems, pink/Built-in materials, missing scripts and references,
    /// odd scale, off-grid kit pieces and the light setup. Writes Docs/Playtest/Logs/static_scan.md and returns a summary.
    /// Run: menu SubGame/Validation/Scan Open Scene, or the AgentBridge: exec SubGame.EditorTools.Validation.SceneValidator.Run
    /// </summary>
    public static class SceneValidator
    {
        private const float ContactEpsilon = 0.02f;     // a prop counts as supported if anything is within 2 cm
        private const float IslandEpsilon = 0.006f;     // mesh islands closer than 6 mm count as touching
        private const string ReportPath = "Docs/Playtest/Logs/static_scan.md";

        public class Finding
        {
            public string Check;
            public string Severity;
            public string Path;
            public string Detail;
        }

        private static readonly List<Finding> Findings = new List<Finding>();

        [MenuItem("SubGame/Validation/Scan Open Scene")]
        public static void RunMenu()
        {
            Debug.Log(Run());
        }

        public static string Run()
        {
            Findings.Clear();
            var active = EditorSceneManager.GetActiveScene();
            bool wasDirty = active.isDirty;
            var temp = new List<Component>();
            try
            {
                AddTemporaryColliders(temp);
                Physics.SyncTransforms();
                CheckFloatingObjects();
                CheckFloatingIslands();
                CheckInterpenetration();
                CheckDoors();
            }
            finally
            {
                foreach (Component c in temp)
                {
                    if (c != null) UnityEngine.Object.DestroyImmediate(c);
                }

                Physics.SyncTransforms();
            }

            CheckColliders();
            CheckMaterials();
            CheckScripts();
            CheckScale();
            CheckLights();
            string summary = WriteReport();
            // The temporary colliders dirtied the scene; reload it from disk when it was clean before the scan.
            if (!wasDirty && !Application.isPlaying && !string.IsNullOrEmpty(active.path)) EditorSceneManager.OpenScene(active.path, OpenSceneMode.Single);
            return summary;
        }

        public static List<Finding> RunAndGetFindings()
        {
            Run();
            return new List<Finding>(Findings);
        }

        private static void Add(string check, string severity, GameObject go, string detail)
        {
            Findings.Add(new Finding { Check = check, Severity = severity, Path = go != null ? PathOf(go.transform) : "-", Detail = detail });
        }

        public static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            while (t.parent != null)
            {
                t = t.parent;
                sb.Insert(0, t.name + "/");
            }

            return sb.ToString();
        }

        // ------------------------------------------------------------------ helpers

        private static IEnumerable<GameObject> SceneRoots()
        {
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                var scene = EditorSceneManager.GetSceneAt(i);
                if (!scene.isLoaded) continue;
                foreach (GameObject root in scene.GetRootGameObjects()) yield return root;
            }
        }

        private static IEnumerable<T> All<T>() where T : Component
        {
            foreach (GameObject root in SceneRoots())
            {
                foreach (T c in root.GetComponentsInChildren<T>(true)) yield return c;
            }
        }

        /// <summary>Objects that are not static set dressing: FX, water, UI, terrain, the camera rig, particle systems.</summary>
        /// <summary>Open-water markers built from kit parts (the route lights' masts): they stand along a line across the
        /// seabed, not on the station's 0.5 m grid, and have no collider by design (DecisionLog D-69). The floating checks
        /// still apply: they must stand in the silt.</summary>
        private static bool IsOpenWaterMarker(Transform t) => t.GetComponentInParent<RouteLights>(true) != null;

        private static bool IsIgnoredRenderer(Renderer r)
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || r is SkinnedMeshRenderer) return true;
            if (!r.enabled || !r.gameObject.activeInHierarchy) return true;
            string path = PathOf(r.transform);
            string n = r.name;
            if (n.StartsWith("Water", StringComparison.Ordinal) || n.StartsWith("FX_", StringComparison.Ordinal) || n.Contains("Beam") || n.Contains("Shaft")
                || n.Contains("GodRay") || n.Contains("Cone") || n.Contains("Bio") || n.Contains("Leviathan") || n.Contains("Waterline") || n.Contains("Snow"))
                return true;
            if (path.Contains("Seabed/") || path.Contains("/Seabed") || path.Contains("Environment/") || path.Contains("FX/")) return true;
            if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Shader Graphs/SG_")) return true;
            return false;
        }

        private static void AddTemporaryColliders(List<Component> temp)
        {
            // Every visible mesh gets a temporary mesh collider so contact can be tested against the visible surface,
            // not just against the gameplay colliders (which are often simplified boxes).
            foreach (MeshRenderer r in All<MeshRenderer>())
            {
                if (IsIgnoredRenderer(r)) continue;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.hideFlags = HideFlags.DontSave;
                temp.Add(mc);
            }
        }

        private static Transform AssemblyRoot(Transform t)
        {
            // The "prefab-like" root of a placed asset: the topmost ancestor below a grouping node (Station/Props/X).
            Transform cur = t;
            while (cur.parent != null && cur.parent.parent != null && cur.parent.parent.parent != null) cur = cur.parent;
            return cur;
        }

        // ------------------------------------------------------------------ floating objects

        private static void CheckFloatingObjects()
        {
            int scanned = 0;
            foreach (MeshRenderer r in All<MeshRenderer>())
            {
                if (IsIgnoredRenderer(r)) continue;
                Bounds b = r.bounds;
                if (b.size.magnitude < 0.01f) continue;
                scanned++;
                // Anything (other than itself) within 2 cm of the renderer's visible surface?
                Collider own = r.GetComponent<MeshCollider>();
                Collider[] near = Physics.OverlapBox(b.center, b.extents + Vector3.one * ContactEpsilon, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                bool touching = false;
                foreach (Collider c in near)
                {
                    if (c == own || c.transform == r.transform) continue;
                    if (c.isTrigger) continue;
                    // Exact distance between the two shapes: use ClosestPoint on the other collider from points of this one.
                    if (Distance(r, own, c) <= ContactEpsilon)
                    {
                        touching = true;
                        break;
                    }
                }

                if (touching) continue;
                // Gap straight down to whatever is below.
                float gap = float.PositiveInfinity;
                if (Physics.Raycast(new Vector3(b.center.x, b.min.y + 0.001f, b.center.z), Vector3.down, out RaycastHit hit, 50f, ~0, QueryTriggerInteraction.Ignore))
                    gap = hit.distance;
                string below = hit.collider != null ? PathOf(hit.collider.transform) : "nothing";
                Add("Floating object", gap > 0.25f ? "MAJOR" : "MINOR", r.gameObject,
                    $"touches nothing within {ContactEpsilon * 100:0} cm; bounds {Fmt(b.min)}..{Fmt(b.max)}; gap below {(float.IsInfinity(gap) ? "inf" : gap.ToString("0.00"))} m to {below}");
            }

            Add("Info", "INFO", null, $"floating-object scan covered {scanned} renderers");
        }

        private static float Distance(Renderer r, Collider own, Collider other)
        {
            if (own == null) return 0f;
            // Approximate: for the corners and face centres of this renderer's bounds, project onto both shapes.
            Bounds b = r.bounds;
            float best = float.PositiveInfinity;
            Vector3 c = b.center, e = b.extents;
            for (int i = 0; i < 27; i++)
            {
                Vector3 p = c + Vector3.Scale(e, new Vector3(i % 3 - 1, (i / 3) % 3 - 1, i / 9 - 1));
                Vector3 onOther = SafeClosest(other, p);
                Vector3 onOwn = SafeClosest(own, onOther);
                best = Mathf.Min(best, Vector3.Distance(onOwn, onOther));
                if (best <= ContactEpsilon) return best;
            }

            // Fallback for thin shapes: penetration test.
            if (Physics.ComputePenetration(own, own.transform.position, own.transform.rotation, other, other.transform.position, other.transform.rotation, out _, out _))
                return 0f;
            return best;
        }

        private static Vector3 SafeClosest(Collider c, Vector3 p)
        {
            if (c is MeshCollider mc && !mc.convex)
            {
                // ClosestPoint does not support non-convex mesh colliders: approximate with a short raycast toward the bounds.
                Vector3 dir = c.bounds.ClosestPoint(p) - p;
                if (dir.sqrMagnitude < 1e-8f) return p;
                if (c.Raycast(new Ray(p - dir.normalized * 0.05f, dir.normalized), out RaycastHit hit, dir.magnitude + 0.5f)) return hit.point;
                return c.bounds.ClosestPoint(p);
            }

            return c.ClosestPoint(p);
        }

        // ------------------------------------------------------------------ floating islands inside one mesh

        private static void CheckFloatingIslands()
        {
            var seen = new HashSet<Mesh>();
            foreach (MeshRenderer r in All<MeshRenderer>())
            {
                if (IsIgnoredRenderer(r)) continue;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !seen.Add(mf.sharedMesh)) continue;
                Mesh m = mf.sharedMesh;
                if (m.vertexCount > 60000) continue;
                List<Bounds> islands = Islands(m);
                if (islands.Count < 2 || islands.Count > 4000) continue;
                for (int i = 0; i < islands.Count; i++)
                {
                    Bounds a = islands[i];
                    a.Expand(IslandEpsilon * 2f);
                    bool touches = false;
                    for (int j = 0; j < islands.Count && !touches; j++)
                    {
                        if (i != j && a.Intersects(islands[j])) touches = true;
                    }

                    if (touches) continue;
                    Vector3 worldCenter = r.transform.TransformPoint(islands[i].center);
                    // A floating island can still rest against another object in the scene (a sign on a wall).
                    Collider[] near = Physics.OverlapBox(worldCenter, Vector3.Scale(islands[i].extents, Abs(r.transform.lossyScale)) + Vector3.one * 0.02f, r.transform.rotation, ~0, QueryTriggerInteraction.Ignore);
                    bool external = near.Any(c => c.transform != r.transform);
                    Add("Floating mesh island", external ? "MINOR" : "MAJOR", r.gameObject,
                        $"mesh '{m.name}': island {i} of {islands.Count} (local centre {Fmt(islands[i].center)}, size {Fmt(islands[i].size)}) touches no other part of the mesh{(external ? " (but touches another object)" : "")}");
                }
            }
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>Connected components by shared (welded) vertex positions; returns local-space bounds of each.</summary>
        public static List<Bounds> Islands(Mesh m)
        {
            Vector3[] v = m.vertices;
            int[] tris = m.triangles;
            var parent = new int[v.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] = parent[parent[x]];
                    x = parent[x];
                }

                return x;
            }

            void Union(int a, int b)
            {
                a = Find(a);
                b = Find(b);
                if (a != b) parent[a] = b;
            }

            // Weld by quantised position (1 mm).
            var weld = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var key = new Vector3Int(Mathf.RoundToInt(v[i].x * 1000f), Mathf.RoundToInt(v[i].y * 1000f), Mathf.RoundToInt(v[i].z * 1000f));
                if (weld.TryGetValue(key, out int other)) Union(i, other);
                else weld[key] = i;
            }

            for (int t = 0; t < tris.Length; t += 3)
            {
                Union(tris[t], tris[t + 1]);
                Union(tris[t], tris[t + 2]);
            }

            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                int root = Find(i);
                if (bounds.TryGetValue(root, out Bounds b))
                {
                    b.Encapsulate(v[i]);
                    bounds[root] = b;
                }
                else
                {
                    bounds[root] = new Bounds(v[i], Vector3.zero);
                }
            }

            return bounds.Values.ToList();
        }

        // ------------------------------------------------------------------ interpenetration (props inside walls / each other)

        private static void CheckInterpenetration()
        {
            var colliders = All<Collider>().Where(c => c.enabled && !c.isTrigger && c.gameObject.activeInHierarchy).ToList();
            var reported = new HashSet<string>();
            foreach (Collider a in colliders)
            {
                if (a is TerrainCollider) continue;
                Transform rootA = AssemblyRoot(a.transform);
                string pa = PathOf(rootA);
                if (pa.Contains("Seabed")) continue;
                Collider[] near = Physics.OverlapBox(a.bounds.center, a.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                foreach (Collider b in near)
                {
                    if (b == a || b.isTrigger) continue;
                    Transform rootB = AssemblyRoot(b.transform);
                    if (rootA == rootB) continue;
                    if (b.transform.IsChildOf(a.transform) || a.transform.IsChildOf(b.transform)) continue;
                    string key = string.CompareOrdinal(pa, PathOf(rootB)) < 0 ? pa + "|" + PathOf(rootB) : PathOf(rootB) + "|" + pa;
                    if (reported.Contains(key)) continue;
                    bool aConvexOk = !(a is MeshCollider ma) || ma.convex;
                    bool bConvexOk = !(b is MeshCollider mb) || mb.convex;
                    if (!aConvexOk && !bConvexOk) continue; // PhysX cannot compute concave-concave penetration
                    if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation, b, b.transform.position, b.transform.rotation, out Vector3 dir, out float depth)
                        && depth > 0.08f)
                    {
                        reported.Add(key);
                        bool structural = (pa.Contains("Hangar") || pa.Contains("Structure")) && (PathOf(rootB).Contains("Hangar") || PathOf(rootB).Contains("Structure"));
                        if (structural) continue; // modular kit pieces overlap at seams by design
                        Add("Interpenetration", depth > 0.25f ? "MAJOR" : "MINOR", a.gameObject,
                            $"overlaps '{PathOf(b.transform)}' by {depth:0.00} m (direction {Fmt(dir)})");
                    }
                }
            }
        }

        // ------------------------------------------------------------------ doors

        public const string SubPrefabPath = "Assets/Prefabs/Submarine/Sub_Explorer.prefab";

        private static void CheckDoors()
        {
            List<SubDoor> doors = All<SubDoor>().ToList();
            GameObject temp = null;
            try
            {
                if (doors.Count == 0)
                {
                    // The sub is spawned by the network at runtime: check the real prefab far away from the station.
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SubPrefabPath);
                    if (prefab != null)
                    {
                        temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        temp.hideFlags = HideFlags.DontSave;
                        temp.transform.position = new Vector3(0f, -3000f, 0f);
                        foreach (MeshRenderer r in temp.GetComponentsInChildren<MeshRenderer>())
                        {
                            MeshFilter mf = r.GetComponent<MeshFilter>();
                            if (mf == null || mf.sharedMesh == null || r.GetComponent<MeshCollider>() != null) continue;
                            var mc = r.gameObject.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                        }

                        Physics.SyncTransforms();
                        doors = temp.GetComponentsInChildren<SubDoor>(true).ToList();
                    }
                }

                foreach (SubDoor door in doors)
                {
                    var so = new SerializedObject(door);
                    SubDoor.Motion motion = (SubDoor.Motion)so.FindProperty("motion").enumValueIndex;
                    Vector3 axis = so.FindProperty("axis").vector3Value;
                    float amount = so.FindProperty("openAmount").floatValue;
                    CheckDoorFit(door.gameObject);
                    CheckDoor(door.gameObject, motion == SubDoor.Motion.Rotate, axis, amount);
                }
            }
            finally
            {
                if (temp != null) UnityEngine.Object.DestroyImmediate(temp);
                Physics.SyncTransforms();
            }

            // Station bulkhead doors (static set dressing, sealed).
            foreach (Transform t in All<Transform>().Where(t => t.name.StartsWith("SM_Kit_BulkheadDoor", StringComparison.Ordinal)))
            {
                CheckDoorFit(t.gameObject);
                CheckDoor(t.gameObject, true, Vector3.up, 0f);
            }
        }

        /// <summary>
        /// Closed fit of a door leaf in its frame: for points along each edge of the leaf, march outward (and inward)
        /// in 5 mm steps casting rays across the door plane, and find where the surrounding frame/wall starts.
        /// Positive = visible gap between leaf and frame, negative = the frame overlaps the leaf.
        /// </summary>
        public static Dictionary<string, float> CheckDoorFit(GameObject leaf)
        {
            var result = new Dictionary<string, float>();
            Renderer[] rs = leaf.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return result;
            Bounds lb = LocalBounds(leaf.transform, rs);
            Vector3 s = lb.size;
            int nAxis = s.x <= s.y && s.x <= s.z ? 0 : s.y <= s.z ? 1 : 2;
            int uAxis = nAxis == 0 ? 2 : 0, vAxis = nAxis == 1 ? 2 : 1;
            Vector3 Ax(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
            Transform t = leaf.transform;
            Vector3 nW = t.TransformDirection(Ax(nAxis)).normalized;
            float thick = s[nAxis];
            var leafColliders = new HashSet<Collider>(leaf.GetComponentsInChildren<Collider>(true));
            string[] sideNames = { "-U", "+U", "-V", "+V" };
            var sb = new StringBuilder();
            for (int side = 0; side < 4; side++)
            {
                int along = side < 2 ? vAxis : uAxis;     // the edge runs along this axis
                int across = side < 2 ? uAxis : vAxis;    // we march along this axis
                float sign = side % 2 == 0 ? -1f : 1f;
                var gaps = new List<float>();
                for (int k = 1; k <= 7; k++)
                {
                    float f = -0.5f + k / 8f;
                    Vector3 edge = lb.center;
                    edge[along] += f * s[along] * 0.9f;
                    edge[across] = lb.center[across] + sign * s[across] * 0.5f;
                    float found = float.NaN;
                    for (int step = -20; step <= 30; step++)
                    {
                        float off = step * 0.005f;
                        Vector3 pLocal = edge;
                        pLocal[across] += sign * off;
                        Vector3 pW = t.TransformPoint(pLocal);
                        float reach = thick * 0.5f + 0.35f;
                        bool frame = HitsNonLeaf(pW - nW * reach, nW, reach * 2f, leafColliders);
                        if (frame)
                        {
                            found = off;
                            break;
                        }
                    }

                    if (!float.IsNaN(found)) gaps.Add(found);
                }

                if (gaps.Count == 0)
                {
                    result[sideNames[side]] = float.PositiveInfinity;
                    sb.Append(sideNames[side]).Append(": no frame within 15 cm; ");
                    continue;
                }

                gaps.Sort();
                float median = gaps[gaps.Count / 2];
                result[sideNames[side]] = median;
                sb.Append(sideNames[side]).Append(median >= 0 ? $": gap {median * 100f:0.0} cm; " : $": overlap {-median * 100f:0.0} cm; ");
            }

            float maxGap = result.Values.Where(v => !float.IsInfinity(v)).DefaultIfEmpty(0f).Max();
            bool open = result.Values.Any(float.IsInfinity);
            float asym = 0f;
            // Off-centre only matters when it opens a gap on one side; a leaf that overlaps its frame everywhere is sealed.
            if (result.TryGetValue("-U", out float a) && result.TryGetValue("+U", out float b) && !float.IsInfinity(a) && !float.IsInfinity(b) && Mathf.Max(a, b) > 0.01f)
                asym = Mathf.Abs(a - b);
            string sev = open || maxGap > 0.03f || asym > 0.04f ? "MAJOR" : maxGap > 0.01f || asym > 0.02f ? "MINOR" : "OK";
            Add("Door fit", sev == "OK" ? "INFO" : sev, leaf, $"leaf {s.x:0.00}x{s.y:0.00}x{s.z:0.00} m; {sb}{(asym > 0.02f ? $"off-centre by {asym * 50f:0.0} cm" : string.Empty)}");
            return result;
        }

        private static bool HitsNonLeaf(Vector3 origin, Vector3 dir, float distance, HashSet<Collider> leaf)
        {
            foreach (RaycastHit h in Physics.RaycastAll(origin, dir, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!leaf.Contains(h.collider)) return true;
            }

            // Rays starting inside a mesh don't hit its back faces: try the other way too.
            foreach (RaycastHit h in Physics.RaycastAll(origin + dir * distance, -dir, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!leaf.Contains(h.collider)) return true;
            }

            return false;
        }

        private static void CheckDoor(GameObject leaf, bool rotate, Vector3 axisParentSpace, float openAmount)
        {
            Renderer[] rs = leaf.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0)
            {
                Add("Door", "MAJOR", leaf, "door has no renderer");
                return;
            }

            Bounds lb = LocalBounds(leaf.transform, rs);
            // Hinge: the pivot (transform origin) should lie on an edge of the leaf, perpendicular to the hinge axis.
            if (rotate)
            {
                Vector3 axisLocal = Quaternion.Inverse(leaf.transform.localRotation) * axisParentSpace.normalized;
                // Distance from the pivot to the nearest leaf edge measured along the leaf's width (the axis that is
                // neither the hinge axis nor the leaf's thin normal); wheels and handles make the bounds thick.
                Vector3 sz = lb.size;
                int nIdx = sz.x <= sz.y && sz.x <= sz.z ? 0 : sz.y <= sz.z ? 1 : 2;
                int hIdx = Mathf.Abs(axisLocal.x) > 0.7f ? 0 : Mathf.Abs(axisLocal.y) > 0.7f ? 1 : 2;
                int wIdx = 3 - nIdx - hIdx;
                Vector3 pivot = Vector3.zero;
                float best = wIdx is >= 0 and <= 2 ? Mathf.Min(Mathf.Abs(lb.min[wIdx]), Mathf.Abs(lb.max[wIdx])) : 0f;

                Vector3 dc = Vector3.ProjectOnPlane(lb.center - pivot, axisLocal);
                float thickness = Mathf.Min(lb.size.x, Mathf.Min(lb.size.y, lb.size.z));
                string sev = best > 0.12f ? "MAJOR" : best > 0.05f ? "MINOR" : "OK";
                if (sev != "OK")
                    Add("Door hinge", sev, leaf, $"pivot is {best:0.00} m from the nearest leaf edge along the hinge axis {Fmt(axisLocal)} (leaf {Fmt(lb.size)}, centre offset {Fmt(dc)}, thickness {thickness:0.00})");
            }

            // Closed fit: rays through the doorway around the leaf perimeter must hit the leaf or the frame.
            Transform frameRoot = leaf.transform.parent;
            Vector3 n = LeafNormal(leaf.transform, lb);
            Vector3 u = Vector3.Cross(n, leaf.transform.TransformDirection(Vector3.up)).normalized;
            if (u.sqrMagnitude < 0.5f) u = Vector3.Cross(n, Vector3.right).normalized;
            Vector3 v = Vector3.Cross(u, n).normalized;
            Vector3 centerW = leaf.transform.TransformPoint(lb.center);
            float halfU = ProjectExtent(leaf.transform, lb, u), halfV = ProjectExtent(leaf.transform, lb, v);
            int leaks = 0, samples = 0;
            var leakSamples = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f;
                // Points just outside the leaf outline: is the frame/wall there to stop light and players?
                Vector3 p = centerW + u * Mathf.Cos(a) * (halfU + 0.03f) + v * Mathf.Sin(a) * (halfV + 0.03f);
                samples++;
                bool blocked = Physics.Raycast(p - n * 0.6f, n, 1.2f, ~0, QueryTriggerInteraction.Ignore);
                if (!blocked)
                {
                    leaks++;
                    if (leakSamples.Count < 4) leakSamples.Add(Fmt(p));
                }
            }

            if (leaks > 0)
                Add("Door gap", leaks > 6 ? "MAJOR" : "MINOR", leaf, $"{leaks}/{samples} rays 3 cm outside the closed leaf outline pass straight through the doorway (gap between leaf and frame) e.g. at {string.Join(" ", leakSamples)}");

            // Open state: rotate/slide to the open pose and test the leaf against the surroundings.
            if (Mathf.Abs(openAmount) > 0.01f)
            {
                Vector3 pos0 = leaf.transform.localPosition;
                Quaternion rot0 = leaf.transform.localRotation;
                try
                {
                    if (rotate) leaf.transform.localRotation = Quaternion.AngleAxis(openAmount, axisParentSpace) * rot0;
                    else leaf.transform.localPosition = pos0 + axisParentSpace.normalized * openAmount;
                    Physics.SyncTransforms();
                    // A temporary convex hull of each leaf mesh, so it can be tested against concave interior walls.
                    var convexTemps = new List<MeshCollider>();
                    foreach (MeshFilter mf in leaf.GetComponentsInChildren<MeshFilter>())
                    {
                        if (mf.sharedMesh == null) continue;
                        var cv = mf.gameObject.AddComponent<MeshCollider>();
                        cv.sharedMesh = mf.sharedMesh;
                        cv.convex = true;
                        convexTemps.Add(cv);
                    }

                    Physics.SyncTransforms();
                    Transform vehicle = leaf.transform.root;
                    foreach (MeshCollider mc in convexTemps)
                    {
                        Collider[] hits = Physics.OverlapBox(mc.bounds.center, mc.bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                        foreach (Collider h in hits)
                        {
                            if (h.transform.IsChildOf(leaf.transform)) continue;
                            // The vehicle's own hull colliders on its root enclose the whole interior by design.
                            if (h.transform == vehicle) continue;
                            if (Physics.ComputePenetration(mc, mc.transform.position, mc.transform.rotation, h, h.transform.position, h.transform.rotation, out _, out float depth) && depth > 0.04f)
                                Add("Door open clip", depth > 0.1f ? "MAJOR" : "MINOR", leaf, $"open leaf penetrates '{PathOf(h.transform)}' by {depth:0.00} m");
                        }
                    }

                    foreach (MeshCollider cv in convexTemps) UnityEngine.Object.DestroyImmediate(cv);

                    // Clear passage when open: the doorway centre must be free for a 0.8 m capsule.
                    Vector3 c = centerW;
                    Collider[] blockers = Physics.OverlapCapsule(c - v * 0.5f, c + v * 0.5f, 0.2f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(h => !h.name.StartsWith("SM_", StringComparison.Ordinal) || h.transform.IsChildOf(leaf.transform)).ToArray();
                    foreach (Collider h in blockers.Where(h => h.transform.IsChildOf(leaf.transform)))
                        Add("Door open blocks passage", "MAJOR", leaf, $"open leaf collider '{h.name}' still blocks the doorway centre");
                }
                finally
                {
                    leaf.transform.localPosition = pos0;
                    leaf.transform.localRotation = rot0;
                    Physics.SyncTransforms();
                }
            }

            Add("Door", "INFO", leaf, $"{(rotate ? "hinged" : "sliding")} leaf {Fmt(lb.size)} m, pivot local {Fmt(leaf.transform.localPosition)}, parent '{(frameRoot != null ? frameRoot.name : "-")}'");
        }

        private static Bounds LocalBounds(Transform t, Renderer[] rs)
        {
            bool first = true;
            var b = new Bounds();
            foreach (Renderer r in rs)
            {
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Bounds mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1));
                    Vector3 p = t.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (first)
                    {
                        b = new Bounds(p, Vector3.zero);
                        first = false;
                    }
                    else
                    {
                        b.Encapsulate(p);
                    }
                }
            }

            return b;
        }

        private static Vector3 LeafNormal(Transform t, Bounds lb)
        {
            Vector3 s = lb.size;
            Vector3 local = s.x <= s.y && s.x <= s.z ? Vector3.right : s.y <= s.z ? Vector3.up : Vector3.forward;
            return t.TransformDirection(local).normalized;
        }

        private static float ProjectExtent(Transform t, Bounds lb, Vector3 worldDir)
        {
            Vector3 d = t.InverseTransformDirection(worldDir);
            return Mathf.Abs(d.x) * lb.extents.x * t.lossyScale.x + Mathf.Abs(d.y) * lb.extents.y * t.lossyScale.y + Mathf.Abs(d.z) * lb.extents.z * t.lossyScale.z;
        }

        // ------------------------------------------------------------------ colliders

        private static void CheckColliders()
        {
            foreach (MeshCollider mc in All<MeshCollider>())
            {
                Rigidbody rb = mc.GetComponentInParent<Rigidbody>();
                if (rb != null && !rb.isKinematic && !mc.convex && mc.enabled)
                    Add("Collider", "MAJOR", mc.gameObject, "non-convex MeshCollider on a dynamic Rigidbody");
                else if (rb != null && !mc.convex && mc.enabled)
                    Add("Collider", "MINOR", mc.gameObject, $"non-convex MeshCollider under a Rigidbody ({(rb.isKinematic ? "kinematic" : "dynamic")}) '{rb.name}' (moving mesh collider)");
                if (mc.sharedMesh == null) Add("Collider", "MAJOR", mc.gameObject, "MeshCollider without a mesh");
            }

            // Large visible props without any collider (walk-through risk).
            foreach (MeshRenderer r in All<MeshRenderer>())
            {
                if (IsIgnoredRenderer(r) || IsOpenWaterMarker(r.transform)) continue;
                Bounds b = r.bounds;
                if (b.size.y < 0.6f || b.size.x * b.size.z < 0.15f) continue;
                Transform root = AssemblyRoot(r.transform);
                if (root.GetComponentInChildren<Collider>(true) != null) continue;
                Add("Collider", "MINOR", r.gameObject, $"{Fmt(b.size)} m object with no collider in its assembly (players walk through it)");
            }
        }

        // ------------------------------------------------------------------ materials / shaders

        private static void CheckMaterials()
        {
            var flagged = new HashSet<Material>();
            foreach (Renderer r in All<Renderer>())
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null)
                    {
                        Add("Material", "MAJOR", r.gameObject, "empty material slot (renders pink/invisible)");
                        continue;
                    }

                    if (!flagged.Add(m)) continue;
                    Shader s = m.shader;
                    if (s == null || s.name == "Hidden/InternalErrorShader" || !s.isSupported)
                        Add("Material", "BLOCKER", r.gameObject, $"material '{m.name}' has a broken shader ({(s != null ? s.name : "null")}) - renders pink");
                    else if (s.name.StartsWith("Standard", StringComparison.Ordinal) || s.name.StartsWith("Legacy Shaders/", StringComparison.Ordinal)
                             || s.name.StartsWith("Mobile/", StringComparison.Ordinal) || s.name == "Unlit/Texture" || s.name == "Unlit/Color")
                        Add("Material", "MAJOR", r.gameObject, $"material '{m.name}' uses Built-in shader '{s.name}' in a URP project");
                }
            }
        }

        // ------------------------------------------------------------------ scripts / references

        private static void CheckScripts()
        {
            foreach (Transform t in All<Transform>())
            {
                int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                if (missing > 0) Add("Missing script", "MAJOR", t.gameObject, $"{missing} missing script(s)");
            }

            foreach (MonoBehaviour mb in All<MonoBehaviour>())
            {
                if (mb == null) continue;
                string ns = mb.GetType().Namespace ?? string.Empty;
                var so = new SerializedObject(mb);
                SerializedProperty p = so.GetIterator();
                bool enter = true;
                while (p.NextVisible(enter))
                {
                    enter = true;
                    if (p.propertyType != SerializedPropertyType.ObjectReference) continue;
                    if (p.objectReferenceValue == null && !p.objectReferenceEntityIdValue.Equals(default(EntityId)))
                        Add("Missing reference", "MAJOR", mb.gameObject, $"{mb.GetType().Name}.{p.propertyPath} points at a missing object");
                    else if (p.objectReferenceValue == null && ns.StartsWith("SubGame", StringComparison.Ordinal) && !p.propertyPath.Contains("Array"))
                        Add("Unassigned field", "INFO", mb.gameObject, $"{mb.GetType().Name}.{p.propertyPath} is unassigned");
                }
            }
        }

        // ------------------------------------------------------------------ scale / grid

        private static void CheckScale()
        {
            foreach (Transform t in All<Transform>())
            {
                Vector3 s = t.lossyScale;
                if (t.GetComponent<RectTransform>() != null) continue;
                bool negative = s.x < 0f || s.y < 0f || s.z < 0f;
                float max = Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                float min = Mathf.Min(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                bool hasVisual = t.GetComponent<Renderer>() != null || t.GetComponent<Collider>() != null;
                if (!hasVisual) continue;
                if (negative) Add("Scale", "MINOR", t.gameObject, $"negative scale {Fmt(s)} (flipped normals/lighting)");
                if (min > 0f && max / min > 1.01f && !t.name.Contains("Beam") && !t.name.Contains("Cone"))
                    Add("Scale", "INFO", t.gameObject, $"non-uniform scale {Fmt(s)}");
                if (max > 50f || min < 0.02f) Add("Scale", "MINOR", t.gameObject, $"extreme scale {Fmt(s)}");
            }

            foreach (Transform t in All<Transform>().Where(x => x.name.StartsWith("SM_Kit_", StringComparison.Ordinal) && !IsOpenWaterMarker(x)))
            {
                Vector3 p = t.position;
                float ox = Mathf.Abs(p.x - Mathf.Round(p.x * 2f) / 2f), oz = Mathf.Abs(p.z - Mathf.Round(p.z * 2f) / 2f);
                if ((ox > 0.01f || oz > 0.01f) && !t.name.Contains("Railing") && !t.name.Contains("Floodlight") && !t.name.Contains("Gangway") && !t.name.Contains("Door"))
                    Add("Off-grid kit", "MINOR", t.gameObject, $"kit piece at {Fmt(p)} is off the 0.5 m grid");
            }
        }

        // ------------------------------------------------------------------ lights

        private static void CheckLights()
        {
            List<Light> lights = All<Light>().Where(l => l.enabled && l.gameObject.activeInHierarchy).ToList();
            int realtime = lights.Count(l => l.lightmapBakeType != LightmapBakeType.Baked);
            int shadowed = lights.Count(l => l.shadows != LightShadows.None && l.lightmapBakeType != LightmapBakeType.Baked);
            Add("Lights", "INFO", null, $"{lights.Count} enabled lights: {lights.Count(l => l.lightmapBakeType == LightmapBakeType.Baked)} baked, {lights.Count(l => l.lightmapBakeType == LightmapBakeType.Mixed)} mixed, {lights.Count(l => l.lightmapBakeType == LightmapBakeType.Realtime)} realtime; {shadowed} realtime shadow casters");
            for (int i = 0; i < lights.Count; i++)
            {
                for (int j = i + 1; j < lights.Count; j++)
                {
                    if (Vector3.Distance(lights[i].transform.position, lights[j].transform.position) < 0.1f && lights[i].type == lights[j].type)
                        Add("Lights", "MINOR", lights[i].gameObject, $"duplicate light at the same spot as '{PathOf(lights[j].transform)}'");
                }
            }

            foreach (Light l in lights.Where(l => l.lightmapBakeType != LightmapBakeType.Baked))
            {
                Add("Light", "INFO", l.gameObject, $"{l.type} {l.lightmapBakeType} intensity {l.intensity:0.0} range {l.range:0.0} shadows {l.shadows} colour {ColorUtility.ToHtmlStringRGB(l.color)}");
            }

            if (realtime > 24) Add("Lights", "MINOR", null, $"{realtime} realtime lights (Forward+ handles it, but each costs per-pixel work)");
            if (realtime == 0) Add("Lights", "INFO", null, "no realtime lights");
        }

        // ------------------------------------------------------------------ report

        private static string WriteReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Static scene scan");
            sb.AppendLine();
            sb.AppendLine($"Scene: `{EditorSceneManager.GetActiveScene().path}`, scanned {DateTime.Now:yyyy-MM-dd HH:mm}. Generated by `SubGame.EditorTools.Validation.SceneValidator`.");
            sb.AppendLine();
            var order = new[] { "BLOCKER", "MAJOR", "MINOR", "INFO" };
            foreach (IGrouping<string, Finding> group in Findings.GroupBy(f => f.Check).OrderBy(g => g.Key))
            {
                sb.AppendLine($"## {group.Key} ({group.Count()})");
                sb.AppendLine();
                sb.AppendLine("| Severity | Object | Detail |");
                sb.AppendLine("|---|---|---|");
                foreach (Finding f in group.OrderBy(f => Array.IndexOf(order, f.Severity)).ThenBy(f => f.Path))
                    sb.AppendLine($"| {f.Severity} | `{f.Path}` | {f.Detail.Replace("|", "/")} |");
                sb.AppendLine();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? ".");
            File.WriteAllText(ReportPath, sb.ToString());
            string counts = string.Join(", ", order.Select(s => s + " " + Findings.Count(f => f.Severity == s)));
            return $"static scan: {Findings.Count} findings ({counts}); report {ReportPath}";
        }

        private static string Fmt(Vector3 v) => $"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})";
    }
}
