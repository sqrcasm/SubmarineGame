using Unity.Netcode;
using UnityEngine;

public class SubmarineController : NetworkBehaviour, IInteractable
{
    [Header("Submarine References")]
    [SerializeField] private Rigidbody submarineRigidbody;
    [SerializeField] private Transform driverSeatPoint;
    [SerializeField] private Transform forwardDirectionTransform;

    [Header("Movement Settings")]
    [SerializeField] private float moveSpeed = 12f;
    [SerializeField] private float turnSpeed = 50f;
    [SerializeField] private float verticalSpeed = 6f;

    private readonly NetworkVariable<ulong> currentDriverId = new NetworkVariable<ulong>(
        ulong.MaxValue,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private Vector3 inputVector;

    private void Awake()
    {
        if (submarineRigidbody == null) submarineRigidbody = GetComponent<Rigidbody>();
    }

    private void Start()
    {
        if (IsServer && !IsSpawned)
        {
            GetComponent<NetworkObject>().Spawn();
        }
    }

    public override void OnNetworkSpawn()
    {
        currentDriverId.OnValueChanged += OnDriverStateChanged;

        // Turn off local physics on clients so NetworkTransform has 100% positional control
        if (!IsServer && submarineRigidbody != null)
        {
            submarineRigidbody.isKinematic = true;
            submarineRigidbody.useGravity = false;
        }

        if (currentDriverId.Value != ulong.MaxValue)
        {
            OnDriverStateChanged(ulong.MaxValue, currentDriverId.Value);
        }
    }

    public override void OnNetworkDespawn()
    {
        currentDriverId.OnValueChanged -= OnDriverStateChanged;
    }

    public void Interact(ulong interactorClientId)
    {
        if (!IsServer) return;

        Player interactor = GetPlayerByClientId(interactorClientId);
        if (interactor == null) return;

        if (currentDriverId.Value == ulong.MaxValue)
        {
            // Only allow driving if player is inside cabin
            if (interactor.GetIncabin())
            {
                currentDriverId.Value = interactorClientId;
            }
            else
            {
                Debug.Log("[SubmarineController] Cannot drive from outside the cabin!");
            }
        }
        else if (currentDriverId.Value == interactorClientId)
        {
            // Driver is stepping down
            currentDriverId.Value = ulong.MaxValue;
        }
    }

    private void OnDriverStateChanged(ulong previousDriver, ulong newDriver)
    {
        // Unseat previous driver on ALL clients
        if (previousDriver != ulong.MaxValue)
        {
            Player prevPlayer = GetPlayerByClientId(previousDriver);
            if (prevPlayer != null)
            {
                if (IsServer && prevPlayer.TryGetComponent(out NetworkObject prevNetObj))
                {
                    prevNetObj.TrySetParent(NetworkObject, true);
                }
                prevPlayer.SetDrivingMode(false, null, previousDriver == NetworkManager.Singleton.LocalClientId);
                prevPlayer.ReevaluateWaterOverlaps();
            }
        }

        // Seat new driver on ALL clients
        if (newDriver != ulong.MaxValue)
        {
            Player newPlayer = GetPlayerByClientId(newDriver);
            if (newPlayer != null)
            {
                if (IsServer)
                {
                    // Zero out any depenetration impulses triggered on entry
                    submarineRigidbody.linearVelocity = Vector3.zero;
                    submarineRigidbody.angularVelocity = Vector3.zero;

                    if (newPlayer.TryGetComponent(out NetworkObject newNetObj))
                    {
                        newNetObj.TrySetParent(NetworkObject, true);
                    }
                }
                newPlayer.SetDrivingMode(true, driverSeatPoint, newDriver == NetworkManager.Singleton.LocalClientId);
            }
        }
    }

    private Player GetPlayerByClientId(ulong clientId)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.SpawnManager == null) return null;

        foreach (var netObj in NetworkManager.Singleton.SpawnManager.SpawnedObjects.Values)
        {
            if (netObj.IsPlayerObject && netObj.OwnerClientId == clientId)
            {
                if (netObj.TryGetComponent(out Player player))
                {
                    return player;
                }
            }
        }
        return null;
    }

    private void Update()
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsClient) return;
        if (currentDriverId.Value != NetworkManager.Singleton.LocalClientId) return;

        GameObject playerObj = NetworkManager.Singleton.LocalClient?.PlayerObject?.gameObject;
        if (playerObj != null && playerObj.TryGetComponent(out GameInput gameInput))
        {
            Vector2 moveVector = gameInput.GetMovementVector();

            float vertical = 0f;
            if (Input.GetKey(KeyCode.Space)) vertical = 1f;
            if (Input.GetKey(KeyCode.LeftControl)) vertical = -1f;

            UpdateInputServerRpc(new Vector3(moveVector.x, vertical, moveVector.y));
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void UpdateInputServerRpc(Vector3 input)
    {
        inputVector = input;
    }

    private void FixedUpdate()
    {
        if (!IsServer || currentDriverId.Value == ulong.MaxValue) return;

        Vector3 moveDirection = forwardDirectionTransform != null ? forwardDirectionTransform.forward : transform.forward;
        Vector3 forwardVelocity = moveDirection * (inputVector.z * moveSpeed);
        Vector3 verticalVelocity = Vector3.up * (inputVector.y * verticalSpeed);
        submarineRigidbody.linearVelocity = forwardVelocity + verticalVelocity;

        float turnAmount = inputVector.x * turnSpeed * Time.fixedDeltaTime;
        Quaternion turnRotation = Quaternion.Euler(0f, turnAmount, 0f);
        submarineRigidbody.MoveRotation(submarineRigidbody.rotation * turnRotation);
    }

    public string GetInteractionPrompt()
    {
        throw new System.NotImplementedException();
    }
}