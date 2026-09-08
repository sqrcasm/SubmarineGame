using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SubmarineGame.Technical
{
    [DefaultExecutionOrder(50)]
    public sealed class CrewMember : NetworkBehaviour
    {
        public Camera ViewCamera;
        public AudioListener Listener;
        public Renderer Body;
        readonly NetworkVariable<CrewPose> poseNet = new NetworkVariable<CrewPose>();
        CrewPose poseLocal;
        CrewPose displayed;
        Vector3 controls;
        float inputReceived, nextSend, nextAction, lookYaw, lookPitch;
        uint seenTransition = uint.MaxValue;
        bool offline, registered, shown;
        public bool AutomatedInput { get; set; }
        public ulong CrewId => offline ? 0 : OwnerClientId;
        public bool IsLocal => offline || (IsSpawned && IsOwner);
        public bool IsReady => registered && TechnicalWorld.Instance != null && TechnicalWorld.Instance.Active;
        public CrewPose State => IsSpawned ? poseNet.Value : poseLocal;
        public bool CanAct => IsReady && State.Frame != CrewFrame.Airlock;
        public Vector3 CurrentControls => Time.unscaledTime - inputReceived < .35f ? controls : Vector3.zero;
        TechnicalWorld World => TechnicalWorld.Instance;

        void Awake() { ViewCamera.enabled = false; Listener.enabled = false; }
        public override void OnNetworkSpawn() => Register(false);
        public void BeginOffline() => Register(true);
        void Register(bool solo)
        {
            offline = solo; registered = true; World.Crew.Add(this);
            if (World.IsSimulationAuthority)
                SetState(new CrewPose { Frame = CrewFrame.Cabin, Position = new Vector3(CrewId % 2 == 0 ? -.8f : .8f, .25f, -1 - (int)((CrewId / 2) % 2)) });
            displayed = State;
            if (IsLocal)
            {
                ViewCamera.enabled = true; Listener.enabled = true; Body.enabled = false;
                TechnicalSession.Instance.TakeControl(this);
            }
        }
        public override void OnNetworkDespawn() { Unregister(); }
        public override void OnDestroy() { Unregister(); base.OnDestroy(); }
        void Unregister() { if (!registered) return; registered = false; if (World != null) World.RemoveCrew(this); }

        public void SetState(CrewPose p)
        {
            if (!World.IsSimulationAuthority) return;
            poseLocal = p; if (IsSpawned) poseNet.Value = p;
            transform.SetPositionAndRotation(World.WorldPosition(p), Quaternion.Euler(0, World.WorldYaw(p), 0));
        }
        public void ClearControls() { controls = Vector3.zero; inputReceived = -10; }

        void Update()
        {
            if (!IsReady || !IsLocal) return;
            if (seenTransition != State.Transition)
            { seenTransition = State.Transition; lookYaw = State.Yaw; lookPitch = State.Pitch; }
            if (AutomatedInput) return;
            var session = TechnicalSession.Instance;
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) session.ToggleMenu();
            bool capture = !session.MenuOpen && Application.isFocused;
            Vector3 move = Vector3.zero;
            if (capture)
            {
                var delta = Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
                lookYaw = Mathf.Repeat(lookYaw + delta.x * session.Sensitivity, 360);
                lookPitch = Mathf.Clamp(lookPitch - delta.y * session.Sensitivity, -80, 80);
                move = new Vector3((kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0),
                    (kb.spaceKey.isPressed ? 1 : 0) - (kb.leftCtrlKey.isPressed ? 1 : 0),
                    (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
                if (kb.eKey.wasPressedThisFrame) RequestAction(0, lookYaw, lookPitch);
                if (kb.gKey.wasPressedThisFrame) RequestAction(1, lookYaw, lookPitch);
                if (kb.hKey.wasPressedThisFrame) RequestAction(2, lookYaw, lookPitch);
            }
            if (Time.unscaledTime >= nextSend)
            { nextSend = Time.unscaledTime + 1f / 30; SubmitControls(move, lookYaw, lookPitch); }
            ViewCamera.fieldOfView = session.FieldOfView;
        }

        // The proof driver uses the same public request paths as keyboard input.
        public void SubmitControls(Vector3 input, float yaw, float pitch)
        {
            if (!IsLocal || !IsReady) return;
            lookYaw = yaw; lookPitch = pitch;
            if (offline) AcceptControls(input, yaw, pitch); else ControlsRpc(input, yaw, pitch);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
        void ControlsRpc(Vector3 input, float yaw, float pitch) => AcceptControls(input, yaw, pitch);
        void AcceptControls(Vector3 input, float yaw, float pitch)
        {
            if (!World.IsSimulationAuthority || !SimulationRules.Finite(input) || !SimulationRules.Finite(yaw) || !SimulationRules.Finite(pitch)) return;
            controls = Vector3.ClampMagnitude(input, 1); inputReceived = Time.unscaledTime;
            var p = State; p.Yaw = Mathf.Repeat(yaw, 360); p.Pitch = Mathf.Clamp(pitch, -80, 80); SetState(p);
        }
        public void RequestAction(byte action, float yaw, float pitch)
        {
            if (!IsLocal || !IsReady) return;
            if (offline) AcceptAction(action, yaw, pitch); else ActionRpc(action, yaw, pitch);
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ActionRpc(byte action, float yaw, float pitch) => AcceptAction(action, yaw, pitch);
        void AcceptAction(byte action, float yaw, float pitch)
        {
            if (!World.IsSimulationAuthority || !CanAct || Time.unscaledTime < nextAction || !SimulationRules.Finite(yaw) || !SimulationRules.Finite(pitch)) return;
            nextAction = Time.unscaledTime + .2f;
            var p = State; p.Yaw = Mathf.Repeat(yaw, 360); p.Pitch = Mathf.Clamp(pitch, -80, 80); SetState(p);
            if (action == 0) World.Use(this);
            else if (action == 1) World.Drop(this);
            else if (action == 2) World.Brake(CrewId);
        }

        public void Simulate(float dt)
        {
            if (!IsReady || !World.IsSimulationAuthority) return;
            var p = State;
            if (p.Frame == CrewFrame.Airlock || World.Ship.Pilot == CrewId)
            { p.Velocity = Vector3.zero; SetState(p); return; }
            Vector3 input = CurrentControls;
            bool ocean = p.Frame == CrewFrame.Ocean;
            Quaternion orientation = Quaternion.Euler(ocean ? p.Pitch : 0, p.Yaw, 0);
            Vector3 desired = orientation * new Vector3(input.x, 0, input.z) + (ocean ? Vector3.up * input.y : Vector3.zero);
            float speed = ocean ? World.SwimSpeed : World.WalkSpeed;
            if (World.Cargo.Location == CargoLocation.Carried && World.Cargo.Carrier == CrewId) speed *= .8f;
            p.Velocity = Vector3.MoveTowards(p.Velocity, Vector3.ClampMagnitude(desired, 1) * speed, dt * (ocean ? 5f : 16f));
            Vector3 worldStart = World.WorldPosition(p);
            Vector3 delta = ocean ? p.Velocity * dt : Quaternion.Euler(0, World.Ship.Yaw, 0) * p.Velocity * dt;
            Vector3 moved = Sweep(worldStart, delta);
            p.Position += ocean ? moved : Quaternion.Euler(0, -World.Ship.Yaw, 0) * moved;
            if (!ocean) p.Position = SimulationRules.ClampCabin(p.Position);
            else p.Position = new Vector3(Mathf.Clamp(p.Position.x, -105, 105), Mathf.Clamp(p.Position.y, -40, -3), Mathf.Clamp(p.Position.z, -105, 105));
            SetState(p);
        }

        Vector3 Sweep(Vector3 feet, Vector3 delta)
        {
            if (delta.sqrMagnitude < .0000001f) return Vector3.zero;
            Vector3 moved = Vector3.zero;
            for (int i = 0; i < 2 && delta.sqrMagnitude > .0000001f; i++)
            {
                float distance = delta.magnitude;
                if (Physics.CapsuleCast(feet + moved + Vector3.up * SimulationRules.DiverBottom, feet + moved + Vector3.up * SimulationRules.DiverTop, SimulationRules.DiverRadius,
                    delta / distance, out var hit, distance + .025f, ~0, QueryTriggerInteraction.Ignore))
                {
                    Vector3 step = delta.normalized * Mathf.Max(0, hit.distance - .025f);
                    moved += step; delta = Vector3.ProjectOnPlane(delta - step, hit.normal);
                }
                else { moved += delta; break; }
            }
            return moved;
        }

        void LateUpdate()
        {
            if (!IsReady) return;
            var target = State;
            if (!shown || displayed.Transition != target.Transition || displayed.Frame != target.Frame || World.IsSimulationAuthority)
                displayed = target;
            else
            {
                float t = 1 - Mathf.Exp(-20 * Time.deltaTime);
                displayed.Position = Vector3.Lerp(displayed.Position, target.Position, t);
                displayed.Yaw = Mathf.LerpAngle(displayed.Yaw, target.Yaw, t);
            }
            shown = true;
            Vector3 position = displayed.Frame == CrewFrame.Ocean ? displayed.Position : World.Vessel.TransformPoint(displayed.Position);
            float yaw = (IsLocal ? lookYaw : displayed.Yaw) + (displayed.Frame == CrewFrame.Ocean ? 0 : World.Vessel.eulerAngles.y);
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            ViewCamera.transform.localRotation = Quaternion.Euler(IsLocal ? lookPitch : target.Pitch, 0, 0);
        }

        public void Notify(string message)
        {
            if (offline) TechnicalSession.Instance.SetNotice(message);
            else if (IsServer) NoticeRpc(message);
        }
        [Rpc(SendTo.Owner)]
        void NoticeRpc(string message) { if (TechnicalSession.Instance != null) TechnicalSession.Instance.SetNotice(message); }
    }
}
