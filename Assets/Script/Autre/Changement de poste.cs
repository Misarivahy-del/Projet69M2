using UnityEngine;

public class Changementdeposte : MonoBehaviour
{
    public GameObject posteSuivant;

    public void TeleporterJoueur()
    {
        GameObject joueur = PlayerController.JoueurLocal;

        joueur.transform.position = posteSuivant.transform.position;

    }


}
