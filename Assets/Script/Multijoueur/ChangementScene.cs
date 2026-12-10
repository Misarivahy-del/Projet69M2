using UnityEngine;
using Unity.Netcode;
using UnityEngine.SceneManagement;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class ChangementScene : NetworkBehaviour
{
#if UNITY_EDITOR
    [Header("Glissez la scène ici")]
    [SerializeField] private SceneAsset sceneAsset;
#endif

    // Stocke le nom de la scène pour le build final (invisible dans l'Inspector)
    [SerializeField, HideInInspector] private string sceneName;

#if UNITY_EDITOR
    // S'exécute automatiquement dans l'éditeur dès que vous modifiez un champ dans l'Inspector
    private void OnValidate()
    {
        if (sceneAsset != null)
        {
            sceneName = sceneAsset.name;
        }
        else
        {
            sceneName = string.Empty;
        }
    }
#endif
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void DemandeSceneRPC()
    {
        ChangerScene();
    }

    public void ChangerScene()
    {

        if (!IsServer || string.IsNullOrEmpty(sceneName))
            return;

        var spawnedObjects = new System.Collections.Generic.List<NetworkObject>(NetworkManager.SpawnManager.SpawnedObjectsList);
        foreach (var netObj in spawnedObjects)
        {
            if (netObj != null && netObj.IsSpawned && !netObj.IsPlayerObject)
            {
                netObj.Despawn(true);
            }
        }

        NetworkManager.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
    }

}

