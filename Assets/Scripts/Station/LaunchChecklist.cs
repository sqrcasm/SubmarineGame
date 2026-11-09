using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The pre-dive checklist board at the gangway (playtest PT-008, onboarding). Seven enamelled steps, each with an
    /// amber NEXT triangle and a green DONE dot (the annunciator code: caution triangle, OK dot). The dots follow the real
    /// launch state; the first open step's triangle blinks at 1 Hz, so a new crew always sees what to do next. The lamps
    /// warm and cool like filaments, as at the helm.
    ///
    /// Steps: a course plotted, fuel for the round trip, air for the dive (milestone 3: the way out, a few minutes on site
    /// and the reserve home), aboard, someone at the helm, clamps released, clear of the pool. Once the clamps let go the
    /// first six hold (fuel and air run down on the way out); the board resets when the sub is back in the cradle.
    /// </summary>
    public sealed class LaunchChecklist : MonoBehaviour
    {
        public const int StepCount = 7;
        /// <summary>The air step (milestone 3), 0-based: the third on the board.</summary>
        public const int AirStep = 2;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        // The helm's lamp colours, dimmer: in the lit hangar the helm's strength tonemapped the jewels to white.
        private static readonly Color Caution = new Color(1f, 0.5f, 0.09f) * 1.8f;
        private static readonly Color Okay = new Color(0.3f, 0.85f, 0.42f) * 1.3f;
        private const float VisibleRange = 40f;

        [SerializeField] private Renderer[] nextLamps = new Renderer[StepCount];
        [SerializeField] private Renderer[] doneLamps = new Renderer[StepCount];

        private readonly bool[] done = new bool[StepCount];
        private readonly float[] level = new float[StepCount * 2];
        private readonly float[] shown = new float[StepCount * 2];
        private MaterialPropertyBlock block;
        private bool dived;

        /// <summary>The board in the loaded station (the playtest bot reads it).</summary>
        public static LaunchChecklist Instance { get; private set; }

        /// <summary>The first open step (0-based), or StepCount when every step is done.</summary>
        public int NextStep { get; private set; }

        public bool IsDone(int step) => step >= 0 && step < StepCount && done[step];

        public void Configure(Renderer[] next, Renderer[] doneDots)
        {
            nextLamps = next;
            doneLamps = doneDots;
        }

        private void OnEnable()
        {
            Instance = this;
            block ??= new MaterialPropertyBlock();
            for (int i = 0; i < shown.Length; i++) shown[i] = -1f;   // push the first state
        }

        private void OnDisable()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            Evaluate();
            float dt = Time.deltaTime;
            Camera cam = Camera.main;
            bool visible = cam != null && (cam.transform.position - transform.position).sqrMagnitude < VisibleRange * VisibleRange;
            float blink = Mathf.Repeat(Time.time, 1f) < 0.5f ? 1f : 0f;
            for (int i = 0; i < StepCount; i++)
            {
                Lamp(i, nextLamps[i], i == NextStep ? blink : 0f, Caution, dt, visible);
                Lamp(StepCount + i, doneLamps[i], done[i] ? 1f : 0f, Okay, dt, visible);
            }
        }

        private void Evaluate()
        {
            GameSession session = GameSession.Instance;
            SubmarineVessel sub = SubmarineVessel.Main;
            DiverController me = DiverController.Local;
            // On audit day step 1 ("plot a course at the expedition board") opens again, so its NEXT lamp sends the crew
            // to the board, where the audit closes (milestone 1).
            bool course = session != null && session.SelectedMap != null && (session.State == null || !session.State.auditDay);
            bool fuel = course && sub != null && sub.HasPower && !sub.LowFuelForTrip;
            bool air = course && sub != null && sub.HasAir && !sub.LowAirForDive;
            bool aboard = sub != null && me != null && me.CurrentInterior != null && me.CurrentInterior == sub.Interior;
            PilotSeat seat = sub != null ? sub.Seat : null;
            bool helm = seat != null && seat.IsOccupied;
            bool cradled = sub == null || (sub.IsDocked && !sub.IsLaunching && !sub.IsReleasePending);
            bool released = !cradled;
            // Clear of the pool: as far from every cradle as the sub must be before a cradle will take it back.
            if (sub != null && !sub.IsDocked && !sub.IsLaunching && !sub.IsDocking &&
                DockingPort.FindNearest(sub.transform.position, sub.RecoveryArmDistance) == null)
                dived = true;
            if (cradled) dived = false;

            done[0] = released || course;
            done[1] = released || fuel;
            done[AirStep] = released || air;
            done[3] = released || aboard;
            done[4] = released || helm;
            done[5] = released;
            done[6] = dived;
            int next = StepCount;
            for (int i = 0; i < StepCount; i++)
            {
                if (done[i]) continue;
                next = i;
                break;
            }

            NextStep = next;
        }

        /// <summary>Filament response: warms in about 100 ms, cools in about 300 ms (UIResearch principle 9).</summary>
        private void Lamp(int i, Renderer lamp, float target, Color color, float dt, bool visible)
        {
            float rate = target > level[i] ? dt / 0.1f : dt / 0.3f;
            level[i] = Mathf.MoveTowards(level[i], target, rate);
            if (!visible || lamp == null || Mathf.Abs(level[i] - shown[i]) < 0.003f) return;
            shown[i] = level[i];
            float glow = level[i] * level[i];
            lamp.GetPropertyBlock(block);
            block.SetColor(EmissionId, color * glow);
            lamp.SetPropertyBlock(block);
        }
    }
}
