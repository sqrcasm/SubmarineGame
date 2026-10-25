using SubGame.Core;
using Unity.Netcode;
using UnityEngine;

namespace SubGame
{
    /// <summary>
    /// The boat's airlock at sea (milestone 2, GameplayLoop §4 "Lockout"). The server runs <see cref="AirlockModel"/> (the
    /// flood, the drain and which door may open) and replicates the phase and the water level; every peer draws the water
    /// rising in the room, turns the flood valve, lights the status lamps and plays the flood and the pumps. Both doors ask
    /// it before they open (<see cref="SubDoor"/>), so the inner door and the outer hatch are never open together at sea. A
    /// diver in the flooded room walks the bottom in lead boots in the interior proxy, as on the seabed
    /// (<see cref="SubmergesLocal"/>), and the camera sees water (<see cref="UnderwaterEnvironment"/>).
    /// </summary>
    public sealed class SubAirlock : NetworkBehaviour
    {
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        // Lamp emission (linear HDR), the dash's lamp code: amber triangle caution, green OK, red danger.
        private static readonly Color Caution = new Color(1f, 0.5f, 0.09f) * 3f;
        private static readonly Color Okay = new Color(0.3f, 0.85f, 0.42f) * 2.4f;
        private static readonly Color Danger = new Color(1f, 0.13f, 0.06f) * 3.6f;

        [SerializeField] private SubDoor innerDoor;
        [SerializeField] private SubDoor outerHatch;
        [Tooltip("The room, sub-local: from the hull to the inner wall, floor to ceiling, bulkhead to bulkhead.")]
        [SerializeField] private Vector3 roomCenter = new Vector3(-1.475f, 0.475f, 0.6f);
        [SerializeField] private Vector3 roomSize = new Vector3(1.75f, 2.55f, 4.0f);
        [Tooltip("The hull's inner radius: the room's outboard wall at each height, where the water surface ends.")]
        [SerializeField] private float hullRadius = 2.35f;
        [Tooltip("Outboard of this (sub-local x) the open hatch's doorway and step are the sea itself.")]
        [SerializeField] private float doorstepX = -3.75f;
        [SerializeField] private float floodSeconds = 12f;
        [SerializeField] private float drainSeconds = 10f;
        [SerializeField] private float valveReach = 3f;
        [SerializeField] private Transform valve;
        [SerializeField] private Vector3 valveAxis = Vector3.right;
        [Tooltip("A unit quad on the XZ plane, scaled to the room at the water's surface.")]
        [SerializeField] private Transform water;
        [SerializeField] private Renderer lampInside;     // over the inner door, airlock side: may the outer hatch open?
        [SerializeField] private Renderer lampOutside;    // the same, corridor side: may the inner door open?
        [SerializeField] private Light lampLight;
        [SerializeField] private AudioSource floodSource;
        [SerializeField] private AudioSource pumpSource;
        [SerializeField] private float loopVolume = 0.6f;

        private readonly NetworkVariable<byte> phase = new NetworkVariable<byte>();
        private readonly NetworkVariable<float> level = new NetworkVariable<float>();
        private readonly AirlockModel model = new AirlockModel();   // the server's, the authority
        private readonly AirlockModel view = new AirlockModel();    // any peer's reading of the replicated state
        private SubmarineVessel vessel;
        private MaterialPropertyBlock block;
        private float shown;            // the level this peer draws (eased toward the replicated one)
        private float valveAngle;
        private float lampIn = -1f, lampOut = -1f;
        private Color lampInColor, lampOutColor;
        private float lastRequest = -10f;
        private float drawnLevel = -1f;

        public AirlockPhase Phase => (AirlockPhase)phase.Value;
        /// <summary>The level this peer sees: 0 dry .. 1 flooded to the ceiling.</summary>
        public float Level => shown;
        public SubDoor InnerDoor => innerDoor;
        public SubDoor OuterHatch => outerHatch;
        public float FloodSeconds => floodSeconds;
        public float DrainSeconds => drainSeconds;
        private float Floor => roomCenter.y - roomSize.y * 0.5f;
        private float Ceiling => roomCenter.y + roomSize.y * 0.5f;
        /// <summary>Sub-local height of the water's surface.</summary>
        public float SurfaceLocalY => Floor + (Ceiling - Floor) * shown;

        public void Configure(SubDoor inner, SubDoor outer, Transform valveWheel, Transform waterSurface, Renderer inside, Renderer outside, Light glow,
            AudioSource flood, AudioSource pump)
        {
            innerDoor = inner;
            outerHatch = outer;
            valve = valveWheel;
            water = waterSurface;
            lampInside = inside;
            lampOutside = outside;
            lampLight = glow;
            floodSource = flood;
            pumpSource = pump;
        }

