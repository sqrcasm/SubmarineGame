using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Water surface objects for the station scene: the moon pool's surface (seen from the hangar and from below).
    /// Pass D1: a 0.25 m world-aligned grid (the Gerstner waves displace it in SubGame/MoonPoolWater) instead of a
    /// stretched quad; the material is configured by FxBuilder. <see cref="Upgrade"/> swaps the surface in the open
    /// scene without rebuilding it (the pool isn't lightmapped, so no re-bake).
    /// </summary>
    public static class WaterSurfaces
    {
        public const string PoolMaterialPath = "Assets/Art/Materials/Water/M_Water_Pool.mat";
        public const string PoolMeshPath = FxBuilder.Folder + "/SM_FX_PoolGrid.asset";
        private static readonly Vector3 PoolCenter = new Vector3(0f, -0.4f, -2f);
        private static readonly Vector2 PoolSize = new Vector2(8f, 28f);
        private const float Spacing = 0.25f;

        public static void Place(Transform parent)
        {
            var pool = new GameObject("PoolWater");
            pool.transform.SetParent(parent, false);
            Configure(pool);
        }

        [MenuItem("SubGame/Build/Upgrade Pool Water")]
        public static string Upgrade()
        {
            GameObject pool = GameObject.Find("PoolWater");
            if (pool == null) return "no PoolWater in the open scene";
            Configure(pool);
            EditorSceneManager.MarkSceneDirty(pool.scene);
            EditorSceneManager.SaveScene(pool.scene);
            string msg = $"pool water: grid {PoolMesh().vertexCount} verts, material {PoolMaterial().shader.name}";
            BuildUtil.Log(msg);
            return msg;
        }

        private static void Configure(GameObject pool)
        {
            pool.transform.SetPositionAndRotation(PoolCenter, Quaternion.identity);
            pool.transform.localScale = Vector3.one;
            pool.layer = 4;   // Water
            Collider col = pool.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            // Explicit null checks: Unity's fake-null components defeat the ?? operator.
            MeshFilter mf = pool.GetComponent<MeshFilter>();
            if (mf == null) mf = pool.AddComponent<MeshFilter>();
            mf.sharedMesh = PoolMesh();
            MeshRenderer r = pool.GetComponent<MeshRenderer>();
            if (r == null) r = pool.AddComponent<MeshRenderer>();
            r.sharedMaterial = PoolMaterial();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            GameObjectUtility.SetStaticEditorFlags(pool, 0);
        }

        /// <summary>World-aligned XZ grid centred on the pool, UV 0..1 across it (the shader fades waves at the edges).</summary>
        public static Mesh PoolMesh()
        {
            int nx = Mathf.RoundToInt(PoolSize.x / Spacing), nz = Mathf.RoundToInt(PoolSize.y / Spacing);
            var verts = new Vector3[(nx + 1) * (nz + 1)];
            var uvs = new Vector2[verts.Length];
            var normals = new Vector3[verts.Length];
            var tris = new int[nx * nz * 6];
            for (int z = 0; z <= nz; z++)
            {
                for (int x = 0; x <= nx; x++)
                {
                    int i = z * (nx + 1) + x;
                    float u = x / (float)nx, v = z / (float)nz;
                    verts[i] = new Vector3((u - 0.5f) * PoolSize.x, 0f, (v - 0.5f) * PoolSize.y);
                    uvs[i] = new Vector2(u, v);
                    normals[i] = Vector3.up;
                }
            }

            int t = 0;
            for (int z = 0; z < nz; z++)
            {
                for (int x = 0; x < nx; x++)
                {
                    int a = z * (nx + 1) + x, b = a + 1, c = a + nx + 1, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = b;
                    tris[t++] = b; tris[t++] = c; tris[t++] = d;
                }
            }

            var mesh = new Mesh { name = "SM_FX_PoolGrid" };
            mesh.indexFormat = verts.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.normals = normals;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(PoolSize.x + 0.2f, 0.4f, PoolSize.y + 0.2f));

            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(PoolMeshPath);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                existing.name = "SM_FX_PoolGrid";
                EditorUtility.SetDirty(existing);
                return existing;
            }

            BuildUtil.EnsureFolder(FxBuilder.Folder);
            AssetDatabase.CreateAsset(mesh, PoolMeshPath);
            return mesh;
        }

        public static Material PoolMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PoolMaterialPath);
            if (mat != null) return mat;
            BuildUtil.EnsureFolder("Assets/Art/Materials/Water");
            mat = new Material(Shader.Find("SubGame/MoonPoolWater")) { name = "M_Water_Pool" };
            AssetDatabase.CreateAsset(mat, PoolMaterialPath);
            return mat;
        }
    }
}
