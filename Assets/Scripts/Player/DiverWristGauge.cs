using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The bail-out bottle's wrist gauge (milestone 3, GameplayLoop §10): a small brass gauge strapped over the back of the
    /// left cuff, its needle on the bottle (200 bar full, down to empty over its 60 s). The wrist key raises the forearm to
    /// read it (DiverAnimator's wrist hold). Placed at runtime on the diver's left hand bone, on every peer: the back of the
    /// hand is worked out from the hand's own finger bones (the fingers' direction crossed with the thumb side), so the
    /// strap sits on the cuff whatever pose the model was saved in. The owner sees it only with the first-person arms
    /// (their own body draws shadows only); everyone else always sees it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiverWristGauge : MonoBehaviour
    {
        [SerializeField] private GameObject model;
        [Tooltip("How far out from the wrist joint, over the back of the hand, the strap's top sits (metres).")]
        [SerializeField] private float cuffRadius = 0.0669f;
        [Tooltip("How far toward the thumb the strap's top sits (metres): the forearm's ridge is off the back of the hand's line.")]
        [SerializeField] private float thumbward = 0.0156f;
        [Tooltip("How far back from the wrist joint, toward the elbow, the strap sits.")]
        [SerializeField] private float behindWrist = 0.05f;
        [SerializeField] private float scale = 1.25f;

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
            Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform index = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
            Transform little = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
            Transform middle = animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
            if (hand == null || index == null || little == null || middle == null) return;

            // In the hand's own frame: the fingers, the thumb side, and the back of the hand (left hand: fingers x thumb).
            Vector3 fingers = hand.InverseTransformPoint(middle.position).normalized;
            Vector3 thumb = (hand.InverseTransformPoint(index.position) - hand.InverseTransformPoint(little.position)).normalized;
            Vector3 back = Vector3.Cross(fingers, thumb).normalized;
            thumb = Vector3.Cross(back, fingers).normalized;

            GameObject go = Instantiate(model, hand, false);
            go.name = "WristGauge";
            gauge = go.transform;
            float handScale = Mathf.Max(1e-4f, hand.lossyScale.x);
            // Milestone 3, pass 1: the strap's circle centred on the sleeve's measured cross-section (build_wrist_gauge.py's
            // CUFF_R), which sits toward the thumb from the back of the hand; centred on the hand, the sleeve came through it.
            gauge.localPosition = (-fingers * behindWrist + back * cuffRadius + thumb * thumbward) / handScale;
            // The dial looks out of the back of the wrist, the strap round the forearm, and it reads as a watch does on a left
            // wrist held across the chest: 12 o'clock to the little finger's side (the far side), 3 o'clock to the hand.
            // (First built with 12 to the thumb: in the reading pose that's the near side, and the dial read upside down.)
            gauge.localRotation = Quaternion.LookRotation(back, -thumb);
            gauge.localScale = Vector3.one * (scale / handScale);
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = gameObject.layer;
                if (t.name.StartsWith("Needle_")) needle = t;
            }

            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            if (needle != null) needleRest = needle.localRotation;
            renderers = go.GetComponentsInChildren<Renderer>(true);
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
