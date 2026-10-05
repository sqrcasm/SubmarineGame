using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// Narrow read/command surfaces that scene components implement so PlayMode tests (which live in an asmdef and can't
    /// reference Assembly-CSharp) can drive the real scene. Production code never depends on these.
    /// </summary>
    public interface ISessionProbe
    {
        bool IsReady { get; }
        int Money { get; }
        ExpeditionState SnapshotState();
        TransactionResult DebugBuyFuel(float liters);
        TransactionResult DebugBuyUpgrade(string upgradeId);
        TransactionResult DebugSellScrap(int count, int valueEach);
    }

    public interface ISubmarineProbe
    {
        bool IsDocked { get; }
        float Fuel { get; }
        float Hull { get; }
        float Depth { get; }
        Vector3 Position { get; }
        Vector3 Velocity { get; }
        void DebugUndock();
        void DebugSetPilotInput(float throttle, float yaw, float pitch, float ballast);
    }

    public interface IPlayerProbe
    {
        bool IsLocalPlayer { get; }
        bool IsInsideSubmarine { get; }
        Vector3 Position { get; }
        Vector3 LocalPositionInSubmarine { get; }
        void DebugTeleportIntoSubmarine(Vector3 localPosition);
        void DebugSetMoveInput(Vector2 move);
    }
}
