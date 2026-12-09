using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SubThreeSimple
{
    [RequireComponent(typeof(Rigidbody))]
    public class Submarine : MonoBehaviour
    {
        public float maxSpeed = 4f;
        public float thrust = 1.5f;
        public float turnSpeed = 0.6f;
        public float climbSpeed = 1f;
        public Transform seat;
        public Transform cradle;
        public Transform mooringCollar;
        public Collider interior;
        public Light[] headlights;
        public Transform homingBell;
        public AudioSource sonarPing;
        public AudioSource depthTick;
        public LayerMask seabed = 1;

        public bool docked = true;
        public bool moored;

        Rigidbody body;
        Diver pilot;
        int satDownFrame;
        float holdTimer;
        float pingTimer;
        float tickTimer;
        bool headingHome;

        public bool PilotSeated => pilot != null;

        public int CrewAboard
        {
            get
            {
                int count = 0;
                foreach (Diver diver in Diver.All)
                {
                    if (interior.bounds.Contains(diver.transform.position))
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.useGravity = false;
            body.linearDamping = 0.6f;
            body.angularDamping = 2f;
            body.isKinematic = true;
        }

        public void Sit()
        {
            if (pilot != null)
            {
                return;
            }

            pilot = Diver.Local;
            pilot.frozen = true;
            pilot.transform.SetParent(seat);
            pilot.transform.localPosition = Vector3.zero;
            satDownFrame = Time.frameCount;
        }

        void StandUp()
        {
            pilot.transform.SetParent(null);
            pilot.frozen = false;
            pilot = null;
        }

        public void StowCarried()
        {
            GameManager.Data.cargoHold.AddRange(Diver.Local.carried);
            Diver.Local.carried.Clear();
        }

        void Update()
        {
            UpdateInstruments();
            if (pilot == null)
            {
                return;
            }

            Keyboard keys = Keyboard.current;
            if (keys.eKey.wasPressedThisFrame && Time.frameCount != satDownFrame)
            {
                StandUp();
                return;
            }

            if (keys.lKey.wasPressedThisFrame)
            {
                ToggleHeadlights();
            }

            if (keys.cKey.isPressed)
            {
                holdTimer += Time.deltaTime;
                if (holdTimer >= 1f)
                {
                    holdTimer = 0f;
                    HoldC();
                }
            }
            else
            {
                holdTimer = 0f;
            }
        }

        void FixedUpdate()
        {
            if (pilot == null || docked || moored || GameManager.Data.fuel <= 0f)
            {
                return;
            }

            Keyboard keys = Keyboard.current;
            float forward = Axis(keys.wKey, keys.sKey);
            float turn = Axis(keys.dKey, keys.aKey);
            float climb = Axis(keys.spaceKey, keys.leftCtrlKey);

            float topSpeed = maxSpeed * (1f + Shop.Bonus(UpgradeType.Engine));
            if (body.linearVelocity.magnitude < topSpeed)
            {
                body.AddForce(transform.forward * forward * thrust, ForceMode.Acceleration);
            }

            body.AddForce(Vector3.up * climb * climbSpeed, ForceMode.Acceleration);
            body.AddTorque(Vector3.up * turn * turnSpeed, ForceMode.Acceleration);
            GameManager.Data.fuel = Mathf.Max(0f, GameManager.Data.fuel - FuelPerSecond(Mathf.Abs(forward)) * Time.fixedDeltaTime);
        }

        float Axis(KeyControl plus, KeyControl minus)
        {
            float value = 0f;
            if (plus.isPressed)
            {
                value += 1f;
            }

            if (minus.isPressed)
            {
                value -= 1f;
            }

            return value;
        }

        float FuelPerSecond(float throttle)
        {
            float litres = 0.05f + 0.55f * throttle;
            return litres * (1f - Shop.Bonus(UpgradeType.Economizer));
        }

        public float RoundTripFuel(Vector3 destination)
        {
            float distance = Vector3.Distance(transform.position, destination) * 2f;
            float seconds = distance / (maxSpeed * 0.75f);
            return FuelPerSecond(0.75f) * seconds;
        }

        void ToggleHeadlights()
        {
            foreach (Light headlight in headlights)
            {
                headlight.enabled = !headlight.enabled;
                headlight.range = 30f + Shop.Bonus(UpgradeType.ArcLamps);
            }
        }

        void HoldC()
        {
            if (docked)
            {
                docked = false;
                body.isKinematic = false;
            }
            else if (moored)
            {
                moored = false;
                body.isKinematic = false;
            }
            else if (IsNear(cradle))
            {
                GameManager.Instance.EndDive(false);
            }
            else if (IsNear(mooringCollar))
            {
                Moor();
            }
        }

        bool IsNear(Transform spot)
        {
            return spot != null && Vector3.Distance(transform.position, spot.position) < 6f;
        }

        void Moor()
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            transform.SetPositionAndRotation(mooringCollar.position, mooringCollar.rotation);
            moored = true;
        }

        public void Dock()
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            body.isKinematic = true;
            transform.SetPositionAndRotation(cradle.position, cradle.rotation);
            docked = true;
            moored = false;
        }

        void OnCollisionEnter(Collision hit)
        {
            float speed = hit.relativeVelocity.magnitude;
            if (speed < 1f)
            {
                return;
            }

            float damage = (speed - 1f) * 4f * GameManager.Instance.CurrentDifficulty.hullDamage;
            damage *= 1f - Shop.Tier(UpgradeType.HullPlating) * 0.1f;
            TakeDamage(damage);
        }

        void TakeDamage(float damage)
        {
            RunData data = GameManager.Data;
            data.hull -= damage;
            if (data.hull > 0f && data.hull < data.maxHull * 0.3f && data.patchKits > 0)
            {
                data.patchKits--;
                data.hull += data.maxHull * 0.25f;
            }

            if (data.hull <= 0f)
            {
                data.hull = 0f;
                GameManager.Instance.EndDive(true);
            }
        }

        void UpdateInstruments()
        {
            if (moored)
            {
                headingHome = true;
            }

            if (docked)
            {
                headingHome = false;
                return;
            }

            Transform target = headingHome ? homingBell : GameManager.Instance.plottedRuin;
            if (target != null && sonarPing != null)
            {
                float range = 600f + Shop.Bonus(UpgradeType.Hydrophone);
                float distance = Vector3.Distance(transform.position, target.position);
                pingTimer += Time.deltaTime;
                if (distance < range && pingTimer > Mathf.Lerp(0.4f, 3f, distance / range))
                {
                    pingTimer = 0f;
                    sonarPing.Play();
                }
            }

            float clearance = 60f;
            if (Physics.Raycast(transform.position, Vector3.down, out RaycastHit below, 60f, seabed))
            {
                clearance = below.distance;
            }

            if (Physics.Raycast(transform.position, transform.forward, out RaycastHit ahead, 60f, seabed))
            {
                clearance = Mathf.Min(clearance, ahead.distance);
            }

            tickTimer += Time.deltaTime;
            if (depthTick != null && clearance < 60f && tickTimer > Mathf.Lerp(0.15f, 1.5f, clearance / 60f))
            {
                tickTimer = 0f;
                depthTick.Play();
            }
        }
    }
}
