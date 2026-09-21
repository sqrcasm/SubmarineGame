using UnityEngine;

[RequireComponent(typeof(Collider))]
public class WaterScript : MonoBehaviour
{
    private Collider collider;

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
            collider = waterCollider;
            waterCollider.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.TryGetComponent<Player>(out Player player))
        {
            player.HandleSwimEnter(collider);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.TryGetComponent<Player>(out Player player))
        {
            player.HandleSwimOut(collider);
        }
    }
}