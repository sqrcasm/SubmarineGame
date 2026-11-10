using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// First-person controller for the hard-hat diver (owner-authoritative, NGO). Three movement spaces:
    /// world (own CharacterController), submarine interior (a CharacterController in the sub's static proxy, see
    /// <see cref="SubmarineInterior"/>; the visible body is parented to the sub), and seated at the pilot station.
    /// With the chest under water the diver swims in the moon pool's column (<see cref="WaterWorld.InSwimColumn"/>) and
    /// everywhere else walks the bottom in lead boots (milestone 2): the same walk at a heavy pace, low gravity, small hops
    /// and no swimming up, in open water and in the flooded airlock alike. What the diver carries slows every gait
    /// (<see cref="CarryModel"/>).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [RequireComponent(typeof(DiverInput))]
    // Runs before UnderwaterEnvironment (-50) so the environment samples this frame's camera pose (eye height, bob,
    // shake) when the camera crosses the waterline. Input is read on demand, so running early adds no latency.
    [DefaultExecutionOrder(-60)]
    public class DiverController : NetworkBehaviour, IPlayerProbe
    {
        public static DiverController Local { get; private set; }
        private static readonly Dictionary<ulong, DiverController> ByClient = new Dictionary<ulong, DiverController>();

        public const byte FlagGrounded = 1, FlagSwimming = 2, FlagSeated = 4, FlagDead = 8, FlagSprinting = 16, FlagWeighted = 32, FlagWrist = 64;

        [Header("References")]
        [SerializeField] private Transform cameraPivot;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private AudioListener audioListener;
        [SerializeField] private CameraRig cameraRig;
        [SerializeField] private DiverAnimator diverAnimator;
        [SerializeField] private DiverInteractor interactor;
        private BreathingAudio breathing;

        [Header("On foot (lead boots)")]
        // Lead-boot gait (playtest pass B2, AN-003): the speeds are the HD diver clips' measured ground speeds, so the
        // locomotion blend plays at 1x (walk 1.08 m/s at 100 steps/min, the 45-degree diagonals the same, back 0.93,
        // side step 0.45, trot 2.0). See GaitSpeed.
        [SerializeField] private float walkSpeed = 1.08f;
        [SerializeField] private float sprintSpeed = 2.0f;
        [SerializeField] private float backwardFactor = 0.86f;
        [SerializeField] private float strafeFactor = 0.42f;
        // Lead boots get going over about 0.3 s and stop in about 0.2 s (AN weight: 3.6 m/s2 is inside the 2.5-4 m/s2
        // range the gait research gives for a weighted suit; 4.5 read as light on the first step).
        [SerializeField] private float acceleration = 3.6f;
        [SerializeField] private float deceleration = 5f;
        [SerializeField] private float airControl = 0.25f;
        [SerializeField] private float jumpHeight = 0.6f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float killY = -400f;

        [Header("Swimming")]
        [SerializeField] private float swimSpeed = 1.5f;
        [SerializeField] private float swimVerticalSpeed = 1.4f;
        [SerializeField] private float swimAcceleration = 2.2f;
        [SerializeField] private float sinkSpeed = 0.3f;
        [SerializeField] private float chestHeight = 1.25f;
        [SerializeField] private float climbReach = 2.0f;

        [Header("Seabed (lead boots, milestone 2)")]
        [Tooltip("Under water outside the moon pool: the walk's speeds times this. DiverAnimator plays the walk clips at the "
                 + "same share of their rate, so the boots stay planted (forward 0.62 m/s).")]
        [SerializeField] private float seabedPace = 0.574f;
        // Heavy but answering: 0.62 m/s in about 0.4 s, a stop in about a quarter of a second (the water holds you).
        [SerializeField] private float seabedAcceleration = 1.6f;
        [SerializeField] private float seabedDeceleration = 2.4f;
        [Tooltip("What the water leaves of gravity with lead boots and a suit full of air (m/s2).")]
        [SerializeField] private float seabedGravity = -3.2f;
        [SerializeField] private float seabedHopHeight = 0.3f;
        [SerializeField] private float seabedAirControl = 0.35f;
        [Tooltip("The fastest a diver sinks off a ledge (m/s).")]
        [SerializeField] private float seabedMaxSink = 2.2f;

        [Header("Look")]
        [SerializeField] private float lookSensitivity = 0.09f;
        [SerializeField] private float gamepadLookSpeed = 140f;
        [SerializeField] private float minPitch = -80f;
        [SerializeField] private float maxPitch = 82f;
        [SerializeField] private float seatedYawLimit = 115f;
        [Tooltip("How far a crewmate's beam, as the Congregation's rule reads it, may point from their body's facing on this "
                 + "peer (degrees): on foot the owner sends its body's own yaw, which a peer draws 0.1-0.16 s behind the look, "
                 + "so turns up to about 600 degrees a second stay inside it; a faster flick's beam trails its view for a few "
                 + "hundredths of a second, like latency (pass 2, R2-1, R2-14, D-155).")]
        [SerializeField] private float lookYawSlack = 90f;
        [SerializeField] private float standingEyeHeight = 1.72f;
        [SerializeField] private float seatedEyeHeight = 1.28f;
        [Tooltip("Holding the wrist key glances down to the raised wrist gauge: the view eases to at least this pitch (degrees "
                 + "down) and back on release (milestone 3; the gauge sits about 50 degrees below the level view).")]
        [SerializeField] private float wristGlancePitch = 44f;

        private readonly NetworkVariable<byte> netFlags = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private readonly NetworkVariable<Vector2> netMove = new NetworkVariable<Vector2>(Vector2.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        // The diver's breathing (milestone 3, D-124): the server steps it (SubmarineVessel's air) and every peer reads it.
        private readonly NetworkVariable<uint> netBreath = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // Where the diver looks, for every peer (milestone 4): the helmet lamp is the Congregation's gaze, so the server must
        // know where each diver's beam points, and a crewmate's beam follows their eyes on every screen (it used to stay
        // level on everyone else's). The view's pitch as drawn in tenths of a degree (low half) and its yaw in the world
        // (high half, a full turn in 65,536 steps), sent when either moves half a degree. The yaw rides along since pass 1
        // (R1-5): the server read it from the body as interpolated, a tenth of a second behind the pitch.
        private readonly NetworkVariable<uint> netLook = new NetworkVariable<uint>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private float viewPitch;             // the owner's pitch as drawn, the wrist glance included
        private float remotePitch;           // a crewmate's, eased toward the replicated value
        private Transform helmetLamp;
        private Light helmetLight;
        private NetworkTransform netTransform;
        private float resendTransformAt = -1f;
        private Vector3 restCheck;           // the owner: where the diver last moved or turned to, and when (pass 2, P2-3)
        private float restYaw;
        private float movedAt;
        private bool restSent = true;
        private DiverBreath serverBreath;
        private bool serverBreathReady;
        private float serverDownAt = -100f;
        private BreathSource serverSource = BreathSource.Station;
        private float wristGlance;           // 0..1: how far the view has glanced down to the wrist gauge

        private CharacterController worldCC;
        private DiverInput input;
        private Vector3 velocity;            // in the active movement frame (world, or sub-local while aboard)
        private float yaw;                   // body yaw in the active frame
        private float pitch;
        private float seatedYaw;
        private bool grounded;
        private bool sprinting;
        private bool swimming;
        private bool weighted;               // lead boots on the bottom (under water, outside the swim column)
        private bool underwater;             // the chest is under water, swimming or walking
        private bool steepContact;           // this move touched footing too steep to stand on (world only)
        private bool flatContact;            // ...and footing it can stand on
        private bool dead;
        private float airTime;
        private float eyeHeight;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation = Quaternion.identity;

        private SubmarineInterior interior;
        private CharacterController proxyCC;
        private Vector3 interiorLocal;
        private Vector3 lastInteriorLocal;
        private PilotSeat seat;
        private int seatChangedFrame = -1;
        private Vector3 preSitLocal;
        private float preSitYaw;
        private bool hasPreSit;
        private bool seatBlendPending;
        private Vector3 seatBlendPosition;
        private Quaternion seatBlendRotation;

        private bool climbing;
        private string lastTransition = "spawn";
        private float climbT;
        private Vector3 climbFrom, climbMid, climbTo;

        public DiverInput Controls => input;
        public DiverAnimator Animation => diverAnimator;
        public PlayerInventory Inventory { get; private set; }
        public bool IsSeated => seat != null;
        public PilotSeat Seat => seat;

        /// <summary>Frame on which the diver sat down or stood up. Interaction skips that frame so one key press can't do both.</summary>
        public int SeatChangedFrame => seatChangedFrame;
        public bool IsSwimming => swimming;
        /// <summary>Lead boots on the bottom: under water outside the moon pool, in open water or the flooded airlock.</summary>
        public bool IsWeighted => weighted;
        /// <summary>The chest is under water (swimming or walking the bottom).</summary>
        public bool IsUnderwater => underwater;
        /// <summary>The walk's speeds times this share in lead boots (the animator plays the clips at the same rate).</summary>
        public float SeabedPace => seabedPace;
        public bool IsGrounded => grounded;
        /// <summary>Blacked out (milestone 3, D-127). The owner knows it first-hand; every other peer reads the replicated
        /// flags, and the server its own copy of the breath too, so the server's checks see a remote crewmate's blackout
        /// (pass 1: only the owner's machine ever knew, so on the host a remote diver lying in the hatchway held the hatch open).</summary>
        public bool IsDead => dead || (!IsOwner && IsSpawned && (netFlags.Value & FlagDead) != 0) || (IsServer && serverBreathReady && serverBreath.BlackedOut);
        public bool IsSprinting => sprinting;
        /// <summary>The chest's height above the feet: under water there, the diver is in the water (every peer; the server
        /// classes where each diver breathes from it).</summary>
        public float ChestHeight => chestHeight;
        public SubmarineInterior CurrentInterior => interior;
        public Transform CameraTransform => playerCamera != null ? playerCamera.transform : transform;
        public Camera PlayerCamera => playerCamera;
        public byte NetFlags => netFlags.Value;
        public Vector2 NetMove => netMove.Value;

        /// <summary>Planar velocity relative to the body facing: x = strafe right, y = forward (m/s).</summary>
        public Vector2 LocalPlanarVelocity
        {
            get
            {
                Vector3 v = Quaternion.Euler(0f, -yaw, 0f) * velocity;
                return new Vector2(v.x, v.z);
            }
        }

        public static bool TryGet(ulong clientId, out DiverController diver) => ByClient.TryGetValue(clientId, out diver) && diver != null;

        /// <summary>Every spawned diver (server checks such as the hatch interlock).</summary>
        public static Dictionary<ulong, DiverController>.ValueCollection All => ByClient.Values;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Local = null;
            ByClient.Clear();
        }

        // ------------------------------------------------------------------ IPlayerProbe (IsLocalPlayer comes from NetworkBehaviour)

        public bool IsInsideSubmarine => interior != null;
        public Vector3 Position => transform.position;
        public Vector3 LocalPositionInSubmarine => interior != null ? interiorLocal : Vector3.zero;

        public void DebugTeleportIntoSubmarine(Vector3 localPosition)
        {
            if (SubmarineInterior.All.Count == 0) return;
            SubmarineInterior sub = SubmarineInterior.All[0];
            if (interior == null) EnterInterior(sub, localPosition);
            else sub.Teleport(proxyCC, localPosition);
            SendJumpSoon();
            interiorLocal = localPosition;
            velocity = Vector3.zero;
            ApplyAnchoredPose();
        }

        public void DebugSetMoveInput(Vector2 move) => input.OverrideMove = move;

        // The co-op playtest's stand-in for a modified client (milestone 3 follow-up, R1-5): the owner leaves the lead-boots
        // flag out of what it publishes. Never set outside the playtest.
        private bool debugClaimDry = false;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // ------------------------------------------------------------------ the co-op playtest (milestone 3 follow-up, P1-6)

        /// <summary>What the host's co-op playtest asks a remote diver to do. The owner does it: the movement is theirs.</summary>
        public enum DebugAct : byte
        {
            Sit,
            StandUp,
            ClaimDry,
            ClaimHonest,
            TryLiftAnchor,
            TryReleaseClamps,
            StrikeFlare,
            Leave,
        }

        /// <summary>Server (the playtest bot): puts this diver aboard at a boat-local point, or at a world point looking at
        /// another, on its owner's machine.</summary>
        public void DebugPlaceRemote(bool aboard, Vector3 at, Vector3 lookAt)
        {
            if (IsServer) DebugPlaceRpc(aboard, at, lookAt);
        }

        /// <summary>Server (the playtest bot): has this diver's owner do something, through the game's own requests.</summary>
        public void DebugActRemote(DebugAct act)
        {
            if (IsServer) DebugActRpc((byte)act);
        }

        [Rpc(SendTo.Owner)]
        private void DebugPlaceRpc(bool aboard, Vector3 at, Vector3 lookAt, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (aboard) DebugTeleportIntoSubmarine(at);
            else DebugTeleportWorld(at, lookAt);
            Debug.Log($"[Coop] diver {OwnerClientId} placed {(aboard ? "aboard at" : "at")} {at}");
        }

        [Rpc(SendTo.Owner)]
        private void DebugActRpc(byte act, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            SubmarineVessel sub = SubmarineVessel.Main;
            PilotSeat helm = sub != null ? sub.Seat : null;
            switch ((DebugAct)act)
            {
                case DebugAct.Sit:
                    if (helm != null && seat == null) helm.Interact(this);
                    break;
                case DebugAct.StandUp:
                    if (seat != null) seat.RequestStandUp();
                    break;
                case DebugAct.ClaimDry:
                    debugClaimDry = true;
                    break;
                case DebugAct.ClaimHonest:
                    debugClaimDry = false;
                    break;
                case DebugAct.TryLiftAnchor:
                    if (sub != null) sub.RequestLiftAnchor();
                    break;
                case DebugAct.TryReleaseClamps:
                    if (sub != null) sub.RequestUndock();
                    break;
                case DebugAct.StrikeFlare:
                    DiverFlares pouch = GetComponent<DiverFlares>();
                    if (pouch != null) pouch.DebugStrike();
                    break;
                case DebugAct.Leave:
                    // A crewmate leaving the session cleanly (pass 1, R1-2: their pouch goes back in the stores).
                    if (NetworkManager.Singleton != null) NetworkManager.Singleton.Shutdown();
                    break;
            }

            Debug.Log($"[Coop] diver {OwnerClientId}: {(DebugAct)act}");
        }
#endif

        /// <summary>Test/demo helper: put the diver on foot at a world position, looking at a point.</summary>
        public void DebugTeleportWorld(Vector3 position, Vector3 lookAt)
        {
            if (seat != null) seat.RequestStandUp();
            if (interior != null) ExitInterior();
            Vector3 flat = lookAt - position;
            Vector3 eye = position + Vector3.up * standingEyeHeight;
            yaw = Quaternion.LookRotation(new Vector3(flat.x, 0f, flat.z).normalized).eulerAngles.y;
            pitch = -Mathf.Atan2(lookAt.y - eye.y, new Vector2(flat.x, flat.z).magnitude) * Mathf.Rad2Deg;
            worldCC.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            worldCC.enabled = true;
            velocity = Vector3.zero;
            SendJumpSoon();
        }

        // ------------------------------------------------------------------ lifecycle

        private void Awake()
        {
            worldCC = GetComponent<CharacterController>();
            input = GetComponent<DiverInput>();
            Inventory = GetComponent<PlayerInventory>();
            if (playerCamera == null) playerCamera = GetComponentInChildren<Camera>(true);
            if (audioListener == null) audioListener = GetComponentInChildren<AudioListener>(true);
            if (cameraRig == null) cameraRig = GetComponentInChildren<CameraRig>(true);
            if (diverAnimator == null) diverAnimator = GetComponent<DiverAnimator>();
            if (interactor == null) interactor = GetComponent<DiverInteractor>();
            breathing = GetComponent<BreathingAudio>();
            if (breathing != null) breathing.enabled = false;   // the owner's helmet only (OnNetworkSpawn)
            HelmetLamp lamp = GetComponentInChildren<HelmetLamp>(true);
            helmetLamp = lamp != null ? lamp.transform : null;
            helmetLight = lamp != null ? lamp.GetComponent<Light>() : null;
            netTransform = GetComponent<NetworkTransform>();
            eyeHeight = standingEyeHeight;
        }

        public override void OnNetworkSpawn()
        {
            ByClient[OwnerClientId] = this;
            if (IsServer)
            {
                serverBreath = DiverBreath.Fresh(GameSession.ActiveConfig);
                serverBreathReady = GameSession.ActiveConfig != null;
                netBreath.Value = serverBreath.Pack(GameSession.ActiveConfig);
            }

            bool owner = IsOwner;
            lastTransition = "spawn " + Time.frameCount;
            input.enabled = owner;
            if (playerCamera != null) playerCamera.enabled = owner;
            if (audioListener != null) audioListener.enabled = owner;
            if (cameraRig != null) cameraRig.enabled = owner;
            if (interactor != null) interactor.enabled = owner;
            if (breathing != null) breathing.enabled = owner;
            worldCC.enabled = owner;
            yaw = transform.eulerAngles.y;
            // CR-13: a late joiner spawns the pilot's diver after the seat, so the seat's own spawn couldn't seat it.
            foreach (PilotSeat s in PilotSeat.Spawned)
            {
                if (s != null && s.IsOccupied && s.Occupant == OwnerClientId && seat != s) ApplySeat(s);
            }

            if (!owner) return;

            Local = this;
            CameraRig.Local = cameraRig;
            // What the air running out does to the eyes and ears (milestone 3): the owner's only.
            if (GetComponent<DiverAirEffects>() == null) gameObject.AddComponent<DiverAirEffects>();
            if (PlayerSpawnPoint.TryPick(OwnerClientId, out Vector3 pos, out Quaternion rot))
            {
                worldCC.enabled = false;
                transform.SetPositionAndRotation(pos, rot);
                worldCC.enabled = true;
                yaw = rot.eulerAngles.y;
            }

            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            DiverInput.SetCursorLocked(!UIState.InputBlocked);
        }

        public override void OnNetworkDespawn()
        {
            lastTransition = "despawn " + Time.frameCount;
            if (ByClient.TryGetValue(OwnerClientId, out DiverController d) && d == this) ByClient.Remove(OwnerClientId);
            if (Local == this) Local = null;
            if (interior != null) interior.ReleaseProxy(this);
            interior = null;
        }

        // ------------------------------------------------------------------ owner simulation

        private void Update()
        {
            if (!IsSpawned || !IsOwner) return;
            float dt = Time.deltaTime;
            bool blocked = UIState.InputBlocked;

            if (!dead)
            {
                Vector2 look = blocked ? Vector2.zero : LookDelta(dt);
                if (seat != null)
                {
                    SeatedLook(look);
                    bool lookingAtSomething = interactor != null && interactor.HasTarget;
                    if (!blocked && input.ExitSeatPressed && !lookingAtSomething) seat.RequestStandUp();
                }
                else if (climbing)
                {
                    Look(look);
                    UpdateClimb(dt);
                }
                else
                {
                    Look(look);
                    Vector2 move = blocked ? Vector2.zero : input.Move;
                    bool sprint = !blocked && input.SprintHeld;
                    bool jump = !blocked && input.JumpPressed;
                    if (interior != null) MoveInterior(move, sprint, jump, dt);
                    else MoveWorld(move, sprint, jump, blocked, dt);
                    CheckSpaceTransitions();
                }
            }

            // The beam's pitch as this frame will draw it (the wrist's glance from the last frame), set before the server's step
            // reads it this frame (pass 1, R1-5: it was set in LateUpdate, a frame late for the host's own lamp).
            viewPitch = Mathf.Lerp(pitch, Mathf.Max(pitch, wristGlancePitch), Mathf.SmoothStep(0f, 1f, wristGlance));
            PublishState();
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (!IsOwner)
            {
                // A crewmate's view (milestone 4): their helmet lamp turns with their eyes on this screen too.
                if (cameraPivot != null)
                {
                    remotePitch = Mathf.Lerp(remotePitch, RemotePitch, 1f - Mathf.Exp(-18f * Time.deltaTime));
                    cameraPivot.localRotation = Quaternion.Euler(remotePitch, 0f, (netFlags.Value & FlagDead) != 0 ? 70f : 0f);
                }

                return;
            }

            ApplyAnchoredPose();
            float targetEye = seat != null ? seatedEyeHeight : dead ? 0.45f : standingEyeHeight;
            eyeHeight = Mathf.MoveTowards(eyeHeight, targetEye, Time.deltaTime * 2.5f);
            // Milestone 3: holding the wrist key glances down at the raised gauge (the forearm comes up across the chest, well
            // below the level view); letting go gives the view back where the player left it.
            bool wristUp = WristRaised;
            wristGlance = Mathf.MoveTowards(wristGlance, wristUp ? 1f : 0f, Time.deltaTime / (wristUp ? 0.35f : 0.3f));
            float shownPitch = Mathf.Lerp(pitch, Mathf.Max(pitch, wristGlancePitch), Mathf.SmoothStep(0f, 1f, wristGlance));
            viewPitch = shownPitch;
            if (cameraPivot != null)
            {
                cameraPivot.localPosition = new Vector3(0f, eyeHeight, seat != null ? 0.1f : 0.06f);
                cameraPivot.localRotation = Quaternion.Euler(shownPitch, seat != null ? seatedYaw : 0f, dead ? 70f : 0f);
            }

            float viewYaw = (transform.rotation * Quaternion.Euler(0f, seat != null ? seatedYaw : 0f, 0f)).eulerAngles.y;
            uint sent = netLook.Value;
            if (Mathf.Abs(shownPitch - LookPitch(sent)) >= 0.5f || Mathf.Abs(Mathf.DeltaAngle(viewYaw, LookYaw(sent))) >= 0.5f)
                netLook.Value = PackLook(shownPitch, viewYaw);
            if (resendTransformAt > 0f && Time.unscaledTime >= resendTransformAt) ResendTransform();

            // Come to rest, the diver's whole transform goes out once more (pass 2, P2-3): a crewmate's copy is still sliding
            // toward the last position for a tenth of a second when the diver stops, and an update carrying only the height in
            // that time (the capsule settling) leaves the rest where the slide was, as after a jump (SendJumpSoon). At rest
            // means not turning either (R2-12: the teleport clears a peer's turn smoothing, so one sent mid-turn snapped the
            // body round). An axis that stops while the diver moves on stays short the same way until it changes again or
            // they stop: Netcode's own (interpolation with the parent switch), for milestone 6 (R2-11).
            bool local = netTransform != null && netTransform.InLocalSpace;
            Vector3 here = local ? transform.localPosition : transform.position;
            float hereYaw = local ? transform.localEulerAngles.y : transform.eulerAngles.y;
            if ((here - restCheck).sqrMagnitude > 1e-6f || Mathf.Abs(Mathf.DeltaAngle(hereYaw, restYaw)) > 0.5f)
            {
                restCheck = here;
                restYaw = hereYaw;
                movedAt = Time.unscaledTime;
                restSent = false;
            }
            else if (!restSent && Time.unscaledTime - movedAt >= 0.33f)
            {
                restSent = true;
                if (resendTransformAt < 0f) ResendTransform();
            }

            if (cameraRig != null)
            {
                if (seatBlendPending)
                {
                    seatBlendPending = false;
                    cameraRig.BeginBlend(seatBlendPosition, seatBlendRotation);
                }

                float planar = new Vector2(velocity.x, velocity.z).magnitude;
                cameraRig.Tick(planar, grounded && !swimming && seat == null, swimming, sprinting, Time.deltaTime);
            }
        }

        private Vector2 LookDelta(float dt)
        {
            Vector2 raw = input.Look;
            if (GameSettings.InvertY) raw.y = -raw.y;
            return input.LookIsGamepad ? raw * (gamepadLookSpeed * GameSettings.PadLookSpeed * dt) : raw * (lookSensitivity * GameSettings.LookSensitivity);
        }

        private void Look(Vector2 look)
        {
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);
        }

        private void SeatedLook(Vector2 look)
        {
            seatedYaw = Mathf.Clamp(seatedYaw + look.x, -seatedYawLimit, seatedYawLimit);
            pitch = Mathf.Clamp(pitch - look.y, -60f, 60f);
        }

        private void MoveWorld(Vector2 move, bool sprint, bool jump, bool blocked, float dt)
        {
            if (!worldCC.enabled)
            {
                // Should never happen; recover instead of spamming CharacterController errors.
                Debug.LogWarning($"[DiverController] world controller was disabled outside the sub (last transition: {lastTransition}); re-enabling.");
                worldCC.enabled = true;
            }

            WaterWorld water = WaterWorld.Instance;
            Vector3 chest = transform.position + Vector3.up * chestHeight;
            bool wet = water != null && water.IsUnderwater(chest);
            if (wet && !underwater)
            {
                // Into the water from the air (the moon pool): a splash, and the water takes most of the speed.
                velocity *= 0.35f;
                AudioDirector.PlayOneShot(SfxId.Splash, chest);
            }

            // The moon pool's column swims; anywhere else under water the boots hold the diver to the bottom (D-109).
            underwater = wet;
            swimming = wet && water.InSwimColumn(chest);
            weighted = wet && !swimming;
            if (swimming)
            {
                bool up = !blocked && input.AscendHeld;
                bool down = !blocked && input.DescendHeld;
                Swim(move, up, down, jump, water, dt);
            }
            else
            {
                Walk(worldCC, move, sprint, jump, dt, weighted);
            }

            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (transform.position.y < killY) Respawn();
        }

        private void MoveInterior(Vector2 move, bool sprint, bool jump, float dt)
        {
            // The flooded airlock is open water in the boat's own space: the same lead boots as on the seabed.
            swimming = false;
            SubAirlock airlock = interior.Airlock;
            underwater = airlock != null && airlock.SubmergesLocal(interiorLocal + Vector3.up * chestHeight);
            weighted = underwater;
            Walk(proxyCC, move, sprint, jump, dt, weighted);
            interiorLocal = interior.ProxyToLocal(proxyCC.transform.position);
            if (interiorLocal.y < -8f)
            {
                // Fell through a gap in the proxy: put the diver back on the deck.
                interiorLocal = interior.InteriorSpawnLocal;
                interior.Teleport(proxyCC, interiorLocal);
                velocity = Vector3.zero;
                SendJumpSoon();
            }
        }

        /// <summary>The share of the walk's speeds this diver moves at: the lead boots' pace under water, times what the load
        /// leaves (<see cref="CarryModel.SpeedFactor"/>), times what laboured breathing leaves (milestone 3: down to 55 % as the
        /// distress meter fills). The animator plays the gait clips at the same rate.</summary>
        public float Pace => (weighted ? seabedPace : 1f) * (Inventory != null ? Inventory.SpeedFactor : 1f) * (1f - 0.45f * Breath.distress);

        // ------------------------------------------------------------------ breathing (milestone 3)

        /// <summary>The owner is holding the wrist key (X, pad d-pad up) on foot with empty hands: the left forearm comes up to
        /// read the bail-out bottle's gauge. Replicated in the flags, so everyone sees the arm come up.</summary>
        public bool WristRaised => IsOwner && !dead && seat == null && !climbing && input != null && !UIState.InputBlocked && input.WristHeld
                                   && (Inventory == null || Inventory.Count == 0);

        /// <summary>This diver's breathing as the server last sent it (every peer): the mode, the bottle, the stale cabin's
        /// time and the distress meter.</summary>
        public DiverBreath Breath => DiverBreath.Unpack(GameSession.ActiveConfig, netBreath.Value);

        /// <summary>The server's own copy, stepped every physics step.</summary>
        public DiverBreath ServerBreath => serverBreath;
        /// <summary>When this diver blacked out (server time).</summary>
        public float ServerDownAt => serverDownAt;

        public void ServerStepBreath(GameConfig config, BreathSource source, bool banksHaveAir, float dt)
        {
            if (!IsServer) return;
            if (!serverBreathReady)
            {
                serverBreath = DiverBreath.Fresh(config);
                serverBreathReady = true;
            }

            serverSource = source;
            serverBreath.Step(config, source, banksHaveAir, dt);
            uint packed = serverBreath.Pack(config);
            if (packed != netBreath.Value) netBreath.Value = packed;
        }

        /// <summary>Where this diver breathed on the boat's last step (server): the flare pouch fills while it isn't the
        /// water (milestone 4). Without a boat stepping it (no session at sea), the station.</summary>
        public BreathSource ServerSource => serverSource;

        // ------------------------------------------------------------------ the helmet lamp (milestone 4)

        private static uint PackLook(float pitch, float yaw)
        {
            int p = Mathf.Clamp(Mathf.RoundToInt(pitch * 10f), short.MinValue, short.MaxValue);
            int y = Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 360f * 65536f) & 0xFFFF;
            return (uint)(ushort)(short)p | ((uint)y << 16);
        }

        private static float LookPitch(uint look) => (short)(look & 0xFFFF) * 0.1f;
        private static float LookYaw(uint look) => (look >> 16) / 65536f * 360f;

        /// <summary>A crewmate's replicated pitch, held to the controller's own limits wherever it is read: the beam the rule
        /// tests and the lamp this peer draws, which the rule tests too (pass 2, R2-1: the drawn lamp eased toward it
        /// unclamped, so a pitch of 180° pointed it behind the diver).</summary>
        private float RemotePitch => Mathf.Clamp(LookPitch(netLook.Value), minPitch, maxPitch);

        /// <summary>A crewmate's replicated yaw, held within reach of their body's facing on this peer (pass 2, R2-1, D-155):
        /// on foot the owner sends its body's own yaw, which this peer draws a little behind; seated, the look turns with the
        /// seat's free look. Nobody else could see a beam pointed elsewhere: every peer draws the lamp from the body. Seated is
        /// the seat as the server's occupancy sets it on every peer, not the flag the owner writes (R2-18).</summary>
        private float RemoteYaw
        {
            get
            {
                float body = transform.eulerAngles.y;
                float slack = seat != null ? seatedYawLimit + lookYawSlack * 0.25f : lookYawSlack;
                return body + Mathf.Clamp(Mathf.DeltaAngle(body, LookYaw(netLook.Value)), -slack, slack);
            }
        }

        /// <summary>
        /// The helmet lamp's beam: where it starts and the way it points. The owner's from its own view; anyone else's from
        /// the look their machine last sent (unsmoothed, so the server judges the beam where the diver last said it was), its
        /// pitch held to the controller's own limits and its yaw near the body's facing (pass 1, R1-6; pass 2, R2-1: a
        /// modified client could point its beam behind it). The Congregation's rule reads it on the server, and every peer's
        /// drawing of the figures.
        /// </summary>
        public void LampRay(out Vector3 origin, out Vector3 direction)
        {
            Quaternion view;
            if (IsOwner)
            {
                view = transform.rotation * Quaternion.Euler(viewPitch, seat != null ? seatedYaw : 0f, 0f);
            }
            else
            {
                view = Quaternion.Euler(RemotePitch, RemoteYaw, 0f);
            }

            Vector3 pivot = cameraPivot != null ? cameraPivot.position : transform.position + Vector3.up * standingEyeHeight;
            Vector3 offset = helmetLamp != null && cameraPivot != null ? helmetLamp.localPosition : new Vector3(0.12f, 0.12f, 0.1f);
            origin = pivot + view * offset;
            direction = view * Vector3.forward;
        }

        /// <summary>The helmet lamp's beam as this peer draws it (a crewmate's eased toward their look): the rule holds a
        /// figure that either this or <see cref="LampRay"/> lights (pass 1, R1-5).</summary>
        public void LampRayDrawn(out Vector3 origin, out Vector3 direction)
        {
            if (helmetLamp == null || IsOwner)
            {
                LampRay(out origin, out direction);
                return;
            }

            origin = helmetLamp.position;
            direction = helmetLamp.forward;
        }

        /// <summary>How far the helmet lamp's light reaches and half its cone's angle: the spot light's own range and outer
        /// cone (14 m, 62 degrees across), so the rule holds a figure wherever the lamp lights it at all (milestone 4).</summary>
        public void LampReach(out float range, out float halfAngle)
        {
            range = helmetLight != null ? helmetLight.range : 14f;
            halfAngle = helmetLight != null ? helmetLight.spotAngle * 0.5f : 31f;
        }

        /// <summary>The helmet lamp burns: the diver is up and their chest is under water. Worked out from the position (as
        /// the server classes breathing, D-137), not from the owner's flags.</summary>
        public bool LampLit => !IsDead && IsSpawned && ChestUnderwater;

        /// <summary>The chest is under water, by the diver's position: the flooded airlock's water aboard, the sea outside
        /// (pass 1, R1-7: the flare pouch's "dry" reads it too).</summary>
        public bool ChestUnderwater
        {
            get
            {
                if (!IsSpawned) return false;
                Vector3 chest = transform.position + Vector3.up * chestHeight;
                // Aboard (parented to the boat on every peer), only the flooded airlock's water lights it.
                SubmarineVessel boat = SubmarineVessel.Main;
                if (boat != null && boat.Interior != null && transform.IsChildOf(boat.transform))
                {
                    SubAirlock airlock = boat.Interior.Airlock;
                    return airlock != null && airlock.SubmergesLocal(boat.Interior.WorldToLocal(chest));
                }

                WaterWorld water = WaterWorld.Instance;
                return water != null && water.IsUnderwater(chest);
            }
        }

        /// <summary>
        /// A live figure of the Congregation has taken this diver (milestone 4): down at once, as a blackout (D-127, D-146).
        /// The distress meter is filled, so the boat's step counts the diver down: the tow comes if the whole crew is, and
        /// the diver wakes in the station when the boat is home.
        /// </summary>
        public void ServerTaken()
        {
            if (!IsServer || IsDead) return;
            if (!serverBreathReady)
            {
                serverBreath = DiverBreath.Fresh(GameSession.ActiveConfig);
                serverBreathReady = true;
            }

            serverBreath.distress = 1f;
            if (GameSession.ActiveConfig != null) netBreath.Value = serverBreath.Pack(GameSession.ActiveConfig);
            ServerBlackout(TakenCause);
            Debug.Log($"[Congregation] diver {OwnerClientId} taken at {transform.position}");
        }

        private const byte TakenCause = 200;

        /// <summary>Playtest setup (the airedge bot), server only: runs this diver's breathing forward as if
        /// <paramref name="seconds"/> had passed breathing from <paramref name="source"/>, on the game's own rules. It stops
        /// short of a blackout, which is left to the boat's own step (it drops what the diver carries and calls the tow).</summary>
        public void DebugAdvanceBreath(BreathSource source, bool banksHaveAir, float seconds)
        {
            if (!IsServer) return;
            GameConfig config = GameSession.ActiveConfig;
            for (float t = 0f; t < seconds && serverBreath.distress < 0.97f; t += 0.02f)
                ServerStepBreath(config, source, banksHaveAir, Mathf.Min(0.02f, seconds - t));
        }

        /// <summary>The distress meter is full (D-127): the diver collapses where they are and what they carried falls with
        /// them. The owner owns the body, so it is told to go down.</summary>
        public void ServerBlackout() => ServerBlackout((byte)serverBreath.mode);

        private void ServerBlackout(byte cause)
        {
            if (!IsServer) return;
            serverDownAt = Time.time;
            if (Inventory != null) Inventory.ServerDropAll();
            // The helm is let go on the server at once (pass 1, R1-1): a remote pilot's own stand-up request comes later, or
            // not at all if their game has dropped.
            SubmarineVessel boat = GetComponentInParent<SubmarineVessel>();
            if (boat != null && boat.Seat != null) boat.Seat.ServerVacateFor(OwnerClientId);
            BlackoutRpc(cause);
        }

        /// <summary>The boat is back in the cradle: the diver wakes in the station (D-127). Milestone 7 makes a body cost.</summary>
        public void ServerRevive(string message)
        {
            if (!IsServer) return;
            serverBreath = DiverBreath.Fresh(GameSession.ActiveConfig);
            serverBreathReady = true;
            serverDownAt = -100f;
            netBreath.Value = serverBreath.Pack(GameSession.ActiveConfig);
            Debug.Log($"[Air] diver {OwnerClientId} wakes in the station");
            ReviveRpc(message ?? string.Empty);
        }

        [Rpc(SendTo.Owner)]
        private void BlackoutRpc(byte mode, RpcParams rpcParams = default)
        {
            // Only the server decides a blackout or a waking (pass 1, R1-5: any peer could send either).
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            Kill();
            // Worded by how the air ran out, which the server sends (pass 1, R1-8: drowning in the flooded airlock, inside the
            // boat, was told the cabin's air gave out), or by what took the diver (milestone 4).
            if (mode == TakenCause)
            {
                AudioDirector.PlayOneShot(SfxId.StoneTake, CameraTransform.position);
                Toast.Show("Stone hands close on your helmet. You black out.", 5f);
                return;
            }

            Toast.Show((BreathMode)mode == BreathMode.Stale ? "The cabin's air gave out. You black out." : "Your bottle's dry. You black out.", 5f);
        }

        [Rpc(SendTo.Owner)]
        private void ReviveRpc(string message, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;
            if (seat != null) seat.RequestStandUp();
            if (interior != null) ExitInterior();
            Vector3 pos = spawnPosition;
            Quaternion rot = spawnRotation;
            if (PlayerSpawnPoint.TryPick(OwnerClientId, out Vector3 p, out Quaternion r))
            {
                pos = p;
                rot = r;
            }

            worldCC.enabled = false;
            transform.SetPositionAndRotation(pos, rot);
            worldCC.enabled = true;
            SendJumpSoon();
            yaw = rot.eulerAngles.y;
            pitch = 0f;
            velocity = Vector3.zero;
            dead = false;
            if (!string.IsNullOrEmpty(message)) Toast.Show(message, 7f);
        }

        private void Walk(CharacterController cc, Vector2 move, bool sprint, bool jump, float dt, bool heavy)
        {
            // The capsule goes where the stick points; how fast depends on the direction (GaitSpeed), the same ring the
            // animation blends on, so every direction plays its clip with the boots planted. On the bottom (heavy) it is the
            // same walk at the lead boots' pace, with the water's low gravity, short hops and no sprint.
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            float amount = Mathf.Min(1f, move.magnitude);
            sprinting = !heavy && sprint && grounded && move.y > 0.3f && Mathf.Abs(move.x) < move.y;
            Vector3 wish = amount > 1e-4f ? facing * new Vector3(move.x, 0f, move.y) * (amount / move.magnitude) : Vector3.zero;

            Vector3 planar = new Vector3(velocity.x, 0f, velocity.z);
            Vector3 goal = wish * (GaitSpeed(move, sprinting) * Pace);
            float rate = goal.sqrMagnitude >= planar.sqrMagnitude ? (heavy ? seabedAcceleration : acceleration) : (heavy ? seabedDeceleration : deceleration);
            planar = Vector3.MoveTowards(planar, goal, rate * (grounded ? 1f : heavy ? seabedAirControl : airControl) * dt);
            float g = heavy ? seabedGravity : gravity;
            float vy = velocity.y;
            if (grounded)
            {
                if (vy < 0f) vy = -2f;
                if (jump)
                {
                    vy = Mathf.Sqrt(2f * -g * (heavy ? seabedHopHeight : jumpHeight));
                    grounded = false;
                    if (diverAnimator != null) diverAnimator.PlayAction(DiverAction.Jump);
                }
            }

            vy += g * dt;
            if (heavy) vy = Mathf.Max(vy, -seabedMaxSink);
            velocity = new Vector3(planar.x, vy, planar.z);
            steepContact = flatContact = false;
            CollisionFlags flags = cc.Move(velocity * dt);
            // Footing too steep to stand on (a rock face, the lip of the shelf edge) doesn't hold the boots: with nothing
            // flatter under them the diver slides down it instead of hanging there or hopping up it.
            bool nowGrounded = (flags & CollisionFlags.Below) != 0 && (cc != worldCC || flatContact || !steepContact);
            if (nowGrounded && !grounded && airTime > 0.3f)
            {
                float strength = Mathf.Clamp01(-velocity.y / 9f);
                if (cameraRig != null) cameraRig.Land(strength);
                AudioDirector.PlayOneShot(SfxId.LandHeavy, transform.position, 0.5f + 0.5f * strength);
            }

            airTime = nowGrounded ? 0f : airTime + dt;
            grounded = nowGrounded;
            if ((flags & CollisionFlags.Above) != 0 && velocity.y > 0f) velocity.y = 0f;
        }

        /// <summary>The world capsule's contacts during its move: which footing it touched under its bottom sphere.</summary>
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit.normal.y <= 0.1f || hit.point.y > transform.position.y + worldCC.radius) return;
            if (hit.normal.y < Mathf.Cos(worldCC.slopeLimit * Mathf.Deg2Rad)) steepContact = true;
            else flatContact = true;
        }

        /// <summary>Top speed on foot in an input direction: the walk forward (the trot when sprinting) and on the
        /// 45-degree diagonals, the side step at 90 degrees, the back walk behind; piecewise-linear in angle between
        /// them (playtest B2 loop 8: the old ellipse sent W+A 23 degrees off the diagonal at 0.83 m/s, between the
        /// forward and side clips, and the planted boot swivelled).</summary>
        private float GaitSpeed(Vector2 move, bool sprint)
        {
            float ang = Mathf.Atan2(Mathf.Abs(move.x), move.y) * Mathf.Rad2Deg;
            float fwd = sprint ? sprintSpeed : walkSpeed, side = walkSpeed * strafeFactor, back = walkSpeed * backwardFactor;
            if (ang <= 45f) return Mathf.Lerp(fwd, walkSpeed, ang / 45f);
            if (ang <= 90f) return Mathf.Lerp(walkSpeed, side, (ang - 45f) / 45f);
            if (ang <= 135f) return Mathf.Lerp(side, back, (ang - 90f) / 45f);
            return back;
        }

        private void Swim(Vector2 move, bool up, bool down, bool jump, WaterWorld water, float dt)
        {
            sprinting = false;
            Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 wish = facing * new Vector3(move.x * strafeFactor, 0f, move.y);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            float vertical = (up ? 1f : 0f) - (down ? 1f : 0f);
            Vector3 target = wish * swimSpeed + Vector3.up * (vertical != 0f ? vertical * swimVerticalSpeed : -sinkSpeed);

            float surface = water.WaterLevelAt(transform.position + Vector3.up * chestHeight);
            float chest = transform.position.y + chestHeight;
            if (chest > surface - 0.05f && target.y > 0f) target.y = 0f;   // bob at the surface instead of flying out

            velocity = Vector3.MoveTowards(velocity, target, swimAcceleration * dt);
            if ((jump || up) && chest > surface - 0.6f && TryStartClimb()) return;
            CollisionFlags flags = worldCC.Move(velocity * dt);
            grounded = (flags & CollisionFlags.Below) != 0;
        }

        private bool TryStartClimb()
        {
            const int mask = GameLayers.WorldStaticMask;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 chest = transform.position + Vector3.up * chestHeight;
            if (!Physics.Raycast(chest, forward, out RaycastHit wall, 1.0f, mask, QueryTriggerInteraction.Ignore))
                return false;
            Vector3 probe = wall.point + forward * 0.45f + Vector3.up * (climbReach + 0.3f);
            if (!Physics.Raycast(probe, Vector3.down, out RaycastHit ledge, climbReach + 0.6f, mask, QueryTriggerInteraction.Ignore))
                return false;
            float rise = ledge.point.y - transform.position.y;
            if (rise < 0.3f || rise > climbReach + 0.3f || ledge.normal.y < 0.7f) return false;
            climbing = true;
            climbT = 0f;
            climbFrom = transform.position;
            climbMid = new Vector3(climbFrom.x, ledge.point.y + 0.15f, climbFrom.z);
            climbTo = ledge.point + forward * 0.25f + Vector3.up * 0.05f;
            worldCC.enabled = false;
            velocity = Vector3.zero;
            if (diverAnimator != null) diverAnimator.PlayAction(DiverAction.Climb);
            return true;
        }

        private void UpdateClimb(float dt)
        {
            climbT += dt / 0.85f;
            float t = Mathf.Clamp01(climbT);
            Vector3 a = Vector3.Lerp(climbFrom, climbMid, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.6f)));
            Vector3 p = Vector3.Lerp(a, climbTo, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.45f) / 0.55f)));
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
            if (t >= 1f)
            {
                climbing = false;
                swimming = false;
                grounded = true;
                worldCC.enabled = true;
            }
        }

        private void Respawn()
        {
            if (interior != null) ExitInterior();
            worldCC.enabled = false;
            transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            worldCC.enabled = true;
            yaw = spawnRotation.eulerAngles.y;
            velocity = Vector3.zero;
        }

        // ------------------------------------------------------------------ boarding

        private void CheckSpaceTransitions()
        {
            if (interior == null)
            {
                Vector3 probe = transform.position + Vector3.up * 0.9f;
                List<SubmarineInterior> all = SubmarineInterior.All;
                for (int i = 0; i < all.Count; i++)
                {
                    SubmarineInterior sub = all[i];
                    if (sub.CanEnterAt(sub.WorldToLocal(probe)))
                    {
                        EnterInterior(sub, sub.WorldToLocal(transform.position));
                        break;
                    }
                }
            }
            else if (interior.ShouldExit(interiorLocal + Vector3.up * 0.9f))
            {
                // Only through an open entry (the hatch). Anything else means the capsule was pushed through the hull
                // (a closing door, a bad teleport): put it back instead of dropping the diver into the sea (CR-12).
                if (interior.InActiveEntry(lastInteriorLocal + Vector3.up * 0.9f)) ExitInterior();
                else
                {
                    interiorLocal = interior.IsStandable(lastInteriorLocal) ? lastInteriorLocal : interior.InteriorSpawnLocal;
                    interior.Teleport(proxyCC, interiorLocal);
                    velocity = Vector3.zero;
                    SendJumpSoon();
                }
            }

            if (interior != null) lastInteriorLocal = interiorLocal;
        }

        private void EnterInterior(SubmarineInterior sub, Vector3 local)
        {
            lastTransition = "enter " + Time.frameCount;
            interior = sub;
            Quaternion localRot = Quaternion.Inverse(sub.transform.rotation) * transform.rotation;
            yaw = localRot.eulerAngles.y;
            velocity = sub.transform.InverseTransformDirection(velocity);
            swimming = false;
            climbing = false;
            worldCC.enabled = false;
            proxyCC = sub.AcquireProxy(this, local);
            interiorLocal = local;
            lastInteriorLocal = local;
            SetParent(sub.NetworkObject);
            ApplyAnchoredPose();
        }

        private void ExitInterior()
        {
            lastTransition = "exit " + Time.frameCount + " at " + interiorLocal;
            SubmarineInterior sub = interior;
            Vector3 world = sub.LocalToWorld(interiorLocal);
            Quaternion worldRot = sub.transform.rotation * Quaternion.Euler(0f, yaw, 0f);
            yaw = worldRot.eulerAngles.y;
            velocity = sub.transform.TransformDirection(velocity);
            sub.ReleaseProxy(this);
            proxyCC = null;
            interior = null;
            SetParent(null);
            transform.SetPositionAndRotation(world, Quaternion.Euler(0f, yaw, 0f));
            worldCC.enabled = true;
        }

        private void SetParent(NetworkObject parent)
        {
            // The player prefab allows owner parenting, so this normally succeeds locally; otherwise ask the server.
            bool ok = parent != null ? NetworkObject.TrySetParent(parent, true) : NetworkObject.TryRemoveParent(true);
            // Milestone 4 (the coop bots): a diver who changes parent and moves in the same frame, then stands still, could
            // stay where the server last had them, in the new parent's frame, for good: the move went out before the parent
            // change reached the server, and a diver standing still sends nothing more. On the host a crewmate put aboard by
            // the helm stood at their station spot, 7.8 m off, so the helm refused them; the server's checks that read where a
            // diver is (the helm, the hatch, where they breathe) all read the stale spot. A quarter of a second after any
            // parent change the owner sends its whole transform once more, after the parent change on the same channel.
            SendJumpSoon();
            if (ok || IsServer) return;
            if (parent != null) SetParentRpc(new NetworkObjectReference(parent));
            else ClearParentRpc();
        }

        /// <summary>
        /// The owner changed parent or moved this diver in one jump (a revive in the station, standing up from the helm, put
        /// back on the deck): its whole transform goes out as a teleport a quarter of a second later. Milestone 4, pass 1
        /// (the cooplag bot): Netcode sends a move as the axes that changed, and with interpolation and parent switching on a
        /// peer fills the axes an update leaves out from where its own slide has got to, not from the last position it was
        /// sent. After a long jump the capsule settling (a height-only update) froze a crewmate on the host 35 % of the way
        /// from the station to the nave, 271 m from where they stood, until they walked; a crewmate revived in the station
        /// after a take could be left out at sea the same way.
        /// </summary>
        private void SendJumpSoon()
        {
            if (IsOwner) resendTransformAt = Time.unscaledTime + 0.25f;
        }

        /// <summary>The owner's whole transform, sent again (as a teleport: no interpolation from wherever the server had it).</summary>
        private void ResendTransform()
        {
            resendTransformAt = -1f;
            if (netTransform == null || !netTransform.IsSpawned || !netTransform.CanCommitToTransform) return;
            if (netTransform.InLocalSpace) netTransform.Teleport(transform.localPosition, transform.localRotation, transform.localScale);
            else netTransform.Teleport(transform.position, transform.rotation, transform.localScale);
        }

        [Rpc(SendTo.Server)]
        private void SetParentRpc(NetworkObjectReference parent)
        {
            if (parent.TryGet(out NetworkObject no)) NetworkObject.TrySetParent(no, true);
        }

        [Rpc(SendTo.Server)]
        private void ClearParentRpc()
        {
            NetworkObject.TryRemoveParent(true);
        }

        /// <summary>While aboard, the body follows the sub (interpolated transform) at the proxy-solved local pose.</summary>
        private void ApplyAnchoredPose()
        {
            if (interior == null) return;
            Vector3 local;
            Quaternion localRot;
            if (seat != null)
            {
                local = seat.SitLocalPosition;
                localRot = seat.SitLocalRotation;
            }
            else
            {
                local = interiorLocal;
                localRot = Quaternion.Euler(0f, yaw, 0f);
            }

            if (transform.parent == interior.transform)
            {
                transform.localPosition = local;
                transform.localRotation = localRot;
            }
            else
            {
                transform.SetPositionAndRotation(interior.LocalToWorld(local), interior.transform.rotation * localRot);
            }
        }

        // ------------------------------------------------------------------ seat (called on every peer by PilotSeat)

        public void ApplySeat(PilotSeat newSeat)
        {
            if (seat == newSeat) return;
            seatChangedFrame = Time.frameCount;
            if (diverAnimator != null) diverAnimator.OnSeatChanged(newSeat);
            if (IsOwner && cameraRig != null)
            {
                // Sitting down or standing up moves the body about a metre in one step; LateUpdate blends the view.
                seatBlendPending = true;
                seatBlendPosition = cameraRig.transform.position;
                seatBlendRotation = cameraRig.transform.rotation;
            }

            if (newSeat != null)
            {
                // Remember where the pilot stood, so standing up puts them back there (when it is still free).
                hasPreSit = IsOwner && interior != null && interior == newSeat.Interior;
                preSitLocal = interiorLocal;
                preSitYaw = yaw;
                seat = newSeat;
                seatedYaw = 0f;
                pitch = 0f;
                velocity = Vector3.zero;
                if (!IsOwner) return;
                if (interior == null && seat.Interior != null) EnterInterior(seat.Interior, seat.SitLocalPosition);
                AudioDirector.PlayOneShot(SfxId.SeatCreak, transform.position);
            }
            else
            {
                PilotSeat old = seat;
                seat = null;
                if (!IsOwner || interior == null) return;
                // Stand-up target: where the pilot came from if it is still free, else the exported stand anchor in the
                // walkway, else the nearest free spot around it. Never a pose that overlaps the interior collision
                // (playtest PT-001: the old hand-typed pose sat in a sealed pocket beside the seat).
                Vector3 preferred = hasPreSit ? preSitLocal : old.StandLocalPosition;
                bool found = interior.FindStandable(preferred, old.StandLocalPosition, out Vector3 target);
                if (!found) Debug.LogWarning("[DiverController] no free stand-up spot near the helm; using the anchor");
                interiorLocal = target;
                interior.Teleport(proxyCC, interiorLocal);
                SendJumpSoon();
                yaw = hasPreSit && target == preSitLocal ? preSitYaw : old.StandLocalYaw;
                pitch = 0f;
                velocity = Vector3.zero;
                ApplyAnchoredPose();
            }
        }

        // ------------------------------------------------------------------ reactions

        public void Flinch(float intensity)
        {
            if (diverAnimator != null) diverAnimator.PlayAction(DiverAction.Flinch);
            if (IsOwner) CameraRig.Shake(0.35f * intensity);
        }

        public void Kill()
        {
            if (dead) return;
            dead = true;
            if (seat != null) seat.RequestStandUp();
            velocity = Vector3.zero;
        }

        public void Revive()
        {
            dead = false;
        }

        private void PublishState()
        {
            byte flags = 0;
            if (grounded) flags |= FlagGrounded;
            if (swimming) flags |= FlagSwimming;
            if (seat != null) flags |= FlagSeated;
            if (dead) flags |= FlagDead;
            if (sprinting) flags |= FlagSprinting;
            if (weighted && !debugClaimDry) flags |= FlagWeighted;
            if (WristRaised) flags |= FlagWrist;
            if (netFlags.Value != flags) netFlags.Value = flags;
            Vector2 mv = LocalPlanarVelocity;
            if ((netMove.Value - mv).sqrMagnitude > 0.0025f) netMove.Value = mv;
        }
    }
}