        private void Awake()
        {
            vessel = GetComponentInParent<SubmarineVessel>();
            block = new MaterialPropertyBlock();
            model.FloodSeconds = floodSeconds;
            model.DrainSeconds = drainSeconds;
            if (water != null) water.gameObject.SetActive(false);
        }

        public override void OnNetworkSpawn()
        {
            shown = level.Value;
            model.Set(Phase, level.Value);
            phase.OnValueChanged += OnPhaseChanged;
        }

        public override void OnNetworkDespawn()
        {
            phase.OnValueChanged -= OnPhaseChanged;
        }

        // ------------------------------------------------------------------ the rules (every peer asks; the server decides)

        /// <summary>The rules as this peer can apply them: the server's own model, or a reading of the replicated state.</summary>
        private AirlockModel Rules
        {
            get
            {
                if (IsServer) return model;
                view.Set(Phase, level.Value);
                return view;
            }
        }

        private AirlockContext Context =>
            new AirlockContext(vessel == null || vessel.IsDocked, vessel != null && vessel.IsMoored, Shut(innerDoor), Shut(outerHatch),
                vessel != null && vessel.IsHeldByCollar);

        private static bool Shut(SubDoor door) => door == null || (!door.TargetOpen && door.OpenFraction <= 0.001f);

        /// <summary>The interlock (milestone 2): may this door open now? The server checks it before any door opens; a
        /// client asks too, so the player hears why at once.</summary>
        public bool CanOpen(SubDoor door, out string reason)
        {
            reason = null;
            AirlockModel rules = Rules;
            if (door != null && door == innerDoor) return rules.CanOpenInner(Context, out reason);
            if (door != null && door == outerHatch) return rules.CanOpenOuter(Context, out reason);
            return true;
        }

        /// <summary>The flood valve's tag: what turning it would do now, or why it won't.</summary>
        public string ValvePrompt()
        {
            if (!IsSpawned) return null;
            AirlockModel rules = Rules;
            AirlockContext c = Context;
            switch (Phase)
            {
                case AirlockPhase.Flooding: return Cycling(FloodingTags, "Flooding {0} %. Turn back to drain");
                case AirlockPhase.Draining:
                    // Docked, the station's pumps drain it and it can't be flooded: no "turn back".
                    return c.Docked ? Cycling(PumpedTags, "Draining {0} % on the station's pumps") : Cycling(DrainingTags, "Draining {0} %. Turn back to flood");
                case AirlockPhase.Flooded: return rules.CanDrain(c, out string drain) ? "Drain the airlock" : drain;
                default: return rules.CanFlood(c, out string flood) ? "Flood the airlock" : flood;
            }
        }

        // The tag while the water moves, one string per whole percent, made once (the interactor asks every frame).
        private static readonly string[] FloodingTags = new string[101], DrainingTags = new string[101], PumpedTags = new string[101];

        private string Cycling(string[] tags, string format)
        {
            int percent = Mathf.Clamp(Mathf.RoundToInt(shown * 100f), 0, 100);
            return tags[percent] ??= string.Format(format, percent);
        }

        /// <summary>Turns the flood valve: floods a dry (or draining) airlock, drains a flooded (or flooding) one. The
        /// request carries the phase its sender saw, so a second press that lands after the first changed it does
        /// nothing (D-96).</summary>
        public void RequestCycle()
        {
            if (Time.unscaledTime - lastRequest < 0.3f) return;   // a double press is one press (D-94)
            lastRequest = Time.unscaledTime;
            string prompt = ValvePrompt();
            if (prompt == null) return;
            AirlockModel rules = Rules;
            AirlockContext c = Context;
            bool flood = Phase == AirlockPhase.Dry || Phase == AirlockPhase.Draining;
            if (flood ? !rules.CanFlood(c, out string reason) : !rules.CanDrain(c, out reason))
            {
                Refuse(reason);
                return;
            }

            AudioDirector.PlayOneShot(SfxId.ValveTurn, valve != null ? valve.position : transform.position, 1f, transform);
            CycleRpc(phase.Value);
        }

        [Rpc(SendTo.Server)]
        private void CycleRpc(byte seenPhase, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (seenPhase != phase.Value) return;
            if (sender != NetworkManager.ServerClientId && valve != null && DiverController.TryGet(sender, out DiverController diver)
                && (diver.transform.position - valve.position).sqrMagnitude > valveReach * valveReach * 4f) return;
            AirlockContext c = Context;
            bool flood = Phase == AirlockPhase.Dry || Phase == AirlockPhase.Draining;
            string reason;
            bool ok = flood ? model.CanFlood(c, out reason) : model.CanDrain(c, out reason);
            if (!ok)
            {
                RefusedRpc(reason ?? string.Empty, RpcTarget.Single(sender, RpcTargetUse.Temp));
                return;
            }

            if (flood) model.Flood(c);
            else model.Drain(c);
            ServerPublish(true);
            Debug.Log($"[Airlock] {(flood ? "flooding" : "draining")} from {model.Level:0.00}");
        }

