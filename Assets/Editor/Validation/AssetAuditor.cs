using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SubGame.EditorTools.Validation
{
    /// <summary>
    /// Asset inventory and quality gate (added by the 2026-10 playtest pass, kept as a validation tool).
    /// For every mesh used by the open scene, the submarine prefab and the player prefab it reports triangles (per LOD),
    /// UV channels, texel density, materials and their maps, texture import settings, LODs, colliders, pivot and scale,
    /// and flags anything outside the style guide budgets. Writes Docs/Playtest/Logs/asset_inventory.md (+ .csv).
    /// Run: menu SubGame/Validation/Audit Assets, or exec SubGame.EditorTools.Validation.AssetAuditor.Run
    /// </summary>
    public static class AssetAuditor
    {
        public const string ReportPath = "Docs/Playtest/Logs/asset_inventory.md";
        public const string CsvPath = "Docs/Playtest/Logs/asset_inventory.csv";
        private static readonly string[] Prefabs = { "Assets/Prefabs/Submarine/Sub_Explorer.prefab", "Assets/Prefabs/Player/Player_Diver.prefab" };

        /// <summary>Texel density targets (px/m) from the style guide: hero 512, general 256, background 128.</summary>
        public static float TargetDensity(string assetClass) => assetClass switch
        {
            "Hero" => 512f,
            "Character" => 512f,
            "Background" => 128f,
            _ => 256f,
        };

        /// <summary>LOD0 triangle budget range per class (min, max).</summary>
        public static Vector2 TriBudget(string assetClass) => assetClass switch
        {
            "Character" => new Vector2(40000, 70000),
            "Hero" => new Vector2(5000, 25000),
            "SubExterior" => new Vector2(150000, 300000),
            "SubInterior" => new Vector2(0, 400000),
            "Kit" => new Vector2(2000, 10000),
            "StationKit" => new Vector2(5000, 30000),
            "Background" => new Vector2(100, 5000),
            _ => new Vector2(500, 5000),
        };

        public class Row
        {
            public string Name, Path, Class, Materials, Maps, Flags, Pivot, Scale, Colliders;
            public int Instances, Tris, Verts, SubMeshes, Lods, MaxTex;
            public bool Uv2;
            public float Density, SizeMax;
            public int Score;
        }

        [MenuItem("SubGame/Validation/Audit Assets")]
        public static void RunMenu() => Debug.Log(Run());

        public static string Run()
        {
            var rows = new Dictionary<Mesh, Row>();
            var instances = new List<(MeshFilter mf, Renderer r, string context)>();
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
                    instances.Add((mf, mf.GetComponent<Renderer>(), "scene"));
                foreach (SkinnedMeshRenderer smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    instances.Add((null, smr, "scene"));
            }

            foreach (string p in Prefabs)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (prefab == null) continue;
                foreach (MeshFilter mf in prefab.GetComponentsInChildren<MeshFilter>(true)) instances.Add((mf, mf.GetComponent<Renderer>(), Path.GetFileNameWithoutExtension(p)));
                foreach (SkinnedMeshRenderer smr in prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true)) instances.Add((null, smr, Path.GetFileNameWithoutExtension(p)));
            }

            foreach ((MeshFilter mf, Renderer r, string context) in instances)
            {
                Mesh mesh = mf != null ? mf.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                if (mesh == null || r == null) continue;
                string meshPath = AssetDatabase.GetAssetPath(mesh);
                if (string.IsNullOrEmpty(meshPath) || meshPath.StartsWith("Library", StringComparison.Ordinal) || meshPath.Contains("unity default resources")) continue;
                if (!rows.TryGetValue(mesh, out Row row))
                {
                    row = Build(mesh, r, meshPath, context);
                    rows[mesh] = row;
                }

                row.Instances++;
                Vector3 s = r.transform.lossyScale;
                if (Mathf.Abs(s.x - s.y) > 0.01f || Mathf.Abs(s.y - s.z) > 0.01f) row.Scale = $"non-uniform {s.x:0.##}/{s.y:0.##}/{s.z:0.##}";
                else if (row.Scale == null) row.Scale = s.x.ToString("0.##");
                Collider col = r.GetComponentInParent<Collider>();
                string ctype = col == null ? "none" : col is MeshCollider mc ? (mc.convex ? "mesh-convex" : "mesh") : col.GetType().Name.Replace("Collider", "").ToLowerInvariant();
                if (row.Colliders == null || !row.Colliders.Contains(ctype)) row.Colliders = row.Colliders == null ? ctype : row.Colliders + "+" + ctype;
                if (row.Lods == 0 && r.GetComponentInParent<LODGroup>() != null) row.Lods = r.GetComponentInParent<LODGroup>().lodCount;
            }

            foreach (Row row in rows.Values) Score(row);
            return Write(rows.Values.OrderByDescending(r => ClassWeight(r.Class)).ThenByDescending(r => r.Tris).ToList());
        }

        private static int ClassWeight(string c) => c switch
        {
            "Hero" => 9, "Character" => 8, "SubExterior" => 7, "SubInterior" => 6, "StationKit" => 5, "Kit" => 4, "Prop" => 3, _ => 1,
        };

        private static string Classify(string path, string name, string context)
        {
            string n = name.ToLowerInvariant();
            if (context.Contains("Player_Diver") || path.Contains("/Characters/")) return "Character";
            if (n.Contains("exterior_lod") || n.Contains("propeller") || n.Contains("rudder") || n.Contains("bowplane") || n.Contains("hatch_outer")) return "SubExterior";
            if (n.StartsWith("int_", StringComparison.Ordinal) || n.StartsWith("lever_", StringComparison.Ordinal) || n.StartsWith("needle_", StringComparison.Ordinal)
                || n.StartsWith("door_", StringComparison.Ordinal) || n.StartsWith("switch_", StringComparison.Ordinal) || n.StartsWith("screen_", StringComparison.Ordinal) || context.Contains("Sub_Explorer"))
                return n.StartsWith("int_cockpit", StringComparison.Ordinal) || n.StartsWith("lever", StringComparison.Ordinal) ? "Hero" : "SubInterior";
            if (path.Contains("/Kit/")) return "StationKit";
            if (n.Contains("fuelpump") || n.Contains("salvagecounter") || n.Contains("upgradebench") || n.Contains("terminal") || n.Contains("expeditionboard") || n.StartsWith("scrap", StringComparison.Ordinal))
                return "Hero";
            if (path.Contains("Seabed") || n.Contains("seabed") || n.Contains("rock") || n.Contains("boulder")) return "Background";
            return "Prop";
        }

        private static Row Build(Mesh mesh, Renderer r, string meshPath, string context)
        {
            var row = new Row
            {
                Name = mesh.name,
                Path = meshPath,
                Tris = (int)Enumerable.Range(0, mesh.subMeshCount).Sum(i => (long)mesh.GetIndexCount(i)) / 3,
                Verts = mesh.vertexCount,
                SubMeshes = mesh.subMeshCount,
                Uv2 = mesh.uv2 != null && mesh.uv2.Length > 0,
                SizeMax = Mathf.Max(mesh.bounds.size.x, mesh.bounds.size.y, mesh.bounds.size.z),
            };
            row.Class = Classify(meshPath, mesh.name, context);
            Bounds b = mesh.bounds;
            Vector3 pivotOffset = -b.center + new Vector3(0f, b.extents.y, 0f); // pivot relative to the bottom centre
            row.Pivot = pivotOffset.magnitude < 0.05f ? "base-centre" : Mathf.Abs(b.min.y) < 0.02f ? "on base" : $"offset {(-b.center).ToString("F2")}";

            var mats = new List<string>();
            var maps = new List<string>();
            float densitySum = 0f, densityWeight = 0f;
            Material[] materials = r.sharedMaterials;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                Material m = sub < materials.Length ? materials[sub] : null;
                if (m == null)
                {
                    mats.Add("(none)");
                    continue;
                }

                mats.Add(m.name);
                Texture baseTex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
                bool normal = m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null;
                bool mask = (m.HasProperty("_MetallicGlossMap") && m.GetTexture("_MetallicGlossMap") != null) || (m.HasProperty("_MaskMap") && m.GetTexture("_MaskMap") != null);
                bool occl = m.HasProperty("_OcclusionMap") && m.GetTexture("_OcclusionMap") != null;
                bool emis = m.IsKeywordEnabled("_EMISSION");
                string shaderShort = m.shader != null ? m.shader.name.Replace("Universal Render Pipeline/", "URP/") : "null";
                maps.Add($"{m.name}[{shaderShort}: {(baseTex != null ? baseTex.width + "px" : "no albedo")}{(normal ? " N" : " -N")}{(mask ? " M" : " -M")}{(occl ? " AO" : "")}{(emis ? " E" : "")}]");
                if (baseTex != null)
                {
                    row.MaxTex = Mathf.Max(row.MaxTex, Mathf.Max(baseTex.width, baseTex.height));
                    Vector2 tiling = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
                    if (TryDensity(mesh, sub, baseTex.width, baseTex.height, tiling, out float d, out float area))
                    {
                        densitySum += d * area;
                        densityWeight += area;
                    }
                }
            }

            row.Density = densityWeight > 0f ? densitySum / densityWeight : 0f;
            row.Materials = string.Join(", ", mats.Distinct());
            row.Maps = string.Join(" ", maps.Distinct());
            return row;
        }

        /// <summary>Area-weighted texel density (px/m) of one submesh: sqrt(uvArea * texW * texH * tiling / worldArea).</summary>
        public static bool TryDensity(Mesh mesh, int sub, int texW, int texH, Vector2 tiling, out float density, out float worldArea)
        {
            density = 0f;
            worldArea = 0f;
            Vector2[] uv = mesh.uv;
            if (uv == null || uv.Length == 0) return false;
            Vector3[] v = mesh.vertices;
            int[] t = mesh.GetTriangles(sub);
            double uvArea = 0, area = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                area += Vector3.Cross(b - a, c - a).magnitude * 0.5;
                Vector2 ua = uv[t[i]], ub = uv[t[i + 1]], uc = uv[t[i + 2]];
                uvArea += Mathf.Abs((ub.x - ua.x) * (uc.y - ua.y) - (uc.x - ua.x) * (ub.y - ua.y)) * 0.5;
            }

            if (area < 1e-6 || uvArea < 1e-9) return false;
            density = (float)Math.Sqrt(uvArea * texW * texH * Mathf.Abs(tiling.x * tiling.y) / area);
            worldArea = (float)area;
            return true;
        }

        private static void Score(Row row)
        {
            var flags = new List<string>();
            Vector2 budget = TriBudget(row.Class);
            if (row.Tris < budget.x * 0.5f && row.Class != "Prop") flags.Add($"under budget ({row.Tris} < {budget.x}): reads low-poly");
            if (row.Tris > budget.y) flags.Add($"over budget ({row.Tris} > {budget.y})");
            float target = TargetDensity(row.Class);
            if (row.Density > 0f && (row.Density < target * 0.5f || row.Density > target * 4f)) flags.Add($"texel density {row.Density:0} px/m vs target {target:0}");
            if (row.Maps.Contains("-N")) flags.Add("missing normal map");
            if (row.Maps.Contains("-M")) flags.Add("missing mask map");
            if (row.Maps.Contains("no albedo")) flags.Add("flat colour material");
            if (row.Lods == 0 && row.SizeMax > 2f) flags.Add("no LODs");
            if (row.Colliders == "none" && row.SizeMax > 0.5f) flags.Add("no collider");
            if (row.Scale != null && row.Scale.StartsWith("non-uniform", StringComparison.Ordinal)) flags.Add(row.Scale);
            row.Flags = string.Join("; ", flags);
            // A rough 1-10 score against the realistic AAA target: polygon budget, maps, density, LODs.
            float s = 10f;
            if (row.Tris < budget.x * 0.25f) s -= 3f;
            else if (row.Tris < budget.x * 0.5f) s -= 2f;
            if (row.Maps.Contains("-N")) s -= 2f;
            if (row.Maps.Contains("-M")) s -= 1f;
            if (row.Maps.Contains("no albedo")) s -= 2f;
            if (flags.Any(f => f.StartsWith("texel", StringComparison.Ordinal))) s -= 1f;
            if (flags.Contains("no LODs")) s -= 1f;
            row.Score = Mathf.Clamp(Mathf.RoundToInt(s), 1, 10);
        }

        private static string Write(List<Row> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Asset inventory (generated)");
            sb.AppendLine();
            sb.AppendLine($"`SubGame.EditorTools.Validation.AssetAuditor`, {DateTime.Now:yyyy-MM-dd HH:mm}. Scene `{EditorSceneManager.GetActiveScene().path}` + `{string.Join("`, `", Prefabs)}`.");
            sb.AppendLine("Density = area-weighted albedo texel density (px/m) including material tiling. Maps: N normal, M metallic/mask, AO occlusion, E emission; `-` = missing.");
            sb.AppendLine();
            sb.AppendLine("| Class | Mesh | Asset | Inst | Tris | Verts | Sub | UV2 | LODs | Max tex | Density | Collider | Pivot | Auto score | Flags | Materials/maps |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            var csv = new StringBuilder("class,mesh,asset,instances,tris,verts,submeshes,uv2,lods,maxtex,density,colliders,pivot,score,flags\n");
            foreach (Row r in rows)
            {
                sb.AppendLine($"| {r.Class} | {r.Name} | `{r.Path.Replace("Assets/Art/", "")}` | {r.Instances} | {r.Tris:N0} | {r.Verts:N0} | {r.SubMeshes} | {(r.Uv2 ? "y" : "n")} | {r.Lods} | {r.MaxTex} | {r.Density:0} | {r.Colliders} | {r.Pivot} | {r.Score} | {r.Flags} | {r.Maps.Replace("|", "/")} |");
                csv.AppendLine($"{r.Class},{r.Name},{r.Path},{r.Instances},{r.Tris},{r.Verts},{r.SubMeshes},{r.Uv2},{r.Lods},{r.MaxTex},{r.Density:0},{r.Colliders},{r.Pivot},{r.Score},\"{r.Flags}\"");
            }

            int total = rows.Sum(r => r.Tris * Math.Max(1, r.Instances));
            sb.AppendLine();
            sb.AppendLine($"Totals: {rows.Count} unique meshes, {rows.Sum(r => r.Instances)} instances, {total:N0} triangles if every instance drew LOD0.");
            foreach (IGrouping<string, Row> g in rows.GroupBy(r => r.Class))
                sb.AppendLine($"- {g.Key}: {g.Count()} meshes, median auto score {g.Select(r => r.Score).OrderBy(x => x).ElementAt(g.Count() / 2)}, {g.Count(r => r.Flags.Contains("missing normal"))} without normal maps, {g.Count(r => r.Flags.Contains("no LODs"))} without LODs");
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath) ?? ".");
            File.WriteAllText(ReportPath, sb.ToString());
            File.WriteAllText(CsvPath, csv.ToString());
            return $"asset audit: {rows.Count} meshes; report {ReportPath}";
        }
    }
}
