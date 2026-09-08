using System;
using Unity.Netcode;
using UnityEngine;

namespace SubmarineGame.Technical
{
    public enum CrewFrame : byte { Cabin, Ocean, Airlock }
    public enum CargoLocation : byte { Ocean, Carried, Stored, Cabin, Delivered }
    public enum LockPhase : byte { Ready, Flooding, OuterOpen, Draining }
    public enum StationKind { Helm, InnerAirlock, OuterAirlock, CargoRack, Salvage, Contract }

    public static class SimulationRules
    {
        public const ulong Nobody = ulong.MaxValue;
        public const float EyeHeight = 1.55f;
        public const float InteractionRange = 3.2f;
        public const float DiverRadius = .3f, DiverBottom = .34f, DiverTop = 1.45f;

        // Yaw-only hull: the diver capsule stays vertical in vessel coordinates.
        public static float HullDistance(Vector3 vesselPosition, float yaw, Vector3 feet)
        {
            Vector3 p = Quaternion.Euler(0, -yaw, 0) * (feet - vesselPosition);
            // Covers the complete authored hull, including aft deck and ceiling edges.
            float x = Mathf.Max(Mathf.Abs(p.x) - 2.7f, 0);
            float z = Mathf.Max(-7.7f - p.z, p.z - 4.95f, 0);
            float y = Mathf.Max(-.05f - (p.y + DiverTop), p.y + DiverBottom - 3.35f, 0);
            return Mathf.Sqrt(x * x + y * y + z * z);
        }
        public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        public static Vector3 ClampCabin(Vector3 p) => new Vector3(Mathf.Clamp(p.x, -2.05f, 2.05f), .25f, Mathf.Clamp(p.z, -3.55f, 4.05f));
        public static Vector3 ToWorld(Vector3 origin, float yaw, CrewFrame frame, Vector3 position) =>
            frame == CrewFrame.Ocean ? position : origin + Quaternion.Euler(0, yaw, 0) * position;
        public static bool CanClaim(CargoLocation location) => location == CargoLocation.Ocean || location == CargoLocation.Cabin;
    }

    [Serializable]
    public struct CrewPose : INetworkSerializable, IEquatable<CrewPose>
    {
        public CrewFrame Frame;
        public Vector3 Position, Velocity;
        public float Yaw, Pitch;
        public uint Transition;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Frame); s.SerializeValue(ref Position); s.SerializeValue(ref Velocity);
            s.SerializeValue(ref Yaw); s.SerializeValue(ref Pitch); s.SerializeValue(ref Transition);
        }
        public bool Equals(CrewPose o) => Frame == o.Frame && Position == o.Position && Velocity == o.Velocity && Yaw == o.Yaw && Pitch == o.Pitch && Transition == o.Transition;
    }

    [Serializable]
    public struct VesselState : INetworkSerializable, IEquatable<VesselState>
    {
        public Vector3 Position, Velocity;
        public float Yaw;
        public ulong Pilot;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        { s.SerializeValue(ref Position); s.SerializeValue(ref Velocity); s.SerializeValue(ref Yaw); s.SerializeValue(ref Pilot); }
        public bool Equals(VesselState o) => Position == o.Position && Velocity == o.Velocity && Yaw == o.Yaw && Pilot == o.Pilot;
    }

    [Serializable]
    public struct AirlockState : INetworkSerializable, IEquatable<AirlockState>
    {
        public LockPhase Phase;
        public ulong Occupant;
        public float Remaining;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        { s.SerializeValue(ref Phase); s.SerializeValue(ref Occupant); s.SerializeValue(ref Remaining); }
        public bool Equals(AirlockState o) => Phase == o.Phase && Occupant == o.Occupant && Remaining == o.Remaining;
    }

    [Serializable]
    public struct CargoState : INetworkSerializable, IEquatable<CargoState>
    {
        public CargoLocation Location;
        public ulong Carrier;
        public Vector3 Position;
        public uint Revision;
        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        { s.SerializeValue(ref Location); s.SerializeValue(ref Carrier); s.SerializeValue(ref Position); s.SerializeValue(ref Revision); }
        public bool Equals(CargoState o) => Location == o.Location && Carrier == o.Carrier && Position == o.Position && Revision == o.Revision;
    }
}
