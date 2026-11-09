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
    /// The server decides: the root, with its NetworkTransform, never moves while the server sees a light on it. Every
    /// other peer also draws the figure still while it sees a light on it itself (<see cref="LateUpdate"/>), so a
    /// crewmate never watches stone move in their own beam while their latest pitch is still on its way to the server;
    /// the drawn figure catches up the moment nothing lights it.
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

        // Every peer: the figure as drawn here.
        private bool heldHere;
        private Vector3 heldPosition;
        private Quaternion heldRotation;
        private FigurePose shownPose;
        private bool shownOnce;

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

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => All.Clear();

        private void Awake()
        {
            if (agent == null) agent = GetComponent<NavMeshAgent>();
            if (agent != null) agent.enabled = false;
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

        private FigurePose pendingPose;
        private bool posePending;

        /// <summary>Server, before it spawns: its pose, written by the server's spawn so the spawn carries it (a kneeler
        /// showed standing for a tick on a crewmate's machine when the pose followed the spawn).</summary>
        public void PreparePose(FigurePose rest)
        {
            pendingPose = rest;
            posePending = true;
        }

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
            live = true;
            return true;
        }

        /// <summary>
        /// One step of the rule, every frame on the server while the Congregation is awake: before the agent's own update,
        /// so a figure a light falls on this frame doesn't move this frame. <paramref name="quarry"/> is the nearest diver
        /// inside the chapel, or null.
        /// </summary>
        public void ServerStep(GameConfig config, DiverController quarry)
        {
            if (!IsServer || config == null) return;
            bool held = LitByAnyone(transform.position, Pose, config);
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
            if (!moving.Value) moving.Value = true;
        }

        public void ServerStop()
        {
            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            if (moving.Value) moving.Value = false;
        }

        // ------------------------------------------------------------------ the rule's light, on every peer

        /// <summary>
        /// Whether any light falls on a figure standing at <paramref name="basePosition"/> in <paramref name="p"/>: a burning
        /// helmet lamp whose light reaches its hood, chest or knees with nothing in between (the lamp's own cone and range:
        /// wherever it lights the stone at all, the stone is held), or a burning flare close enough that sees one of them. The server's decision and every peer's drawing use this same test on their own copy of
        /// the divers and flares.
        /// </summary>
        public static bool LitByAnyone(Vector3 basePosition, FigurePose p, GameConfig config)
        {
            if (config == null) return false;
            foreach (DiverController d in DiverController.All)
            {
                if (d == null || !d.LampLit) continue;
                d.LampRay(out Vector3 origin, out Vector3 axis);
                d.LampReach(out float range, out float half);
                for (int i = 0; i < CongregationRules.Samples; i++)
                {
                    Vector3 s = basePosition + Vector3.up * CongregationRules.SampleHeight(p, i);
                    if (CongregationRules.InCone(origin, axis, range, half, s) && Clear(origin, s)) return true;
                }
            }

            float radius = config.FlareHoldRadius;
            List<Flare> flares = Flare.All;
            for (int f = 0; f < flares.Count; f++)
            {
                Flare flare = flares[f];
                if (flare == null || !flare.Holds) continue;
                Vector3 light = flare.LightPosition;
                for (int i = 0; i < CongregationRules.Samples; i++)
                {
                    Vector3 s = basePosition + Vector3.up * CongregationRules.SampleHeight(p, i);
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
                GameConfig config = GameSession.ActiveConfig;
                Vector3 drawnAt = heldHere ? heldPosition : transform.position;
                bool lit = config != null && LitByAnyone(drawnAt, shownPose, config);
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
                    visual.localPosition = Vector3.zero;
                    visual.localRotation = Quaternion.identity;
                    if (shownPose != Pose)
                    {
                        shownPose = Pose;
                        ApplyPose(shownPose);
                    }
                }
            }

            // Stone grinding over stone while it moves, where nothing here holds it still.
            if (grind != null)
            {
                bool grinding = moving.Value && !(heldHere && !IsServer);
                if (grinding && !grind.isPlaying) grind.Play();
                else if (!grinding && grind.isPlaying) grind.Stop();
            }
        }
    }
}