        [Rpc(SendTo.SpecifiedInParams)]
        private void RefusedRpc(string reason, RpcParams rpcParams) => Refuse(reason);

        private static void Refuse(string reason)
        {
            if (!string.IsNullOrEmpty(reason)) Toast.Show(reason, 3f);
            AudioDirector.PlayUI(SfxId.UiDeny);
        }

        private void ServerPublish(bool force)
        {
            if (phase.Value != (byte)model.Phase) phase.Value = (byte)model.Phase;
            // The level goes out in steps (about a quarter of a second of flooding); every peer eases between them.
            if (force || Mathf.Abs(level.Value - model.Level) >= 0.02f || model.Level <= 0f || model.Level >= 1f)
            {
                if (!Mathf.Approximately(level.Value, model.Level)) level.Value = model.Level;
            }
        }

        private void OnPhaseChanged(byte previous, byte current)
        {
            var p = (AirlockPhase)current;
            Vector3 at = valve != null ? valve.position : transform.position;
            if (p == AirlockPhase.Flooded || p == AirlockPhase.Dry) AudioDirector.PlayOneShot(SfxId.AirlockEqualize, at, 1f, transform);
        }

        // ------------------------------------------------------------------ water (any peer)

        /// <summary>True when a sub-local point is under the airlock's water: in the room below the surface, or outboard of
        /// it in the open hatch's doorway (the sea).</summary>
        public bool SubmergesLocal(Vector3 local)
        {
            if (shown <= 0.001f || local.y >= SurfaceLocalY || local.y < Floor - 0.5f) return false;
            Vector3 d = local - roomCenter;
            if (Mathf.Abs(d.z) > roomSize.z * 0.5f) return false;
            float inner = roomCenter.x + roomSize.x * 0.5f;
            float outer = outerHatch != null && outerHatch.OpenFraction > 0.02f ? doorstepX : roomCenter.x - roomSize.x * 0.5f;
            return local.x <= inner && local.x >= outer;
        }

        /// <summary>World-space test for the camera: under the airlock's water, and the surface's world height.</summary>
        public bool SubmergesWorld(Vector3 world, out float surfaceY)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            surfaceY = transform.TransformPoint(new Vector3(local.x, SurfaceLocalY, local.z)).y;
            return SubmergesLocal(local);
        }

