using UnityEngine;

namespace SubGame
{
    /// <summary>Visual docking clamp: the arm presses on the hull while docked and swings up when released.</summary>
    public class DockClampArm : MonoBehaviour
    {
        [SerializeField] private Transform arm;
        [SerializeField] private float releasedAngle = -70f;
        [SerializeField] private float speed = 45f;
        [Tooltip("Hydraulic feel: the arm eases out of rest and settles into place instead of moving at constant speed.")]
        [SerializeField] private float smoothTime = 0.55f;

        private Quaternion rest;
        private float angle;
        private float angularVelocity;

        private void Awake()
        {
            if (arm == null) arm = transform.Find("Arm");
            if (arm != null) rest = arm.localRotation;
        }

        private void Update()
        {
            if (arm == null) return;
            SubmarineVessel sub = SubmarineVessel.Main;
            float target = sub == null || sub.IsDocked ? 0f : releasedAngle;
            if (Mathf.Abs(angle - target) < 0.01f && Mathf.Abs(angularVelocity) < 0.01f) return;
            angle = Mathf.SmoothDamp(angle, target, ref angularVelocity, smoothTime, speed, Time.deltaTime);
            arm.localRotation = rest * Quaternion.AngleAxis(angle, Vector3.right);
        }
    }
}
