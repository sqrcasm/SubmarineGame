using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.AI;

namespace SubGame
{
    /// <summary>
    /// One of the Sunken Chapel's hooded stone figures (milestone 4, GameplayLoop §7: "Moves only when no lamp is on it.
    /// Your lamp is your gaze; flares buy time."). Every figure is a networked statue; at each launch the server makes a
    /// few of them live (<see cref="ChapelCongregation"/>), and nothing tells a live one from the rest until it moves.
    /// A live figure moves only while no helmet lamp and no burning flare is on it: toward the nearest diver inside the
    /// chapel, rising if it knelt and reaching out once it is close. An unlit one within reach takes the diver.
    ///
    /// The server decides: the root, with its NetworkTransform, never moves while the server sees a light on it (a held
    /// figure's agent stops driving it, so another figure can't shove it either). Every other peer also draws the figure
    /// still while it sees a light on it itself (<see cref="LateUpdate"/>), so a crewmate never watches stone move in their
    /// own beam while their latest look is still on its way to the server; the drawn figure catches up the moment nothing
    /// lights it.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class CongregationFigure : NetworkBehaviour
    {
        public static readonly List<CongregationFigure> All = new List<CongregationFigure>();

        [SerializeField] private Transform visual;
        [SerializeField] private GameObject standing;
        [SerializeField] private GameObject kneeling;
        [SerializeField] private GameObject reaching;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private NetworkTransform netTransform;
        [SerializeField] private AudioSource grind;
        [Tooltip("After it takes a diver, a figure stands over them this long before it moves again (s).")]
        [SerializeField] private float pauseAfterTake = 4f;
        [Tooltip("How far up or down a figure reaches to take a diver (m): not through the crypt's ceiling.")]
        [SerializeField] private float takeRise = 1.5f;
        [Tooltip("A figure moving this close to a diver, where nothing on their machine holds it, quickens their breathing (m).")]
        [SerializeField] private float startleRange = 7f;

        private readonly NetworkVariable<byte> pose = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<bool> moving = new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // Server.
        private bool live;
        private bool hasMoved;
        private FigurePose restPose;
        private Vector3 home;
        private Quaternion homeRotation = Quaternion.identity;
        private float resumeAt;
        private float repathAt;
        private DiverController lastQuarry;
        private FigurePose pendingPose;
        private bool posePending;

        // Every peer: the figure as drawn here.
        private bool heldHere;
        private Vector3 heldPosition;
        private Quaternion heldRotation;
        private FigurePose shownPose;
        private bool shownOnce;
        private Vector3 lastRoot;
        private float nextIdleTest;
        private float nextStartle;

        /// <summary>Live this dive (server only: nobody else is told).</summary>
        public bool Live => live;
        public bool HasMoved => hasMoved;
        public bool IsMoving => moving.Value;
        public FigurePose Pose => (FigurePose)pose.Value;
        /// <summary>The pose drawn on this peer (it changes only while nothing here lights the figure).</summary>
        public FigurePose ShownPose => shownPose;
        public FigurePose RestPose => restPose;
        public Vector3 Home => home;
        /// <summary>Server: a light was on it at its last step.</summary>
        public bool HeldLastStep { get; private set; }
        /// <summary>Drawn still on this peer because a light here is on it.</summary>
        public bool HeldHere => heldHere;
        /// <summary>Where it is drawn on this peer.</summary>
        public Vector3 DrawnPosition => visual != null ? visual.position : transform.position;

        public void Configure(Transform newVisual, GameObject stand, GameObject kneel, GameObject reach, NavMeshAgent newAgent, NetworkTransform nt, AudioSource grindLoop)
        {
            visual = newVisual;
            standing = stand;
            kneeling = kneel;
            reaching = reach;
            agent = newAgent;
            netTransform = nt;
            grind = grindLoop;
        }

        /// <summary>Raised on every peer as the bell's toll plays there, with where it tolls (the playtests listen for it).</summary>
        public static event System.Action<Vector3> Tolled;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            All.Clear();
            Tolled = null;
        }

        private void Awake()
        {
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (agent != null) agent.enabled = false;
        }

        /// <summary>Server, before it spawns: its pose, written by the server's spawn so the spawn carries it (a kneeler
        /// showed standing for a tick on a crewmate's machine when the pose followed the spawn).</summary>
        public void PreparePose(FigurePose rest)
        {
            pendingPose = rest;
            posePending = true;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && posePending)
            {
                pose.Value = (byte)pendingPose;
                restPose = pendingPose;
                posePending = false;
            }

