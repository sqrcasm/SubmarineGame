using SubGame.Core;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// Monster-aggression placeholder until real monster AI exists: schedules ambient dread (distant moans, knocks,
    /// whale calls) and occasional silhouette passes at the edge of visibility. Frequency scales with the difficulty's
    /// MonsterAggression, the selected map's threat level and depth; nothing happens inside the station.
    /// </summary>
    public class ThreatDirector : MonoBehaviour
    {
        [SerializeField] private Transform[] silhouettes = new Transform[0];
        [SerializeField] private Vector2 soundInterval = new Vector2(25f, 70f);
        [SerializeField] private Vector2 silhouetteInterval = new Vector2(70f, 160f);
        [SerializeField] private float silhouetteDistance = 48f;
        [SerializeField] private float silhouetteSpeed = 5f;

        private float soundTimer;
        private float silhouetteTimer;
        private int activeSilhouette = -1;
        private Vector3 passStart, passEnd;
        private float passT;
        private bool exposedNow;

        /// <summary>Current aggression (0 = calm). Exposed for future monster AI and for debug overlays.</summary>
        public static float Aggression { get; private set; }

        /// <summary>When the last dread cue played or a silhouette began its pass (the diver's breathing reacts).</summary>
        public static float LastCueTime { get; private set; } = -100f;

        /// <summary>How many times something moving close by has startled the diver (Startle; the playtests count them, pass 2,
        /// R2-15: the dread cues set LastCueTime too).</summary>
        public static int Startles { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Aggression = 0f;
            LastCueTime = -100f;
            Startles = 0;
        }

        public void Configure(Transform[] newSilhouettes) => silhouettes = newSilhouettes;

        /// <summary>Something moved close by in the dark (milestone 4: a figure of the Congregation): the diver's breathing
        /// quickens as it does for a dread cue (BreathingAudio).</summary>
        public static void Startle()
        {
            LastCueTime = Time.time;
            Startles++;
        }

        private void Start()
        {
            soundTimer = Random.Range(soundInterval.x, soundInterval.y) * 0.5f;
            silhouetteTimer = Random.Range(silhouetteInterval.x, silhouetteInterval.y);
            foreach (Transform s in silhouettes)
            {
                if (s != null) s.gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            DifficultyDefinition difficulty = session != null ? session.Difficulty : null;
            MapDefinition map = session != null ? session.SelectedMap : null;
            float depth01 = Mathf.Clamp01(UnderwaterEnvironment.CameraDepth / 150f);
            // Sitting in the docked sub inside the hangar is not "exposed" (CR-21); being aboard under way is.
            bool aboardUnderway = DiverController.Local != null && DiverController.Local.CurrentInterior != null
                                  && SubmarineVessel.Main != null && !SubmarineVessel.Main.IsDocked;
            bool exposed = UnderwaterEnvironment.InteriorWeight < 0.5f || aboardUnderway;
            bool away = SubmarineVessel.Main != null && !SubmarineVessel.Main.IsDocked;
            exposedNow = away || exposed;
            Aggression = (difficulty != null ? difficulty.MonsterAggression : 1f) * (0.5f + 0.25f * (map != null ? map.ThreatLevel : 1)) * (0.4f + depth01) * (away || exposed ? 1f : 0.15f);

            float dt = Time.deltaTime * Mathf.Max(0.05f, Aggression);
            soundTimer -= dt;
            if (soundTimer <= 0f)
            {
                soundTimer = Random.Range(soundInterval.x, soundInterval.y);
                PlayDistant();
            }

            if (activeSilhouette >= 0)
            {
                AdvanceSilhouette();
                return;
            }

            silhouetteTimer -= dt;
            if (silhouetteTimer <= 0f && away && silhouettes.Length > 0)
            {
                silhouetteTimer = Random.Range(silhouetteInterval.x, silhouetteInterval.y);
                StartSilhouette();
            }
        }

        private void PlayDistant()
        {
            Camera cam = DiverController.Local != null ? DiverController.Local.PlayerCamera : Camera.main;
            if (cam == null) return;
            Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
            Vector3 at = cam.transform.position + dir * Random.Range(60f, 140f) + Vector3.down * Random.Range(5f, 30f);
            float r = Random.value;
            SfxId id = r < 0.55f ? SfxId.DistantMoan : r < 0.85f ? SfxId.DistantKnock : SfxId.WhaleCall;
            AudioDirector.PlayOneShot(id, at, Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(Aggression)));
            if (exposedNow && id != SfxId.WhaleCall) LastCueTime = Time.time;
        }

        private void StartSilhouette()
        {
            Camera cam = DiverController.Local != null ? DiverController.Local.PlayerCamera : Camera.main;
            if (cam == null) return;
            activeSilhouette = Random.Range(0, silhouettes.Length);
            LastCueTime = Time.time;
            Transform s = silhouettes[activeSilhouette];
            if (s == null)
            {
                activeSilhouette = -1;
                return;
            }

            // Cross the view at the edge of visibility, slightly below the camera.
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            Vector3 center = cam.transform.position + fwd * silhouetteDistance + Vector3.down * Random.Range(6f, 16f);
            float sign = Random.value < 0.5f ? -1f : 1f;
            passStart = center - side * 70f * sign;
            passEnd = center + side * 70f * sign;
            passT = 0f;
            s.position = passStart;
            s.rotation = Quaternion.LookRotation(passEnd - passStart);
            s.gameObject.SetActive(true);
            AudioDirector.PlayOneShot(SfxId.WhaleCall, center, 0.7f);
        }

        private void AdvanceSilhouette()
        {
            Transform s = silhouettes[activeSilhouette];
            float length = Vector3.Distance(passStart, passEnd);
            passT += Time.deltaTime * silhouetteSpeed / Mathf.Max(1f, length);
            s.position = Vector3.Lerp(passStart, passEnd, passT) + Vector3.up * Mathf.Sin(passT * 9f) * 1.2f;
            if (passT >= 1f)
            {
                s.gameObject.SetActive(false);
                activeSilhouette = -1;
            }
        }
    }
}
