using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Flip-book caustics on light cookies (the sun underwater, and the pool lights that throw ripples on the hangar
    /// ceiling). Swapping a cookie reference per frame costs nothing on the GPU side.
    /// </summary>
    public class CausticsAnimator : MonoBehaviour
    {
        [SerializeField] private Light[] lights = new Light[0];
        [SerializeField] private Texture[] frames = new Texture[0];
        [SerializeField] private float framesPerSecond = 12f;
        [Tooltip("Directional lights only: world size of one cookie tile.")]
        [SerializeField] private float directionalCookieSize = 9f;

        private float time;
        private int current = -1;

        public void Configure(Light[] newLights, Texture[] newFrames)
        {
            lights = newLights;
            frames = newFrames;
        }

        private void Start()
        {
            foreach (Light l in lights)
            {
                if (l == null || l.type != LightType.Directional) continue;
                var data = l.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                if (data != null) data.lightCookieSize = new Vector2(directionalCookieSize, directionalCookieSize);
            }
        }

        private void Update()
        {
            if (frames.Length == 0) return;
            time += Time.deltaTime * framesPerSecond;
            int frame = (int)time % frames.Length;
            if (frame == current) return;
            current = frame;
            Texture tex = frames[frame];
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].isActiveAndEnabled) lights[i].cookie = tex;
            }
        }
    }
}
