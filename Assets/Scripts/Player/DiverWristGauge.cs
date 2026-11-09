using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The bail-out bottle's wrist gauge (milestone 3, GameplayLoop §10): a small brass gauge strapped round the glove's rubber
    /// gauntlet on the left forearm, its needle on the bottle (200 bar full, down to empty over its 60 s). The wrist key raises
    /// the forearm to read it (DiverAnimator's wrist hold). Placed at runtime on the diver's left forearm bone, on every peer,
    /// centred on the gauntlet's axis (from the skinned meshes' bind poses); the back of the wrist is worked out from the
    /// hand's own finger bones (the fingers' direction crossed with the thumb side), so the dial faces out whatever pose the
    /// model was saved in. The owner sees it only with the first-person arms (their own body draws shadows only); everyone
    /// else always sees it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiverWristGauge : MonoBehaviour
    {
        [SerializeField] private GameObject model;
        [Tooltip("The strap's inner radius at its middle, in the model's units (build_wrist_gauge.py's CUFF_R): the glove's "
                 + "gauntlet there plus 1 mm, over the drawing scale.")]
        [SerializeField] private float strapRadius = 0.0448f;
        [Tooltip("How far back from the wrist joint, toward the elbow, the strap's middle sits (metres).")]
        [SerializeField] private float behindWrist = 0.05f;
        [Tooltip("How far round the forearm from the back of the wrist the dial sits (degrees, about the forearm's axis pointing "
                 + "up the arm): on the forearm it no longer turns with the hand, and the reading pose's twist is the hand's. At 0 "
                 + "the raised dial faced 46 degrees off the eye (on the hand, 26); 20 brings it back to 26 and keeps the case on the "
                 + "back of the wrist (the wrist bot's report).")]
        [SerializeField] private float dialRoll = 20f;
        [SerializeField] private float scale = 1.25f;

        /// <summary>The strap's taper along the forearm (build_wrist_gauge.py's TAPER): the gauntlet's cone, 50 mm at the wrist to
        /// 64 mm 125 mm up, wider toward the elbow.</summary>
        public const float StrapTaper = (0.064f - 0.05f) / 0.125f;

        /// <summary>The strap's inner radius at its middle, in the model's units (the strap-fit report).</summary>
        public float StrapRadius => strapRadius;

        /// <summary>How far round the forearm the dial sits from the back of the wrist (the wrist bot's report).</summary>
        public float DialRoll => dialRoll;

        private DiverController diver;
        private DiverAnimator diverAnimator;
        private Transform gauge, needle;
        private Quaternion needleRest;
        private Renderer[] renderers;
        private float shown = -1f;
        private bool lastVisible = true;

        /// <summary>Where the needle points, 0..1 of its sweep (the playtest bot reads it).</summary>
        public float Needle { get; private set; } = 1f;
        public Transform Gauge => gauge;

        public void Configure(GameObject gaugeModel) => model = gaugeModel;

        private void Awake()
        {
            diver = GetComponent<DiverController>();
            diverAnimator = GetComponent<DiverAnimator>();
        }

        private void Start()
        {
            Animator animator = GetComponentInChildren<Animator>();
            if (model == null || animator == null || !animator.isHuman) return;
            Transform forearm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform index = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            Transform little = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
            Transform middle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            if (forearm == null || hand == null || index == null || little == null || middle == null) return;

            // The milestone 3 follow-up (P2-1): the strap goes round the glove's rubber gauntlet, a cone bound to the forearm bone
            // alone (build_diver_hd.py tucks the sleeve inside it). So the gauge rides that bone, centred on the cone's axis, and
            // sits on the cone in every pose; on the hand, the strap swung off it whenever the wrist bent.
            Vector3 axisLocal = forearm.InverseTransformDirection(hand.position - forearm.position).normalized;
            Vector3 wristLocal = forearm.InverseTransformPoint(hand.position);
            ConeAxis(forearm, hand, ref axisLocal, ref wristLocal);
            Vector3 axis = forearm.TransformDirection(axisLocal).normalized;   // toward the hand
            // The dial looks out of the back of the wrist, worked out from the hand's own bones (the fingers crossed with the thumb
            // side), whatever pose the model was saved in.
            Vector3 back = Vector3.ProjectOnPlane(Vector3.Cross(middle.position - hand.position, index.position - little.position), axis).normalized;
            back = Quaternion.AngleAxis(dialRoll, -axis) * back;   // round the cone, which keeps the strap's fit
            Vector3 thumb = Vector3.Cross(back, axis);

            GameObject go = Instantiate(model, forearm, false);
            go.name = "WristGauge";
            gauge = go.transform;
            // The pivot is the strap's inner top: its radius (as drawn) out from the axis, over the back of the wrist. The dial
            // reads as a watch does on a left wrist held across the chest: 12 o'clock to the little finger's side (the far side),
            // 3 o'clock to the hand. (First built with 12 to the thumb: in the reading pose that's the near side, and it read
            // upside down.) The model's +X, where the strap widens with the cone, points up the forearm.
            Vector3 middleOfStrap = forearm.TransformPoint(wristLocal) - axis * behindWrist;
            gauge.SetPositionAndRotation(middleOfStrap + back * (strapRadius * scale), Quaternion.LookRotation(back, -thumb));
            gauge.localScale = Vector3.one * (scale / Mathf.Max(1e-4f, forearm.lossyScale.x));
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = gameObject.layer;
                if (t.name.StartsWith("Needle_")) needle = t;
            }

            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            if (needle != null) needleRest = needle.localRotation;
            renderers = go.GetComponentsInChildren<Renderer>(true);
        }

        /// <summary>
        /// The gauntlet cone's axis and the wrist joint in the forearm bone's frame, exactly: build_diver_hd.py lays the cone along
        /// the rest pose's X through the wrist joint, so they are read from a skinned mesh's bind poses, whatever pose the bones
        /// are in now (the elbow-to-wrist line runs a degree off it, which put the strap's middle 0.9 mm off the cone). Leaves the
        /// elbow-to-wrist estimate when no mesh is skinned to both bones.
        /// </summary>
        private void ConeAxis(Transform forearm, Transform hand, ref Vector3 axisLocal, ref Vector3 wristLocal)
        {
            foreach (SkinnedMeshRenderer smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                Transform[] bones = smr.bones;
                int f = System.Array.IndexOf(bones, forearm), h = System.Array.IndexOf(bones, hand);
                Matrix4x4[] binds = smr.sharedMesh.bindposes;
                if (f < 0 || h < 0 || f >= binds.Length || h >= binds.Length) continue;
                // A bind pose maps the mesh's space to the bone's: the cone runs along the mesh's X, through the hand bone's origin.
                Vector3 wrist = binds[f].MultiplyPoint3x4(binds[h].inverse.MultiplyPoint3x4(Vector3.zero));
                Vector3 x = binds[f].MultiplyVector(Vector3.right).normalized;
                if (Vector3.Dot(x, wrist) < 0f) x = -x;   // toward the hand
                axisLocal = x;
                wristLocal = wrist;
                return;
            }
        }

        private void LateUpdate()
        {
            if (gauge == null || diver == null) return;
            // The owner's own wrist shows with the first-person arms only: otherwise it would hang in the view without a hand.
            // (When the owner's view is set to third person for review, it shows as everyone else sees it.)
            bool visible = !diver.IsOwner || (diverAnimator != null && (diverAnimator.ArmsVisible || !diverAnimator.OwnerView));
            if (visible != lastVisible)
            {
                lastVisible = visible;
                foreach (Renderer r in renderers) r.enabled = visible;
            }

            GameConfig config = GameSession.ActiveConfig;
            float full = config != null ? Mathf.Max(1f, config.BottleSeconds) : 60f;
            float target = Mathf.Clamp01(diver.Breath.bottle / full);
            // A Bourdon tube's needle: quick, with a little lag.
            Needle = shown < 0f ? target : Mathf.MoveTowards(Needle, target, Time.deltaTime * 1.5f);
            shown = Needle;
            if (needle != null) needle.localRotation = needleRest * Quaternion.AngleAxis(Mathf.Lerp(-135f, 135f, Needle), Vector3.forward);
        }
    }
}
