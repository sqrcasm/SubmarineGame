using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    public enum DiverAction : byte
    {
        Jump = 1,
        Interact = 2,
        PickUp = 3,
        Flinch = 4,
    }

    /// <summary>
    /// Drives the diver's Animator for every peer from the controller's replicated state. Locomotion blend positions are
    /// matched to the clips' authored stride speeds so the boots stay planted (MotionSpeed scales playback beyond them).
    /// One-shot actions are replicated with a small RPC. The local owner's head is collapsed so the first-person camera
    /// never sees the inside of the helmet. Also plays footsteps.
    /// </summary>
    public class DiverAnimator : NetworkBehaviour
    {
        private static readonly int MoveXId = Animator.StringToHash("MoveX");
        private static readonly int MoveYId = Animator.StringToHash("MoveY");
        private static readonly int MotionSpeedId = Animator.StringToHash("MotionSpeed");
        private static readonly int SwimSpeedId = Animator.StringToHash("SwimSpeed");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private static readonly int SwimmingId = Animator.StringToHash("Swimming");
        private static readonly int SeatedId = Animator.StringToHash("Seated");
        private static readonly int DeadId = Animator.StringToHash("Dead");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        private static readonly int InteractId = Animator.StringToHash("Interact");
        private static readonly int PickUpId = Animator.StringToHash("PickUp");
        private static readonly int FlinchId = Animator.StringToHash("Flinch");

        [SerializeField] private Animator animator;
        [SerializeField] private DiverController controller;
        [Tooltip("Authored root speeds of the clips (m/s), from SK_Diver_clips.json.")]
        [SerializeField] private float walkStride = 1.2f;
        [SerializeField] private float sideStride = 0.84f;
        [SerializeField] private float runStride = 2.917f;
        [SerializeField] private float swimStride = 1.5f;
        [SerializeField] private float blendDamp = 0.12f;
        [SerializeField] private bool hideHeadForOwner = true;

        [Header("Footsteps")]
        [SerializeField] private float walkStepLength = 0.68f;
        [SerializeField] private float runStepLength = 1.05f;

        private Transform head;
        private Vector3 headScale = Vector3.one;
        private bool headHidden;
        private float stepAccumulator;
        private float airborneTime;

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (controller == null) controller = GetComponent<DiverController>();
            if (animator != null && animator.isHuman) head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (head != null) headScale = head.localScale;
        }

        public override void OnNetworkSpawn()
        {
            SetHeadHidden(IsOwner && hideHeadForOwner);
        }

        public override void OnNetworkDespawn()
        {
            SetHeadHidden(false);
        }

        private void SetHeadHidden(bool hidden)
        {
            headHidden = hidden;
            if (head != null) head.localScale = hidden ? headScale * 0.001f : headScale;
        }

        /// <summary>Local trigger plus replication to everyone else. Call on the owner.</summary>
        public void PlayAction(DiverAction action)
        {
            Trigger(action);
            if (IsSpawned && IsOwner) ActionRpc(action);
        }

        [Rpc(SendTo.NotOwner)]
        private void ActionRpc(DiverAction action) => Trigger(action);

        private void Trigger(DiverAction action)
        {
            if (animator == null) return;
            switch (action)
            {
                case DiverAction.Jump:
                    // The ledge climb fires Jump while swimming, where no transition consumes it; a stale trigger then
                    // played a phantom jump on landing (CR-29).
                    if (controller != null && controller.IsSwimming) break;
                    animator.SetTrigger(JumpId);
                    break;
                case DiverAction.Interact: animator.SetTrigger(InteractId); break;
                case DiverAction.PickUp: animator.SetTrigger(PickUpId); break;
                case DiverAction.Flinch: animator.SetTrigger(FlinchId); break;
            }
        }

        private void Update()
        {
            if (animator == null || controller == null || !IsSpawned) return;
            float dt = Time.deltaTime;

            bool owner = IsOwner;
            byte flags = owner ? LocalFlags() : controller.NetFlags;
            Vector2 v = owner ? controller.LocalPlanarVelocity : controller.NetMove;
            bool grounded = (flags & DiverController.FlagGrounded) != 0;
            bool swimming = (flags & DiverController.FlagSwimming) != 0;
            bool seated = (flags & DiverController.FlagSeated) != 0;
            bool dead = (flags & DiverController.FlagDead) != 0;

            // Debounce: a frame or two without ground contact (steps, slopes) must not start the fall animation.
            airborneTime = grounded || seated || swimming ? 0f : airborneTime + dt;
            animator.SetBool(GroundedId, airborneTime < 0.15f);
            animator.SetBool(SwimmingId, swimming);
            animator.SetBool(SeatedId, seated);
            animator.SetBool(DeadId, dead);

            float speed = v.magnitude;
            float x = 0f, y = 0f, motionSpeed = 1f;
            if (speed > 0.05f && !seated)
            {
                Vector2 dir = v / speed;
                // Natural speed on the walk ring in this direction (ellipse between forward and side strides).
                float natural = Mathf.Lerp(sideStride, walkStride, Mathf.Abs(dir.y));
                float radius;
                if (dir.y > 0.7f && speed > walkStride * 1.05f)
                {
                    float t = Mathf.Clamp01((speed - walkStride) / (runStride - walkStride));
                    radius = 1f + t;
                    motionSpeed = speed / Mathf.Lerp(walkStride, runStride, t);
                }
                else
                {
                    radius = Mathf.Min(1f, speed / natural);
                    motionSpeed = Mathf.Max(1f, speed / natural);
                }

                x = dir.x * radius;
                y = dir.y * radius;
            }

            animator.SetFloat(MoveXId, x, blendDamp, dt);
            animator.SetFloat(MoveYId, y, blendDamp, dt);
            animator.SetFloat(MotionSpeedId, Mathf.Clamp(motionSpeed, 0.5f, 1.8f), blendDamp, dt);
            animator.SetFloat(SwimSpeedId, Mathf.Clamp01(speed / swimStride), 0.25f, dt);

            if (grounded && !swimming && !seated && !dead) Footsteps(speed, dt);
            else stepAccumulator = 0f;
        }

        private byte LocalFlags()
        {
            byte f = 0;
            if (controller.IsGrounded) f |= DiverController.FlagGrounded;
            if (controller.IsSwimming) f |= DiverController.FlagSwimming;
            if (controller.IsSeated) f |= DiverController.FlagSeated;
            if (controller.IsDead) f |= DiverController.FlagDead;
            return f;
        }

        private void Footsteps(float speed, float dt)
        {
            if (speed < 0.3f)
            {
                stepAccumulator = Mathf.Min(stepAccumulator, walkStepLength * 0.5f);
                return;
            }

            float stepLength = Mathf.Lerp(walkStepLength, runStepLength, Mathf.InverseLerp(walkStride, runStride, speed));
            stepAccumulator += speed * dt;
            if (stepAccumulator < stepLength) return;
            stepAccumulator -= stepLength;
            float volume = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.5f, runStride, speed)) * (IsOwner ? 0.7f : 1f);
            SfxId id = controller.CurrentInterior != null || transform.parent != null ? SfxId.FootstepMetal : SfxId.FootstepGrate;
            AudioDirector.PlayOneShot(id, transform.position + Vector3.up * 0.05f, volume, transform);
        }

        private void LateUpdate()
        {
            // Animation never drives scale on a humanoid, but re-assert in case the rig was rebound.
            if (headHidden && head != null && head.localScale.x > 0.01f) head.localScale = headScale * 0.001f;
        }
    }
}
