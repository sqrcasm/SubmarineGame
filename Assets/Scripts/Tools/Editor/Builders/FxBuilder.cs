using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame.EditorTools
{
    /// <summary>
    /// FX assets that are pure geometry or material setup: beam/shaft cone meshes, the leviathan silhouette mesh, and
    /// the materials for the generated Shader Graphs (water, shafts, sonar, bioluminescence, waterline).
    /// </summary>
    public static class FxBuilder
    {
        public const string Folder = "Assets/Art/FX";
        public const string MatFolder = "Assets/Art/Materials/FX";

        public static Mesh HeadCone, SpotCone, GodRayCone, FloodCone, WindowDisc, Leviathan, BioCard;
        public static Material Water, GodRay, Beam, Sonar, Bio, Waterline, Silhouette;

        public static void Build()
        {
            BuildUtil.EnsureFolder(Folder);
            BuildUtil.EnsureFolder(MatFolder);
            HeadCone = SaveMesh(Cone("SM_FX_HeadCone", 0.16f, 5.5f, 16f, 20, 6), "SM_FX_HeadCone");
            SpotCone = SaveMesh(Cone("SM_FX_SpotCone", 0.12f, 3.2f, 22f, 16, 6), "SM_FX_SpotCone");
            GodRayCone = SaveMesh(Cone("SM_FX_GodRay", 2.5f, 8f, 70f, 12, 4), "SM_FX_GodRay");
            FloodCone = SaveMesh(Cone("SM_FX_FloodCone", 0.25f, 7.5f, 15f, 20, 6), "SM_FX_FloodCone");
            WindowDisc = SaveMesh(Disc("SM_FX_WindowDisc", 0.5f, 24), "SM_FX_WindowDisc");
            Leviathan = SaveMesh(BuildLeviathan(), "SM_FX_Leviathan");
            BioCard = SaveMesh(BuildBioCard(), "SM_FX_BioCard");

            Shader water = Find("SubGame/SG_WaterSurface");
            Shader shaft = Find("SubGame/SG_LightShaft");
            Shader sonar = Find("SubGame/SG_SonarScreen");
            Shader bio = Find("SubGame/SG_Bioluminescence");
            Shader line = Find("SubGame/SG_WaterlineOverlay");

            // The moon pool (pass D1): Gerstner surface over the absorbed scene (SubGame/MoonPoolWater).
            Shader pool = Find("SubGame/MoonPoolWater");
            Water = LookBuilder.Mat(WaterSurfaces.PoolMaterialPath, pool != null ? pool : water, m =>
            {
                m.shaderKeywords = new string[0];
                m.SetTexture("_NormalA", BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_WaterRippleA_N.png"));
                m.SetTexture("_NormalB", BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_WaterRippleB_N.png"));
                m.SetVector("_Detail", new Vector4(0.35f, 0.6f, 0.35f, 30f));
                m.SetVector("_Scroll", new Vector4(0.035f, 0.02f, -0.025f, 0.03f));
                // Wavelength (m) and amplitude (m): a slow slosh plus short ripples (WaterTechDecision.md).
                m.SetVector("_WaveA", new Vector4(1f, 0.15f, 4.0f, 0.03f));
                m.SetVector("_WaveB", new Vector4(-0.35f, 1f, 2.3f, 0.015f));
                m.SetVector("_WaveC", new Vector4(0.7f, -0.6f, 1.3f, 0.008f));
                m.SetVector("_WaveD", new Vector4(-0.8f, -0.45f, 0.7f, 0.004f));
                m.SetFloat("_Steepness", 0.55f);
                m.SetVector("_Grid", new Vector4(8f, 28f, 0.6f, 0f));
                m.SetFloat("_PerceptualRoughness", 0.07f);
                m.SetColor("_BodyColor", new Color(0.004f, 0.018f, 0.02f, 1f));
                m.SetColor("_UnderColor", new Color(0.003f, 0.014f, 0.016f, 1f));
                m.SetColor("_FoamColor", new Color(0.62f, 0.66f, 0.64f, 1f));
                m.SetVector("_Foam", new Vector4(0.35f, 0.7f, 0f, 0f));
                m.SetFloat("_GlintClamp", 30f);
                m.renderQueue = 3000;
            });
            GodRay = LookBuilder.Mat($"{MatFolder}/M_FX_GodRay.mat", shaft, m =>
            {
                m.SetTexture("_ShaftTex", BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_LightShaft.png"));
                m.SetColor("_Tint", new Color(0.55f, 0.9f, 0.95f, 1f) * 1.4f);
                m.SetVector("_Params", new Vector4(0.25f, 4f, 0.5f, 1.2f));
            });
            Beam = LookBuilder.Mat($"{MatFolder}/M_FX_HeadlightBeam.mat", shaft, m =>
            {
                m.SetTexture("_ShaftTex", BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_LightShaft.png"));
                m.SetColor("_Tint", new Color(1f, 0.92f, 0.78f, 1f) * 1.2f);
                m.SetVector("_Params", new Vector4(0.16f, 1.2f, 0.35f, 2.2f));
            });
            Sonar = LookBuilder.Mat($"{MatFolder}/M_FX_Sonar.mat", sonar, m =>
            {
                m.SetColor("_Tint", new Color(0.25f, 1f, 0.72f, 1f) * 1.5f);
                m.SetVector("_Params", new Vector4(0.31f, 4f, 1.6f, 0f));
            });
            Bio = LookBuilder.Mat($"{MatFolder}/M_FX_Bioluminescence.mat", bio, m =>
            {
                m.SetTexture("_GlowTex", BuildUtil.Load<Texture>("Assets/Art/Textures/FX/T_FX_Glow.png"));
                m.SetColor("_Tint", new Color(0.15f, 0.95f, 1f, 1f));
                m.SetVector("_Params", new Vector4(2.4f, 0.9f, 0.75f, 0.4f));
            });
            Waterline = LookBuilder.Mat($"{MatFolder}/M_FX_Waterline.mat", line, m =>
            {
                m.SetColor("_Tint", new Color(0.04f, 0.3f, 0.32f, 0.45f));
                m.SetColor("_LineColor", new Color(0.8f, 0.95f, 0.95f, 0.85f));
                m.SetVector("_Params", new Vector4(0.012f, 0.008f, 7f, 0.003f));
            });
            Silhouette = LookBuilder.Mat($"{MatFolder}/M_FX_Silhouette.mat", Shader.Find("Universal Render Pipeline/Unlit"), m =>
            {
                m.SetColor("_BaseColor", new Color(0.004f, 0.01f, 0.014f, 1f));
            });
            AssetDatabase.SaveAssets();
            BuildUtil.Log("fx: meshes + shader graph materials");
        }

        private static Shader Find(string name)
        {
            Shader s = Shader.Find(name);
            if (s == null) Debug.LogError("[AGENT] shader not found: " + name);
            return s;
        }

        private static Mesh SaveMesh(Mesh mesh, string name)
        {
            string path = $"{Folder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                return existing;
            }

            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        /// <summary>Open cone along +Z from radius r0 at z=0 to r1 at z=length. UV.x around, UV.y along (0 at the apex).</summary>
        public static Mesh Cone(string name, float r0, float r1, float length, int segments, int rings)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            float slope = (r1 - r0) / length;
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float z = t * length;
                float r = Mathf.Lerp(r0, r1, t);
                for (int i = 0; i <= segments; i++)
                {
                    float a = i / (float)segments * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    verts.Add(dir * r + Vector3.forward * z);
                    normals.Add(new Vector3(dir.x, dir.y, -slope).normalized);
                    uvs.Add(new Vector2(i / (float)segments, t));
                }
            }

            int row = segments + 1;
            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < segments; i++)
                {
                    int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);
                }
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Single-sided disc in the XY plane facing -Z (out of a wall piece), UVs 0..1 across it.</summary>
        public static Mesh Disc(string name, float radius, int segments)
        {
            var verts = new List<Vector3> { Vector3.zero };
            var uvs = new List<Vector2> { new Vector2(0.5f, 0.5f) };
            var normals = new List<Vector3> { Vector3.back };
            var tangents = new List<Vector4> { new Vector4(1f, 0f, 0f, -1f) };
            var tris = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                verts.Add(new Vector3(d.x, d.y, 0f) * radius);
                uvs.Add(new Vector2(0.5f + d.x * 0.5f, 0.5f + d.y * 0.5f));   // a viewer outside (looking +Z) has +X on the right
                normals.Add(Vector3.back);
                tangents.Add(new Vector4(1f, 0f, 0f, -1f));
            }

            for (int i = 0; i < segments; i++)
            {
                // Clockwise as seen from -Z (Unity's front face).
                int a = 1 + i, b = 1 + (i + 1) % segments;
                tris.Add(0); tris.Add(b); tris.Add(a);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTangents(tangents);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Long eel-like leviathan silhouette (~40 m): lathe body plus fins. Only ever seen as a dark shape in fog.</summary>
        private static Mesh BuildLeviathan()
        {
            const int seg = 10;
            const int rings = 18;
            const float length = 40f;
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int j = 0; j <= rings; j++)
            {
                float t = j / (float)rings;
                float z = (t - 0.5f) * length;
                float r = 2.8f * Mathf.Pow(Mathf.Sin(Mathf.PI * Mathf.Pow(t, 0.75f)), 0.8f) + 0.05f;
                float yScale = 0.75f + 0.25f * t;
                for (int i = 0; i < seg; i++)
                {
                    float a = i / (float)seg * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r * yScale - 0.4f * Mathf.Sin(t * 6f), z));
                }
            }

            for (int j = 0; j < rings; j++)
            {
                for (int i = 0; i < seg; i++)
                {
                    int a = j * seg + i, b = j * seg + (i + 1) % seg, c = a + seg, d = b + seg;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(b); tris.Add(d); tris.Add(c);
                }
            }

            void Fin(Vector3 p0, Vector3 p1, Vector3 p2)
            {
                int i0 = verts.Count;
                verts.Add(p0); verts.Add(p1); verts.Add(p2);
                tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2);
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
            }

            Fin(new Vector3(0f, 0.5f, -length * 0.5f), new Vector3(0f, 5f, -length * 0.5f - 4f), new Vector3(0f, -5f, -length * 0.5f - 4f));
            Fin(new Vector3(2.2f, -0.6f, length * 0.2f), new Vector3(8f, -2.5f, length * 0.05f), new Vector3(2.4f, -0.8f, length * 0.05f));
            Fin(new Vector3(-2.2f, -0.6f, length * 0.2f), new Vector3(-8f, -2.5f, length * 0.05f), new Vector3(-2.4f, -0.8f, length * 0.05f));
            Fin(new Vector3(0f, 2.4f, length * 0.05f), new Vector3(0f, 5.5f, -length * 0.15f), new Vector3(0f, 2.2f, -length * 0.25f));
            var mesh = new Mesh { name = "SM_FX_Leviathan" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Three crossed quads (0.6 m) for glowing anemones and plankton clumps.</summary>
        private static Mesh BuildBioCard()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int k = 0; k < 3; k++)
            {
                Quaternion q = Quaternion.Euler(0f, k * 60f, 0f);
                int i0 = verts.Count;
                verts.Add(q * new Vector3(-0.3f, 0f, 0f));
                verts.Add(q * new Vector3(0.3f, 0f, 0f));
                verts.Add(q * new Vector3(0.3f, 0.6f, 0f));
                verts.Add(q * new Vector3(-0.3f, 0.6f, 0f));
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(1f, 1f)); uvs.Add(new Vector2(0f, 1f));
                tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1);
                tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2);
            }

            var mesh = new Mesh { name = "SM_FX_BioCard" };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Adds a mesh renderer child with no shadows/probes (FX helper).</summary>
        public static MeshRenderer FxObject(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(go, 0);
            return r;
        }
    }
}
