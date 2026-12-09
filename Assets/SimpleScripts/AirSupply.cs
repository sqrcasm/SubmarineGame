using System.Collections;
using UnityEngine;

namespace SubThreeSimple
{
    public class AirSupply : MonoBehaviour
    {
        public Submarine boat;
        public AudioSource recallHorn;

        bool hornSounded;
        float hornTimer;

        public float Bar => GameManager.Data.air / GameManager.Data.airCapacity * 200f;

        void Update()
        {
            if (!boat.docked)
            {
                DrainBanks();
            }

            foreach (Diver diver in Diver.All)
            {
                Breathe(diver);
            }
        }

        void DrainBanks()
        {
            RunData data = GameManager.Data;
            float perMinute = 6f;
            int diversOut = 0;
            foreach (Diver diver in Diver.All)
            {
                if (diver.InWater && !diver.blackedOut)
                {
                    perMinute += 0.029f * (1f + diver.Depth / 10f);
                    diversOut++;
                }
            }

            data.air = Mathf.Max(0f, data.air - perMinute / 60f * Time.deltaTime);
            CheckRecallHorn(diversOut);
        }

        void CheckRecallHorn(int diversOut)
        {
            bool atReserve = GameManager.Data.air <= GameManager.Data.airCapacity * 0.25f;
            if (!atReserve)
            {
                hornSounded = false;
                return;
            }

            if (!hornSounded)
            {
                hornSounded = true;
                hornTimer = 60f;
                Debug.Log("RECALL. The air banks are at reserve: back to the boat.");
                StartCoroutine(SoundHorn(3));
                return;
            }

            hornTimer -= Time.deltaTime;
            if (diversOut > 0 && hornTimer <= 0f)
            {
                hornTimer = 60f;
                StartCoroutine(SoundHorn(1));
            }
        }

        IEnumerator SoundHorn(int blasts)
        {
            for (int i = 0; i < blasts; i++)
            {
                if (recallHorn != null)
                {
                    recallHorn.Play();
                }

                yield return new WaitForSeconds(2.5f);
            }
        }

        void Breathe(Diver diver)
        {
            if (diver.blackedOut)
            {
                return;
            }

            bool banksHaveAir = GameManager.Data.air > 0f;
            if (banksHaveAir)
            {
                diver.staleAir = Mathf.Max(0f, diver.staleAir - Time.deltaTime / 20f);
                if (!diver.InWater)
                {
                    diver.bottleLeft = diver.bottleSeconds;
                }

                return;
            }

            if (diver.InWater)
            {
                diver.bottleLeft -= Time.deltaTime;
                if (diver.bottleLeft <= -15f)
                {
                    diver.BlackOut("Your bottle's dry. You black out.");
                }
            }
            else
            {
                diver.staleAir += Time.deltaTime / 120f;
                if (diver.staleAir >= 1f)
                {
                    diver.BlackOut("The cabin's air gave out. You black out.");
                }
            }
        }
    }
}
