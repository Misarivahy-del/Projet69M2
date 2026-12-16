using UnityEngine;

public class FaceCameraOnStart : MonoBehaviour
{
    public float distance = 2.5f;

    void Start()
    {
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            Vector3 forward = mainCam.transform.forward;
            forward.y = 0;
            forward.Normalize();

            transform.position = mainCam.transform.position + forward * distance;
            transform.rotation = Quaternion.LookRotation(forward);
        }
    }
}
