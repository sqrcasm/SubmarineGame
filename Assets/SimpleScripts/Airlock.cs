using UnityEngine;

namespace SubThreeSimple
{
    public class Airlock : MonoBehaviour
    {
        public Collider room;
        public GameObject innerDoor;
        public GameObject outerHatch;
        public Light readyLamp;
        public float fillTime = 6f;

        public bool innerDoorOpen;
        public bool outerHatchOpen;
        public float water;

        bool filling;
        bool draining;

        public bool IsDry => water <= 0f && !filling;
        public bool IsFull => water >= 1f && !draining;

        public void UseInnerDoor()
        {
            if (innerDoorOpen)
            {
                innerDoorOpen = false;
            }
            else if (IsDry && !outerHatchOpen)
            {
                innerDoorOpen = true;
            }
        }

        public void UseOuterHatch()
        {
            if (outerHatchOpen)
            {
                outerHatchOpen = false;
            }
            else if (IsFull && !innerDoorOpen)
            {
                outerHatchOpen = true;
            }
        }

        public void UseValve()
        {
            if (innerDoorOpen || outerHatchOpen)
            {
                return;
            }

            if (IsDry)
            {
                filling = true;
            }
            else if (IsFull)
            {
                draining = true;
            }
        }

        void Update()
        {
            if (filling)
            {
                water += Time.deltaTime / fillTime;
                if (water >= 1f)
                {
                    water = 1f;
                    filling = false;
                }
            }

            if (draining)
            {
                water -= Time.deltaTime / fillTime;
                if (water <= 0f)
                {
                    water = 0f;
                    draining = false;
                }
            }

            innerDoor.SetActive(!innerDoorOpen);
            outerHatch.SetActive(!outerHatchOpen);
            readyLamp.enabled = IsFull;
        }
    }
}