            All.Add(this);
            pose.OnValueChanged += OnPoseChanged;
            shownPose = Pose;
            ApplyPose(shownPose);
            lastRoot = transform.position;
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            pose.OnValueChanged -= OnPoseChanged;
            if (grind != null) grind.Stop();
        }

        private void OnPoseChanged(byte before, byte after)
        {
            // Drawn at once only where nothing lights it (LateUpdate catches up otherwise).
            if (!heldHere)
            {
                shownPose = (FigurePose)after;
                ApplyPose(shownPose);
            }
        }

        private void ApplyPose(FigurePose p)
        {
            if (standing != null) standing.SetActive(p == FigurePose.Standing);
            if (kneeling != null) kneeling.SetActive(p == FigurePose.Kneeling);
            if (reaching != null) reaching.SetActive(p == FigurePose.Reaching);
            shownOnce = true;
        }

        // ------------------------------------------------------------------ server

        /// <summary>Puts the figure on its spot as a statue: still, not live, in its own pose (each launch and each dock).</summary>
        public void ServerPlace(Vector3 at, Quaternion rotation, FigurePose rest)
        {
            if (!IsServer) return;
            home = at;
            homeRotation = rotation;
            restPose = rest;
            live = false;
            hasMoved = false;
            resumeAt = 0f;
            lastQuarry = null;
            HeldLastStep = false;
            if (agent != null) agent.enabled = false;
            if (netTransform != null && netTransform.IsSpawned) netTransform.Teleport(at, rotation, transform.localScale);
            else transform.SetPositionAndRotation(at, rotation);
            pose.Value = (byte)rest;
            moving.Value = false;
        }

        /// <summary>Makes it live for this dive: it walks the chapel's mesh from its spot. False when its spot isn't on it.</summary>
        public bool ServerMakeLive()
        {
            if (!IsServer || agent == null) return false;
            agent.enabled = true;
            if (!agent.isOnNavMesh && !agent.Warp(home))
            {
                agent.enabled = false;
                return false;
            }

            agent.updateRotation = false;
            agent.isStopped = true;
            Pin();
            live = true;
            return true;
        }

        /// <summary>
        /// One step of the rule, every frame on the server while the Congregation is awake: before the agent's own update,
        /// so a figure a light finds this frame doesn't move this frame. <paramref name="quarry"/> is the nearest diver
        /// inside the chapel, or null.
        /// </summary>
        public void ServerStep(GameConfig config, DiverController quarry)
        {
            if (!IsServer || config == null) return;
            bool held = LitByAnyone(transform.position, transform.forward, Pose, config);
            HeldLastStep = held;
            if (!live || held || quarry == null || Time.time < resumeAt)
            {
                ServerStop();
                return;
            }

            Vector3 at = transform.position;
            Vector3 target = quarry.transform.position;
            if (CongregationRules.CanTake(at, target, config.FigureTakeReach, takeRise))
            {
                quarry.ServerTaken();
                resumeAt = Time.time + pauseAfterTake;
                ServerStop();
                return;
            }

            if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            {
                ServerStop();
                return;
            }

            Unpin();
            agent.speed = config.FigureSpeed;
            agent.isStopped = false;
            if (Time.time >= repathAt || quarry != lastQuarry)
            {
                agent.SetDestination(target);
                repathAt = Time.time + 0.25f;
                lastQuarry = quarry;
            }

            Vector3 flat = target - at;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0004f) transform.rotation = Quaternion.LookRotation(flat);
            hasMoved = true;
            var want = (byte)CongregationRules.PoseFor(restPose, true, flat.magnitude, config.FigureReachPose);
            if (pose.Value != want) pose.Value = want;
            // The grind follows the stone's real speed, not the wish to move (pass 1, R1-9: it ground on while a figure was
            // blocked, or parked at its stopping distance).
            bool going = agent.velocity.sqrMagnitude > 0.01f;
            if (moving.Value != going) moving.Value = going;
        }

        public void ServerStop()
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
                Pin();
            }

            if (moving.Value) moving.Value = false;
        }

        /// <summary>A held (or stopped) figure's agent no longer drives its transform, and its simulated position is kept where
        /// the figure stands (pass 1, R1-3: a held agent stayed in the crowd's avoidance, so an unlit figure pushing past
        /// could slide it in the beam).</summary>
        private void Pin()
        {
            if (agent.updatePosition) agent.updatePosition = false;
            agent.nextPosition = transform.position;
        }

        private void Unpin()
        {
            if (agent.updatePosition) return;
            agent.nextPosition = transform.position;
            agent.updatePosition = true;
        }

        /// <summary>The bell's toll when the figures wake, on every peer (the director is no network object).</summary>
        public void ServerTollBell(Vector3 at)
        {
            if (IsServer) TollRpc(at);
        }

        [Rpc(SendTo.Everyone)]
        private void TollRpc(Vector3 at)
        {
            AudioDirector.PlayOneShot(SfxId.BellToll, at);
            Tolled?.Invoke(at);
        }

        /// <summary>Playtest setup (server): stands a live figure at another point of the walking mesh.</summary>
        public bool DebugMoveTo(Vector3 at, Vector3 facing)
        {
            if (!IsServer || agent == null || !agent.enabled) return false;
            if (!agent.Warp(at)) return false;
            Vector3 flat = facing - at;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0004f) transform.rotation = Quaternion.LookRotation(flat);
            Pin();
            return true;
        }

        // ------------------------------------------------------------------ the rule's light, on every peer

        /// <summary>
        /// Whether any light falls on a figure standing at <paramref name="basePosition"/> facing <paramref name="forward"/> in
        /// <paramref name="p"/>: a burning helmet lamp whose light reaches its hood, chest, knees or (reaching) hands with nothing
        /// in between, or a burning flare whose light sees one of them. Each crewmate's lamp is tested twice: as their own
        /// machine last said it points (the raw look) and as this peer draws it (eased), so a figure is held whenever either
        /// beam lights it (pass 1, R1-5). The server's decision and every peer's drawing use this same test.
        /// </summary>
        public static bool LitByAnyone(Vector3 basePosition, Vector3 forward, FigurePose p, GameConfig config)
        {
            if (config == null) return false;
            int samples = CongregationRules.SampleCount(p);
            foreach (DiverController d in DiverController.All)
            {
                if (d == null || !d.LampLit) continue;
                d.LampReach(out float range, out float half);
                d.LampRay(out Vector3 origin, out Vector3 axis);
                d.LampRayDrawn(out Vector3 drawnOrigin, out Vector3 drawnAxis);
                bool twoBeams = (drawnAxis - axis).sqrMagnitude > 1e-6f || (drawnOrigin - origin).sqrMagnitude > 1e-6f;
                for (int i = 0; i < samples; i++)
                {
                    Vector3 s = CongregationRules.SamplePoint(p, i, basePosition, forward);
                    if (CongregationRules.InCone(origin, axis, range, half, s) && Clear(origin, s)) return true;
                    if (twoBeams && CongregationRules.InCone(drawnOrigin, drawnAxis, range, half, s) && Clear(drawnOrigin, s)) return true;
                }
            }

            List<Flare> flares = Flare.All;
            for (int f = 0; f < flares.Count; f++)
            {
                Flare flare = flares[f];
                if (flare == null || !flare.Holds) continue;
                Vector3 light = flare.LightPosition;
                float radius = flare.HoldRadius;
                for (int i = 0; i < samples; i++)
                {
                    Vector3 s = CongregationRules.SamplePoint(p, i, basePosition, forward);
                    if (CongregationRules.InFlare(light, radius, s) && Clear(light, s)) return true;
                }
            }

            return false;
        }

        private static bool Clear(Vector3 from, Vector3 to) =>
            !Physics.Linecast(from, to, GameLayers.WorldStaticMask, QueryTriggerInteraction.Ignore);

        // ------------------------------------------------------------------ drawing

        private void LateUpdate()
        {
            if (!IsSpawned || visual == null) return;
            if (IsServer)
            {
                // The server's root already obeys the rule.
                heldHere = HeldLastStep && live;
                if (visual.localPosition != Vector3.zero) visual.localPosition = Vector3.zero;
                if (visual.localRotation != Quaternion.identity) visual.localRotation = Quaternion.identity;
                if (shownPose != Pose || !shownOnce)
                {
                    shownPose = Pose;
                    ApplyPose(shownPose);
                }
            }
            else
            {
                // A figure drawn held, or whose body moved since the last frame, is tested every frame; a statue standing still
                // four times a second, so one a light here falls on is held before the server's copy (which hears of this
                // peer's look a little late) can start it moving (pass 1, P1-3: every peer tested all seven every frame).
                bool rootMoved = (transform.position - lastRoot).sqrMagnitude > 1e-8f;
                bool idleTest = Time.time >= nextIdleTest;
                if (idleTest) nextIdleTest = Time.time + 0.25f;
                bool lit = false;
                if (heldHere || rootMoved || idleTest)
                {
                    GameConfig config = GameSession.ActiveConfig;
                    Vector3 drawnAt = heldHere ? heldPosition : transform.position;
                    Vector3 drawnForward = heldHere ? heldRotation * Vector3.forward : transform.forward;
                    lit = config != null && LitByAnyone(drawnAt, drawnForward, shownPose, config);
                }

                if (lit)
                {
                    if (!heldHere)
                    {
                        heldHere = true;
                        heldPosition = visual.position;
                        heldRotation = visual.rotation;
                    }

                    visual.SetPositionAndRotation(heldPosition, heldRotation);
                }
                else
                {
                    heldHere = false;
                    if (visual.localPosition != Vector3.zero) visual.localPosition = Vector3.zero;
                    if (visual.localRotation != Quaternion.identity) visual.localRotation = Quaternion.identity;
                    if (shownPose != Pose)
                    {
                        shownPose = Pose;
                        ApplyPose(shownPose);
                    }
                }
            }

            lastRoot = transform.position;
            bool grinding = moving.Value && !(heldHere && !IsServer);

            // Stone grinding over stone while it moves, where nothing here holds it still.
            if (grind != null)
            {
                if (grinding && !grind.isPlaying) grind.Play();
                else if (!grinding && grind.isPlaying) grind.Stop();
            }

            // Close by, the diver's breathing quickens (pass 1, P1-2: the grinding was the only warning of a take).
            if (grinding && Time.time >= nextStartle)
            {
                DiverController me = DiverController.Local;
                if (me != null && !me.IsDead && (me.transform.position - transform.position).sqrMagnitude < startleRange * startleRange)
                {
                    nextStartle = Time.time + 1f;
                    ThreatDirector.Startle();
                }
            }
        }
    }
}
