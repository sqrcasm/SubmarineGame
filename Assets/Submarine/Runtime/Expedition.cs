using System;
using Unity.Netcode;
using UnityEngine;

namespace SubmarineGame.Technical
{
    public enum ExpeditionPhase : byte { Available, Active, Returning, Complete }

    [Serializable]
    public struct ExpeditionState : INetworkSerializable, IEquatable<ExpeditionState>
    {
        public ExpeditionPhase Phase;
        public uint Credits;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        { s.SerializeValue(ref Phase); s.SerializeValue(ref Credits); }
        public bool Equals(ExpeditionState other) => Phase == other.Phase && Credits == other.Credits;
    }

    public sealed partial class TechnicalWorld
    {
        public Vector3 MissionCargoPosition = new Vector3(-12, -18.5f, 36);
        public const uint ContractReward = 100;
        // The original engineering scene remains available to opt-in proof drivers.
        [NonSerialized] public bool TechnicalSandbox;
        readonly NetworkVariable<ExpeditionState> expeditionNet = new NetworkVariable<ExpeditionState>();
        ExpeditionState expeditionLocal;
        public ExpeditionState Expedition => IsSpawned ? expeditionNet.Value : expeditionLocal;
        public bool ExpeditionUnderway => !TechnicalSandbox && (Expedition.Phase == ExpeditionPhase.Active || Expedition.Phase == ExpeditionPhase.Returning);
        public bool AtDock => Vector2.Distance(new Vector2(Ship.Position.x, Ship.Position.z), new Vector2(InitialVesselPosition.x, InitialVesselPosition.z)) <= 6
            && Mathf.Abs(Ship.Position.y - InitialVesselPosition.y) <= 2 && Ship.Velocity.magnitude < .2f;
        void SetExpedition(ExpeditionState state)
        { expeditionLocal = state; if (IsSpawned && IsServer) expeditionNet.Value = state; }

        void UseContract(CrewMember member)
        {
            if (TechnicalSandbox) { member.Notify("Engineering sandbox: no contract rewards."); return; }
            if (member.State.Frame != CrewFrame.Cabin || !AtDock)
            { member.Notify("Return to the Keel mooring (within 6m, depth 12m) and stop engines to contact dispatch."); return; }
            if (Lock.Phase != LockPhase.Ready || Crew.Exists(c => c != null && c.State.Frame != CrewFrame.Cabin))
            { member.Notify("Bring every connected diver aboard and finish the airlock cycle first."); return; }
            var expedition = Expedition;
            if (expedition.Phase == ExpeditionPhase.Available)
            {
                expedition.Phase = ExpeditionPhase.Active; SetExpedition(expedition);
                foreach (var crew in Crew) crew.Notify("Contract accepted: recover Lantern wreck's yellow survey case, store it aboard, then return to Keel dispatch. Reward: 100 crew credits.");
            }
            else if (expedition.Phase == ExpeditionPhase.Complete)
                member.Notify("Contract already paid. Crew balance: " + expedition.Credits + ". Start a new session to replay.");
            else if (Cargo.Location != CargoLocation.Stored)
                member.Notify("Dispatch needs the survey case secured in the cabin rack before delivery.");
            else
            {
                // Server serializes all requests: consuming the case and moving to Complete
                // makes repeated or simultaneous E requests idempotent.
                var cargo = Cargo; cargo.Location = CargoLocation.Delivered; cargo.Carrier = SimulationRules.Nobody; cargo.Revision++; SetCargo(cargo);
                expedition.Phase = ExpeditionPhase.Complete; expedition.Credits += ContractReward; SetExpedition(expedition);
                foreach (var crew in Crew) crew.Notify("Survey case delivered. +100 shared crew credits. Expedition complete! Credits are session-only in this prototype.");
            }
        }

        public string Objective
        {
            get
            {
                if (TechnicalSandbox) return "Engineering sandbox: recover the yellow case behind the skiff.";
                if (Expedition.Phase == ExpeditionPhase.Available) return "KEEL MOORING / Accept the wreck recovery contract at the green dispatch terminal in the cabin.";
                if (Expedition.Phase == ExpeditionPhase.Complete) return "EXPEDITION COMPLETE / Survey case delivered. +100 crew credits. Start a new session to replay.";
                if (Cargo.Location == CargoLocation.Stored) return "RETURN / Bring all divers aboard, pilot to Keel (depth 12m), stop, then use dispatch to deliver.";
                if (Cargo.Location == CargoLocation.Carried || Cargo.Location == CargoLocation.Cabin) return "RECOVER / Carry the survey case into the cabin and secure it at the yellow rack.";
                return "LANTERN WRECK / Follow the bearing. Park clear of the wreck, stop engines, cycle out and recover the lit yellow case.";
            }
        }
        public string Navigation
        {
            get
            {
                bool home = Expedition.Phase == ExpeditionPhase.Available || Cargo.Location == CargoLocation.Stored || Expedition.Phase == ExpeditionPhase.Complete;
                Vector3 target = home ? InitialVesselPosition : MissionCargoPosition;
                Vector3 delta = target - Ship.Position;
                return (home ? "KEEL" : "WRECK") + "  " + new Vector2(delta.x, delta.z).magnitude.ToString("0") + "m  /  bearing "
                    + Mathf.Repeat(Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, 360).ToString("000") + "  /  depth " + (-target.y).ToString("0.0") + "m";
            }
        }
    }
}
