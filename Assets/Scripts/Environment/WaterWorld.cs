using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Answers "where is the water surface here?" for gameplay, audio and rendering. The ocean has one surface height;
    /// air pockets (the station's moon-pool hangar) override it inside their box with their own internal water level.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class WaterWorld : MonoBehaviour
    {
        public static WaterWorld Instance { get; private set; }

        [SerializeField] private float oceanSurfaceY = 40f;
        [SerializeField] private WaterEnvironmentProfile profile;

        private readonly List<AirPocketVolume> pockets = new List<AirPocketVolume>();

        public float OceanSurfaceY => oceanSurfaceY;
        public WaterEnvironmentProfile Profile => profile;
        public IReadOnlyList<AirPocketVolume> Pockets => pockets;

        private void Awake()
        {
            Instance = this;
            pockets.Clear();
            pockets.AddRange(FindObjectsByType<AirPocketVolume>(FindObjectsInactive.Exclude));
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void SetProfile(WaterEnvironmentProfile newProfile) => profile = newProfile;

        public bool TryGetPocket(Vector3 position, out AirPocketVolume pocket)
        {
            for (int i = 0; i < pockets.Count; i++)
            {
                if (pockets[i] != null && pockets[i].Contains(position))
                {
                    pocket = pockets[i];
                    return true;
                }
            }

            pocket = null;
            return false;
        }

        public float WaterLevelAt(Vector3 position)
        {
            return TryGetPocket(position, out AirPocketVolume pocket) ? pocket.WaterLevel : oceanSurfaceY;
        }

        public bool IsUnderwater(Vector3 position) => position.y < WaterLevelAt(position);

        /// <summary>Depth below the ocean surface in meters (drives the look of the water; positive underwater).</summary>
        public float DepthAt(Vector3 position) => oceanSurfaceY - position.y;
    }
}
