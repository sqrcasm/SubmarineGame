using UnityEngine;

namespace SubGame
{
    /// <summary>Visual docking clamp: the arm presses on the hull while docked and swings up when released.</summary>
    public class DockClampArm : MonoBehaviour
    {
        [SerializeField] private Transform arm;
        [SerializeField] private float releasedAngle = -70f;
        [SerializeField] private float speed = 45f;

        private Quaternion rest;
        private float angle;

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
            if (Mathf.Approximately(angle, target)) return;
            angle = Mathf.MoveTowards(angle, target, speed * Time.deltaTime);
            arm.localRotation = rest * Quaternion.AngleAxis(angle, Vector3.right);
        }
    }
}
