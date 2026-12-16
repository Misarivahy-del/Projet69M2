using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class ChangementScene : NetworkBehaviour
{
#if UNITY_EDITOR
    [Header("Glissez la scène cible ici")]
    [SerializeField] private SceneAsset sceneAsset;
#endif

    // On retire HideInInspector temporairement pour que vous puissiez vérifier que le nom est bien rempli !
    [SerializeField] private string sceneName;

    [Header("Configuration")]
    [SerializeField] private string loadingSceneName = "LoadingScreen";

    private string cibleEnCours;
    private bool enTransition = false;

#if UNITY_EDITOR
    private void OnValidate()
    {
        sceneName = sceneAsset != null ? sceneAsset.name : string.Empty;
    }
#endif

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DemandeSceneRPC()
    {
        ChangerScene();
    }

    public void ChangerScene()
    {
        Debug.Log($"[ChangementScene] 1. Demande reçue. IsServer={IsServer}, sceneName='{sceneName}', enTransition={enTransition}");

        if (!IsServer)
        {
            Debug.LogWarning("[ChangementScene] Annulé : appelé par un client (pas le serveur).");
            return;
        }
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("[ChangementScene] Annulé : sceneName est VIDE ! Reglissez la scène dans l'Inspector.");
            return;
        }
        if (enTransition) return;

        enTransition = true;
        cibleEnCours = sceneName;

        // Détache l'objet de son parent éventuel et le rend persistant jusqu'à l'arrivée dans la scène B
        transform.SetParent(null);
        DontDestroyOnLoad(gameObject);

        // Abonnement à l'événement de fin de chargement
        NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetcodeLoadCompleted;

        // Nettoyage des objets spawnés dynamiquement uniquement (on laisse Netcode gérer les objets de scène)
        var spawnedObjects = new List<NetworkObject>(NetworkManager.SpawnManager.SpawnedObjectsList);
        foreach (var netObj in spawnedObjects)
        {
            if (netObj != null && netObj.IsSpawned && !netObj.IsPlayerObject && !netObj.IsSceneObject.GetValueOrDefault())
            {
                netObj.Despawn(true);
            }
        }

        Debug.Log($"[ChangementScene] 2. Chargement de '{loadingSceneName}'...");
        var status = NetworkManager.SceneManager.LoadScene(loadingSceneName, LoadSceneMode.Single);
        Debug.Log($"[ChangementScene] Statut lancement LoadingScreen : {status}");
    }

    private void OnNetcodeLoadCompleted(string loadedSceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        Debug.Log($"[ChangementScene] 3. Scène terminée : '{loadedSceneName}' (Cible attendue : '{cibleEnCours}')");

        if (loadedSceneName == loadingSceneName && IsServer)
        {
            Debug.Log($"[ChangementScene] 4. Lancement de la scène finale '{cibleEnCours}'...");
            var status = NetworkManager.SceneManager.LoadScene(cibleEnCours, LoadSceneMode.Single);
            Debug.Log($"[ChangementScene] Statut lancement Scène B : {status}");
        }
        else if (loadedSceneName == cibleEnCours)
        {
            Debug.Log("[ChangementScene] 5. Arrivée dans la Scène B réussie !");
            NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetcodeLoadCompleted;
            enTransition = false;
            Destroy(gameObject); // Nettoyage de l'ancien déclencheur
        }
    }
}
