using UnityEngine;
using Unity.XR.CoreUtils;

public class Changementdeposte : MonoBehaviour
{
    public GameObject posteSuivant;

    public void TeleporterJoueur()
    {
        if (posteSuivant == null)
        {
            Debug.LogError($"[Changementdeposte] 'posteSuivant' n'est pas assigné sur {gameObject.name} !");
            return;
        }

        XROrigin xrOrigin = FindFirstObjectByType<XROrigin>();
        if (xrOrigin == null)
        {
            Debug.LogError("[Changementdeposte] Aucun XROrigin trouvé dans la scène !");
            return;
        }

        // Désactiver le CharacterController le temps du déplacement pour ne pas être bloqué par la physique
        CharacterController cc = xrOrigin.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        xrOrigin.transform.position = posteSuivant.transform.position;

        if (cc != null) cc.enabled = true;
    }
}
