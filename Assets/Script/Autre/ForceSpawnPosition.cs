using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

public class ForceSpawnPosition : MonoBehaviour
{
    public Transform pointDeSpawn;

    private void OnEnable()
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
        {
            NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoaded;
        }
    }

    private void OnDisable()
    {
        if (NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
        {
            NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoaded;
        }
    }

    private void OnNetworkSceneLoaded(string sceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        StartCoroutine(DeplacerApresSync());
    }

    private IEnumerator DeplacerApresSync()
    {
        // Laisse le script du template VR Multiplayer terminer sa propre initialisation
        yield return new WaitForSeconds(0.1f);

        XROrigin xrOrigin = FindFirstObjectByType<XROrigin>();
        if (xrOrigin != null && pointDeSpawn != null)
        {
            // Désactive temporairement le CharacterController s'il existe, car il bloque les téléportations directes
            CharacterController cc = xrOrigin.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            xrOrigin.transform.SetPositionAndRotation(pointDeSpawn.position, pointDeSpawn.rotation);

            if (cc != null) cc.enabled = true;

            Debug.Log($"Joueur déplacé vers {pointDeSpawn.name} à {pointDeSpawn.position}");
        }
    }
}
