using UnityEngine;

namespace SubGame
{
    /// <summary>Visual-only animation of the propeller, bow planes and rudder from the replicated helm state.</summary>
    public class SubControlSurfaces : MonoBehaviour
    {
        [SerializeField] private Transform propeller;
        [SerializeField] private Transform bowPlanes;
        [SerializeField] private Transform rudder;
        [SerializeField] private float maxPropellerRpm = 140f;
        [SerializeField] private float planeAngle = 22f;
        [SerializeField] private float rudderAngle = 28f;
        [SerializeField] private float response = 3f;

        private SubmarineVessel vessel;
        private Quaternion propRest = Quaternion.identity;
        private Quaternion planesRest = Quaternion.identity;
        private Quaternion rudderRest = Quaternion.identity;
        private float propAngle;
        private float propSpeed;
        private float planes;
        private float rudderValue;

        public void Configure(Transform newPropeller, Transform newPlanes, Transform newRudder)
        {
            propeller = newPropeller;
            bowPlanes = newPlanes;
            rudder = newRudder;
        }

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            if (propeller != null) propRest = propeller.localRotation;
            if (bowPlanes != null) planesRest = bowPlanes.localRotation;
            if (rudder != null) rudderRest = rudder.localRotation;
        }

        private void Update()
        {
            if (vessel == null || !vessel.IsSpawned) return;
            float dt = Time.deltaTime;
            float k = 1f - Mathf.Exp(-response * dt);

            // Spin follows throttle with inertia; reverse spins backwards.
            float targetSpeed = vessel.ThrottleVisual * maxPropellerRpm * 6f;   // rpm -> deg/s
            propSpeed = Mathf.Lerp(propSpeed, targetSpeed, 1f - Mathf.Exp(-1.2f * dt));
            if (propeller != null && Mathf.Abs(propSpeed) > 0.1f)
            {
                propAngle = Mathf.Repeat(propAngle + propSpeed * dt, 360f);
                propeller.localRotation = propRest * Quaternion.AngleAxis(propAngle, Vector3.forward);
            }

            planes = Mathf.Lerp(planes, vessel.PitchVisual, k);
            rudderValue = Mathf.Lerp(rudderValue, vessel.YawVisual, k);
            if (bowPlanes != null) bowPlanes.localRotation = planesRest * Quaternion.AngleAxis(-planes * planeAngle, Vector3.right);
            if (rudder != null) rudder.localRotation = rudderRest * Quaternion.AngleAxis(-rudderValue * rudderAngle, Vector3.up);
        }
    }
}
