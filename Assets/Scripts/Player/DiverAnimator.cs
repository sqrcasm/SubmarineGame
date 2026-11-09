using SubGame.Core;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace SubGame
{
    public enum DiverAction : byte
    {
        Jump = 1,
        Interact = 2,
        PickUp = 3,
        Flinch = 4,
        InteractHeavy = 5,
        Climb = 6,
        IdleLook = 7,
        IdleGauge = 8,
    }

    /// <summary>
    /// Drives the HD diver's Animator (AC_DiverHD) for every peer from the controller's replicated state (playtest pass
    /// B2). Locomotion blend positions are the clips' measured ground speeds in m/s, so feeding the deck-relative
    /// velocity keeps the boots planted; MotionSpeed only stretches playback beyond the blend ring. The visual body lags
    /// the camera yaw while standing and catches up with a stepping turn clip (body yaw lives on the Model child; the
    /// capsule still turns with the camera). Footsteps and the camera bob come from the legs' FootL/FootR stance curves.
    /// For the owner the body renders shadow-only and the first-person arms mesh shows only while the hands are busy
    /// (see UpdateArms). One-shot actions replicate through a small RPC; DiverIK (on the Model) does the feet, look-at
    /// and hand IK.
    /// </summary>
    public class DiverAnimator : NetworkBehaviour
    {
        private static readonly int MoveXId = Animator.StringToHash("MoveX");
        private static readonly int MoveZId = Animator.StringToHash("MoveZ");
        private static readonly int MotionSpeedId = Animator.StringToHash("MotionSpeed");
        private static readonly int GateId = Animator.StringToHash("MotionSpeedGate");
        private static readonly int SwimSpeedId = Animator.StringToHash("SwimSpeed");
        private static readonly int GroundedId = Animator.StringToHash("Grounded");
        private static readonly int SwimmingId = Animator.StringToHash("Swimming");
        private static readonly int SeatedId = Animator.StringToHash("Seated");
        private static readonly int DeadId = Animator.StringToHash("Dead");
        private static readonly int DieId = Animator.StringToHash("Die");
        private static readonly int CarryingId = Animator.StringToHash("Carrying");
        private static readonly int JumpId = Animator.StringToHash("Jump");
        private static readonly int ClimbId = Animator.StringToHash("Climb");
        private static readonly int TurnLeftId = Animator.StringToHash("TurnLeft");
        private static readonly int TurnRightId = Animator.StringToHash("TurnRight");
        private static readonly int InteractId = Animator.StringToHash("Interact");
        private static readonly int InteractHeavyId = Animator.StringToHash("InteractHeavy");
        private static readonly int PickUpId = Animator.StringToHash("PickUp");
        private static readonly int FlinchId = Animator.StringToHash("Flinch");
        private static readonly int IdleLookId = Animator.StringToHash("IdleLook");
        private static readonly int IdleGaugeId = Animator.StringToHash("IdleGauge");
        private static readonly int BreathPhaseId = Animator.StringToHash("BreathPhase");
        private static readonly int EmptyStateId = Animator.StringToHash("Empty");
        // Milestone 3: holding the wrist gauge up (Idle_Gauge held at its reading frame by WristTime).
        private static readonly int WristId = Animator.StringToHash("Wrist");
        private static readonly int WristTimeId = Animator.StringToHash("WristTime");
        private static readonly int WristHoldId = Animator.StringToHash("WristHold");
        private static readonly int CarryStateId = Animator.StringToHash("Carry");
        private static readonly int TurnLeftStateId = Animator.StringToHash("TurnLeft");
        private static readonly int TurnRightStateId = Animator.StringToHash("TurnRight");

        [SerializeField] private Animator animator;
        [SerializeField] private DiverController controller;
        [SerializeField] private DiverIK ik;
        [SerializeField] private Renderer[] bodyRenderers;
        [SerializeField] private Renderer armsRenderer;

        [Header("Clip speeds (m/s, from SK_DiverHD_clips.json)")]
        [SerializeField] private float walkForward = 1.083f;
        [SerializeField] private float walkBack = 0.929f;
        [SerializeField] private float walkSide = 0.45f;
        [SerializeField] private float trot = 2.0f;
        [SerializeField] private float blendDamp = 0.1f;

        [Header("Body yaw")]
        [SerializeField] private float turnThreshold = 65f;
        [SerializeField] private float catchUpHalfLife = 0.12f;

        [Header("First-person arms")]
        [Tooltip("Show the owner's arms while they hold scrap in both hands.")]
        [SerializeField] private bool armsWhileCarrying = true;
        [Tooltip("Show the owner's arms while their hands grip the helm levers.")]
        [SerializeField] private bool armsAtHelm = true;
        [Tooltip("Seconds the arms stay after a hands action ends, so back-to-back actions do not flicker.")]
        [SerializeField] private float armsLinger = 0.12f;

        private float airborneTime;
        private bool wasDead;
        private float bodyYaw;                 // offset of the Model from the capsule's yaw (degrees)
        private float lastRootYaw;
        private bool turning;
        private float turnScale = 1f;
        private float yawRate;                 // smoothed camera yaw rate (deg/s)
        private float settled;                 // seconds the camera has been still while standing
        private float actionWeight;
        private float actionHold;
        private float prevFootL, prevFootR;
        private float lastStrike = -10f;
        private float stepPeriod = 0.6f;
        private int lastFoot;
        private bool ownerView;
        private float handsHold;               // a hands action was triggered: show the arms before the state switches
        private float armsLeft;
        private bool handsOnHelm;

        /// <summary>Phase within the current step (0 at heel strike, 1 at the next) and the foot that struck last
        /// (-1 left, +1 right). Valid while walking; the camera bob follows it.</summary>
        public float StepPhase { get; private set; }

        public int StepFoot => lastFoot;
        public bool GaitValid { get; private set; }
        public float BodyYawOffset => bodyYaw;
        public Animator Animator => animator;
        public DiverController Controller => controller;
        public bool IsTurning => turning;

        /// <summary>This frame's state flags (the owner's own, the replicated ones on other peers).</summary>
        public byte Flags { get; private set; }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (controller == null) controller = GetComponent<DiverController>();
            if (ik == null && animator != null) ik = animator.GetComponent<DiverIK>();
        }

        public override void OnNetworkSpawn()
        {
            lastRootYaw = transform.eulerAngles.y;
            SetOwnerView(IsOwner);
        }

        public override void OnNetworkDespawn()
        {
            SetOwnerView(false);
        }

        /// <summary>The owner sees only the first-person arms (and those only while the hands are busy); the full body
        /// still casts its shadow.</summary>
        private void SetOwnerView(bool owner)
        {
            ownerView = owner;
            // The owner's body is never "visible" (shadows and arms only): keep it animating regardless of culling.
            if (animator != null) animator.cullingMode = owner ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullUpdateTransforms;
            if (bodyRenderers != null)
            {
                foreach (Renderer r in bodyRenderers)
                {
                    if (r != null) r.shadowCastingMode = owner ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                }
            }

            if (armsRenderer != null)
            {
                armsRenderer.enabled = owner && armsLeft > 0f;
                armsRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        private Vector3 pendingReach;
        private bool hasPendingReach;

        /// <summary>The next interact / pick-up reaches for this point (set by DiverInteractor just before it fires).</summary>
        public void SetReachTarget(Vector3 worldPoint)
        {
            pendingReach = worldPoint;
            hasPendingReach = true;
        }

        /// <summary>Review tooling (PlaytestBot "diver"): render the owner's full body as other players see it.</summary>
        public void DebugThirdPerson(bool on) => SetOwnerView(IsOwner && !on);

        /// <summary>True while the body renders shadow-only (the owner's first-person view).</summary>
        public bool OwnerView => ownerView;

        /// <summary>True while the owner's first-person arms are drawn (review tooling and tests).</summary>
        public bool ArmsVisible => armsRenderer != null && armsRenderer.enabled;

        /// <summary>Review tooling (PlaytestBot "diver"): the next idle variation starts after this many seconds still.</summary>
        public void DebugIdleSoon(float seconds)
        {
            idleFor = 0f;
            nextIdleVariation = seconds;
        }

        /// <summary>Local trigger plus replication to everyone else. Call on the owner.</summary>
        public void PlayAction(DiverAction action)
        {
            bool reach = hasPendingReach && (action == DiverAction.Interact || action == DiverAction.InteractHeavy || action == DiverAction.PickUp);
            if (reach && ik != null) ik.Reach(pendingReach);
            Trigger(action);
            if (IsSpawned && IsOwner) ActionRpc(action, reach, pendingReach);
            hasPendingReach = false;
        }

        [Rpc(SendTo.NotOwner)]
        private void ActionRpc(DiverAction action, bool reach, Vector3 point)
        {
            if (reach && ik != null) ik.Reach(point);
            Trigger(action);
        }

        /// <summary>Piloting: hands go to the ballast (left) and throttle (right) lever knobs. Called on every peer.</summary>
        public void OnSeatChanged(PilotSeat seat)
        {
            handsOnHelm = false;
            if (ik == null) return;
            if (seat == null || seat.Vessel == null)
            {
                ik.SetHelm(null, Vector3.zero, null, Vector3.zero);
                return;
            }

            SubLever ballast = null, throttle = null;
            foreach (SubLever lever in seat.Vessel.GetComponentsInChildren<SubLever>(true))
            {
                if (lever.LeverKind == SubLever.Kind.Ballast) ballast = lever;
                else if (lever.LeverKind == SubLever.Kind.Throttle) throttle = lever;
            }

            ik.SetHelm(ballast != null ? ballast.transform : null, KnobLocal(ballast), throttle != null ? throttle.transform : null, KnobLocal(throttle));
            handsOnHelm = ballast != null && throttle != null;
        }

        /// <summary>The top of a lever's mesh in its own space: where a hand closes on it.</summary>
        private static Vector3 KnobLocal(SubLever lever)
        {
            if (lever == null) return Vector3.zero;
            MeshFilter mf = lever.GetComponentInChildren<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return Vector3.up * 0.2f;
            Bounds b = mf.sharedMesh.bounds;
            Vector3 top = b.center + Vector3.up * (b.extents.y * 0.8f);
            return lever.transform.InverseTransformPoint(mf.transform.TransformPoint(top));
        }

        private void Trigger(DiverAction action)
        {
            if (animator == null) return;
            switch (action)
            {
                case DiverAction.Jump:
                    // The ledge climb used to fire Jump while swimming (CR-29); it has its own action now.
                    if (controller != null && controller.IsSwimming) break;
                    animator.SetTrigger(JumpId);
                    break;
                case DiverAction.Climb:
                    animator.SetTrigger(ClimbId);
                    handsHold = 0.3f;
                    break;
                case DiverAction.Interact:
                    Action(InteractId);
                    handsHold = 0.3f;
                    break;
                case DiverAction.InteractHeavy:
                    Action(InteractHeavyId);
                    handsHold = 0.3f;
                    break;
                case DiverAction.PickUp:
                    Action(PickUpId);
                    handsHold = 0.3f;
                    break;
                case DiverAction.Flinch: Action(FlinchId); break;
                case DiverAction.IdleLook: Action(IdleLookId); break;
                case DiverAction.IdleGauge: Action(IdleGaugeId); break;
            }
        }

        private void Action(int trigger)
        {
            animator.SetTrigger(trigger);
            actionHold = 0.25f;                    // raise the layer before the state machine has switched
        }

        private void Update()
        {
            if (animator == null || controller == null || !IsSpawned) return;
            float dt = Time.deltaTime;

            bool owner = IsOwner;
            byte flags = owner ? LocalFlags() : controller.NetFlags;
            Flags = flags;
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
            if (dead && !wasDead) animator.SetTrigger(DieId);
            wasDead = dead;
            // Carried scrap shows in the hands (CarryVisual, AN-007): the upper body takes the Carry pose.
            if (carry == null) carry = GetComponent<CarryVisual>();
            bool carrying = carry != null && carry.Carrying && !seated && !swimming && !dead;
            animator.SetBool(CarryingId, carrying);
            UpdateWrist((flags & DiverController.FlagWrist) != 0 && !seated && !swimming && !dead && !carrying, dt);

            UpdateBodyYaw(v, seated || swimming || dead, dt);

            // Velocity in the body's frame (the Model may lag the capsule's yaw).
            Vector2 body = Rotate(v, -bodyYaw);
            float speed = body.magnitude;
            float ring = RingSpeed(body, controller.IsSprinting || (flags & DiverController.FlagSprinting) != 0);
            // The pace (milestone 2): lead boots on the bottom and the weight carried slow the walk, so the clips play at
            // that share of their rate (MotionSpeed) with the blend on the ring, and the boots stay planted. Below the
            // paced speed the blend runs toward the idle, as a slow stick always did; above it the clips play faster.
            float pace = Pace(flags);
            float paced = ring * pace;
            float motionSpeed = speed > paced && ring > 0.01f ? Mathf.Clamp(speed / ring, pace, 1.35f) : pace;
            Vector2 blend = speed > 1e-4f && paced > 0.01f ? body * (ring * Mathf.Min(1f, speed / paced) / speed) : body;
            animator.SetFloat(MoveXId, blend.x, blendDamp, dt);
            animator.SetFloat(MoveZId, blend.y, blendDamp, dt);
            animator.SetFloat(MotionSpeedId, motionSpeed, blendDamp, dt);
            animator.SetFloat(GateId, speed);
            animator.SetFloat(SwimSpeedId, speed, 0.25f, dt);

            UpdateActionLayer(dt);
            UpdateArms(carrying, seated && !dead, dt);
            UpdateGait(grounded && !swimming && !seated && !dead, speed);
            UpdateBreath(owner, speed, dead, dt);
            UpdateIdleVariation(owner, grounded && !swimming && !seated && !dead, speed, dt);
            UpdateLean(body, grounded && !swimming && !seated && !dead, dt);
        }

        /// <summary>The share of the gait clips' rate this diver walks at: the lead boots' pace on the bottom times what the
        /// load leaves. The owner reads its controller; other peers work it out from the replicated flags and hands.</summary>
        private float Pace(byte flags)
        {
            if (IsOwner) return controller.Pace;
            if (inventory == null) inventory = GetComponent<PlayerInventory>();
            float load = inventory != null ? inventory.SpeedFactor : 1f;
            return ((flags & DiverController.FlagWeighted) != 0 ? controller.SeabedPace : 1f) * load;
        }

        /// <summary>Inertia lean (AN weight): the torso pitches into a push-off and settles back against a stop, from the
        /// change in forward speed (body frame), smoothed so steady walking reads upright. In lead boots the diver also
        /// leans into the water while walking (milestone 2).</summary>
        private void UpdateLean(Vector2 bodyVelocity, bool onFoot, float dt)
        {
            float forward = bodyVelocity.y;
            float accel = dt > 0f ? (forward - lastForward) / dt : 0f;
            lastForward = forward;
            float target = onFoot ? Mathf.Clamp(accel / 3.6f, -1f, 1f) : 0f;   // full lean at the walk's 3.6 m/s2 push-off
            if (onFoot && (Flags & DiverController.FlagWeighted) != 0)
                target = Mathf.Clamp(target + 0.9f * Mathf.Clamp01(forward / (walkForward * controller.SeabedPace)), -1f, 1f);
            lean = Mathf.Lerp(lean, target, 1f - Mathf.Exp(-dt / 0.12f));
        }

        /// <summary>The lean is a rotation of the chest after the animator and its IK, so it cannot move the planted feet
        /// (as additive spine muscles did: the humanoid solve shifts the hips to keep the centre of mass).</summary>
        private void LateUpdate()
        {
            if (animator == null || Mathf.Abs(lean) < 0.002f) return;
            if (leanChest == null)
            {
                leanChest = animator.GetBoneTransform(HumanBodyBones.Chest);
                leanUpper = animator.GetBoneTransform(HumanBodyBones.UpperChest);
            }

            Vector3 axis = animator.transform.right;
            float degrees = lean > 0f ? lean * 6f : lean * 4f;
            if (leanChest != null) leanChest.rotation = Quaternion.AngleAxis(degrees * (leanUpper != null ? 0.6f : 1f), axis) * leanChest.rotation;
            if (leanUpper != null) leanUpper.rotation = Quaternion.AngleAxis(degrees * 0.4f, axis) * leanUpper.rotation;
        }

        /// <summary>The additive breathing layer: the owner follows the helmet audio's breaths (BreathingAudio); other
        /// divers breathe on their own clock, faster and deeper after they have been moving fast.</summary>
        private void UpdateBreath(bool owner, float speed, bool dead, float dt)
        {
            if (breathLayer < 0) breathLayer = animator.GetLayerIndex("Breath");
            if (breathLayer < 0) return;
            float phase, depth;
            if (owner && BreathingAudio.Active)
            {
                phase = BreathingAudio.Phase;
                depth = BreathingAudio.Depth;
            }
            else
            {
                breathEffort = Mathf.MoveTowards(breathEffort, speed > walkForward * 1.4f ? 1f : 0f, dt / (speed > walkForward * 1.4f ? 6f : 25f));
                breathClock += dt * Mathf.Lerp(14f, 26f, breathEffort) / 60f;
                phase = Mathf.Repeat(breathClock, 1f);
                depth = 0.6f + 0.4f * breathEffort;
            }

            animator.SetFloat(BreathPhaseId, phase);
            animator.SetLayerWeight(breathLayer, dead ? 0f : depth);
        }

        /// <summary>Natural speed on the blend ring in this direction, through the measured clip speeds: forward (or
        /// trot), the 45-degree diagonals (hips-turned walks at the walk's own speed), the side steps and back,
        /// piecewise-linear in angle between them. DiverController.GaitSpeed moves the capsule on the same ring.</summary>
        private float RingSpeed(Vector2 dir, bool sprint)
        {
            if (dir.sqrMagnitude < 1e-6f) return walkForward;
            Vector2 d = dir.normalized;
            float ang = Mathf.Atan2(Mathf.Abs(d.x), d.y) * Mathf.Rad2Deg;   // 0 forward .. 180 back
            float fwd = sprint ? trot : walkForward;
            if (ang <= 45f) return Mathf.Lerp(fwd, walkForward, ang / 45f);
            if (ang <= 90f) return Mathf.Lerp(walkForward, walkSide, (ang - 45f) / 45f);
            if (ang <= 135f) return Mathf.Lerp(walkSide, walkBack, (ang - 90f) / 45f);
            return walkBack;
        }

        private static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c + v.y * s, -v.x * s + v.y * c);
        }

        /// <summary>The Model keeps its world facing while the capsule turns under it; past the threshold a 90-degree
        /// stepping turn plays (its yaw arrives through DiverIK.OnAnimatorMove). Moving off, sitting, swimming or dying
        /// catches the body up smoothly.</summary>
        private void UpdateBodyYaw(Vector2 v, bool locked, float dt)
        {
            float rootYaw = transform.eulerAngles.y;
            float delta = Mathf.DeltaAngle(lastRootYaw, rootYaw);
            lastRootYaw = rootYaw;
            bodyYaw = Mathf.Clamp(bodyYaw - delta, -170f, 170f);
            if (dt > 0f) yawRate = Mathf.Lerp(yawRate, Mathf.Abs(delta) / dt, 1f - Mathf.Exp(-dt / 0.1f));

            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(0);
            turning = st.shortNameHash == TurnLeftStateId || st.shortNameHash == TurnRightStateId || animator.IsInTransition(0) && (animator.GetNextAnimatorStateInfo(0).shortNameHash == TurnLeftStateId || animator.GetNextAnimatorStateInfo(0).shortNameHash == TurnRightStateId);
            bool moving = v.sqrMagnitude > 0.15f * 0.15f;
            settled = moving || locked || yawRate > 50f ? 0f : settled + dt;
            if (locked || moving)
            {
                bodyYaw *= Mathf.Pow(0.5f, dt / catchUpHalfLife);
            }
            else if (!turning && yawRate < 50f && (Mathf.Abs(bodyYaw) > turnThreshold || (Mathf.Abs(bodyYaw) > 25f && settled > 0.75f)))
            {
                // Research row 19: step round once the camera has (nearly) stopped: at once past the threshold, or as a
                // small corrective step after 0.75 s still. Positive offset = body yawed clockwise of the camera, so
                // the body steps round to the left. The clip turns 90 degrees; its yaw is scaled to the gap.
                turnScale = Mathf.Clamp(Mathf.Abs(bodyYaw) / 90f, 0.25f, 1.2f);
                settled = 0f;
                animator.SetTrigger(bodyYaw > 0f ? TurnLeftId : TurnRightId);
            }

            if (Mathf.Abs(bodyYaw) < 0.01f) bodyYaw = 0f;
            animator.transform.localRotation = Quaternion.Euler(0f, bodyYaw, 0f);
        }

        /// <summary>Called by DiverIK with the yaw a turn clip produced this frame.</summary>
        public void ApplyBodyRotation(float yawDegrees)
        {
            bodyYaw = Mathf.Clamp(bodyYaw + yawDegrees * turnScale, -170f, 170f);
            animator.transform.localRotation = Quaternion.Euler(0f, bodyYaw, 0f);
        }

        private int breathLayer = -1;
        private float idleFor;
        private float nextIdleVariation = 12f;
        private bool lastIdleWasLook;

        /// <summary>Idle variations (believability): after 10-18 s standing still, with no menu open, the owner's diver
        /// looks around or checks the wrist gauge (upper body; replicated like any action). Moving off fades it out.</summary>
        private void UpdateIdleVariation(bool owner, bool onFoot, float speed, float dt)
        {
            if (animator.layerCount < 2) return;
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(1);
            bool inVariation = st.shortNameHash == IdleLookId || st.shortNameHash == IdleGaugeId;
            if (inVariation && (speed > 0.25f || !onFoot) && !animator.IsInTransition(1)) animator.CrossFadeInFixedTime(EmptyStateId, 0.3f, 1);
            if (!owner) return;
            bool still = onFoot && speed < 0.05f && actionWeight < 0.01f && !(carry != null && carry.Carrying) && !UIState.InputBlocked;
            idleFor = still ? idleFor + dt : 0f;
            if (idleFor < nextIdleVariation) return;
            lastIdleWasLook = !lastIdleWasLook;
            PlayAction(lastIdleWasLook ? DiverAction.IdleLook : DiverAction.IdleGauge);
            idleFor = 0f;
            nextIdleVariation = Random.Range(10f, 18f);
        }
        private float lean;
        private float lastForward;
        private Transform leanChest, leanUpper;
        private CarryVisual carry;
        private PlayerInventory inventory;
        private float breathClock;
        private float breathEffort;

        private int wristParams = -1;     // -1 unknown; 0 the controller predates the wrist hold; 1 it has it
        private float wristTime;
        private bool wristUp;

        /// <summary>Milestone 3: the wrist key holds the left forearm up to read the bail-out bottle's gauge. The pose is
        /// Idle_Gauge's own, held at its reading frame (WristTime 0.47 of the clip); raising runs the clip's way up from 0.12,
        /// lowering its way down to 0.9 while the layer hands back. Every peer runs it from the replicated flag.</summary>
        private void UpdateWrist(bool raised, float dt)
        {
            if (wristParams < 0)
            {
                // Only once the controller is playing: an Animator that hasn't initialised lists no parameters, and caching
                // that would leave the wrist down for the whole session.
                AnimatorControllerParameter[] parameters = animator.isInitialized ? animator.parameters : null;
                if (parameters == null || parameters.Length == 0) return;
                wristParams = 0;
                foreach (AnimatorControllerParameter p in parameters)
                    if (p.nameHash == WristTimeId) wristParams = 1;
            }

            if (wristParams == 0) return;
            if (raised && !wristUp) wristTime = 0.12f;
            wristUp = raised;
            wristTime = Mathf.MoveTowards(wristTime, raised ? 0.47f : 0.9f, dt / (raised ? 0.75f : 0.6f));
            animator.SetBool(WristId, raised);
            animator.SetFloat(WristTimeId, wristTime);
        }

        /// <summary>True while the left forearm is up reading the wrist gauge, or on its way there (the playtest bot).</summary>
        public bool WristUp => wristUp;

        /// <summary>The wrist's parameter check for the playtest bot: "unknown", "missing" or "ready".</summary>
        public string WristParams => wristParams < 0 ? "unknown" : wristParams == 0 ? "missing" : "ready";

        private void UpdateActionLayer(float dt)
        {
            if (animator.layerCount < 2) return;
            actionHold = Mathf.Max(0f, actionHold - dt);
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(1);
            bool busy = actionHold > 0f || st.shortNameHash != EmptyStateId || animator.IsInTransition(1);
            actionWeight = Mathf.MoveTowards(actionWeight, busy ? 1f : 0f, dt / 0.15f);
            animator.SetLayerWeight(1, actionWeight);
        }

        /// <summary>First-person arms (playtest feedback 2026-10): the owner sees their own arms only while the hands
        /// do something: an interact or pick-up clip (a door, a terminal, a lever, scrap), the ledge climb, holding
        /// scrap, and gripping the helm levers. Walking, swimming, flinching and the idle variations keep them out of
        /// view. The arms appear with the clip's first frames, while the hand is still low, and stay until the clip has
        /// handed back (its exit transition) plus a short linger.</summary>
        private void UpdateArms(bool carrying, bool seated, float dt)
        {
            if (armsRenderer == null) return;
            handsHold = Mathf.Max(0f, handsHold - dt);
            bool busy = handsHold > 0f || HandsClip() || (armsWhileCarrying && carrying) || (armsAtHelm && seated && handsOnHelm);
            armsLeft = busy ? armsLinger : Mathf.Max(0f, armsLeft - dt);
            bool show = ownerView && (busy || armsLeft > 0f);
            if (armsRenderer.enabled != show) armsRenderer.enabled = show;
        }

        /// <summary>An interact / pick-up (or, when shown, carry) state on the action layer, or the climb on the base
        /// layer, is playing or being blended into.</summary>
        private bool HandsClip()
        {
            if (animator.layerCount >= 2)
            {
                if (IsHandsState(animator.GetCurrentAnimatorStateInfo(1).shortNameHash)) return true;
                if (animator.IsInTransition(1) && IsHandsState(animator.GetNextAnimatorStateInfo(1).shortNameHash)) return true;
            }

            if (animator.GetCurrentAnimatorStateInfo(0).shortNameHash == ClimbId) return true;
            return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).shortNameHash == ClimbId;
        }

        private bool IsHandsState(int hash) => hash == InteractId || hash == InteractHeavyId || hash == PickUpId || (armsWhileCarrying && hash == CarryStateId) || hash == WristHoldId;

        /// <summary>Footsteps and the gait phase from the legs' stance curves (heel strike = the curve crossing 0.6).</summary>
        private void UpdateGait(bool walking, float speed)
        {
            DiverStance.Read(animator, out float fl, out float fr);
            bool active = walking && (speed > 0.15f || turning);
            if (active)
            {
                if (fl >= 0.6f && prevFootL < 0.6f) Strike(-1, speed);
                if (fr >= 0.6f && prevFootR < 0.6f) Strike(+1, speed);
            }

            prevFootL = fl;
            prevFootR = fr;
            float since = Time.time - lastStrike;
            GaitValid = active && since < stepPeriod * 1.6f;
            StepPhase = GaitValid ? Mathf.Clamp01(since / Mathf.Max(0.2f, stepPeriod)) : 0f;
            if (IsOwner && CameraRig.Local != null) CameraRig.Local.SetGait(StepPhase, GaitValid, lastFoot);
        }

        private void Strike(int foot, float speed)
        {
            float now = Time.time;
            float gap = now - lastStrike;
            if (gap > 0.2f && gap < 1.5f) stepPeriod = Mathf.Lerp(stepPeriod, gap, 0.5f);
            lastStrike = now;
            lastFoot = foot;
            Transform t = animator.GetBoneTransform(foot < 0 ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            Vector3 at = t != null ? t.position : transform.position;
            float volume = Mathf.Lerp(0.45f, 1f, Mathf.InverseLerp(0.3f, trot, speed)) * (IsOwner ? 0.7f : 1f);
            SfxId id = controller.CurrentInterior != null || transform.parent != null ? SfxId.FootstepMetal : SurfaceAt(at);
            AudioDirector.PlayOneShot(id, at, volume, transform);
            if (IsOwner && CameraRig.Local != null) CameraRig.Local.Footfall(Mathf.InverseLerp(0.3f, trot, speed));
        }

        /// <summary>Station floors (AU-001): grating (the grate tiles, the gangway) rattles, deck plate thuds. On the bottom
        /// (milestone 2) the boots sink into silt or ring on the chapel's stone.</summary>
        private static SfxId SurfaceAt(Vector3 foot)
        {
            if (!Physics.Raycast(foot + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.8f, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore))
                return SfxId.FootstepMetal;
            // Object.name makes a string on every read: each collider's surface is worked out once.
            if (SurfaceByCollider.TryGetValue(hit.collider, out SfxId known)) return known;
            SfxId surface = SurfaceOf(hit.collider.transform);
            SurfaceByCollider[hit.collider] = surface;
            return surface;
        }

        private static readonly System.Collections.Generic.Dictionary<Collider, SfxId> SurfaceByCollider = new System.Collections.Generic.Dictionary<Collider, SfxId>();

        private static SfxId SurfaceOf(Transform t)
        {
            string n = t.name;
            if (n.StartsWith("Seabed", System.StringComparison.Ordinal)) return SfxId.FootstepSilt;
            if (n.StartsWith("SM_Chapel", System.StringComparison.Ordinal) || (t.parent != null && t.parent.name.StartsWith("SM_Chapel", System.StringComparison.Ordinal)))
                return n.Contains("Grate") ? SfxId.FootstepGrate : SfxId.FootstepStone;
            bool grating = n.Contains("Grate") || n.Contains("Gangway") || (t.parent != null && t.parent.name.Contains("Gangway"));
            return grating ? SfxId.FootstepGrate : SfxId.FootstepMetal;
        }

        private byte LocalFlags()
        {
            byte f = 0;
            if (controller.IsGrounded) f |= DiverController.FlagGrounded;
            if (controller.IsSwimming) f |= DiverController.FlagSwimming;
            if (controller.IsSeated) f |= DiverController.FlagSeated;
            if (controller.IsDead) f |= DiverController.FlagDead;
            if (controller.IsSprinting) f |= DiverController.FlagSprinting;
            if (controller.IsWeighted) f |= DiverController.FlagWeighted;
            if (controller.WristRaised) f |= DiverController.FlagWrist;
            return f;
        }
    }
}
