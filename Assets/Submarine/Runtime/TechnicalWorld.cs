using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SubmarineGame.Technical
{
    // Only this authority advances shared simulation. Rendering never feeds simulation.
    [DefaultExecutionOrder(-200)]
    public sealed partial class TechnicalWorld : NetworkBehaviour
    {
        public static TechnicalWorld Instance { get; private set; }
        public Transform Vessel, InnerDoor, OuterDoor, CargoVisual, CargoMount;
        public Collider CargoCollider;
        public Vector3 InitialVesselPosition = new Vector3(0, -12, 0);
        public Vector3 InitialCargoPosition = new Vector3(0, -11, -14);
        public float VesselSpeed = 4f, SwimSpeed = 3f, WalkSpeed = 2.7f, AirlockSeconds = 3f;
        public readonly List<CrewMember> Crew = new List<CrewMember>();
        readonly NetworkVariable<VesselState> vesselNet = new NetworkVariable<VesselState>();
        readonly NetworkVariable<AirlockState> lockNet = new NetworkVariable<AirlockState>();
        readonly NetworkVariable<CargoState> cargoNet = new NetworkVariable<CargoState>();
        VesselState vesselLocal;
        AirlockState lockLocal;
        CargoState cargoLocal;
        bool offline;
        float nextObstructionNotice;
        string exitObstruction;
        public bool Active => offline || IsSpawned;
        public bool IsSimulationAuthority => offline || (IsSpawned && IsServer);
        public VesselState Ship => IsSpawned ? vesselNet.Value : vesselLocal;
        public AirlockState Lock => IsSpawned ? lockNet.Value : lockLocal;
        public CargoState Cargo => IsSpawned ? cargoNet.Value : cargoLocal;

        void Awake() { ResetState(); }
        void OnEnable() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }
        void ResetState()
        {
            vesselLocal = new VesselState { Position = InitialVesselPosition, Pilot = SimulationRules.Nobody };
            lockLocal = new AirlockState { Occupant = SimulationRules.Nobody };
            cargoLocal = new CargoState { Location = CargoLocation.Ocean, Position = TechnicalSandbox ? InitialCargoPosition : MissionCargoPosition, Carrier = SimulationRules.Nobody };
            expeditionLocal = new ExpeditionState();
        }
        public override void OnNetworkSpawn()
        {
            if (IsServer) { ResetState(); SetShip(vesselLocal); SetLock(lockLocal); SetCargo(cargoLocal); SetExpedition(expeditionLocal); }
            ApplyVessel(Ship.Position, Ship.Yaw);
        }
        public void BeginOffline() { offline = true; ResetState(); ApplyVessel(Ship.Position, Ship.Yaw); }
        void SetShip(VesselState s) { vesselLocal = s; if (IsSpawned && IsServer) vesselNet.Value = s; }
        void SetLock(AirlockState s) { lockLocal = s; if (IsSpawned && IsServer) lockNet.Value = s; }
        void SetCargo(CargoState s) { cargoLocal = s; if (IsSpawned && IsServer) cargoNet.Value = s; }
        public CrewMember FindCrew(ulong id) => Crew.Find(p => p != null && p.CrewId == id);
        public Vector3 WorldPosition(CrewPose p) => SimulationRules.ToWorld(Ship.Position, Ship.Yaw, p.Frame, p.Position);
        public float WorldYaw(CrewPose p) => p.Yaw + (p.Frame == CrewFrame.Ocean ? 0 : Ship.Yaw);

        void FixedUpdate()
        {
            if (!Active || !IsSimulationAuthority) return;
            float dt = Time.fixedDeltaTime;
            AdvanceVessel(dt);
            Physics.SyncTransforms();
            foreach (var member in Crew) if (member != null) member.Simulate(dt);
            AdvanceAirlock(dt);
            UpdateCargoView();
            Physics.SyncTransforms();
        }

        void AdvanceVessel(float dt)
        {
            var s = Ship;
            var pilot = FindCrew(s.Pilot);
            Vector3 input = pilot != null && Lock.Phase == LockPhase.Ready ? pilot.CurrentControls : Vector3.zero;
            float yaw = s.Yaw + input.x * 24f * dt;
            Vector3 desired = Quaternion.Euler(0, yaw, 0) * Vector3.forward * input.z * VesselSpeed + Vector3.up * input.y * VesselSpeed * .6f;
            s.Velocity = Vector3.MoveTowards(s.Velocity, desired, dt * 1.6f);
            Vector3 next = s.Position + s.Velocity * dt;
            next.y = Mathf.Clamp(next.y, -34, -6);
            next.x = Mathf.Clamp(next.x, -95, 95); next.z = Mathf.Clamp(next.z, -95, 95);
            // Conservative hull volume prevents navigation through terrain. Yaw-only for this proof.
            bool blocked = false;
            foreach (var hit in Physics.OverlapBox(next + Vector3.up * 1.6f, new Vector3(2.65f, 1.65f, 7.4f), Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(Vessel) || hit == CargoCollider) continue;
                blocked = true; break;
            }
            if (!blocked && VesselWouldMeetDiver(s.Position, s.Yaw, next, yaw))
            {
                blocked = true;
                if (pilot != null && Time.unscaledTime >= nextObstructionNotice)
                { pilot.Notify("Propulsion stopped: diver beside the hull. Back away or wait for them to clear."); nextObstructionNotice = Time.unscaledTime + 3; }
            }
            if (!blocked) { s.Position = next; s.Yaw = Mathf.Repeat(yaw, 360); }
            else s.Velocity = Vector3.zero;
            SetShip(s); ApplyVessel(s.Position, s.Yaw);
        }

        bool VesselWouldMeetDiver(Vector3 start, float startYaw, Vector3 end, float endYaw)
        {
            // Bound surface travel during translation AND rotation, including between samples.
            float travel = Vector3.Distance(start, end) + Mathf.Abs(Mathf.DeltaAngle(startYaw, endYaw)) * Mathf.Deg2Rad * 8.2f;
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / .04f));
            float padding = travel / steps + .025f;
            foreach (var member in Crew)
            {
                if (member == null || member.State.Frame != CrewFrame.Ocean) continue;
                Vector3 feet = member.State.Position;
                float previous = SimulationRules.HullDistance(start, startYaw, feet);
                for (int i = 1; i <= steps; i++)
                {
                    float t = (float)i / steps;
                    float distance = SimulationRules.HullDistance(Vector3.Lerp(start, end, t), Mathf.LerpAngle(startYaw, endYaw, t), feet);
                    // An already close diver must still allow the vessel to retreat.
                    if (distance < SimulationRules.DiverRadius + padding && distance <= previous + .000001f) return true;
                    previous = distance;
                }
            }
            return false;
        }

        public bool DestinationClear(Vector3 feet, CrewMember member, out string obstruction)
        {
            Physics.SyncTransforms();
            foreach (var hit in Physics.OverlapCapsule(feet + Vector3.up * SimulationRules.DiverBottom,
                feet + Vector3.up * SimulationRules.DiverTop, SimulationRules.DiverRadius + .025f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit == CargoCollider) continue;
                obstruction = hit.name; return false;
            }
            foreach (var other in Crew)
            {
                if (other == null || other == member || other.State.Frame != CrewFrame.Ocean) continue;
                var delta = other.State.Position - feet;
                float vertical = Mathf.Max(0, Mathf.Abs(delta.y) - (SimulationRules.DiverTop - SimulationRules.DiverBottom));
                if (delta.x * delta.x + delta.z * delta.z + vertical * vertical < .625f * .625f)
                { obstruction = "another diver"; return false; }
            }
            obstruction = null; return true;
        }

        void Update()
        {
            if (!Active) return;
            if (!IsSimulationAuthority)
            {
                float blend = 1 - Mathf.Exp(-18 * Time.deltaTime);
                ApplyVessel(Vector3.Lerp(Vessel.position, Ship.Position, blend), Mathf.LerpAngle(Vessel.eulerAngles.y, Ship.Yaw, blend));
            }
            InnerDoor.localPosition = new Vector3(Lock.Phase == LockPhase.Ready ? 1.8f : 0, 1.6f, -4.3f);
            OuterDoor.localPosition = new Vector3(Lock.Phase == LockPhase.OuterOpen ? 1.8f : 0, 1.6f, -7.3f);
        }
        void LateUpdate() { if (Active) UpdateCargoView(); }
        void ApplyVessel(Vector3 position, float yaw) => Vessel.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));

        void UpdateCargoView()
        {
            var c = Cargo;
            if (c.Location == CargoLocation.Carried)
            {
                var carrier = FindCrew(c.Carrier);
                if (carrier != null)
                    CargoVisual.SetPositionAndRotation(carrier.transform.TransformPoint(new Vector3(.42f, .9f, .7f)), carrier.transform.rotation);
            }
            else if (c.Location == CargoLocation.Stored || c.Location == CargoLocation.Delivered) CargoVisual.SetPositionAndRotation(CargoMount.position, CargoMount.rotation);
            else if (c.Location == CargoLocation.Cabin) CargoVisual.SetPositionAndRotation(Vessel.TransformPoint(c.Position), Vessel.rotation);
            else CargoVisual.SetPositionAndRotation(c.Position, Quaternion.identity);
            CargoCollider.enabled = SimulationRules.CanClaim(c.Location);
        }

        public void Use(CrewMember member)
        {
            if (!IsSimulationAuthority || member == null || !member.CanAct) return;
            if (Ship.Pilot == member.CrewId) { ReleaseHelm(member.CrewId); member.Notify("Helm released. Station keeping engaged."); return; }
            // Derive the ray from authoritative pose, never from a client-supplied target or position.
            Physics.SyncTransforms();
            CrewPose pose = member.State;
            Vector3 eye = WorldPosition(pose) + Vector3.up * SimulationRules.EyeHeight;
            Vector3 direction = Quaternion.Euler(pose.Pitch, WorldYaw(pose), 0) * Vector3.forward;
            if (!Physics.Raycast(eye, direction, out var hit, SimulationRules.InteractionRange, ~0, QueryTriggerInteraction.Ignore)) return;
            var station = hit.collider.GetComponentInParent<InteractionStation>();
            if (station == null) return;
            switch (station.Kind)
            {
                case StationKind.Helm:
                    if (pose.Frame != CrewFrame.Cabin || Ship.Pilot != SimulationRules.Nobody) { member.Notify("Helm is occupied."); return; }
                    var s = Ship; s.Pilot = member.CrewId; SetShip(s); member.ClearControls(); member.Notify("Helm: WASD steer / Space-Ctrl depth / H stop / E release."); break;
                case StationKind.InnerAirlock: TryCycle(member, true); break;
                case StationKind.OuterAirlock: TryCycle(member, false); break;
                case StationKind.Salvage: TryClaim(member); break;
                case StationKind.CargoRack: TryStoreOrRetrieve(member); break;
                case StationKind.Contract: UseContract(member); break;
            }
        }

        public bool TryClaim(CrewMember member)
        {
            if (!IsSimulationAuthority || !member.CanAct || !SimulationRules.CanClaim(Cargo.Location)) return false;
            if (!TechnicalSandbox && Expedition.Phase == ExpeditionPhase.Available)
            { member.Notify("Accept the recovery contract at Keel dispatch before collecting this case."); return false; }
            var c = Cargo; c.Location = CargoLocation.Carried; c.Carrier = member.CrewId; c.Revision++; SetCargo(c);
            member.Notify("Survey case secured. G to drop; use the cabin cargo rack to store."); return true;
        }
        void TryStoreOrRetrieve(CrewMember member)
        {
            if (member.State.Frame != CrewFrame.Cabin) return;
            var c = Cargo;
            if (c.Location == CargoLocation.Carried && c.Carrier == member.CrewId)
            {
                c.Location = CargoLocation.Stored; c.Carrier = SimulationRules.Nobody; c.Revision++; SetCargo(c);
                if (!TechnicalSandbox) { var expedition = Expedition; expedition.Phase = ExpeditionPhase.Returning; SetExpedition(expedition); }
                member.Notify(TechnicalSandbox ? "Survey case stored aboard. Technical recovery complete." : "Survey case secured. Return to Keel mooring and use dispatch to collect the reward.");
            }
            else if (c.Location == CargoLocation.Stored)
            { c.Location = CargoLocation.Carried; c.Carrier = member.CrewId; c.Revision++; SetCargo(c); member.Notify("Survey case retrieved from storage."); }
            else member.Notify("Bring the yellow survey case here to store it.");
        }

        public void Drop(CrewMember member)
        {
            if (!IsSimulationAuthority || Cargo.Location != CargoLocation.Carried || Cargo.Carrier != member.CrewId) return;
            var c = Cargo; var p = member.State;
            c.Location = p.Frame == CrewFrame.Ocean ? CargoLocation.Ocean : CargoLocation.Cabin;
            // Keep dropped cargo at the actor's safe position, so it cannot be placed through walls.
            c.Position = p.Position + Vector3.up * .6f;
            c.Carrier = SimulationRules.Nobody; c.Revision++; SetCargo(c);
        }

        public bool TryCycle(CrewMember member, bool departing)
        {
            if (!IsSimulationAuthority || Lock.Phase != LockPhase.Ready) { member.Notify("Airlock occupied. Wait for the current cycle."); return false; }
            if (Ship.Velocity.magnitude > .4f) { member.Notify("Stop the submarine before cycling the airlock."); return false; }
            if ((departing && member.State.Frame != CrewFrame.Cabin) || (!departing && member.State.Frame != CrewFrame.Ocean)) return false;
            ReleaseHelm(member.CrewId);
            exitObstruction = null;
            var p = member.State;
            if (p.Frame == CrewFrame.Ocean) p.Yaw -= Ship.Yaw;
            p.Frame = CrewFrame.Airlock; p.Position = new Vector3(0, .25f, -5.8f); p.Velocity = Vector3.zero; p.Transition++;
            member.SetState(p); member.ClearControls();
            SetLock(new AirlockState { Phase = departing ? LockPhase.Flooding : LockPhase.Draining, Occupant = member.CrewId, Remaining = AirlockSeconds });
            member.Notify(departing ? "Inner hatch sealed. Flooding airlock..." : "Outer hatch sealed. Draining airlock..."); return true;
        }

        void AdvanceAirlock(float dt)
        {
            var a = Lock; if (a.Phase == LockPhase.Ready) return;
            a.Remaining -= dt;
            if (a.Remaining <= 0)
            {
                var member = FindCrew(a.Occupant);
                if (a.Phase == LockPhase.OuterOpen || member == null) a = new AirlockState { Occupant = SimulationRules.Nobody };
                else
                {
                    var p = member.State;
                    bool exit = a.Phase == LockPhase.Flooding;
                    p.Frame = exit ? CrewFrame.Ocean : CrewFrame.Cabin;
                    p.Position = exit ? SimulationRules.ToWorld(Ship.Position, Ship.Yaw, CrewFrame.Cabin, new Vector3(0, .25f, -8.7f)) : new Vector3(0, .25f, -3.1f);
                    if (!DestinationClear(WorldPosition(p), member, out var obstruction))
                    {
                        if (exit)
                        {
                            exitObstruction = obstruction;
                            a.Phase = LockPhase.Draining; a.Remaining = AirlockSeconds;
                            member.Notify("Exit blocked by " + obstruction + ". Draining to return you safely to the cabin; reposition the vessel and retry.");
                        }
                        else
                        {
                            // A dropped object does not block transfer. If future cabin geometry
                            // obstructs the normal landing, select a checked point on the dry deck.
                            bool found = false;
                            for (float z = -3; z <= 2 && !found; z += 1)
                                for (float x = -1; x <= 1 && !found; x += 1)
                                { p.Position = new Vector3(x, .25f, z); found = DestinationClear(WorldPosition(p), member, out _); }
                            if (found) { CompleteTransfer(member, p); return; }
                            a.Remaining = 1;
                            member.Notify("Cabin landing obstructed. Keeping the chamber sealed and checking for clearance.");
                        }
                        SetLock(a); return;
                    }
                    if (exit) p.Yaw += Ship.Yaw;
                    p.Velocity = Vector3.zero; p.Transition++;
                    member.SetState(p); member.ClearControls();
                    member.Notify(exit ? "Dive released. Return to the blue airlock panel." : exitObstruction == null ? "Cabin dry. Welcome aboard." : "Exit blocked by " + exitObstruction + ". Safely back in cabin; airlock available. Reposition the vessel and retry.");
                    a = exit ? new AirlockState { Phase = LockPhase.OuterOpen, Occupant = member.CrewId, Remaining = 1.2f } : new AirlockState { Occupant = SimulationRules.Nobody };
                }
            }
            SetLock(a);
        }

        void CompleteTransfer(CrewMember member, CrewPose p)
        {
            p.Velocity = Vector3.zero; p.Transition++; member.SetState(p); member.ClearControls();
            SetLock(new AirlockState { Occupant = SimulationRules.Nobody });
            member.Notify("Cabin landing moved to a clear deck position. Airlock available.");
        }

        public void Brake(ulong crewId)
        { if (!IsSimulationAuthority || Ship.Pilot != crewId) return; var s = Ship; s.Velocity = Vector3.zero; SetShip(s); FindCrew(crewId)?.ClearControls(); }
        void ReleaseHelm(ulong crewId)
        { if (Ship.Pilot != crewId) return; var s = Ship; s.Pilot = SimulationRules.Nobody; SetShip(s); }
        public void RemoveCrew(CrewMember member)
        {
            if (IsSimulationAuthority)
            {
                Drop(member); ReleaseHelm(member.CrewId);
                if (Lock.Occupant == member.CrewId) SetLock(new AirlockState { Occupant = SimulationRules.Nobody });
            }
            Crew.Remove(member);
        }
    }
}
