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
        private static readonly RaycastHit[] HitBuffer = new RaycastHit[16];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            All.Clear();
            nextSlot = 0;
        }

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
        // The pose last written to each mirror (sub-local), so static ones aren't re-posed every frame (CR-26).
        private readonly List<Vector3> mirrorPos = new List<Vector3>();
        private readonly List<Quaternion> mirrorRot = new List<Quaternion>();
        private readonly Dictionary<Collider, ProxyLink> proxyLinks = new Dictionary<Collider, ProxyLink>();
        private readonly Dictionary<Object, CharacterController> proxies = new Dictionary<Object, CharacterController>();

        private NetworkObject networkObject;
        private SubAirlock airlock;

        public Transform ProxyRoot => proxyRoot;
        /// <summary>The boat's airlock (milestone 2): a diver in its water walks in lead boots, here in proxy space.</summary>
        public SubAirlock Airlock => airlock;
        public Vector3 InteriorSpawnLocal => interiorSpawnLocal;
        public List<EntryZone> EntryZones => entryZones;
        public NetworkObject NetworkObject => networkObject != null ? networkObject : (networkObject = GetComponentInParent<NetworkObject>());
        public Vector3 BoundsCenter => boundsCenter;
        public Vector3 BoundsSize => boundsSize;

        private void Awake()
        {
            airlock = GetComponentInChildren<SubAirlock>(true);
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
                // Slightly larger than the solid copy of the same object so a coincident wall face never wins the ray.
                Inflate(m, 0.03f);
                var link = m.gameObject.AddComponent<ProxyLink>();
                link.Target = c.GetComponentInParent<IInteractable>() as Component;
                proxyLinks[m] = link;
                mirrors.Add(new KeyValuePair<Collider, Collider>(c, m));
                // Interaction-only colliders are useless (and cost compound updates) on the moving hull itself.
                if (!mirroredBlockers.Contains(c)) c.enabled = false;
            }
        }

        private static void Inflate(Collider c, float amount)
        {
            switch (c)
            {
                case BoxCollider b:
                    Vector3 s = c.transform.lossyScale;
                    b.size += new Vector3(amount * 2f / Mathf.Max(0.001f, Mathf.Abs(s.x)), amount * 2f / Mathf.Max(0.001f, Mathf.Abs(s.y)), amount * 2f / Mathf.Max(0.001f, Mathf.Abs(s.z)));
                    break;
                case SphereCollider sp:
                    sp.radius += amount;
                    break;
                case CapsuleCollider cap:
                    cap.radius += amount;
                    cap.height += amount * 2f;
                    break;
            }
        }

        /// <summary>True when the sub-local point is inside an entry zone whose door is open (a legitimate way out).</summary>
        public bool InActiveEntry(Vector3 local)
        {
            for (int i = 0; i < entryZones.Count; i++)
            {
                EntryZone z = entryZones[i];
                if (z.IsActive && InBox(local, z.center, z.size, -exitMargin)) return true;
            }

            return false;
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
            while (mirrorPos.Count < mirrors.Count)
            {
                mirrorPos.Add(new Vector3(float.NaN, 0f, 0f));
                mirrorRot.Add(Quaternion.identity);
            }

            for (int i = 0; i < mirrors.Count; i++)
            {
                Collider src = mirrors[i].Key;
                Collider dst = mirrors[i].Value;
                if (src == null || dst == null) continue;
                // Only moving parts (doors, levers) change relative to the sub; moving a collider costs a physics update,
                // so the others are left alone (CR-26: every mirror was re-posed every frame).
                Vector3 p = transform.InverseTransformPoint(src.transform.position);
                Quaternion r = Quaternion.Inverse(transform.rotation) * src.transform.rotation;
                if ((p - mirrorPos[i]).sqrMagnitude > 1e-10f || Quaternion.Angle(r, mirrorRot[i]) > 0.01f || float.IsNaN(mirrorPos[i].x))
                {
                    ApplyLocalPose(src.transform, dst.transform);
                    mirrorPos[i] = p;
                    mirrorRot[i] = r;
                }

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

        /// <summary>
        /// True when a character capsule standing at <paramref name="local"/> (feet, sub-local) overlaps no interior
        /// collision and has deck under it. Used to validate stand-up and teleport targets so the capsule never starts
        /// inside geometry.
        /// </summary>
        public bool IsStandable(Vector3 local, float margin = 0.02f)
        {
            if (proxyRoot == null) return false;
            Vector3 feet = LocalToProxy(local);
            float r = characterRadius + margin;
            Vector3 bottom = feet + Vector3.up * (r + 0.06f);
            Vector3 top = feet + Vector3.up * Mathf.Max(r + 0.07f, characterHeight - r);
            if (Physics.CheckCapsule(bottom, top, r, 1 << GameLayers.InteriorProxy, QueryTriggerInteraction.Ignore)) return false;
            return Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, 0.6f, 1 << GameLayers.InteriorProxy, QueryTriggerInteraction.Ignore)
                   && ContainsLocal(local + Vector3.up * 0.9f, 0.05f);
        }

        /// <summary>
        /// The first standable spot among <paramref name="preferred"/>, the fallback <paramref name="anchor"/> and rings of
        /// candidates around the anchor. Returns false (and the anchor) only if nothing nearby is free.
        /// </summary>
        public bool FindStandable(Vector3 preferred, Vector3 anchor, out Vector3 result)
        {
            if (IsStandable(preferred))
            {
                result = preferred;
                return true;
            }

            if (IsStandable(anchor))
            {
                result = anchor;
                return true;
            }

            for (int ring = 1; ring <= 4; ring++)
            {
                float radius = ring * 0.25f;
                for (int k = 0; k < 12; k++)
                {
                    float a = k * Mathf.PI / 6f;
                    Vector3 c = anchor + new Vector3(Mathf.Sin(a) * radius, 0f, -Mathf.Cos(a) * radius);
                    if (IsStandable(c))
                    {
                        result = c;
                        return true;
                    }
                }
            }

            result = anchor;
            return false;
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
            int n = Physics.RaycastNonAlloc(origin, direction, HitBuffer, maxDistance, GameLayers.ProxyInteractMask, QueryTriggerInteraction.Collide);
            // Nearest linked hit wins, unless a plain wall copy is clearly in front of it (more than 6 cm). The old single
            // raycast returned the wall copy whenever it coincided with an interactable's own solid copy (CR-07).
            float wall = float.PositiveInfinity;
            float best = float.PositiveInfinity;
            ProxyLink bestLink = null;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = HitBuffer[i];
                if (proxyLinks.TryGetValue(h.collider, out ProxyLink link) && link != null && link.Target != null)
                {
                    if (h.distance < best)
                    {
                        best = h.distance;
                        bestLink = link;
                    }
                }
                else if (!h.collider.isTrigger && h.distance < wall)
                {
                    wall = h.distance;
                }
            }

            if (bestLink == null || best > wall + 0.06f) return false;
            targetComponent = bestLink.Target;
            target = bestLink.Target as IInteractable;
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
