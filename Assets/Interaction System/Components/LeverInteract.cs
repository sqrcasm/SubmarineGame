using System.Collections;
using Unity.Netcode;
using UnityEngine;

public class NetworkLever : NetworkBehaviour, IInteractable
{
    [Header("Visual References")]
    [SerializeField] private Transform handlePivot;

    [Header("Rotation Angles")]
    [SerializeField] private Vector3 offRotation = new Vector3(-45f, 0f, 0f);
    [SerializeField] private Vector3 onRotation = new Vector3(45f, 0f, 0f);
    [SerializeField] private float animationDuration = 0.3f;

    private readonly NetworkVariable<bool> isActivated = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private Coroutine animateRoutine;

    public bool IsActivated => isActivated.Value;

    public override void OnNetworkSpawn()
    {
        // Subscribe to value changes on all clients
        isActivated.OnValueChanged += OnStateChanged;

        // Set initial state without animating
        handlePivot.localRotation = Quaternion.Euler(isActivated.Value ? onRotation : offRotation);
    }

    public override void OnNetworkDespawn()
    {
        isActivated.OnValueChanged -= OnStateChanged;
    }

    // Called on the Server by PlayerInteractor
    public void Interact(ulong interactorClientId)
    {
        isActivated.Value = !isActivated.Value;
    }

    private void OnStateChanged(bool previousValue, bool newValue)
    {
        if (animateRoutine != null)
        {
            StopCoroutine(animateRoutine);
        }
        animateRoutine = StartCoroutine(AnimateLever(newValue));
    }

    private IEnumerator AnimateLever(bool targetState)
    {
        Quaternion startRotation = handlePivot.localRotation;
        Quaternion targetRotation = Quaternion.Euler(targetState ? onRotation : offRotation);
        float elapsed = 0f;

        while (elapsed < animationDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / animationDuration;
            handlePivot.localRotation = Quaternion.Slerp(startRotation, targetRotation, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        handlePivot.localRotation = targetRotation;
        animateRoutine = null;
    }

    public string GetInteractionPrompt()
    {
        return "Flick Lever";
    }
}