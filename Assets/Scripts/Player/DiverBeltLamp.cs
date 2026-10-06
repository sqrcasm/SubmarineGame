using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The hand lamp clipped to the left of the diver's belt on a short lanyard (animation review: secondary motion).
    /// A damped pendulum hung from the pelvis: it trails the walk, swings out on turns and settles when the diver stops;
    /// slow and heavily damped in the water. Seated, it lies along the thigh. The owner sees it as a shadow only, like the
    /// rest of their body. Purely visual.
    /// </summary>
    [DefaultExecutionOrder(110)]   // after the animator, the IK and the lean
    public sealed class DiverBeltLamp : MonoBehaviour
    {
        private const float Length = 0.14f;                                   // clip to the lamp's centre of mass
        private static readonly Vector3 BeltOffset = new Vector3(-0.235f, 0.02f, 0.05f);   // from the pelvis, body axes

        [SerializeField] private GameObject lampModel;

        private DiverController controller;
        private Animator animator;
        private Transform pelvis;
        private Transform lamp;
        private Renderer[] renderers;
        private Vector3 bob, bobPrev;     // the lamp's centre of mass (world), this and last step
        private bool started;
        private bool ownerShadow;

        public void Configure(GameObject model) => lampModel = model;

        private void Awake()
        {
            controller = GetComponent<DiverController>();
            animator = GetComponentInChildren<Animator>(true);
        }

        private void Start()
        {
            if (lampModel == null || animator == null) return;
            pelvis = animator.GetBoneTransform(HumanBodyBones.Hips);
            GameObject go = Instantiate(lampModel, transform);
            go.name = "BeltLamp";
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
            lamp = go.transform;
            renderers = go.GetComponentsInChildren<Renderer>(true);
        }

        private void LateUpdate()
        {
            if (lamp == null || pelvis == null) return;
            bool owner = controller != null && controller.Animation != null && controller.Animation.OwnerView;
            if (owner != ownerShadow || !started)
            {
                ownerShadow = owner;
                foreach (Renderer r in renderers)
                    r.shadowCastingMode = owner ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
            }

            Transform body = animator.transform;
            Vector3 anchor = pelvis.position + body.rotation * BeltOffset;
            float dt = Mathf.Clamp(Time.deltaTime, 0f, 1f / 30f);
            bool seated = controller != null && controller.IsSeated;
            bool wet = WaterWorld.Instance != null && WaterWorld.Instance.IsUnderwater(anchor);

            if (!started || (bob - anchor).sqrMagnitude > 1f)
            {
                bob = bobPrev = anchor + Vector3.down * Length;
                started = true;
            }

            if (seated)
            {
                // Lying along the thigh, toward the knee.
                Vector3 along = (body.forward * 0.9f - body.up * 0.45f).normalized;
                bob = bobPrev = Vector3.Lerp(bob, anchor + along * Length, 1f - Mathf.Exp(-12f * dt));
            }
            else if (dt > 0f)
            {
                // Verlet: inertia with damping (damping ratio about 0.15 on the leather lanyard, 0.55 in the water; per second,
                // so the swing doesn't depend on the frame rate), gravity (buoyancy takes most of it underwater), the lanyard.
                float keep = Mathf.Exp(-(wet ? 9f : 2.5f) * dt);
                Vector3 gravity = Physics.gravity * (wet ? 0.25f : 1f);
                Vector3 next = bob + (bob - bobPrev) * keep + gravity * (dt * dt);
                bobPrev = bob;
                Vector3 dir = (next - anchor).normalized;
                // Keep it outside the leg and below the belt: no more than about 55 degrees off vertical, never inward.
                Vector3 local = body.InverseTransformDirection(dir);
                local.x = Mathf.Min(local.x, -0.05f);
                local.y = Mathf.Min(local.y, -0.57f);
                dir = body.TransformDirection(local.normalized);
                bob = anchor + dir * Length;
            }

            Vector3 hang = (bob - anchor).normalized;
            lamp.SetPositionAndRotation(anchor, Quaternion.FromToRotation(Vector3.down, hang) * Quaternion.LookRotation(Vector3.ProjectOnPlane(body.forward, Vector3.up), Vector3.up));
        }
    }
}
