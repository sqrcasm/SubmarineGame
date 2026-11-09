using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Marks a scene object that only exists to show something in the editor (e.g. the submarine at its dock, which
    /// the server spawns at runtime). Removed on entering play mode; tagged EditorOnly so builds strip it.
    /// </summary>
    public class EditorPreviewOnly : MonoBehaviour
    {
        private void Awake()
        {
            if (Application.isPlaying) Destroy(gameObject);
        }
    }
}