        /// <summary>True when a world point is in the room (or the open hatch's doorway) while it holds water, above the
        /// surface or below it: there the surface is the waterline the camera sees.</summary>
        public bool InRoomWorld(Vector3 world, out float surfaceY)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            surfaceY = transform.TransformPoint(new Vector3(local.x, SurfaceLocalY, local.z)).y;
            if (shown <= 0.001f) return false;
            local.y = Mathf.Min(local.y, SurfaceLocalY - 0.01f);
            return SubmergesLocal(local);
        }

        /// <summary>The water in the room as a box for the underwater volume pass (world to unit box), false when dry. It is
        /// kept inside the cabin's air box, which the pass subtracts, so the pass counts the room's water once.</summary>
        public bool WaterBox(Vector3 cabinMin, out Matrix4x4 worldToBox)
        {
            worldToBox = Matrix4x4.zero;
            if (shown <= 0.001f) return false;
            float xMin = Mathf.Max(roomCenter.x - roomSize.x * 0.5f, cabinMin.x + 0.01f);
            float xMax = roomCenter.x + roomSize.x * 0.5f;
            float top = SurfaceLocalY;
            var center = new Vector3((xMin + xMax) * 0.5f, (Floor + top) * 0.5f, roomCenter.z);
            var size = new Vector3(xMax - xMin, Mathf.Max(0.001f, top - Floor), roomSize.z);
            worldToBox = (transform.localToWorldMatrix * Matrix4x4.TRS(center, Quaternion.identity, size)).inverse;
            return true;
        }

        // ------------------------------------------------------------------ simulation (server) and the look (every peer)

        private void Update()
        {
            if (!IsSpawned) return;
            float dt = Time.deltaTime;
            if (IsServer)
            {
                if (model.Tick(dt, Context))
                {
                    Debug.Log($"[Airlock] {model.Phase}");
                    ServerPublish(true);
                }
                else
                {
                    ServerPublish(false);
                }
            }

            // Ease toward the replicated level at a little over the cycle's own rate, so the steps never show.
            float target = IsServer ? model.Level : level.Value;
            float rate = 1.3f / Mathf.Min(floodSeconds, drainSeconds);
            shown = Mathf.MoveTowards(shown, target, rate * dt + (Mathf.Abs(target - shown) > 0.1f ? Mathf.Abs(target - shown) : 0f));
            DrawWater();
            TurnValve(dt);
            TickLamps();
            TickAudio(dt);
        }

        private void DrawWater()
        {
            if (water == null || Mathf.Approximately(drawnLevel, shown)) return;
            drawnLevel = shown;
            // Hidden when dry, and at the ceiling (the room is full: no surface to see).
            bool visible = shown > 0.002f && shown < 0.995f;
            if (water.gameObject.activeSelf != visible) water.gameObject.SetActive(visible);
            if (!visible) return;
            float y = SurfaceLocalY;
            // The hull curves in above the floor: the surface ends at the hull at this height, not at the room's box.
            float hull = -Mathf.Sqrt(Mathf.Max(0f, hullRadius * hullRadius - y * y)) + 0.02f;
            float inner = roomCenter.x + roomSize.x * 0.5f - 0.02f;
            float outer = Mathf.Max(hull, roomCenter.x - roomSize.x * 0.5f);
            water.localPosition = new Vector3((outer + inner) * 0.5f, y, roomCenter.z);
            water.localRotation = Quaternion.identity;
            water.localScale = new Vector3(Mathf.Max(0.01f, inner - outer), 1f, roomSize.z - 0.04f);
        }

        private void TurnValve(float dt)
        {
            if (valve == null) return;
            AirlockPhase p = Phase;
            float speed = p == AirlockPhase.Flooding ? 180f : p == AirlockPhase.Draining ? -180f : 0f;
            if (speed == 0f) return;
            valveAngle = Mathf.Repeat(valveAngle + speed * dt, 360f);
            valve.localRotation = Quaternion.AngleAxis(valveAngle, valveAxis);
        }

        /// <summary>Over the inner door. Airlock side: green when the outer hatch may open, amber blinking while the water
        /// moves, red while it is sealed. Corridor side: the same for the inner door (red while the room is flooded).</summary>
        private void TickLamps()
        {
            AirlockPhase p = Phase;
            bool blink = Mathf.Repeat(Time.time, 1f) < 0.5f;
            AirlockModel rules = Rules;
            AirlockContext c = Context;
            bool cycling = p == AirlockPhase.Flooding || p == AirlockPhase.Draining;
            bool outerOk = rules.CanOpenOuter(c, out _) || (outerHatch != null && outerHatch.TargetOpen);
            bool innerOk = rules.CanOpenInner(c, out _) || (innerDoor != null && innerDoor.TargetOpen);
            Color inColor = cycling ? Caution : outerOk ? Okay : Danger;
            Color outColor = cycling ? Caution : innerOk ? Okay : Danger;
            float inLevel = cycling && !blink ? 0.08f : 1f, outLevel = inLevel;
            SetLamp(lampInside, inColor, inLevel, ref lampIn, ref lampInColor);
            SetLamp(lampOutside, outColor, outLevel, ref lampOut, ref lampOutColor);
            if (lampLight != null)
            {
                Color glow = inColor / 3f;
                lampLight.color = glow.maxColorComponent > 0f ? glow / glow.maxColorComponent : Color.white;
                lampLight.intensity = inLevel * (p == AirlockPhase.Dry && (vessel == null || vessel.IsDocked) ? 0.3f : 1.2f);
            }
        }

        private void SetLamp(Renderer lamp, Color color, float value, ref float shownValue, ref Color shownColor)
        {
            if (lamp == null || (Mathf.Abs(value - shownValue) < 0.003f && color == shownColor)) return;
            shownValue = value;
            shownColor = color;
            lamp.GetPropertyBlock(block);
            block.SetColor(EmissionId, color * value);
            lamp.SetPropertyBlock(block);
        }

        private void TickAudio(float dt)
        {
            AirlockPhase p = Phase;
            Loop(floodSource, p == AirlockPhase.Flooding, dt);
            Loop(pumpSource, p == AirlockPhase.Draining, dt);
        }

        private void Loop(AudioSource source, bool on, float dt)
        {
            if (source == null) return;
            float target = on ? loopVolume * GameSettings.EffectsVolume : 0f;
            source.volume = Mathf.MoveTowards(source.volume, target, loopVolume * dt / (on ? 0.25f : 0.8f));
            if (source.volume > 0.001f && !source.isPlaying) source.Play();
            else if (source.volume <= 0.001f && source.isPlaying) source.Stop();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(0.2f, 0.6f, 1f, 0.5f);
            Gizmos.DrawWireCube(roomCenter, roomSize);
        }
    }
}
