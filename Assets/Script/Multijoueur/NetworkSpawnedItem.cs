using System.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(NetworkObject), typeof(XRGrabInteractable))]
public class NetworkSpawnedItem : NetworkBehaviour
{
    private Vector3 originalScale;
    private RigidbodyConstraints originalConstraints;
    private Rigidbody rb;
    private XRGrabInteractable grabInteractable;
    private NetworkTransform netTransform;
    private XRInteractionManager interactionManager;

    private bool grabbedLocally = false;
    private bool isSnapped = false;
    private Coroutine ownershipTimeoutRoutine;

    private NetworkVariable<float> netScaleMultiplier = new NetworkVariable<float>(1f);
    private NetworkVariable<bool> netIsFrozen = new NetworkVariable<bool>(false);
    private NetworkVariable<bool> netIsGrabbedOnce = new NetworkVariable<bool>(false);

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabInteractable = GetComponent<XRGrabInteractable>();
        netTransform = GetComponent<NetworkTransform>();
        interactionManager = grabInteractable.interactionManager != null
            ? grabInteractable.interactionManager
            : FindFirstObjectByType<XRInteractionManager>();

        // Empêche XRGrabInteractable de mémoriser et réappliquer l'échelle réduite du spawner
        grabInteractable.trackScale = false;

        originalScale = transform.localScale;
        if (rb != null)
            originalConstraints = rb.constraints;
    }

    public override void OnNetworkSpawn()
    {
        netScaleMultiplier.OnValueChanged += OnNetworkStateChanged;
        netIsFrozen.OnValueChanged += OnNetworkStateChanged;
        netIsGrabbedOnce.OnValueChanged += OnNetworkStateChanged;

        ApplyVisualAndPhysicsState();

        grabInteractable.selectEntered.AddListener(OnLocalGrabbed);
        grabInteractable.selectExited.AddListener(OnLocalReleased);
    }

    public override void OnNetworkDespawn()
    {
        netScaleMultiplier.OnValueChanged -= OnNetworkStateChanged;
        netIsFrozen.OnValueChanged -= OnNetworkStateChanged;
        netIsGrabbedOnce.OnValueChanged -= OnNetworkStateChanged;

        grabInteractable.selectEntered.RemoveListener(OnLocalGrabbed);
        grabInteractable.selectExited.RemoveListener(OnLocalReleased);

        StopOwnershipTimeout();
    }

    private void OnNetworkStateChanged<T>(T previousValue, T newValue)
    {
        ApplyVisualAndPhysicsState();
    }

    public override void OnGainedOwnership()
    {
        base.OnGainedOwnership();
        if (!IsOwner) return;

        StopOwnershipTimeout();

        if (!isSnapped && transform.parent == null && netTransform != null)
        {
            netTransform.enabled = true;
        }
    }

    public override void OnLostOwnership()
    {
        base.OnLostOwnership();
        if (IsOwner) return;

        StopOwnershipTimeout();

        // Annule la saisie locale de l'ancien propriétaire si un autre joueur reprend la pièce
        if (grabInteractable != null && grabInteractable.isSelected)
        {
            var manager = grabInteractable.interactionManager != null ? grabInteractable.interactionManager : interactionManager;
            if (manager != null)
                manager.CancelInteractableSelection((IXRSelectInteractable)grabInteractable);
        }

        if (!isSnapped && transform.parent == null && netTransform != null)
        {
            netTransform.enabled = true;
        }
    }

    protected override void OnOwnershipChanged(ulong previous, ulong current)
    {
        ApplyVisualAndPhysicsState();
    }

    public void ConfigureOnServer(float scaleMultiplier, bool freeze)
    {
        if (!IsServer) return;

        netScaleMultiplier.Value = scaleMultiplier;
        netIsFrozen.Value = freeze;
        netIsGrabbedOnce.Value = false;
        ApplyVisualAndPhysicsState();
    }

    /// <summary>
    /// Restaure l'échelle d'origine avant parentage si besoin et verrouille l'état contre toute modification ultérieure.
    /// </summary>
    public void MarkAsSnapped()
    {
        isSnapped = true;
        grabbedLocally = true;
        StopOwnershipTimeout();

        if (transform.parent == null)
            transform.localScale = originalScale;

        if (IsServer && IsSpawned && !netIsGrabbedOnce.Value)
        {
            netIsGrabbedOnce.Value = true;
            netIsFrozen.Value = false;
            netScaleMultiplier.Value = 1f;
        }
    }

    private void ApplyVisualAndPhysicsState()
    {
        // Une fois assemblée ou parentée, SnapZone contrôle l'échelle et la physique
        if (isSnapped || transform.parent != null)
            return;

        if (netIsGrabbedOnce.Value || grabbedLocally)
        {
            transform.localScale = originalScale;

            if (rb != null)
            {
                rb.constraints = originalConstraints;
                if (grabInteractable == null || !grabInteractable.isSelected)
                    rb.isKinematic = false;
            }
        }
        else
        {
            transform.localScale = originalScale * netScaleMultiplier.Value;
            if (rb != null && netIsFrozen.Value)
            {
                rb.constraints = RigidbodyConstraints.FreezeAll;
            }
        }
    }

    private void OnLocalGrabbed(SelectEnterEventArgs args)
    {
        if (!IsSpawned || isSnapped || transform.parent != null) return;

        grabbedLocally = true;
        transform.localScale = originalScale;

        if (rb != null)
        {
            rb.constraints = originalConstraints;
        }

        if (!IsOwner || !netIsGrabbedOnce.Value)
        {
            // Coupe temporairement NetworkTransform pendant le transfert d'ownership pour éviter un retour à l'ancienne position
            if (!IsOwner && netTransform != null)
                netTransform.enabled = false;

            RequestGrabServerRpc(NetworkManager.Singleton.LocalClientId);

            if (!IsOwner)
                StartOwnershipTimeout();
        }
    }

    private void OnLocalReleased(SelectExitEventArgs args)
    {
        if (!IsSpawned || isSnapped || transform.parent != null) return;

        if (!grabInteractable.isSelected && !IsOwner && netTransform != null)
        {
            netTransform.enabled = true;
        }
    }

    private void StartOwnershipTimeout()
    {
        StopOwnershipTimeout();
        ownershipTimeoutRoutine = StartCoroutine(OwnershipTimeoutCoroutine());
    }

    private void StopOwnershipTimeout()
    {
        if (ownershipTimeoutRoutine != null)
        {
            StopCoroutine(ownershipTimeoutRoutine);
            ownershipTimeoutRoutine = null;
        }
    }

    private IEnumerator OwnershipTimeoutCoroutine()
    {
        float waitTime = 1.0f;
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.NetworkConfig.NetworkTransport != null)
        {
            float rtt = NetworkManager.Singleton.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId) * 2f;
            if (rtt >= 0.05f && rtt <= 5.0f)
                waitTime = rtt;
        }

        yield return new WaitForSeconds(waitTime);

        if (!IsOwner && !isSnapped && transform.parent == null && netTransform != null)
            netTransform.enabled = true;

        ownershipTimeoutRoutine = null;
    }

    [Rpc(SendTo.Server)]
    private void RequestGrabServerRpc(ulong clientId)
    {
        if (!IsSpawned || isSnapped || transform.parent != null) return;

        if (NetworkObject.OwnerClientId != clientId)
        {
            NetworkObject.ChangeOwnership(clientId);
        }

        if (!netIsGrabbedOnce.Value)
        {
            netIsGrabbedOnce.Value = true;
            netIsFrozen.Value = false;
            netScaleMultiplier.Value = 1f;
        }
    }
}
