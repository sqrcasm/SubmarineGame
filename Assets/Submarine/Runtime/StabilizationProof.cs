using System;
using System.Collections;
using UnityEngine;

namespace SubmarineGame.Technical
{
    public sealed partial class TechnicalWorld
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Explicit test arrangements only; no client RPC or release-build entry point.
        internal void ArrangeProof(Vector3 position, float yaw = 0)
        {
            if (!IsSimulationAuthority) return;
            SetShip(new VesselState { Position = position, Yaw = yaw, Pilot = SimulationRules.Nobody });
            SetLock(new AirlockState { Occupant = SimulationRules.Nobody });
            SetCargo(new CargoState { Position = InitialCargoPosition, Carrier = SimulationRules.Nobody });
            ApplyVessel(position, yaw); UpdateCargoView();
            foreach (var member in Crew) PlaceProofCrew(member, CrewFrame.Cabin, new Vector3(member.CrewId == 0 ? -.6f : .6f, .25f, -2.65f));
            Physics.SyncTransforms();
        }
        internal void PlaceProofCrew(CrewMember member, CrewFrame frame, Vector3 position)
        {
            if (!IsSimulationAuthority) return;
            member.ClearControls();
            member.SetState(new CrewPose { Frame = frame, Position = position, Transition = member.State.Transition + 1 });
        }
        internal void PlaceProofCargo(Vector3 position)
        {
            if (!IsSimulationAuthority) return;
            SetCargo(new CargoState { Position = position, Carrier = SimulationRules.Nobody }); UpdateCargoView(); Physics.SyncTransforms();
        }
#endif
    }

    public sealed partial class TechnicalProofDriver
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        bool samplingCabin;
        int cabinSamples;
        float maxCabinError;
        Vector3 cabinAnchor;
        void LateUpdate()
        {
            if (!samplingCabin || Player == null || !Player.IsReady) return;
            cabinSamples++;
            maxCabinError = Mathf.Max(maxCabinError, Vector3.Distance(cabinAnchor, World.Vessel.InverseTransformPoint(Player.transform.position)));
        }
        bool Hatches(bool innerOpen, bool outerOpen)
        {
            return Vector3.Distance(World.InnerDoor.localPosition, new Vector3(innerOpen ? 1.8f : 0, 1.6f, -4.3f)) < .001f
                && Vector3.Distance(World.OuterDoor.localPosition, new Vector3(outerOpen ? 1.8f : 0, 1.6f, -7.3f)) < .001f
                && World.InnerDoor.GetComponent<Collider>().enabled && World.OuterDoor.GetComponent<Collider>().enabled;
        }
        IEnumerator Barrier(string name)
        {
            Check(true, "Checkpoint " + name);
            if (role != "offline") yield return WaitForPeerCheckpoint("PASS: Checkpoint " + name);
        }
        IEnumerator Arrange(string name, Action arrangement)
        {
            if (World.IsSimulationAuthority) { arrangement(); Check(true, "Arranged " + name); }
            else yield return WaitForPeerCheckpoint("PASS: Arranged " + name);
            yield return Delay(.6f);
            yield return Barrier(name + " ready");
        }
        IEnumerator TakeHelm()
        {
            yield return Move(new Vector3(-.65f, .25f, 1.6f));
            Use(Station(StationKind.Helm));
            yield return WaitFor(() => World.Ship.Pilot == Player.CrewId, 4, "take helm");
        }
        IEnumerator Release()
        {
            Stop(); Player.RequestAction(2, 0, 0); yield return Delay(.3f); Player.RequestAction(0, 0, 0);
            yield return WaitFor(() => World.Ship.Pilot == SimulationRules.Nobody && World.Ship.Velocity.magnitude < .05f, 4, "release helm");
        }
        IEnumerator Drive(Vector3 controls, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) { Player.SubmitControls(controls, 0, 0); yield return null; }
            Stop();
        }
        IEnumerator PilotProof(string pilotRole)
        {
            yield return Arrange(pilotRole + " pilot", () => World.ArrangeProof(new Vector3(-40, -12, -40)));
            bool piloting = role == pilotRole || role == "offline";
            if (piloting) yield return TakeHelm();
            else yield return WaitFor(() => World.Ship.Pilot != SimulationRules.Nobody, 10, "remote helm");
            yield return Delay(.5f);
            cabinAnchor = World.Vessel.InverseTransformPoint(Player.transform.position); cabinSamples = 0; maxCabinError = 0; samplingCabin = true;
            var start = World.Ship;
            yield return Barrier(pilotRole + " sampling");
            if (piloting) { yield return Drive(new Vector3(.5f, .35f, 1), 6); yield return Release(); }
            else yield return WaitFor(() => World.Ship.Pilot == SimulationRules.Nobody, 15, "remote release");
            yield return Delay(.4f); samplingCabin = false;
            Check(Vector3.Distance(start.Position, World.Ship.Position) > 5 && Mathf.Abs(Mathf.DeltaAngle(start.Yaw, World.Ship.Yaw)) > 10 && Mathf.Abs(start.Position.y - World.Ship.Position.y) > 1,
                pilotRole + " pilot controls translate, turn and change vessel depth on this peer");
            Check(cabinSamples > 50 && maxCabinError < .01f, pilotRole + " pilot: continuous LateUpdate cabin samples=" + cabinSamples + ", maximum local presentation drift=" + maxCabinError.ToString("F6") + "m");
            yield return Barrier(pilotRole + " pilot verified");
        }
        IEnumerator DiverCollision(bool rotation)
        {
            string label = rotation ? "rotation" : "translation";
            yield return Arrange(label + " diver", () =>
            {
                World.ArrangeProof(new Vector3(-40, -12, -40));
                var diver = World.Crew.Find(c => c.CrewId != 0);
                World.PlaceProofCrew(diver, CrewFrame.Ocean, World.Ship.Position + (rotation ? new Vector3(3.3f, .25f, 4.5f) : new Vector3(0, .25f, 6.55f)));
            });
            var stationary = World.Crew.Find(c => c.CrewId != 0);
            Vector3 anchor = stationary.State.Position;
            if (role == "host") yield return TakeHelm();
            else yield return WaitFor(() => World.Ship.Pilot == 0, 10, "host helm near diver");
            yield return Barrier(label + " start");
            var start = World.Ship;
            float until = Time.realtimeSinceStartup + 4, minimum = float.MaxValue;
            while (Time.realtimeSinceStartup < until)
            {
                if (role == "host") Player.SubmitControls(rotation ? Vector3.right : Vector3.forward, 0, 0);
                minimum = Mathf.Min(minimum, SimulationRules.HullDistance(World.Ship.Position, World.Ship.Yaw, stationary.State.Position));
                yield return null;
            }
            if (role == "host") yield return Release();
            else yield return WaitFor(() => World.Ship.Pilot == SimulationRules.Nobody, 5, "collision stop");
            Check(Vector3.Distance(anchor, stationary.State.Position) < .001f && minimum >= SimulationRules.DiverRadius,
                label + " samples keep stationary diver outside authoritative hull (minimum capsule-axis distance=" + minimum.ToString("F4") + "m)");
            Check(rotation ? Mathf.Abs(Mathf.DeltaAngle(start.Yaw, World.Ship.Yaw)) > 1 && Mathf.Abs(Mathf.DeltaAngle(start.Yaw, World.Ship.Yaw)) < 20 : Vector3.Distance(start.Position, World.Ship.Position) > .1f && Vector3.Distance(start.Position, World.Ship.Position) < 1.4f,
                label + " approaches then stops short of diver instead of accepting full commanded motion");
            yield return Barrier(label + " checked");
            // The pilot can recover by reversing the obstructed motion.
            if (role == "host") { yield return TakeHelm(); yield return Drive(rotation ? Vector3.left : Vector3.back, 2); yield return Release(); }
            else yield return WaitForPeerCheckpoint("PASS: Checkpoint " + label + " retreated");
            yield return Barrier(label + " retreated");
            Check(SimulationRules.HullDistance(World.Ship.Position, World.Ship.Yaw, anchor) > .8f, label + " obstruction permits retreat");
            yield return Barrier(label + " complete");
        }
        IEnumerator DisconnectProof(bool inAirlock)
        {
            string label = inAirlock ? "airlock disconnect" : "cargo disconnect";
            yield return Arrange(label, () =>
            {
                World.ArrangeProof(new Vector3(-40, -12, -40));
                World.PlaceProofCargo(World.Ship.Position + new Vector3(0, 1, -9.8f));
                World.PlaceProofCrew(World.Crew.Find(c => c.CrewId != 0), CrewFrame.Ocean, World.Ship.Position + new Vector3(-.6f, .25f, -9));
            });
            if (role == "client") Use(World.CargoVisual);
            yield return WaitFor(() => World.Cargo.Location == CargoLocation.Carried && World.Cargo.Carrier != 0, 5, "client carries cargo");
            if (inAirlock)
            {
                if (role == "client") { yield return Delay(.3f); Use(Station(StationKind.OuterAirlock)); }
                yield return WaitFor(() => World.Lock.Phase == LockPhase.Draining, 5, "client in chamber");
                yield return Delay(.2f);
                Check(Hatches(false, false), "Disconnect fixture has both hatches physically closed");
            }
            yield return Barrier(label + " occupied");
            if (role == "client")
            {
                Session.Manager.Shutdown();
                yield return WaitFor(() => !Session.Manager.IsListening && !Session.Manager.ShutdownInProgress, 8, "client disconnect");
                Check(true, "Client shutdown completed while carrying cargo" + (inAirlock ? " in airlock" : " in ocean"));
                yield return WaitForPeerCheckpoint("PASS: Checkpoint " + label + " recovered");
            }
            else
            {
                yield return WaitFor(() => World.Crew.Count == 1, 10, "host removes disconnected crew");
                yield return Delay(.3f);
                Check(World.Cargo.Carrier == SimulationRules.Nobody && World.Cargo.Revision == 2 && World.Lock.Occupant == SimulationRules.Nobody && World.Lock.Phase == LockPhase.Ready && Hatches(true, false),
                    label + " releases cargo owner and airlock reservation and restores dry hatch positions");
                if (inAirlock) yield return Move(new Vector3(0, .25f, -3.3f));
                else { yield return Cycle(true); yield return Move(World.Cargo.Position + new Vector3(-.7f, -.6f, .5f)); }
                Use(World.CargoVisual);
                yield return WaitFor(() => World.Cargo.Carrier == Player.CrewId, 5, "host recovers disconnected client's cargo through interaction");
                Check(World.Cargo.Revision == 3, label + " cargo is recoverable with E and a single new revision");
                if (inAirlock) yield return Cycle(true);
                Check(Player.State.Frame == CrewFrame.Ocean, label + " remaining host can use airlock again");
                Check(true, "Checkpoint " + label + " recovered");
                yield return Delay(1);
            }
        }
        IEnumerator Stabilize()
        {
            yield return WaitFor(() => Session != null && World != null, 8, "scene");
            if (role == "offline") Session.StartOffline();
            else Check(Session.StartNetwork(role == "host", "127.0.0.1", 7791), "Transport starts");
            yield return WaitFor(() => Player != null && Player.IsReady, 20, "spawn"); Player.AutomatedInput = true;
            if (role != "offline") yield return WaitFor(() => World.Crew.Count == 2, 25, "two crew");
            if (suite == "airlock-disconnect") { yield return DisconnectProof(true); yield break; }

            yield return Arrange("near barrier", () =>
            {
                World.ArrangeProof(new Vector3(-40, -12, -40));
                World.PlaceProofCargo(World.Ship.Position + new Vector3(1, 1.5f, 5.5f));
                foreach (var c in World.Crew) World.PlaceProofCrew(c, CrewFrame.Cabin, new Vector3(1, .25f, 3.5f));
            });
            Vector3 eye = World.WorldPosition(Player.State) + Vector3.up * SimulationRules.EyeHeight;
            Check(Vector3.Distance(eye, World.CargoVisual.position) < SimulationRules.InteractionRange && Physics.Raycast(eye, (World.CargoVisual.position - eye).normalized, out var hit, SimulationRules.InteractionRange) && hit.collider.name == "Observation port / closed glass collider",
                "Nearby case is within interaction range and its sightline hits solid observation glass");
            Use(World.CargoVisual); yield return Delay(.5f);
            Check(World.Cargo.Revision == 0 && World.Cargo.Location == CargoLocation.Ocean, "E through nearby solid barrier leaves case unclaimed");
            yield return Barrier("barrier verified");

            yield return Arrange("pier regression", () => World.ArrangeProof(new Vector3(18, -12, 17.6f)));
            var exiting = World.FindCrew(0);
            var destination = World.Ship.Position + new Vector3(0, .25f, -8.7f);
            Physics.SyncTransforms();
            bool hullClear = true;
            foreach (var collider in Physics.OverlapBox(World.Ship.Position + Vector3.up * 1.6f, new Vector3(2.65f, 1.65f, 7.4f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                if (!collider.transform.IsChildOf(World.Vessel) && collider != World.CargoCollider) hullClear = false;
            Check(hullClear, "Exact pier regression vessel passes environment hull overlap check");
            Check(!World.DestinationClear(destination, exiting, out var obstruction) && obstruction == "Keel outpost pier", "Exact reported exit capsule overlaps Keel outpost pier");
            if (role != "client") Use(Station(StationKind.InnerAirlock));
            yield return WaitFor(() => exiting.State.Frame == CrewFrame.Airlock, 5, "pier reservation");
            yield return Delay(.2f); Check(Hatches(false, false), "Pier cycle physically closes both hatch colliders");
            float until = Time.realtimeSinceStartup + 9; bool drained = false;
            while (World.Lock.Phase != LockPhase.Ready)
            {
                if (Time.realtimeSinceStartup > until) throw new Exception("Pier cycle failed to release reservation");
                if (exiting.State.Frame == CrewFrame.Ocean) throw new Exception("Diver transferred into obstructed pier");
                drained |= World.Lock.Phase == LockPhase.Draining; yield return null;
            }
            yield return Delay(.2f);
            Check(drained && exiting.State.Frame == CrewFrame.Cabin && World.Lock.Occupant == SimulationRules.Nobody && Hatches(true, false) && World.DestinationClear(World.WorldPosition(exiting.State), exiting, out _),
                "Obstructed exit drains, returns to clear cabin, reopens inner hatch and releases reservation");
            if (role != "client") Check(Session.Notice.Contains("Exit blocked by Keel outpost pier"), "Blocked-exit notice identifies pier and recovery");
            yield return Barrier("pier safe");
            if (role != "client")
            {
                yield return TakeHelm(); yield return Drive(Vector3.forward, 3); yield return Release();
                yield return Move(new Vector3(-.6f, .25f, -2.65f)); yield return Cycle(true);
                Check(World.DestinationClear(Player.State.Position, Player, out _), "Repositioning via helm allows a clear airlock exit after pier rejection");
                yield return Move(World.Ship.Position + new Vector3(-.6f, .25f, -9.1f)); yield return Cycle(false);
                Check(true, "Pier recovery completed");
            }
            else yield return WaitForPeerCheckpoint("PASS: Pier recovery completed");
            yield return Barrier("pier recovered");
            yield return PilotProof("host");
            if (role != "offline")
            {
                yield return PilotProof("client");
                yield return DiverCollision(false); yield return DiverCollision(true);
                yield return DisconnectProof(false);
            }
            else Player.AutomatedInput = false;
        }
#endif
    }
}
