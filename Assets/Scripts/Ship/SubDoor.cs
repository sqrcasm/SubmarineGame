using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// A hinged or sliding door/hatch on the submarine. Open state is server-authoritative; every peer animates the
    /// leaf locally (eased) and plays the mechanism sounds. The leaf's collider is mirrored into the interior proxy.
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
        [Tooltip("Outer hatches can only be opened while the submarine is docked.")]
        [SerializeField] private bool requiresDocked;
        [SerializeField] private bool startOpen;
        [SerializeField] private SfxId openSound = SfxId.HatchOpen;
        [SerializeField] private SfxId closeSound = SfxId.HatchClose;

        private readonly NetworkVariable<bool> open = new NetworkVariable<bool>();
        private Vector3 closedPosition;
        private Quaternion closedRotation;
        private float t;
        private SubmarineVessel vessel;

        public bool IsOpen => t > 0.7f;
        public bool TargetOpen => open.Value;
        public float OpenFraction => t;
        public bool RequiresDocked => requiresDocked;

        private void Awake()
        {
            closedPosition = transform.localPosition;
            closedRotation = transform.localRotation;
            vessel = GetComponentInParent<SubmarineVessel>();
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

        public void ServerSetOpen(bool value)
        {
            if (IsServer) open.Value = value;
        }

        public string GetPrompt(DiverController diver)
        {
            if (!IsSpawned) return null;
            return open.Value ? closePrompt : openPrompt;
        }

        public void Interact(DiverController diver)
        {
            if (!open.Value && requiresDocked && vessel != null && !vessel.IsDocked)
            {
                Toast.Show("The outer hatch stays sealed while under way.");
                AudioDirector.PlayUI(SfxId.UiDeny);
                return;
            }

            if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.Interact);
            ToggleRpc();
        }

        [Rpc(SendTo.Server)]
        private void ToggleRpc()
        {
            if (!open.Value && requiresDocked && vessel != null && !vessel.IsDocked) return;
            open.Value = !open.Value;
        }

        private void Update()
        {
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
