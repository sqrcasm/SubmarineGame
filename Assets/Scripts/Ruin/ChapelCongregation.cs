using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.AI;

namespace SubGame
{
    /// <summary>
    /// The Sunken Chapel's Congregation (milestone 4, GameplayLoop §7). Placed on the chapel by its builder with the
    /// figures' spots and the chapel's walking mesh (the figures' only ground: they never leave the chapel).
    ///
    /// On the server it spawns a networked stone figure on every spot when the session starts, and at each launch for
    /// the chapel makes <see cref="MapDefinition.Congregation"/> of them live, picked at random among the spots on the
    /// mesh. They wake when the time on site would make the Stir Uneasy (pass 1, P1-1: GameplayLoop §6.2, the time-on-site
    /// part alone until milestone 5 builds the Stir; counted from the first mooring, D-154), and the fallen bell in the
    /// crypt tolls once as they do. From then
    /// until the boat is home every live figure goes for the nearest diver inside the chapel whenever nothing lights it
    /// (<see cref="CongregationFigure.ServerStep"/>). A diver outside the chapel is nobody's quarry.
    /// </summary>
    public sealed class ChapelCongregation : MonoBehaviour
    {
        public static ChapelCongregation Instance { get; private set; }

        /// <summary>Playtest scenarios that aren't about the Congregation keep it asleep, so they still test what they test
        /// (the old chapel walks never look behind them). Set by the bot; cleared when it finishes.</summary>
        public static bool DebugAsleep;

        /// <summary>Playtest: raised on the server when the figures wake (the bell's toll).</summary>
        public static event System.Action Woke;

        [SerializeField] private MapDefinition map;
        [SerializeField] private CongregationFigure figurePrefab;
        [SerializeField] private FigureSpot[] spots = new FigureSpot[0];
        [SerializeField] private NavMeshData walkingMesh;
        [Tooltip("Where the fallen bell lies in the crypt: its toll is heard from here when the figures wake.")]
        [SerializeField] private Transform bell;
        [Tooltip("A diver is inside the chapel when the walking mesh is this close under their feet (m).")]
        [SerializeField] private float insideReach = 0.9f;

        private NavMeshDataInstance meshInstance;
        private readonly List<CongregationFigure> figures = new List<CongregationFigure>();
        private readonly List<int> liveSpots = new List<int>();
        private readonly List<int> eligible = new List<int>();
        private readonly List<int> order = new List<int>();
        private readonly List<DiverController> inside = new List<DiverController>();
        private bool spawned;
        private bool awake;
        private int live;
        private float siteSeconds;
        private bool onSite;
        /// <summary>The server's step for the live figures (pass 2, P2-2: profiler marker, measured by congregationedge).</summary>
        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("Congregation.Step");
        private float wakeSeconds = float.PositiveInfinity;

        public MapDefinition Map => map;
        public IReadOnlyList<FigureSpot> Spots => spots;
        public IReadOnlyList<CongregationFigure> Figures => figures;
        /// <summary>Server: the live figures have woken this dive.</summary>
        public bool Awake => awake;
        /// <summary>Server: how many figures are live this dive.</summary>
        public int LiveCount => live;
        /// <summary>Server: seconds on site this dive (from the first mooring at the chapel, anchor up or down since; D-154), and
        /// when the figures wake.</summary>
        public float SiteSeconds => siteSeconds;
        public float WakeSeconds => wakeSeconds;
        public Vector3 BellPosition => bell != null ? bell.position : transform.position;

        public void Configure(MapDefinition ruin, CongregationFigure prefab, FigureSpot[] figureSpots, NavMeshData mesh, Transform bellPoint)
        {
            map = ruin;
            figurePrefab = prefab;
            spots = figureSpots;
            walkingMesh = mesh;
            bell = bellPoint;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            DebugAsleep = false;
            Woke = null;
        }

        private void OnEnable()
        {
            Instance = this;
            if (walkingMesh != null) meshInstance = NavMesh.AddNavMeshData(walkingMesh);
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
            if (meshInstance.valid) meshInstance.Remove();
            figures.Clear();
            spawned = false;
        }

        /// <summary>Whether a point stands inside the chapel: on (or within reach above) the figures' walking mesh.</summary>
        public bool Inside(Vector3 feet)
        {
            if (!NavMesh.SamplePosition(feet, out NavMeshHit hit, insideReach, NavMesh.AllAreas)) return false;
            return Mathf.Abs(hit.position.y - feet.y) < insideReach;
        }

        private void Update()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !nm.IsListening)
            {
                if (spawned && (nm == null || !nm.IsListening))
                {
                    figures.Clear();
                    spawned = false;
                }

                return;
            }

            GameSession session = GameSession.Instance;
            if (session == null || !session.IsReady || !session.IsSpawned) return;
            if (!spawned) ServerSpawn();
            if (live == 0 || DebugAsleep) return;

            SubmarineVessel boat = SubmarineVessel.Main;
            // The time on site runs from the first mooring at this ruin until the boat is home, anchor up or down (pass 2, R2-2,
            // D-154: counted only while moored, a pilot who lifted the anchor once the divers were out kept the figures asleep).
            if (boat != null && boat.IsMoored && session.SelectedMap == map) onSite = true;
            if (onSite) siteSeconds += Time.deltaTime;
            if (!awake)
            {
                if (siteSeconds < wakeSeconds) return;
                ServerWake();
            }

            using var step = StepMarker.Auto();
            inside.Clear();
            foreach (DiverController d in DiverController.All)
            {
                if (d != null && d.IsSpawned && !d.IsDead && Inside(d.transform.position)) inside.Add(d);
            }

