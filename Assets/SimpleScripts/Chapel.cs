using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SubThreeSimple
{
    public class Chapel : MonoBehaviour
    {
        public List<NavMeshAgent> figures = new List<NavMeshAgent>();
        public Collider inside;
        public Submarine boat;
        public AudioSource bell;
        public int liveFigures = 3;

        readonly List<NavMeshAgent> live = new List<NavMeshAgent>();
        float timeOnSite;
        bool awake;
        bool boatWasDocked = true;

        float WakeUpTime => 375f / GameManager.Instance.CurrentDifficulty.monsterSpeed;

        void Update()
        {
            if (boatWasDocked && !boat.docked)
            {
                StartNewDive();
            }

            boatWasDocked = boat.docked;
            if (boat.moored || timeOnSite > 0f)
            {
                timeOnSite += Time.deltaTime;
            }

            if (!awake && timeOnSite >= WakeUpTime)
            {
                awake = true;
                if (bell != null)
                {
                    bell.Play();
                }
            }

            if (!awake)
            {
                return;
            }

            Diver.Flares.RemoveAll(flare => flare == null);
            foreach (NavMeshAgent figure in live)
            {
                MoveFigure(figure);
            }
        }

        void StartNewDive()
        {
            live.Clear();
            List<NavMeshAgent> pool = new List<NavMeshAgent>(figures);
            for (int i = 0; i < liveFigures && pool.Count > 0; i++)
            {
                int pick = Random.Range(0, pool.Count);
                live.Add(pool[pick]);
                pool.RemoveAt(pick);
            }

            timeOnSite = 0f;
            awake = false;
        }

        void MoveFigure(NavMeshAgent figure)
        {
            Diver target = NearestDiverInside(figure.transform.position);
            if (target == null || IsLit(figure.transform.position))
            {
                Stop(figure);
                return;
            }

            if (Vector3.Distance(figure.transform.position, target.transform.position) < 0.9f)
            {
                target.BlackOut("Stone hands close on your helmet. You black out.");
                Stop(figure);
                return;
            }

            figure.speed = 1.4f;
            figure.isStopped = false;
            figure.SetDestination(target.transform.position);
            AudioSource grind = figure.GetComponent<AudioSource>();
            if (grind != null && !grind.isPlaying)
            {
                grind.Play();
            }
        }

        void Stop(NavMeshAgent figure)
        {
            figure.isStopped = true;
            figure.velocity = Vector3.zero;
            AudioSource grind = figure.GetComponent<AudioSource>();
            if (grind != null)
            {
                grind.Stop();
            }
        }

        bool IsLit(Vector3 feet)
        {
            Vector3[] points = { feet + Vector3.up * 0.5f, feet + Vector3.up * 1.2f, feet + Vector3.up * 1.7f };
            foreach (Vector3 point in points)
            {
                foreach (Diver diver in Diver.All)
                {
                    if (diver.LampShinesOn(point))
                    {
                        return true;
                    }
                }

                foreach (GameObject flare in Diver.Flares)
                {
                    if (Vector3.Distance(flare.transform.position, point) < 8f)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        Diver NearestDiverInside(Vector3 from)
        {
            Diver nearest = null;
            float bestDistance = float.MaxValue;
            foreach (Diver diver in Diver.All)
            {
                if (diver.blackedOut || !inside.bounds.Contains(diver.transform.position))
                {
                    continue;
                }

                float distance = Vector3.Distance(from, diver.transform.position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    nearest = diver;
                }
            }

            return nearest;
        }
    }
}
