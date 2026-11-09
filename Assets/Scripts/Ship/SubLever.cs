using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Cockpit levers and switches. Throttle/ballast levers only mirror the pilot's input; the clamp lever releases the
    /// docking clamps and the switch toggles the headlights. Rotates around its local X axis.
    /// </summary>
    public class SubLever : MonoBehaviour, IInteractable
    {
        public enum Kind
        {
            Throttle,
            Ballast,
            Clamps,
            Lights,
            Hatch,
        }

        [SerializeField] private Kind kind;

        public Kind LeverKind => kind;
        [SerializeField] private Vector3 axis = Vector3.right;
        [SerializeField] private float minAngle = -28f;
        [SerializeField] private float maxAngle = 28f;
        [SerializeField] private float response = 10f;

        private SubmarineVessel vessel;
        private Quaternion rest;
        private float angle;

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            rest = transform.localRotation;
        }

        public string GetPrompt(DiverController diver)
        {
            if (vessel == null || !vessel.IsSpawned) return null;
            switch (kind)
            {
                case Kind.Clamps:
                    if (!vessel.IsDocked) return null;
                    return vessel.CanUndock(out string reason) ? "Release docking clamps" : reason;
                case Kind.Lights:
                    return vessel.LightsOn ? "Headlights off" : "Headlights on";
                case Kind.Hatch:
                    return vessel.OuterHatch != null ? vessel.OuterHatch.GetPrompt(diver) : null;
                default:
                    return null;
            }
        }

        public void Interact(DiverController diver)
        {
            if (vessel == null) return;
            switch (kind)
            {
                case Kind.Clamps:
                    if (!vessel.CanUndock(out string reason))
                    {
                        Toast.Show(reason);
                        AudioDirector.PlayUI(SfxId.UiDeny);
                        break;
                    }

                    // The helm's second confirmations hold here too (milestone 3 follow-up, R1-10: the lever launched short of
                    // fuel or air without a word): the first pull warns, the next one inside 8 s launches.
                    string caution = vessel.LaunchCaution("Pull the lever again to launch.");
                    if (caution != null)
                    {
                        Toast.Show(caution, 4f);
                        AudioDirector.PlayUI(SfxId.UiDeny);
                        break;
                    }

                    // The hands do the work (first-person arms show for it): a heavy pull on the clamp lever.
                    if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.InteractHeavy);
                    vessel.RequestUndock();
                    AudioDirector.PlayOneShot(SfxId.LeverClunk, transform.position, 1f, transform);
                    break;
                case Kind.Lights:
                    if (diver.Animation != null) diver.Animation.PlayAction(DiverAction.Interact);
                    vessel.RequestToggleLights();
                    AudioDirector.PlayOneShot(SfxId.SwitchClick, transform.position, 1f, transform);
                    break;
                case Kind.Hatch:
                    if (vessel.OuterHatch != null)
                    {
                        vessel.OuterHatch.Interact(diver);
                        AudioDirector.PlayOneShot(SfxId.LeverClunk, transform.position, 1f, transform);
                    }

                    break;
            }
        }

        private void Update()
        {
            if (vessel == null) return;
            float target;
            switch (kind)
            {
                case Kind.Throttle: target = Mathf.Lerp(minAngle, maxAngle, (vessel.ThrottleVisual + 1f) * 0.5f); break;
                case Kind.Ballast: target = Mathf.Lerp(minAngle, maxAngle, (vessel.VerticalVisual + 1f) * 0.5f); break;
                case Kind.Clamps: target = vessel.IsDocked ? minAngle : maxAngle; break;
                case Kind.Hatch: target = vessel.OuterHatch != null && vessel.OuterHatch.TargetOpen ? maxAngle : minAngle; break;
                default: target = vessel.LightsOn ? maxAngle : minAngle; break;
            }

            if (Mathf.Abs(target - angle) < 0.01f) return;
            angle = Mathf.Lerp(angle, target, 1f - Mathf.Exp(-response * Time.deltaTime));
            transform.localRotation = rest * Quaternion.AngleAxis(angle, axis);
        }
    }
}
