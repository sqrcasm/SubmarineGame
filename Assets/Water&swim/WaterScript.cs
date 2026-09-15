using UnityEngine;

[RequireComponent(typeof(Collider))]
public class WaterScript : MonoBehaviour
{
    // Buoyancy reference threshold mass in kg
    public static readonly float buoyantEquilibriumMass = 120f;

    private void Reset()
    {
        // Runs automatically when the component is first added in the Editor
        ConfigureWaterCollider();
    }

    private void OnValidate()
    {
        // Runs automatically whenever Inspector properties are modified
        ConfigureWaterCollider();
    }

    private void Awake()
    {
        // Runtime safeguard to guarantee trigger behavior
        ConfigureWaterCollider();
    }

    private void ConfigureWaterCollider()
    {
        if (TryGetComponent<Collider>(out Collider waterCollider))
        {
            waterCollider.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.TryGetComponent<Player>(out Player player))
        {
            player.HandleSwimEnter();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.TryGetComponent<Player>(out Player player))
        {
            player.HandleSwimOut();
        }
    }
}