using UnityEngine;
using Unity.Netcode;

public class Changementdeposte : NetworkBehaviour
{
    public GameObject posteSuivant;

    public void TeleporterJoueur()
    {
        NetworkObject localPlayerObject = NetworkManager.Singleton.LocalClient.PlayerObject;

        localPlayerObject.transform.position = posteSuivant.transform.position;

    }


}