            GameConfig config = session.Config;
            for (int i = 0; i < figures.Count; i++)
            {
                CongregationFigure f = figures[i];
                if (f == null || !f.Live) continue;
                f.ServerStep(config, Nearest(f.transform.position));
            }
        }

        private void ServerWake()
        {
            awake = true;
            Debug.Log($"[Congregation] {siteSeconds / 60f:0.0} minutes on site: {live} figures wake; the bell tolls");
            for (int i = 0; i < figures.Count; i++)
            {
                if (figures[i] == null || !figures[i].IsSpawned) continue;
                figures[i].ServerTollBell(BellPosition);
                break;
            }

            Woke?.Invoke();
        }

        private DiverController Nearest(Vector3 from)
        {
            DiverController best = null;
            float bestD = float.PositiveInfinity;
            for (int i = 0; i < inside.Count; i++)
            {
                DiverController d = inside[i];
                if (d == null || d.IsDead) continue;
                float dd = (d.transform.position - from).sqrMagnitude;
                if (dd < bestD)
                {
                    bestD = dd;
                    best = d;
                }
            }

            return best;
        }

        /// <summary>A statue on every spot, for every peer (the session's start; late joiners get them with the rest).</summary>
        private void ServerSpawn()
        {
            spawned = true;
            figures.Clear();
            if (figurePrefab == null) return;
            for (int i = 0; i < spots.Length; i++)
            {
                FigureSpot s = spots[i];
                if (s == null) continue;
                CongregationFigure f = Instantiate(figurePrefab, s.transform.position, s.transform.rotation);
                f.name = "Congregation_" + i;
                f.PreparePose(s.Pose);
                f.GetComponent<NetworkObject>().Spawn(true);
                f.ServerPlace(s.transform.position, s.transform.rotation, s.Pose);
                figures.Add(f);
            }

            live = 0;
            awake = false;
            Debug.Log($"[Congregation] {figures.Count} stone figures in the chapel");
        }

        /// <summary>The boat launches: every figure back on its spot, and for the chapel a few made live (milestone 4). A spot
        /// whose figure can't stand on the walking mesh is replaced by the next in the roll (pass 1, R1-9).</summary>
        public void ServerRoll(MapDefinition plotted, System.Random rng)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            if (!spawned) ServerSpawn();
            ServerReset();
            if (plotted == null || plotted != map || map.Congregation <= 0) return;
            GameSession session = GameSession.Instance;
            GameConfig config = session != null ? session.Config : null;
            DifficultyDefinition difficulty = session != null ? session.Difficulty : null;
            wakeSeconds = config != null
                ? 60f * CongregationRules.WakeMinutes(config.StirUneasy, config.StirPerMinute, map.ThreatLevel, difficulty != null ? difficulty.MonsterAggression : 1f)
                : 375f;
            eligible.Clear();
            for (int i = 0; i < figures.Count && i < spots.Length; i++)
                if (spots[i] != null && spots[i].Eligible) eligible.Add(i);
            CongregationRules.Shuffle(eligible.Count, rng, order);
            for (int k = 0; k < order.Count && live < map.Congregation; k++)
            {
                int index = eligible[order[k]];
                if (figures[index] != null && figures[index].ServerMakeLive())
                {
                    liveSpots.Add(index);
                    live++;
                }
                else
                {
                    Debug.LogWarning($"[Congregation] spot {index} is off the chapel's walking mesh: it stays stone");
                }
            }

            liveSpots.Sort();
            Debug.Log($"[Congregation] {live} of {figures.Count} figures are live this dive (spots {string.Join(",", liveSpots)}); " +
                      $"they wake {wakeSeconds / 60f:0.0} minutes after the anchor");
        }

        /// <summary>The boat is home (or about to launch): every figure stone again, on its own spot.</summary>
        public void ServerReset()
        {
            for (int i = 0; i < figures.Count && i < spots.Length; i++)
            {
                if (figures[i] == null || spots[i] == null) continue;
                figures[i].ServerPlace(spots[i].transform.position, spots[i].transform.rotation, spots[i].Pose);
            }

            live = 0;
            awake = false;
            siteSeconds = 0f;
            onSite = false;
            liveSpots.Clear();
        }

        /// <summary>Playtest: which spots are live this dive (server).</summary>
        public IReadOnlyList<int> LiveSpots => liveSpots;

        /// <summary>Playtest setup (server): makes exactly these spots live, whatever the roll said, asleep, with the time on
        /// site started over (the wake time is kept).</summary>
        public void DebugMakeLive(params int[] which)
        {
            float wake = wakeSeconds;
            ServerReset();
            wakeSeconds = wake;
            for (int k = 0; k < which.Length; k++)
            {
                int i = which[k];
                if (i < 0 || i >= figures.Count || figures[i] == null) continue;
                if (figures[i].ServerMakeLive())
                {
                    liveSpots.Add(i);
                    live++;
                }
            }
        }

        /// <summary>Playtest setup (server): the time on site runs forward (the wake follows on the next frame if it is due).</summary>
        public void DebugAdvanceSite(float seconds) => siteSeconds += seconds;

        /// <summary>Playtest setup (server): wake them now (the bell tolls), as if the time on site had come.</summary>
        public void DebugWakeNow()
        {
            if (siteSeconds < wakeSeconds) siteSeconds = wakeSeconds;
        }

        /// <summary>Playtest setup (server): stands a live figure somewhere else on the walking mesh.</summary>
        public bool DebugPlaceFigure(int index, Vector3 at, Vector3 facing)
        {
            if (index < 0 || index >= figures.Count || figures[index] == null) return false;
            return figures[index].DebugMoveTo(at, facing);
        }
    }
}
