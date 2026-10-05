using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Moving-platform solution for walking inside the submarine.
    ///
    /// A CharacterController can't stand reliably on a moving rigidbody: it sweeps against colliders at their physics
    /// pose while its own transform follows the interpolated render pose, so it jitters and slides. Instead, on spawn
    /// the sub's interior collision is cloned into a static "proxy" copy far below the world. Characters aboard walk in
    /// that proxy (in sub-local coordinates, gravity = sub-down), and their visible transform is parented to the sub at
    /// the same local position. Doors and interactables are mirrored into the proxy every frame. Result: zero relative
    /// motion between the floor and the player no matter how the sub accelerates, turns or pitches.
    /// </summary>
    public class SubmarineInterior : MonoBehaviour
    {
        public static readonly List<SubmarineInterior> All = new List<SubmarineInterior>();
        private static int nextSlot;

        [Tooltip("The imported Col_*_COL MeshColliders (static interior collision). Kept disabled on the sub itself.")]
        [SerializeField] private List<Collider> collisionSources = new List<Collider>();
        [Tooltip("Sub-local box of walkable interior space. Leaving it through an open hatch hands the character back to the world.")]
        [SerializeField] private Vector3 boundsCenter = new Vector3(0f, 0.78f, 0.15f);
        [SerializeField] private Vector3 boundsSize = new Vector3(4.5f, 3.3f, 19.2f);
        [SerializeField] private float exitMargin = 0.15f;
        [Tooltip("Places where a character outside can step in (the outer hatch). Each zone extends the walkable box.")]
        [SerializeField] private List<EntryZone> entryZones = new List<EntryZone> { new EntryZone() };
        [SerializeField] private Vector3 interiorSpawnLocal = new Vector3(0.8f, -0.8f, 1.6f);
        [SerializeField] private Vector3 proxyBase = new Vector3(0f, -5000f, 0f);
        [Tooltip("Moving solid parts (doors, hatch leaf). Mirrored into the proxy every frame.")]
        [SerializeField] private List<Collider> mirroredBlockers = new List<Collider>();
        [Tooltip("Interaction targets (levers, seat, cargo hold, doors). Mirrored as triggers so raycasts work in proxy space.")]
        [SerializeField] private List<Collider> mirroredInteractables = new List<Collider>();
        [SerializeField] private float characterHeight = 1.95f;
        [SerializeField] private float characterRadius = 0.4f;
        [SerializeField] private float stepOffset = 0.35f;

        private Transform proxyRoot;
        private readonly List<KeyValuePair<Collider, Collider>> mirrors = new List<KeyValuePair<Collider, Collider>>();
        private readonly Dictionary<Collider, ProxyLink> proxyLinks = new Dictionary<Collider, ProxyLink>();
        private readonly Dictionary<Object, CharacterController> proxies = new Dictionary<Object, CharacterController>();

        private NetworkObject networkObject;

        public Transform ProxyRoot => proxyRoot;
        public Vector3 InteriorSpawnLocal => interiorSpawnLocal;
        public List<EntryZone> EntryZones => entryZones;
        public NetworkObject NetworkObject => networkObject != null ? networkObject : (networkObject = GetComponentInParent<NetworkObject>());
        public Vector3 BoundsCenter => boundsCenter;
        public Vector3 BoundsSize => boundsSize;

        private void Awake()
        {
            BuildProxy();
        }

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDisable()
        {
            All.Remove(this);
        }

        private void OnDestroy()
        {
            if (proxyRoot != null) Destroy(proxyRoot.gameObject);
        }

        public void Configure(List<Collider> collision, List<Collider> blockers, List<Collider> interactables, List<EntryZone> zones, Vector3 spawnLocal)
        {
            collisionSources = collision;
            mirroredBlockers = blockers;
            mirroredInteractables = interactables;
            entryZones = zones;
            interiorSpawnLocal = spawnLocal;
        }

        private void BuildProxy()
        {
            proxyRoot = new GameObject(name + "_InteriorProxy").transform;
            proxyRoot.SetPositionAndRotation(proxyBase + Vector3.right * (nextSlot++ * 150f), Quaternion.identity);

            foreach (Collider source in collisionSources)
            {
                if (source == null) continue;
                // Static copy; the original is non-convex and lives on a dynamic rigidbody, so it must never be active there.
                Collider copy = Mirror(source, GameLayers.InteriorProxy, false);
                copy.name = source.name;
                source.enabled = false;
            }

            foreach (Collider c in mirroredBlockers)
            {
                if (c != null) mirrors.Add(new KeyValuePair<Collider, Collider>(c, Mirror(c, GameLayers.InteriorProxy, false)));
            }

            foreach (Collider c in mirroredInteractables)
            {
                if (c == null) continue;
                Collider m = Mirror(c, GameLayers.Interactable, true);
                var link = m.gameObject.AddComponent<ProxyLink>();
                link.Target = c.GetComponentInParent<IInteractable>() as Component;
                proxyLinks[m] = link;
                mirrors.Add(new KeyValuePair<Collider, Collider>(c, m));
                // Interaction-only colliders are useless (and cost compound updates) on the moving hull itself.
                if (!mirroredBlockers.Contains(c)) c.enabled = false;
            }
        }

        private Collider Mirror(Collider source, int layer, bool trigger)
        {
            var go = new GameObject(source.name + (trigger ? "_Interact" : "_Block")) { layer = layer };
            go.transform.SetParent(proxyRoot, false);
            ApplyLocalPose(source.transform, go.transform);
            Collider copy;
            switch (source)
            {
                case BoxCollider b:
                    var nb = go.AddComponent<BoxCollider>();
                    nb.center = b.center;
                    nb.size = b.size;
                    copy = nb;
                    break;
                case SphereCollider s:
                    var ns = go.AddComponent<SphereCollider>();
                    ns.center = s.center;
                    ns.radius = s.radius;
                    copy = ns;
                    break;
                case CapsuleCollider cap:
                    var nc = go.AddComponent<CapsuleCollider>();
                    nc.center = cap.center;
                    nc.radius = cap.radius;
                    nc.height = cap.height;
                    nc.direction = cap.direction;
                    copy = nc;
                    break;
                case MeshCollider mc:
                    var nm = go.AddComponent<MeshCollider>();
                    nm.sharedMesh = mc.sharedMesh;
                    nm.convex = trigger || mc.convex;
                    copy = nm;
                    break;
                default:
                    copy = go.AddComponent<BoxCollider>();
                    break;
            }

            copy.isTrigger = trigger;
            return copy;
        }

        private void ApplyLocalPose(Transform source, Transform target)
        {
            target.localPosition = transform.InverseTransformPoint(source.position);
            target.localRotation = Quaternion.Inverse(transform.rotation) * source.rotation;
            target.localScale = source.lossyScale;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < mirrors.Count; i++)
            {
                Collider src = mirrors[i].Key;
                Collider dst = mirrors[i].Value;
                if (src == null || dst == null) continue;
                ApplyLocalPose(src.transform, dst.transform);
                bool active = src.gameObject.activeInHierarchy;
                if (dst.enabled != active) dst.enabled = active;
            }
        }

        // ------------------------------------------------------------------ space conversion

        public Vector3 LocalToProxy(Vector3 local) => proxyRoot.position + local;
        public Vector3 ProxyToLocal(Vector3 proxy) => proxy - proxyRoot.position;
        public Vector3 WorldToLocal(Vector3 world) => transform.InverseTransformPoint(world);
        public Vector3 LocalToWorld(Vector3 local) => transform.TransformPoint(local);

        public bool ContainsLocal(Vector3 local, float shrink) => InBox(local, boundsCenter, boundsSize, shrink);

        /// <summary>True when a character outside (probe point in sub-local space) is stepping through an open entry.</summary>
        public bool CanEnterAt(Vector3 local)
        {
            for (int i = 0; i < entryZones.Count; i++)
            {
                EntryZone z = entryZones[i];
                if (z.IsActive && InBox(local, z.center, z.size, 0.05f)) return true;
            }

            return false;
        }

        /// <summary>True when a character aboard has left both the hull box and every entry zone (with hysteresis).</summary>
        public bool ShouldExit(Vector3 local)
        {
            if (InBox(local, boundsCenter, boundsSize, -exitMargin)) return false;
            for (int i = 0; i < entryZones.Count; i++)
            {
                if (InBox(local, entryZones[i].center, entryZones[i].size, -exitMargin)) return false;
            }

            return true;
        }

        private static bool InBox(Vector3 p, Vector3 center, Vector3 size, float shrink)
        {
            Vector3 d = p - center;
            Vector3 h = size * 0.5f - Vector3.one * shrink;
            return Mathf.Abs(d.x) <= h.x && Mathf.Abs(d.y) <= h.y && Mathf.Abs(d.z) <= h.z;
        }

        // ------------------------------------------------------------------ character proxies

        public CharacterController AcquireProxy(Object owner, Vector3 local)
        {
            if (!proxies.TryGetValue(owner, out CharacterController cc) || cc == null)
            {
                var go = new GameObject("CharacterProxy") { layer = GameLayers.PlayerProxy };
                go.transform.SetParent(proxyRoot, false);
                cc = go.AddComponent<CharacterController>();
                cc.height = characterHeight;
                cc.radius = characterRadius;
                cc.center = new Vector3(0f, characterHeight * 0.5f, 0f);
                cc.stepOffset = stepOffset;
                cc.slopeLimit = 50f;
                cc.skinWidth = 0.04f;
                cc.minMoveDistance = 0f;
                proxies[owner] = cc;
            }

            Teleport(cc, local);
            return cc;
        }

        public void ReleaseProxy(Object owner)
        {
            if (proxies.TryGetValue(owner, out CharacterController cc) && cc != null) Destroy(cc.gameObject);
            proxies.Remove(owner);
        }

        public void Teleport(CharacterController cc, Vector3 local)
        {
            cc.enabled = false;
            cc.transform.position = LocalToProxy(local);
            cc.enabled = true;
        }

        public bool RaycastInteractable(Vector3 worldOrigin, Vector3 worldDirection, float maxDistance, out IInteractable target, out Component targetComponent)
        {
            target = null;
            targetComponent = null;
            Vector3 origin = LocalToProxy(WorldToLocal(worldOrigin));
            Vector3 direction = transform.InverseTransformDirection(worldDirection);
            if (!Physics.Raycast(origin, direction, out RaycastHit hit, maxDistance, GameLayers.ProxyInteractMask, QueryTriggerInteraction.Collide))
                return false;
            // The ray also hits plain wall copies, which have no link.
            if (!proxyLinks.TryGetValue(hit.collider, out ProxyLink link) || link == null || link.Target == null) return false;
            targetComponent = link.Target;
            target = link.Target as IInteractable;
            return target != null;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.3f, 0.9f, 0.8f, 0.4f);
            Gizmos.DrawWireCube(boundsCenter, boundsSize);
            Gizmos.color = new Color(1f, 0.7f, 0.2f, 0.6f);
            foreach (EntryZone z in entryZones) Gizmos.DrawWireCube(z.center, z.size);
        }
    }

    /// <summary>A doorway box (sub-local) through which characters outside can board, optionally gated by a door.</summary>
    [System.Serializable]
    public class EntryZone
    {
        public Vector3 center = new Vector3(-2.62f, 0.2f, 0.3f);
        public Vector3 size = new Vector3(0.76f, 2.2f, 1.4f);
        [Tooltip("Boarding is only possible while this door is open (empty = always open).")]
        public SubDoor door;

        public bool IsActive => door == null || door.IsOpen;
    }

    /// <summary>Points a proxy-space trigger back at the real interactable on the moving sub.</summary>
    public class ProxyLink : MonoBehaviour
    {
        public Component Target;
    }
}
