using System.Collections.Generic;
using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Placeholder destination in open water for a map (until the ruin levels exist): a pulsing beacon the HUD points
    /// at. Only the selected map's marker is shown. Arriving announces the ruin and is where the level load will hook in.
    /// </summary>
    public class RuinMarker : MonoBehaviour
    {
        private static readonly List<RuinMarker> Markers = new List<RuinMarker>();

        [SerializeField] private MapDefinition map;
        [SerializeField] private float arrivalRadius = 30f;
        [SerializeField] private Light beacon;
        [SerializeField] private float pulsePeriod = 2.6f;
        [SerializeField] private GameObject visuals;

        private float beaconBase;
        private bool arrived;

        public MapDefinition Map => map;

        /// <summary>The boat has reached the ruin inside this distance (3D, metres).</summary>
        public float ArrivalRadius => arrivalRadius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Markers.Clear();

        public void Configure(MapDefinition newMap, Light newBeacon, GameObject newVisuals)
        {
            map = newMap;
            beacon = newBeacon;
            visuals = newVisuals;
        }

        private void Awake()
        {
            if (beacon != null) beaconBase = beacon.intensity;
        }

        private void OnEnable() => Markers.Add(this);
        private void OnDisable() => Markers.Remove(this);

        public static RuinMarker ForSelectedMap()
        {
            GameSession session = GameSession.Instance;
            MapDefinition selected = session != null ? session.SelectedMap : null;
            for (int i = 0; i < Markers.Count; i++)
            {
                if (Markers[i].map == selected) return Markers[i];
            }

            return null;
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            bool shown = session != null && session.SelectedMap == map;
            if (visuals != null && visuals.activeSelf != shown) visuals.SetActive(shown);
            if (!shown) return;

            if (beacon != null)
            {
                float phase = Mathf.Repeat(Time.time / pulsePeriod, 1f);
                beacon.intensity = beaconBase * (0.15f + 0.85f * Mathf.Exp(-phase * 6f));
            }

            SubmarineVessel sub = SubmarineVessel.Main;
            if (sub == null || sub.IsDocked)
            {
                arrived = false;
                return;
            }

            bool near = (sub.transform.position - transform.position).sqrMagnitude < arrivalRadius * arrivalRadius;
            if (near && !arrived)
            {
                arrived = true;
                if (sub.IsLocalAboard())
                {
                    string name = map != null ? map.DisplayName : "the ruin";
                    Toast.Show("Arrived over " + name + ". (Placeholder: the ruin level loads here.)", 7f);
                    AudioDirector.PlayOneShot(SfxId.SonarPing, sub.transform.position, 1f, sub.transform);
                }
            }
            else if (!near && arrived && (sub.transform.position - transform.position).sqrMagnitude > arrivalRadius * arrivalRadius * 4f)
            {
                arrived = false;
            }
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, arrivalRadius);
        }
    }
}
