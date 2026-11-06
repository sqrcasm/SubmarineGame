using UnityEngine;

namespace SubGame.Core
{
    /// <summary>
    /// Base (un-upgraded) handling and capacity values of a submarine hull. Units: meters, seconds, liters, newtons.
    /// </summary>
    [CreateAssetMenu(menuName = "SubGame/Submarine Stats", fileName = "SubStats_")]
    public class SubmarineStatsDefinition : ScriptableObject
    {
        [Header("Hull")]
        [SerializeField] private float maxHull = 100f;
        [SerializeField, Range(0f, SubmarineStats.MaxFraction)] private float damageResistance;
        [Tooltip("Impacts slower than this (m/s) do no damage.")]
        [SerializeField] private float safeImpactSpeed = 1.6f;

        [Header("Propulsion")]
        [SerializeField] private float massKg = 42000f;
        [SerializeField] private float engineThrust = 120000f;
        [SerializeField] private float maxSpeed = 6f;
        [SerializeField] private float verticalForce = 70000f;
        [SerializeField] private float yawTorque = 900000f;
        [SerializeField] private float pitchTorque = 600000f;

        [Header("Fuel (liters)")]
        [SerializeField] private float fuelCapacity = 200f;
        [SerializeField] private float idleBurnPerSecond = 0.02f;
        [SerializeField] private float thrustBurnPerSecond = 0.85f;
        [SerializeField] private float ballastBurnPerSecond = 0.25f;

        [Header("Sensors & lights")]
        [SerializeField] private float lightRange = 32f;
        [SerializeField] private float lightIntensity = 1f;
        [SerializeField] private float sonarRange = 120f;

        [Header("Air banks (milestone 3)")]
        [Tooltip("Cubic metres of free air the banks hold, shown as 200 bar full. The draws are in GameConfig (D-123).")]
        [SerializeField] private float airCapacity = 120f;

        public float MaxHull => maxHull;
        public float DamageResistance => damageResistance;
        public float SafeImpactSpeed => safeImpactSpeed;
        public float MassKg => massKg;
        public float EngineThrust => engineThrust;
        public float MaxSpeed => maxSpeed;
        public float VerticalForce => verticalForce;
        public float YawTorque => yawTorque;
        public float PitchTorque => pitchTorque;
        public float FuelCapacity => fuelCapacity;
        public float IdleBurnPerSecond => idleBurnPerSecond;
        public float ThrustBurnPerSecond => thrustBurnPerSecond;
        public float BallastBurnPerSecond => ballastBurnPerSecond;
        public float LightRange => lightRange;
        public float LightIntensity => lightIntensity;
        public float SonarRange => sonarRange;
        public float AirCapacity => airCapacity;

        /// <summary>Base value of an upgradeable stat. FuelEfficiency's base is 0 (a percentage reduction of burn).</summary>
        public float GetBase(SubStat stat)
        {
            switch (stat)
            {
                case SubStat.MaxHull: return maxHull;
                case SubStat.DamageResistance: return damageResistance;
                case SubStat.LightRange: return lightRange;
                case SubStat.LightIntensity: return lightIntensity;
                case SubStat.EngineThrust: return engineThrust;
                case SubStat.MaxSpeed: return maxSpeed;
                case SubStat.FuelEfficiency: return 0f;
                case SubStat.FuelCapacity: return fuelCapacity;
                case SubStat.SonarRange: return sonarRange;
                case SubStat.AirCapacity: return airCapacity;
                default: return 0f;
            }
        }
    }
}
