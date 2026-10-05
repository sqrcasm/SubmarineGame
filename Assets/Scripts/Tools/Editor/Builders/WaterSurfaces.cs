using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame.EditorTools
{
    /// <summary>
    /// Water surface objects for the station scene: the moon pool's surface (seen from the hangar and from below).
    /// Uses the Shader Graph water material when it exists, otherwise a URP Lit transparent stand-in.
    /// </summary>
    public static class WaterSurfaces
    {
        public const string PoolMaterialPath = "Assets/Art/Materials/Water/M_Water_Pool.mat";

        public static void Place(Transform parent)
        {
            Material mat = PoolMaterial();
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            pool.name = "PoolWater";
            Object.DestroyImmediate(pool.GetComponent<Collider>());
            pool.transform.SetParent(parent, false);
            pool.transform.SetPositionAndRotation(new Vector3(0f, -0.4f, -2f), Quaternion.Euler(90f, 0f, 0f));
            pool.transform.localScale = new Vector3(8f, 28f, 1f);
            pool.layer = 4;   // Water
            var r = pool.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            GameObjectUtility.SetStaticEditorFlags(pool, 0);
        }

        public static Material PoolMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PoolMaterialPath);
            if (mat != null) return mat;
            BuildUtil.EnsureFolder("Assets/Art/Materials/Water");
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "M_Water_Pool" };
            mat.SetColor("_BaseColor", new Color(0.05f, 0.28f, 0.3f, 0.75f));
            mat.SetFloat("_Smoothness", 0.95f);
            mat.SetFloat("_Cull", 0f);
            LookBuilder.SetTransparent(mat, false);
            var normal = AssetDatabase.LoadAssetAtPath<Texture>("Assets/Art/Textures/FX/T_FX_WaterRippleA_N.png");
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetTextureScale("_BumpMap", new Vector2(2f, 7f));
                mat.EnableKeyword("_NORMALMAP");
            }

            AssetDatabase.CreateAsset(mat, PoolMaterialPath);
            return mat;
        }
    }
}
