using System;
using System.Collections;
using UnityEngine;

namespace SubmarineGame.Technical
{
    public sealed partial class TechnicalProofDriver
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        IEnumerator Navigate(Vector3 destination, bool reverse)
        {
            float until = Time.realtimeSinceStartup + 30;
            while (Vector3.Distance(World.Ship.Position, destination) > .35f)
            {
                if (Time.realtimeSinceStartup > until) throw new Exception("Navigation blocked: " + World.Ship.Position + " -> " + destination);
                Vector3 delta = destination - World.Ship.Position;
                float desiredYaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg + (reverse ? 180 : 0);
                float turn = Mathf.Clamp(Mathf.DeltaAngle(World.Ship.Yaw, desiredYaw) / 20, -1, 1);
                float thrust = Mathf.Clamp(new Vector2(delta.x, delta.z).magnitude * .3f, .12f, 1) * (reverse ? -1 : 1);
                Player.SubmitControls(new Vector3(turn, Mathf.Clamp(delta.y, -1, 1), thrust), 0, 0);
                yield return null;
            }
            yield return Release();
        }
        IEnumerator Dispatch()
        { yield return Move(new Vector3(-.85f, .25f, 1.7f)); Use(Station(StationKind.Contract)); yield return Delay(.4f); }
        IEnumerator ExpeditionProof()
        {
            yield return WaitFor(() => Session != null && World != null, 8, "expedition scene");
            if (role == "offline") Session.StartOffline();
            else Check(Session.StartNetwork(role == "host", "127.0.0.1", 7791), "Transport starts");
            yield return WaitFor(() => Player != null && Player.IsReady, 20, "crew spawn"); Player.AutomatedInput = true;
            if (role != "offline") yield return WaitFor(() => World.Crew.Count == 2, 25, "crew assembled before contract");
            Check(!World.TechnicalSandbox && World.AtDock && World.Expedition.Phase == ExpeditionPhase.Available && World.Expedition.Credits == 0, "Expedition starts at Keel mooring with an unpaid available contract");
            yield return Barrier("expedition start");
            if (role != "client") yield return Dispatch();
            yield return WaitFor(() => World.Expedition.Phase == ExpeditionPhase.Active, 6, "contract accepted through E");
            Check(World.Expedition.Credits == 0 && World.ExpeditionUnderway, "Accepted contract replicates without paying a reward");
            if (role != "client") { yield return Delay(.3f); Use(Station(StationKind.Contract)); yield return Delay(.4f); }
            yield return Barrier("empty delivery attempted");
            Check(World.Expedition.Credits == 0 && World.Cargo.Location == CargoLocation.Ocean, "Dispatch does not reward an undelivered case");
            Vector3 dock = World.Ship.Position;
            if (role != "client") { yield return TakeHelm(); yield return Navigate(new Vector3(0, -12, 25), false); Check(true, "Wreck parking reached"); }
            else yield return WaitForPeerCheckpoint("PASS: Wreck parking reached");
            yield return Barrier("wreck parked");
            Check(Vector3.Distance(dock, World.Ship.Position) > 24 && World.Ship.Velocity.magnitude < .05f && !World.AtDock, "Helm gameplay travels from Keel to a stopped wreck approach");
            bool diving = role != "host";
            if (diving)
            {
                yield return Move(new Vector3(-.6f, .25f, -2.65f)); yield return Cycle(true);
                Vector3 outside = World.Ship.Position + new Vector3(-.6f, .25f, -9.1f);
                yield return Move(new Vector3(-7, -11.75f, outside.z));
                yield return Move(new Vector3(-12, -18.1f, 33));
                yield return Move(new Vector3(-12, -18.1f, 34.5f));
                Use(World.CargoVisual);
                yield return WaitFor(() => World.Cargo.Location == CargoLocation.Carried && World.Cargo.Carrier == Player.CrewId, 5, "wreck pickup with E");
                Check(World.Cargo.Revision == 1 && Player.State.Frame == CrewFrame.Ocean, "Diver swims to authored wreck and claims mission case through E");
                yield return Move(new Vector3(-12, -18.1f, 33));
                yield return Move(new Vector3(-7, -11.75f, outside.z));
                yield return Move(outside); yield return Cycle(false);
                yield return Move(new Vector3(.85f, .25f, -1.5f)); Use(Station(StationKind.CargoRack));
            }
            yield return WaitFor(() => World.Cargo.Location == CargoLocation.Stored && World.Expedition.Phase == ExpeditionPhase.Returning, 80, "wreck case recovered and stored");
            Check(World.Cargo.Carrier == SimulationRules.Nobody && World.Cargo.Revision == 2 && World.Expedition.Credits == 0, "Stored mission case replicates with no premature reward");
            yield return Barrier("mission case stored");
            if (role != "client") yield return Dispatch();
            yield return Barrier("remote delivery attempted");
            Check(World.Expedition.Phase == ExpeditionPhase.Returning && World.Expedition.Credits == 0 && World.Cargo.Location == CargoLocation.Stored,
                "Dispatch rejects delivery away from Keel even with stored cargo");
            if (role != "client") { yield return TakeHelm(); yield return Navigate(dock, true); Check(true, "Keel return reached"); }
            else yield return WaitForPeerCheckpoint("PASS: Keel return reached");
            yield return Barrier("moored with case");
            Check(World.AtDock && World.Crew.TrueForAll(c => c.State.Frame == CrewFrame.Cabin), "Vessel returns to Keel with connected crew aboard");
            yield return Move(new Vector3(-.85f, .25f, 1.7f));
            yield return Barrier("delivery ready");
            for (int i = 0; i < 4; i++) { Use(Station(StationKind.Contract)); yield return Delay(.3f); }
            yield return WaitFor(() => World.Expedition.Phase == ExpeditionPhase.Complete, 5, "dispatch payment");
            Check(World.Expedition.Credits == TechnicalWorld.ContractReward && World.Cargo.Location == CargoLocation.Delivered && World.Cargo.Revision == 3 && World.Cargo.Carrier == SimulationRules.Nobody,
                role == "offline" ? "Repeated dispatch interactions consume one case and pay exactly 100 session credits" : "Both peers' repeated dispatch interactions consume one case and pay exactly 100 shared session credits");
            yield return Move(new Vector3(.85f, .25f, -1.5f)); Use(Station(StationKind.CargoRack)); yield return Delay(.4f);
            Check(World.Cargo.Location == CargoLocation.Delivered && World.Expedition.Credits == 100, "Delivered case cannot be retrieved for another payout");
            yield return Barrier("expedition verified");
            if (role == "host") { yield return Delay(1); Session.Manager.Shutdown(); yield return Delay(1); }
            else if (role == "client") yield return WaitFor(() => !Session.Manager.IsConnectedClient, 10, "host ends completed expedition");
            else Player.AutomatedInput = false;
        }
#endif
    }
}
