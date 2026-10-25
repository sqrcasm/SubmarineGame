using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A hinged or sliding door/hatch on the submarine. Open state is server-authoritative; every peer animates the
    /// leaf locally (eased) and plays the mechanism sounds. The leaf's collider is mirrored into the interior proxy.
    /// Interlock (LV-012): the server won't close a door on a diver standing in its doorway; a close asked for while
    /// someone is there waits until they step clear, and a closing leaf swings back open if someone steps in. The airlock's
    /// two doors also ask <see cref="SubAirlock"/> before they open (milestone 2): at sea the outer hatch opens only moored
    /// with the airlock flooded, the inner door only with it drained, and never both at once.
    /// </summary>
    public class SubDoor : NetworkBehaviour, IInteractable
    {
        public enum Motion
        {
            Rotate,
            Slide,
        }

        [SerializeField] private Motion motion = Motion.Rotate;
        [Tooltip("Axis in the parent's space (hinge axis or slide direction).")]
        [SerializeField] private Vector3 axis = Vector3.forward;
        [Tooltip("Degrees (Rotate) or meters (Slide) at fully open.")]
        [SerializeField] private float openAmount = -100f;
        [SerializeField] private float duration = 1.3f;
        [SerializeField] private string openPrompt = "Open hatch";
        [SerializeField] private string closePrompt = "Close hatch";
        [Tooltip("Opens only while the submarine is docked, unless the boat's airlock rules this door (the outer hatch asks the airlock).")]
        [SerializeField] private bool requiresDocked;
        [SerializeField] private bool startOpen;
        [SerializeField] private SfxId openSound = SfxId.HatchOpen;
        [SerializeField] private SfxId closeSound = SfxId.HatchClose;

        private readonly NetworkVariable<bool> open = new NetworkVariable<bool>();
        private Vector3 closedPosition;
        private Quaternion closedRotation;
        private float t;
        private SubmarineVessel vessel;
        private SubAirlock airlock;
        private Bounds doorway;          // the closed leaf, in the parent's space, grown to the doorway
        private bool hasDoorway;
        private bool closeWanted;
        private float lastPress = -10f;
        private float obstructedToastAt = -10f;

        public bool IsOpen => t > 0.7f;
        public bool TargetOpen => open.Value;
        public float OpenFraction => t;
        public bool RequiresDocked => requiresDocked;

        private void Awake()
        {
            closedPosition = transform.localPosition;
            closedRotation = transform.localRotation;
            vessel = GetComponentInParent<SubmarineVessel>();
            airlock = vessel != null ? vessel.GetComponentInChildren<SubAirlock>(true) : null;
            MeshFilter mf = GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && transform.parent != null)
            {
                Matrix4x4 m = transform.parent.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                Bounds b = mf.sharedMesh.bounds;
                Vector3 c = m.MultiplyPoint3x4(b.center);
                Vector3 e = b.extents;
                Vector3 ax = m.MultiplyVector(new Vector3(e.x, 0f, 0f)), ay = m.MultiplyVector(new Vector3(0f, e.y, 0f)), az = m.MultiplyVector(new Vector3(0f, 0f, e.z));
                var ext = new Vector3(Mathf.Abs(ax.x) + Mathf.Abs(ay.x) + Mathf.Abs(az.x), Mathf.Abs(ax.y) + Mathf.Abs(ay.y) + Mathf.Abs(az.y),
                    Mathf.Abs(ax.z) + Mathf.Abs(ay.z) + Mathf.Abs(az.z));
                doorway = new Bounds(c, ext * 2f);
                doorway.Expand(new Vector3(0.7f, 0.2f, 0.7f));   // a body's width either side of the leaf's plane
                hasDoorway = true;
            }
        }

        /// <summary>A diver's body is in the doorway (server-side interlock check).</summary>
        public bool Obstructed
        {
            get
            {
                if (!hasDoorway || transform.parent == null) return false;
                foreach (DiverController d in DiverController.All)
                {
                    if (d == null || d.IsDead) continue;
                    Vector3 local = transform.parent.InverseTransformPoint(d.transform.position + Vector3.up * 0.9f);
                    if (doorway.Contains(local)) return true;
                }

                return false;
            }
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) open.Value = startOpen;
            t = open.Value ? 1f : 0f;
            Apply();
            open.OnValueChanged += OnOpenChanged;
        }

        public override void OnNetworkDespawn()
        {
            open.OnValueChanged -= OnOpenChanged;
        }

        private void OnOpenChanged(bool previous, bool current)
        {
            AudioDirector.PlayOneShot(current ? openSound : closeSound, transform.position, 1f, transform);
        }

        /// <summary>May this door open now? The airlock's doors ask the airlock (milestone 2). A door marked
        /// <see cref="requiresDocked"/> that has no airlock opens only in the cradle: the outer hatch's fallback.</summary>
        public bool MayOpen(out string reason)
        {
            if (airlock != null && (airlock.InnerDoor == this || airlock.OuterHatch == this)) return airlock.CanOpen(this, out reason);
            reason = requiresDocked && vessel != null && !vessel.IsDocked ? "The outer hatch stays sealed while under way." : null;
            return reason == null;
        }

        public void ServerSetOpen(bool value)
        {
            if (!IsServer) return;
            if (!value && Obstructed)
            {
                closeWanted = true;   // closes once the doorway is clear (Update)
                return;
            }

            if (value && !open.Value && !MayOpen(out _)) return;
            closeWanted = false;
            open.Value = value;
        }

        public string GetPrompt(DiverController diver)
        {
            if (!IsSpawned) return null;
            if (open.Value) return closePrompt;
            // A door the interlock holds says why on its tag, the way the clamp lever does, so the cycle teaches itself.
            return MayOpen(out string reason) ? openPrompt : reason;
        }

        public void Interact(DiverController diver)
        {
            if (!open.Value && !MayOpen(out string reason))
            {
                Toast.Show(reason);
                AudioDirector.PlayUI(SfxId.UiDeny);
                return;
            }

            // A double press is one press (D-94), and the press carries what its sender saw: two crew working the same
            // door at once (its leaf and its lever, or the inner door's handle) no longer open it and shut it again.
            if (Time.unscaledTime - lastPress < 0.3f) return;
            lastPress = Time.unscaledTime;
            if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.Interact);
            ToggleRpc(open.Value);
        }

        [Rpc(SendTo.Server)]
        private void ToggleRpc(bool sawOpen, RpcParams rpcParams = default)
        {
            if (sawOpen != open.Value) return;
            if (!open.Value && !MayOpen(out string reason))
            {
                // The client's view was stale (a crewmate's valve or door got there first): say why on its screen.
                RefusedRpc(reason ?? string.Empty, RpcTarget.Single(rpcParams.Receive.SenderClientId, RpcTargetUse.Temp));
                return;
            }

            if (open.Value && Obstructed)
            {
                ObstructedRpc();
                return;
            }

            closeWanted = false;
            open.Value = !open.Value;
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void RefusedRpc(string reason, RpcParams rpcParams)
        {
            if (!string.IsNullOrEmpty(reason)) Toast.Show(reason, 3f);
            AudioDirector.PlayUI(SfxId.UiDeny);
        }

        [Rpc(SendTo.Everyone)]
        private void ObstructedRpc()
        {
            if (Time.time - obstructedToastAt < 2f) return;
            obstructedToastAt = Time.time;
            Toast.Show("Someone is in the hatchway.", 2.5f);
            AudioDirector.PlayOneShot(SfxId.UiDeny, transform.position, 0.6f);
        }

        private void Update()
        {
            if (IsServer && IsSpawned)
            {
                bool obstructed = (closeWanted || (!open.Value && t > 0.02f)) && Obstructed;
                if (!open.Value && t > 0.02f && obstructed)
                {
                    open.Value = true;          // swing back off whoever stepped in
                    closeWanted = true;
                }
                else if (closeWanted && !obstructed)
                {
                    closeWanted = false;
                    open.Value = false;
                }
            }

            float target = open.Value ? 1f : 0f;
            if (Mathf.Approximately(t, target)) return;
            t = Mathf.MoveTowards(t, target, Time.deltaTime / Mathf.Max(0.05f, duration));
            Apply();
        }

        private void Apply()
        {
            float e = t * t * (3f - 2f * t);
            if (motion == Motion.Rotate)
            {
                transform.localRotation = Quaternion.AngleAxis(openAmount * e, axis) * closedRotation;
            }
            else
            {
                transform.localPosition = closedPosition + axis.normalized * (openAmount * e);
            }
        }
    }
}
