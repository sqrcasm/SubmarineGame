using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Humanoid IK for the HD diver (playtest pass B2, issues AN-001/AN-005), on the Model next to its Animator:
    ///   Feet (base layer IK pass): each foot is ray-cast to the ground under its animated position (inside a sub the
    ///   ray runs in the interior proxy, where the collision lives) and set on it with the swing lift kept; the pelvis
    ///   drops to the lower foot; soles align to the slope up to 25 degrees. While a clip's stance curve (FootL/FootR)
    ///   says the foot is planted, it is locked in the support frame (the sub or the world) so blends, starts, stops
    ///   and deck motion can't skate it.
    ///   Look-at: the torso turns toward where the camera looks (the Mark V helmet is bolted to the corselet, so the
    ///   look must come from the spine); the visual body may lag the camera yaw.
    ///   Hands (actions layer IK pass): the throttle and ballast lever knobs while piloting, and the interaction point
    ///   during interact / pick-up clips.
    ///   Root motion: only the turn-in-place clips carry yaw; it is applied to the body (the capsule follows the camera).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class DiverIK : MonoBehaviour
    {
        private static readonly int FootLId = Animator.StringToHash("FootL");
        private static readonly int FootRId = Animator.StringToHash("FootR");
        private const int GroundMask = (1 << GameLayers.Default) | (1 << GameLayers.Submarine) | (1 << GameLayers.SubWalk);
        private const int ProxyMask = 1 << GameLayers.InteriorProxy;

        [SerializeField] private DiverAnimator diverAnimator;
        [SerializeField] private float rayAbove = 0.5f;
        [SerializeField] private float rayBelow = 0.6f;
        [SerializeField] private float footRadius = 0.05f;
        [SerializeField] private float maxFootAngle = 25f;
        [SerializeField] private float pelvisDownHalfLife = 0.05f;
        [SerializeField] private float pelvisUpHalfLife = 0.1f;
        [SerializeField] private float lockReleaseDistance = 0.22f;

        private struct Foot
        {
            public AvatarIKGoal Goal;
            public int Curve;
            public bool Locked;
            public bool[] PointLocked;     // heel, ball, toe tip: each pins where it touched down this stance
            public Vector3[] PointLock;    // ... in the support frame
            public Vector3 Offset;         // horizontal correction applied to the ankle target
            public float Weight;
            public float GroundDelta;
            public Vector3 Target;
            public Quaternion Rotation;
            public bool HasGround;
            public Vector3 AnimGoal;
            public Quaternion AnimRot;
            public Vector3[] Sole;         // heel, ball, toe tip in the goal frame (calibrated while standing)
            public Vector3 BallJoint;      // the ball (toes) joint in the goal frame: the pivot of the heel-off roll
            public Vector3 LastTarget;     // review: the ankle goal set this frame
            public Quaternion Tilt;        // smoothed slope alignment of the sole
            public float Pivot;            // 0..1: how much the heel pin is released for a turn's pivot on the ball
        }

        private Animator animator;
        private Foot left, right;
        private readonly Vector3[] solePoints = new Vector3[3];
        private readonly float[] soleHeights = new float[3];
        private float pelvisOffset;
        private float lookWeight;
        private float handWeightL, handWeightR;
        private Transform helmLeft, helmRight;
        private Vector3 helmLeftLocal, helmRightLocal;
        private Vector3 reachPoint;
        private bool reachRight;
        private float reachTime = -10f;
        private int gripLayerL = -1, gripLayerR = -1;
        private CarryVisual carry;

        public bool FeetEnabled { get; set; } = true;
        private bool calibrated;
        private bool goalsSampled;

        /// <summary>Review counters (PlaytestBot "diver"): frames each foot spent locked.</summary>
        public int LockFramesL { get; private set; }
        public int LockFramesR { get; private set; }
        public bool LockedL => left.Locked;
        public bool LockedR => right.Locked;
        public bool Calibrated => calibrated;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            if (diverAnimator == null) diverAnimator = GetComponentInParent<DiverAnimator>();
            left = new Foot { Goal = AvatarIKGoal.LeftFoot, Curve = FootLId, Rotation = Quaternion.identity, Sole = new Vector3[3], PointLocked = new bool[3], PointLock = new Vector3[3], Tilt = Quaternion.identity };
            right = new Foot { Goal = AvatarIKGoal.RightFoot, Curve = FootRId, Rotation = Quaternion.identity, Sole = new Vector3[3], PointLocked = new bool[3], PointLock = new Vector3[3], Tilt = Quaternion.identity };
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                gripLayerL = animator.GetLayerIndex("GripL");
                gripLayerR = animator.GetLayerIndex("GripR");
            }
        }

        /// <summary>Hands on the helm: the lever transforms plus each knob's local offset.</summary>
        public void SetHelm(Transform leftLever, Vector3 leftKnobLocal, Transform rightLever, Vector3 rightKnobLocal)
        {
            helmLeft = leftLever;
            helmLeftLocal = leftKnobLocal;
            helmRight = rightLever;
            helmRightLocal = rightKnobLocal;
        }

        /// <summary>Reach for a world point with the nearer hand during the next interact / pick-up clip.</summary>
        public void Reach(Vector3 worldPoint)
        {
            reachPoint = worldPoint;
            reachTime = Time.time;
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            reachRight = local.x > -0.08f;
        }

        private void OnAnimatorMove()
        {
            // Root motion is otherwise unused (the CharacterController moves the capsule): only turn clips have yaw.
            if (animator == null || diverAnimator == null) return;
            float yaw = Mathf.DeltaAngle(0f, animator.deltaRotation.eulerAngles.y);
            if (Mathf.Abs(yaw) > 1e-4f) diverAnimator.ApplyBodyRotation(yaw);
        }

        private void OnAnimatorIK(int layer)
        {
            if (diverAnimator == null) return;
            DiverController c = diverAnimator.Controller;
            byte flags = diverAnimator.Flags;
            bool grounded = (flags & DiverController.FlagGrounded) != 0;
            bool seated = (flags & DiverController.FlagSeated) != 0;
            bool swimming = (flags & DiverController.FlagSwimming) != 0;
            bool dead = (flags & DiverController.FlagDead) != 0;
            if (layer == 0)
            {
                Feet(FeetEnabled && c != null && grounded && !seated && !swimming && !dead, c);
                Look(c, seated, swimming, dead);
            }
            else
            {
                Hands(c, seated);
            }
        }

        // ------------------------------------------------------------------ feet

        private void Feet(bool standing, DiverController c)
        {
            float dt = Time.deltaTime;
            Vector3 up = transform.up;
            Transform support = transform.root != transform ? diverAnimator.transform.parent : null;
            SubmarineInterior interior = c != null ? c.CurrentInterior : null;

            Probe(ref left, standing, interior, up);
            Probe(ref right, standing, interior, up);

            // Pelvis: drop to the lower foot (never raise above the animation), fast down, slower up.
            float want = standing ? Mathf.Min(0f, Mathf.Min(left.HasGround ? left.GroundDelta : 0f, right.HasGround ? right.GroundDelta : 0f)) : 0f;
            want = Mathf.Max(want, -0.35f);
            float hl = want < pelvisOffset ? pelvisDownHalfLife : pelvisUpHalfLife;
            pelvisOffset = Mathf.Lerp(want, pelvisOffset, Mathf.Pow(0.5f, dt / hl));
            animator.bodyPosition += up * pelvisOffset;

            Apply(ref left, standing, support, dt);
            Apply(ref right, standing, support, dt);
        }

        private void Probe(ref Foot f, bool standing, SubmarineInterior interior, Vector3 up)
        {
            f.HasGround = false;
            Vector3 goal = animator.GetIKPosition(f.Goal);
            Quaternion rot = animator.GetIKRotation(f.Goal);
            f.AnimGoal = goal;
            f.AnimRot = rot;
            goalsSampled = true;
            if (!standing) return;
            float bottom = f.Goal == AvatarIKGoal.LeftFoot ? animator.leftFeetBottomHeight : animator.rightFeetBottomHeight;
            // The animated sole's lift above the model's own floor plane (keeps steps and swings intact).
            float lift = Vector3.Dot(goal - transform.position, up) - bottom;
            Vector3 origin = goal + up * rayAbove;
            if (!CastDown(origin, -up, rayAbove + rayBelow, footRadius, interior, out Vector3 point, out Vector3 normal)) return;
            Vector3 sole = point + up * Mathf.Max(lift, 0f);
            f.Target = sole + up * bottom;
            f.GroundDelta = Vector3.Dot(f.Target - goal, up);
            // Slope alignment only on real slopes (over 3 degrees), smoothed: on flat decks a sphere cast catching a
            // tile edge returned slanted normals and swung the planted ball around the pinned ankle (B2 loop 6).
            float angle = Vector3.Angle(up, normal);
            Quaternion want = angle < 3f ? Quaternion.identity
                : angle > maxFootAngle ? Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(up, normal), maxFootAngle / angle)
                : Quaternion.FromToRotation(up, normal);
            f.Tilt = Quaternion.Slerp(f.Tilt, want, 1f - Mathf.Pow(0.5f, Time.deltaTime / 0.08f));
            f.Rotation = f.Tilt * rot;
            f.HasGround = true;
        }

        private void Apply(ref Foot f, bool standing, Transform support, float dt)
        {
            float stance = animator.GetFloat(f.Curve);
            Vector3 up = transform.up;
            bool active = standing && f.HasGround && calibrated;
            if (active && stance > 0.35f)
            {
                // Each sole point (heel, ball, toe tip) pins where it touches down while the clip says the foot is
                // planted; the ankle correction is the soft blend of the pinned points' pulls, weighted by how close
                // each point is to the floor (so the heel-to-toe roll hands over smoothly; a hard lowest-point choice
                // flipped between points and re-anchored every frame).
                Vector3 shift = up * f.GroundDelta;
                Vector3 acc = Vector3.zero;
                float wsum = 0f;
                Vector3[] pts = solePoints;     // reused scratch: this ran 4 allocations a frame (pass E perf capture)
                float[] hs = soleHeights;
                for (int k = 0; k < 3; k++)
                {
                    pts[k] = f.AnimGoal + f.AnimRot * f.Sole[k] + shift;
                    hs[k] = Vector3.Dot(pts[k] - shift - transform.position, up);
                }

                // The ball is pinned at its joint, not the sole point under it: the foot rolls about the joint with the
                // toes flat, so the sole point slid ~0.5 cm through push-off while the joint stays put (B2 loop 8).
                pts[1] = f.AnimGoal + f.AnimRot * f.BallJoint + shift;

                // Pin the foot as one rigid set when the ball comes down (foot flat), so the three pins agree; locking
                // each point at its own touch-down set the heel's pin a few cm off the ball's and they fought (loop 6).
                // Heel strike: pin the heel alone until the ball comes down (the foot rolls onto it).
                if (!f.PointLocked[0] && !f.PointLocked[1] && stance > 0.9f && hs[0] < 0.01f)
                {
                    f.PointLocked[0] = true;
                    f.PointLock[0] = ToSupport(support, pts[0] + f.Offset);
                }

                // (2.5 cm: in a diagonal blend the ball may never quite reach the floor.)
                if (!f.PointLocked[1] && stance > 0.9f && hs[1] < 0.025f)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        f.PointLocked[k] = true;
                        f.PointLock[k] = ToSupport(support, pts[k] + f.Offset);
                    }
                }

                // Heel and ball only: the toe tip rides the toes bone, which bends at heel-off; modelled rigid with the
                // foot it read as below the floor and dragged the ball through push-off (B2 loop 6). A stepping turn
                // pivots the foot on its ball: the heel pin fades out over 0.15 s and, while faded, follows the heel
                // round, so it fades back in where the heel now is (switching it off and on in one frame popped the
                // planted foot 1-4 cm at both ends of the turn, B2 loop 8).
                bool turningNow = diverAnimator != null && diverAnimator.IsTurning;
                f.Pivot = Mathf.MoveTowards(f.Pivot, turningNow ? 1f : 0f, dt / 0.15f);
                if (f.Pivot > 0f && f.PointLocked[0]) f.PointLock[0] = ToSupport(support, pts[0] + f.Offset);
                for (int k = 0; k < 2; k++)
                {
                    Vector3 pk = pts[k];
                    float h = hs[k];
                    if (!f.PointLocked[k]) continue;
                    float w = Mathf.Exp(-Mathf.Max(0f, h) / 0.006f) * (k == 0 ? 1f - f.Pivot : 1f);
                    acc += Vector3.ProjectOnPlane(FromSupport(support, f.PointLock[k]) - pk, up) * w;
                    wsum += w;
                }

                f.Locked = wsum > 1e-3f;
                if (f.Locked)
                {
                    Vector3 pull = acc / wsum;
                    if (pull.sqrMagnitude > lockReleaseDistance * lockReleaseDistance)
                    {
                        // The body moved off (teleport, shove): let go.
                        for (int k = 0; k < 3; k++) f.PointLocked[k] = false;
                        f.Locked = false;
                    }
                    else
                    {
                        f.Offset = pull * Mathf.Clamp01((stance - 0.35f) / 0.25f);
                    }
                }
            }
            else
            {
                for (int k = 0; k < 3; k++) f.PointLocked[k] = false;
                f.Locked = false;
            }

            if (!f.Locked) f.Offset = Vector3.MoveTowards(f.Offset, Vector3.zero, dt * 0.9f);
            if (!active) f.Offset = Vector3.zero;

            // No foot IK until the sole points are calibrated (that needs one frame of the plain animated pose).
            float want = active ? 1f : 0f;
            f.Weight = Mathf.MoveTowards(f.Weight, want, dt / 0.12f);
            if (f.Locked)
            {
                if (f.Goal == AvatarIKGoal.LeftFoot) LockFramesL++;
                else LockFramesR++;
            }

            animator.SetIKPositionWeight(f.Goal, f.Weight);
            animator.SetIKRotationWeight(f.Goal, f.Weight * 0.85f);
            if (f.Weight > 0f)
            {
                animator.SetIKPosition(f.Goal, f.Target + f.Offset);
                animator.SetIKRotation(f.Goal, f.Rotation);
                f.LastTarget = f.Target + f.Offset;
            }
        }

        private static Vector3 ToSupport(Transform support, Vector3 world) => support != null ? support.InverseTransformPoint(world) : world;

        private static Vector3 FromSupport(Transform support, Vector3 local) => support != null ? support.TransformPoint(local) : local;

        /// <summary>Calibrates the sole points (heel under the ankle, ball, toe tip) in each foot goal frame, on the
        /// first frame the diver stands with no IK applied (bones = animated pose, feet flat on the model floor).</summary>
        /// <summary>Review counters: mean and max horizontal distance (m) between a locked ball and the final toes bone.</summary>
        public float LockDriftMean => lockDriftN > 0 ? lockDriftSum / lockDriftN : 0f;
        public float LockDriftMax { get; private set; }
        public float TargetMissSum;
        public float ModelErrSum, RotErrSum;
        public float ModelErrMean => lockDriftN > 0 ? ModelErrSum / lockDriftN : 0f;
        public float RotErrMean => lockDriftN > 0 ? RotErrSum / lockDriftN : 0f;
        private Quaternion calFootToGoalL = Quaternion.identity, calFootToGoalR = Quaternion.identity;
        private Quaternion CalFootToGoal(HumanBodyBones toe) => toe == HumanBodyBones.LeftToes ? calFootToGoalL : calFootToGoalR;
        public float TargetMissMean => lockDriftN > 0 ? TargetMissSum / lockDriftN : 0f;
        private float lockDriftSum;
        private int lockDriftN;

        public void ResetLockDrift()
        {
            lockDriftSum = 0f;
            lockDriftN = 0;
            LockDriftMax = 0f;
            TargetMissSum = 0f;
            ModelErrSum = 0f;
            RotErrSum = 0f;
        }

        private void LateUpdate()
        {
            if (calibrated)
            {
                Transform support = diverAnimator != null ? diverAnimator.transform.parent : null;
                MeasureLock(ref left, HumanBodyBones.LeftToes, support);
                MeasureLock(ref right, HumanBodyBones.RightToes, support);
            }

            if (calibrated || !goalsSampled || left.Weight > 0.001f || right.Weight > 0.001f) return;
            if (!Calibrate(ref left, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes)) return;
            if (!Calibrate(ref right, HumanBodyBones.RightFoot, HumanBodyBones.RightToes)) return;
            calibrated = true;
        }

        /// <summary>Review counters for one foot (no allocation: the tuple array this replaced cost 380 B a frame).</summary>
        private void MeasureLock(ref Foot f, HumanBodyBones toe, Transform support)
        {
            if (!f.Locked || !f.PointLocked[1] || f.Weight < 0.99f) return;
            Transform t = animator.GetBoneTransform(toe);
            float dd = Vector3.ProjectOnPlane(FromSupport(support, f.PointLock[1]) - t.position, transform.up).magnitude;
            lockDriftSum += dd;
            lockDriftN++;
            LockDriftMax = Mathf.Max(LockDriftMax, dd);
            Transform ft = animator.GetBoneTransform(toe == HumanBodyBones.LeftToes ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
            TargetMissSum += (ft.position - f.LastTarget).magnitude;
            // Model check: the ball predicted from the goal frame vs the real toes joint (horizontal).
            Vector3 predicted = f.LastTarget + f.AnimRot * f.BallJoint;
            ModelErrSum += Vector3.ProjectOnPlane(predicted - t.position, transform.up).magnitude;
            RotErrSum += Quaternion.Angle(f.AnimRot, ft.rotation * Quaternion.Inverse(CalFootToGoal(toe)));
        }

        private bool Calibrate(ref Foot f, HumanBodyBones footBone, HumanBodyBones toeBone)
        {
            Transform foot = animator.GetBoneTransform(footBone), toes = animator.GetBoneTransform(toeBone);
            if (foot == null || toes == null) return false;
            Vector3 up = transform.up;
            float floor = Vector3.Dot(transform.position, up);
            Vector3 OnFloor(Vector3 p) => p - up * (Vector3.Dot(p, up) - floor);
            Vector3 fwd = Vector3.ProjectOnPlane(toes.position - foot.position, up).normalized;
            Quaternion inv = Quaternion.Inverse(f.AnimRot);
            // Constant offset between the foot bone and its IK goal rotation (review check).
            if (footBone == HumanBodyBones.LeftFoot) calFootToGoalL = Quaternion.Inverse(f.AnimRot) * foot.rotation;
            else calFootToGoalR = Quaternion.Inverse(f.AnimRot) * foot.rotation;
            f.Sole[0] = inv * (OnFloor(foot.position) - fwd * 0.03f - f.AnimGoal);
            f.Sole[1] = inv * (OnFloor(toes.position) - f.AnimGoal);
            f.Sole[2] = inv * (OnFloor(toes.position + fwd * 0.079f) - f.AnimGoal);
            f.BallJoint = inv * (toes.position - f.AnimGoal);
            return true;
        }

        private static bool CastDown(Vector3 origin, Vector3 dir, float distance, float radius, SubmarineInterior interior, out Vector3 point, out Vector3 normal)
        {
            point = default;
            normal = Vector3.up;
            if (interior != null)
            {
                // Inside a sub the collision is the axis-aligned interior proxy: cast there in interior-local axes.
                Vector3 localOrigin = interior.WorldToLocal(origin);
                Vector3 localDir = interior.transform.InverseTransformDirection(dir);
                Vector3 proxyOrigin = interior.LocalToProxy(localOrigin);
                if (!Physics.Raycast(proxyOrigin, localDir, out RaycastHit ph, distance, ProxyMask, QueryTriggerInteraction.Ignore)
                    && !Physics.SphereCast(proxyOrigin, radius, localDir, out ph, distance, ProxyMask, QueryTriggerInteraction.Ignore))
                    return false;
                Vector3 proxyPoint = proxyOrigin + localDir * Vector3.Dot(ph.point - proxyOrigin, localDir);
                point = interior.LocalToWorld(interior.ProxyToLocal(proxyPoint));
                normal = interior.transform.TransformDirection(ph.normal);
                return true;
            }

            // A ray gives the floor right under the foot and its face normal; the sphere is only the fallback for gaps.
            if (!Physics.Raycast(origin, dir, out RaycastHit hit, distance, GroundMask, QueryTriggerInteraction.Ignore)
                && !Physics.SphereCast(origin, radius, dir, out hit, distance, GroundMask, QueryTriggerInteraction.Ignore)) return false;
            point = origin + dir * Vector3.Dot(hit.point - origin, dir);
            normal = hit.normal;
            return true;
        }

        // ------------------------------------------------------------------ look

        private void Look(DiverController c, bool seated, bool swimming, bool dead)
        {
            float want = c == null || dead ? 0f : swimming ? 0.35f : seated ? 0.6f : 1f;
            lookWeight = Mathf.MoveTowards(lookWeight, want, Time.deltaTime / 0.3f);
            if (lookWeight <= 0f || c == null) return;
            Transform cam = c.IsOwner ? c.CameraTransform : null;
            Vector3 target = cam != null && cam != c.transform
                ? cam.position + cam.forward * 8f
                : c.transform.position + Vector3.up * 1.6f + c.transform.forward * 8f;
            // Body 0.35 / head 0.6, clamp 0.5: the chest turns about a third of the way, the helmet rides it.
            animator.SetLookAtWeight(lookWeight, 0.35f, 0.6f, 0f, 0.5f);
            animator.SetLookAtPosition(target);
        }

        // ------------------------------------------------------------------ hands

        private void Hands(DiverController c, bool seated)
        {
            float dt = Time.deltaTime;
            bool helm = c != null && seated && helmLeft != null && helmRight != null;
            float reachW = ReachWeight();
            // Carrying (AN-007): both hands on the sides of the carried piece, unless a reach takes one of them.
            if (carry == null && c != null) carry = c.GetComponent<CarryVisual>();
            bool holding = !helm && carry != null && carry.Carrying;
            float hold = holding ? 0.9f : 0f;
            float wl = helm ? 1f : !reachRight && reachW > 0f ? reachW : hold;
            float wr = helm ? 1f : reachRight && reachW > 0f ? reachW : hold;
            handWeightL = Mathf.MoveTowards(handWeightL, wl, dt / 0.25f);
            handWeightR = Mathf.MoveTowards(handWeightR, wr, dt / 0.25f);
            Vector3 lp = helm ? helmLeft.TransformPoint(helmLeftLocal) : !reachRight && reachW > 0f ? reachPoint : holding ? carry.LeftGrip : reachPoint;
            Vector3 rp = helm ? helmRight.TransformPoint(helmRightLocal) : reachRight && reachW > 0f ? reachPoint : holding ? carry.RightGrip : reachPoint;
            // The hand goal is the wrist: put the inside of the closing fist on the knob instead (B2 loop 8: the
            // wrist sat on the knob and the open palm hovered past it), and close the fingers as the hand arrives.
            SetHand(AvatarIKGoal.LeftHand, handWeightL, lp - GripOffset(true));
            SetHand(AvatarIKGoal.RightHand, handWeightR, rp - GripOffset(false));
            if (gripLayerL >= 0) animator.SetLayerWeight(gripLayerL, handWeightL);
            if (gripLayerR >= 0) animator.SetLayerWeight(gripLayerR, handWeightR);
        }

        /// <summary>Wrist to the centre of the closing fist (between the palm and the middle finger joints), from the
        /// last frame's bones; the hand turns slowly while it holds a control, so the one-frame lag is invisible.</summary>
        private Vector3 GripOffset(bool leftHand)
        {
            Transform hand = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform m1 = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            Transform m2 = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftMiddleIntermediate : HumanBodyBones.RightMiddleIntermediate);
            Transform i2 = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftIndexIntermediate : HumanBodyBones.RightIndexIntermediate);
            Transform r2 = animator.GetBoneTransform(leftHand ? HumanBodyBones.LeftRingIntermediate : HumanBodyBones.RightRingIntermediate);
            if (hand == null || m1 == null || m2 == null) return Vector3.zero;
            Vector3 palm = Vector3.Lerp(hand.position, m1.position, 0.5f);
            Vector3 curl = ((i2 != null ? i2.position : m2.position) + m2.position + (r2 != null ? r2.position : m2.position)) / 3f;
            return (palm + curl) * 0.5f - hand.position;
        }

        private void SetHand(AvatarIKGoal goal, float w, Vector3 point)
        {
            animator.SetIKPositionWeight(goal, w);
            animator.SetIKRotationWeight(goal, 0f);
            if (w > 0f) animator.SetIKPosition(goal, point);
        }

        /// <summary>Rises over the reach phase of an interact / pick-up clip (0.15-0.35 of it), holds, releases by 0.85.</summary>
        private float ReachWeight()
        {
            if (Time.time - reachTime > 3f || animator.layerCount < 2) return 0f;
            AnimatorStateInfo st = animator.GetCurrentAnimatorStateInfo(1);
            if (st.IsName("Empty") || st.IsName("Carry")) return 0f;
            float t = st.normalizedTime;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.35f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.65f, 0.85f, t))) * 0.85f;
        }
    }
}
