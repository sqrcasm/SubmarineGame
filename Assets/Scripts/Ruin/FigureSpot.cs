using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Where one of the chapel's hooded stone figures stands (milestone 4). The server spawns a networked figure on every
    /// spot when the session starts (<see cref="ChapelCongregation"/>); at each launch a few of them are made live, and
    /// only spots on the chapel's walking mesh can be (<see cref="Eligible"/>: the builder checks each one against it).
    /// </summary>
    public sealed class FigureSpot : MonoBehaviour
    {
        [SerializeField] private FigurePose pose = FigurePose.Standing;
        [Tooltip("On the chapel's walking mesh: a live figure can start here (the builder sets it after the bake).")]
        [SerializeField] private bool eligible = true;

        public FigurePose Pose => pose;
        public bool Eligible => eligible;

        public void Configure(FigurePose restPose, bool canBeLive)
        {
            pose = restPose;
            eligible = canBeLive;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = eligible ? new Color(0.7f, 0.5f, 1f, 0.8f) : new Color(0.5f, 0.5f, 0.5f, 0.6f);
            float h = pose == FigurePose.Kneeling ? 1.05f : 1.7f;
            Gizmos.DrawWireCube(transform.position + Vector3.up * (h * 0.5f), new Vector3(0.6f, h, 0.6f));
            Gizmos.DrawLine(transform.position + Vector3.up * h * 0.8f, transform.position + Vector3.up * h * 0.8f + transform.forward * 0.6f);
        }
    }
}
