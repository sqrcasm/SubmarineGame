using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Clean waterline crossing: a quad just in front of the near plane, drawn with SG_WaterlineOverlay, tints the part
    /// of the view below the local water level and draws a thin meniscus. Only enabled while the lens is within reach
    /// of the surface, so it costs nothing the rest of the time.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class WaterlineOverlay : MonoBehaviour
    {
        [SerializeField] private Material material;
        [SerializeField] private float activeBand = 0.9f;

        private Camera cam;
        private MeshRenderer quad;

        public void Configure(Material overlayMaterial) => material = overlayMaterial;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (material == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "WaterlineOverlay";
            Destroy(go.GetComponent<Collider>());
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            quad = go.GetComponent<MeshRenderer>();
            quad.sharedMaterial = material;
            quad.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quad.receiveShadows = false;
            quad.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            quad.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            quad.enabled = false;
        }

        private void LateUpdate()
        {
            if (quad == null) return;
            float level = UnderwaterEnvironment.WaterLevelAtCamera;
            bool near = Mathf.Abs(transform.position.y - level) < activeBand;
            if (quad.enabled != near) quad.enabled = near;
            if (!near) return;

            // Fit the quad to the frustum slice just beyond the near plane.
            float d = cam.nearClipPlane + 0.01f;
            float h = 2f * d * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.08f;
            Transform t = quad.transform;
            t.localPosition = new Vector3(0f, 0f, d);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(h * cam.aspect, h, 1f);
        }
    }
}
