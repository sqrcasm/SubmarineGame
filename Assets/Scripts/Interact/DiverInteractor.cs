using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Owner-only look-at interaction. In the world it raycasts the physics scene; aboard a submarine it raycasts the
    /// sub's static interior proxy (see <see cref="SubmarineInterior"/>), so levers and doors work while the sub moves.
    /// Also handles dropping carried scrap.
    /// </summary>
    [RequireComponent(typeof(DiverController))]
    public class DiverInteractor : MonoBehaviour
    {
        [SerializeField] private float reach = 2.3f;
        [SerializeField] private float seatedReach = 1.9f;

        private DiverController diver;
        private IInteractable target;
        private Component targetComponent;
        private string prompt;
        private Collider lastHitCollider;
        private IInteractable lastHitTarget;

        public bool HasTarget => target != null && prompt != null;
        public string Prompt => prompt;
        public Component TargetComponent => targetComponent;

        private void Awake()
        {
            diver = GetComponent<DiverController>();
        }

        private void OnDisable()
        {
            target = null;
            targetComponent = null;
            prompt = null;
        }

        private void Update()
        {
            if (!diver.IsSpawned || !diver.IsOwner || diver.IsDead)
            {
                target = null;
                prompt = null;
                return;
            }

            FindTarget();
            if (UIState.InputBlocked) return;
            // The press that seated or unseated the diver this frame must not also interact (CR-06: on the host the
            // seat RPC runs synchronously, so the same E could stand the pilot up and sit them straight back down).
            if (diver.SeatChangedFrame == Time.frameCount) return;

            DiverInput input = diver.Controls;
            if (target != null && prompt != null && input.InteractPressed)
            {
                // The hand reaches for the nearest point of what was used (the clip's IK reach, playtest pass B2).
                if (diver.Animation != null && targetComponent != null)
                {
                    Collider col = targetComponent.GetComponentInChildren<Collider>();
                    Vector3 point = col != null && col.enabled && !(col is MeshCollider mc && !mc.convex)
                        ? col.ClosestPoint(diver.CameraTransform.position)
                        : targetComponent.transform.position;
                    diver.Animation.SetReachTarget(point);
                }

                target.Interact(diver);
            }
            else if (input.DropPressed && !diver.IsSeated && !diver.IsSwimming && diver.Inventory != null && diver.Inventory.Count > 0)
            {
                diver.Inventory.RequestDrop();
            }
        }

        private void FindTarget()
        {
            Transform cam = diver.CameraTransform;
            float distance = diver.IsSeated ? seatedReach : reach;
            target = null;
            targetComponent = null;
            prompt = null;

            SubmarineInterior interior = diver.CurrentInterior;
            if (interior != null)
            {
                if (interior.RaycastInteractable(cam.position, cam.forward, distance, out IInteractable hit, out Component comp))
                {
                    target = hit;
                    targetComponent = comp;
                }
            }
            else if (Physics.Raycast(cam.position, cam.forward, out RaycastHit hitInfo, distance, GameLayers.InteractMask, QueryTriggerInteraction.Collide))
            {
                // The mask includes floors and walls, so the ray hits something nearly every frame: only look the target
                // up again when the collider changes.
                if (hitInfo.collider != lastHitCollider)
                {
                    lastHitCollider = hitInfo.collider;
                    lastHitTarget = lastHitCollider.GetComponentInParent<IInteractable>();
                }

                target = lastHitTarget;
                targetComponent = target as Component;
                if (targetComponent == null)
                {
                    // Destroyed since it was cached (a picked-up scrap, a despawned prop).
                    target = null;
                    targetComponent = null;
                }
            }

            if (target != null) prompt = target.GetPrompt(diver);
        }
    }
}
