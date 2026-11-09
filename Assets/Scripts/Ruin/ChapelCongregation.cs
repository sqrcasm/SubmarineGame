using System.Collections.Generic;
using SubGame.Core;
using Unity.Netcode;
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
    /// mesh. They wake the first time a diver steps inside the chapel, and from then until the boat is home every live
    /// figure goes for the nearest diver inside whenever nothing lights it (<see cref="CongregationFigure.ServerStep"/>).
    /// A diver outside the chapel is nobody's quarry. Until the Stir (milestone 5) nothing else wakes them (D-144).
    /// </summary>
    public sealed class ChapelCongregation : MonoBehaviour
    {
        public static ChapelCongregation Instance { get; private set; }

        /// <summary>Playtest scenarios that aren't about the Congregation keep it asleep, so they still test what they test
        /// (the old chapel walks never look behind them). Set by the bot; cleared when it finishes.</summary>
        public static bool DebugAsleep;

        [SerializeField] private MapDefinition map;
        [SerializeField] private CongregationFigure figurePrefab;
        [SerializeField] private FigureSpot[] spots = new FigureSpot[0];
        [SerializeField] private NavMeshData walkingMesh;
        [Tooltip("A diver is inside the chapel when the walking mesh is this close under their feet (m).")]
        [SerializeField] private float insideReach = 0.9f;

        private NavMeshDataInstance meshInstance;
        private readonly List<CongregationFigure> figures = new List<CongregationFigure>();
        private readonly List<int> liveSpots = new List<int>();
        private readonly List<int> eligible = new List<int>();
        private readonly List<int> picked = new List<int>();
        private readonly List<DiverController> inside = new List<DiverController>();
        private bool spawned;
        private bool awake;
        private int live;

        public MapDefinition Map => map;
        public IReadOnlyList<FigureSpot> Spots => spots;
        public IReadOnlyList<CongregationFigure> Figures => figures;
        /// <summary>Server: the live figures have woken this dive.</summary>
        public bool Awake => awake;
        /// <summary>Server: how many figures are live this dive.</summary>
        public int LiveCount => live;

        public void Configure(MapDefinition ruin, CongregationFigure prefab, FigureSpot[] figureSpots, NavMeshData mesh)
        {
            map = ruin;
            figurePrefab = prefab;
            spots = figureSpots;
            walkingMesh = mesh;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
            DebugAsleep = false;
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

            inside.Clear();
            foreach (DiverController d in DiverController.All)
            {
                if (d != null && d.IsSpawned && !d.IsDead && Inside(d.transform.position)) inside.Add(d);
            }

            if (!awake)
            {
                if (inside.Count == 0) return;
                awake = true;
                Debug.Log($"[Congregation] diver {inside[0].OwnerClientId} came into the chapel: {live} figures wake");
            }

            GameConfig config = session.Config;
            for (int i = 0; i < figures.Count; i++)
            {
                CongregationFigure f = figures[i];
                if (f == null || !f.Live) continue;
                f.ServerStep(config, Nearest(f.transform.position));
            }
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

        /// <summary>The boat launches: every figure back on its spot, and for the chapel a few made live (milestone 4).</summary>
        public void ServerRoll(MapDefinition plotted, System.Random rng)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            if (!spawned) ServerSpawn();
            ServerReset();
            if (plotted == null || plotted != map || map.Congregation <= 0) return;
            eligible.Clear();
            for (int i = 0; i < figures.Count && i < spots.Length; i++)
                if (spots[i] != null && spots[i].Eligible) eligible.Add(i);
            CongregationRules.PickLive(eligible.Count, map.Congregation, rng, picked);
            liveSpots.Clear();
            for (int i = 0; i < picked.Count; i++)
            {
                int index = eligible[picked[i]];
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

            Debug.Log($"[Congregation] {live} of {figures.Count} figures are live this dive (spots {string.Join(",", liveSpots)})");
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
            liveSpots.Clear();
        }

        /// <summary>Playtest: which spots are live this dive (server).</summary>
        public IReadOnlyList<int> LiveSpots => liveSpots;

        /// <summary>Playtest setup (server): makes exactly these spots live, whatever the roll said, still asleep.</summary>
        public void DebugMakeLive(params int[] which)
        {
            ServerReset();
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
    }
}
