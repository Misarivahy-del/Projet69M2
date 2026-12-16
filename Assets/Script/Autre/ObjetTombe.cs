using UnityEngine;

public class ObjetTombe : MonoBehaviour
{
    private GameObject GoManipule;
    public GameObject[] GoSuface;
    private Vector3 PosDepart;
    private Quaternion AngDepart;
    void Start()
    {
        GoManipule = gameObject;
        PosDepart = GoManipule.transform.position;
        AngDepart = GoManipule.transform.rotation;
    }
    //picnic douille c'est toi l'andouille
    void OnCollisionEnter(Collision other)
    {
        bool touche =false;
        foreach(GameObject surface in GoSuface)
        {
            if (other.gameObject == surface) { 
                touche = true;
                Debug.Log("touche table");
            }
        }

        if (touche != true) {
            GoManipule.GetComponent<Rigidbody>().linearVelocity = new Vector3(0, 0, 0);
            GoManipule.GetComponent<Rigidbody>().angularVelocity = new Vector3(0, 0, 0);
            GoManipule.transform.position = PosDepart;
            GoManipule.transform.rotation = AngDepart;
        }
    }

}