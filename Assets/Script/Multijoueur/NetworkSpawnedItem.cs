using Unity.Netcode;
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
    private bool grabbedLocally = false;
    private bool isSnapped = false;

    private NetworkVariable<float> netScaleMultiplier = new NetworkVariable<float>(1f);
    private NetworkVariable<bool> netIsFrozen = new NetworkVariable<bool>(false);
    private NetworkVariable<bool> netIsGrabbedOnce = new NetworkVariable<bool>(false);

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabInteractable = GetComponent<XRGrabInteractable>();

        // Empêche XRGrabInteractable de mémoriser et réappliquer l'échelle réduite du spawner
        grabInteractable.trackScale = false;

        originalScale = transform.localScale;
        if (rb != null)
            originalConstraints = rb.constraints;
    }

    public override void OnNetworkSpawn()
    {
        netScaleMultiplier.OnValueChanged += (_, _) => ApplyVisualAndPhysicsState();
        netIsFrozen.OnValueChanged += (_, _) => ApplyVisualAndPhysicsState();
        netIsGrabbedOnce.OnValueChanged += (_, _) => ApplyVisualAndPhysicsState();

        ApplyVisualAndPhysicsState();

        grabInteractable.selectEntered.AddListener(OnLocalGrabbed);
    }

    public override void OnNetworkDespawn()
    {
        grabInteractable.selectEntered.RemoveListener(OnLocalGrabbed);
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
            rb.isKinematic = false;
        }

        if (!netIsGrabbedOnce.Value)
        {
            RequestGrabServerRpc(NetworkManager.Singleton.LocalClientId);
        }
    }

    [Rpc(SendTo.Server)]
    private void RequestGrabServerRpc(ulong clientId)
    {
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
