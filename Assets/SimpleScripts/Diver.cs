using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace SubThreeSimple
{
    [RequireComponent(typeof(CharacterController))]
    public class Diver : MonoBehaviour
    {
        public static List<Diver> All = new List<Diver>();
        public static List<GameObject> Flares = new List<GameObject>();
        public static Diver Local;

        public Camera view;
        public Light helmetLamp;
        public LayerMask walls;
        public GameObject flarePrefab;
        public GameObject wristGauge;
        public float walkSpeed = 3.2f;
        public float leadBootSpeed = 1.4f;
        public int slots = 4;
        public float bottleSeconds = 60f;

        public List<ScrapItem> carried = new List<ScrapItem>();
        public int flares;
        public bool frozen;
        public bool blackedOut;
        public float bottleLeft;
        public float staleAir;

        CharacterController controller;
        float pitch;
        float fallSpeed;

        public float Depth => Mathf.Max(0f, -transform.position.y);

        public bool InWater
        {
            get
            {
                Airlock airlock = GameManager.Instance.airlock;
                if (airlock != null && airlock.room.bounds.Contains(transform.position))
                {
                    return !airlock.IsDry;
                }

                foreach (Collider room in GameManager.Instance.dryRooms)
                {
                    if (room.bounds.Contains(transform.position))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        void Awake()
        {
            controller = GetComponent<CharacterController>();
            Local = this;
            bottleLeft = bottleSeconds;
        }

        void OnEnable()
        {
            All.Add(this);
        }

        void OnDisable()
        {
            All.Remove(this);
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            if (wristGauge != null)
            {
                wristGauge.SetActive(keys.xKey.isPressed);
            }

            if (!InWater)
            {
                RefillFlarePouch();
            }

            if (frozen || blackedOut)
            {
                return;
            }

            Look();
            Walk();
            if (keys.eKey.wasPressedThisFrame)
            {
                Use();
            }

            if (keys.gKey.wasPressedThisFrame)
            {
                DropLast();
            }

            if (keys.fKey.wasPressedThisFrame)
            {
                StrikeFlare();
            }
        }

        void Look()
        {
            Vector2 mouse = Mouse.current.delta.ReadValue() * 0.09f;
            transform.Rotate(0f, mouse.x, 0f);
            pitch = Mathf.Clamp(pitch - mouse.y, -80f, 80f);
            view.transform.localEulerAngles = new Vector3(pitch, 0f, 0f);
        }

        void Walk()
        {
            Keyboard keys = Keyboard.current;
            Vector3 direction = transform.forward * Axis(keys.wKey, keys.sKey) + transform.right * Axis(keys.dKey, keys.aKey);
            float speed = InWater ? leadBootSpeed : walkSpeed;
            speed *= Mathf.Max(0.5f, 1f - CarriedWeight() * 0.01f);

            if (controller.isGrounded)
            {
                fallSpeed = -1f;
            }
            else
            {
                fallSpeed -= (InWater ? 3f : 9.81f) * Time.deltaTime;
            }

            Vector3 move = direction.normalized * speed + Vector3.up * fallSpeed;
            controller.Move(move * Time.deltaTime);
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

        void Use()
        {
            if (!Physics.Raycast(view.transform.position, view.transform.forward, out RaycastHit hit, 2f))
            {
                return;
            }

            Interactable thing = hit.collider.GetComponentInParent<Interactable>();
            if (thing == null)
            {
                return;
            }

            if (thing.isScrap)
            {
                PickUp(thing);
            }
            else
            {
                thing.onUse.Invoke();
            }
        }

        void PickUp(Interactable scrap)
        {
            bool holdingHeavy = carried.Exists(item => item.twoHanded);
            bool fits = scrap.scrap.twoHanded ? carried.Count == 0 : carried.Count < slots && !holdingHeavy;
            if (fits)
            {
                carried.Add(scrap.scrap);
                Destroy(scrap.gameObject);
            }
        }

        public void DropLast()
        {
            if (carried.Count > 0)
            {
                carried.RemoveAt(carried.Count - 1);
            }
        }

        float CarriedWeight()
        {
            float kg = 0f;
            foreach (ScrapItem item in carried)
            {
                kg += item.kg;
            }

            return kg;
        }

        void StrikeFlare()
        {
            if (flares <= 0)
            {
                return;
            }

            flares--;
            GameObject flare = Instantiate(flarePrefab, transform.position + transform.forward, Quaternion.identity);
            Flares.Add(flare);
            Destroy(flare, 60f);
        }

        void RefillFlarePouch()
        {
            while (flares < 4 && GameManager.Data.flares > 0)
            {
                flares++;
                GameManager.Data.flares--;
            }
        }

        public bool LampShinesOn(Vector3 point)
        {
            Vector3 lampPosition = view.transform.position;
            Vector3 toPoint = point - lampPosition;
            if (!helmetLamp.enabled || toPoint.magnitude > 14f || Vector3.Angle(view.transform.forward, toPoint) > 31f)
            {
                return false;
            }

            return !Physics.Linecast(lampPosition, point, walls);
        }

        public void BlackOut(string reason)
        {
            if (blackedOut)
            {
                return;
            }

            blackedOut = true;
            carried.Clear();
            Debug.Log(reason);
            GameManager.Instance.CheckWholeCrewDown();
        }

        public void WakeUp()
        {
            blackedOut = false;
            bottleLeft = bottleSeconds;
            staleAir = 0f;
        }
    }
}
