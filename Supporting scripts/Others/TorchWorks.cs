using UnityEngine;

[DefaultExecutionOrder(100)]
public class TorchWorks : MonoBehaviour
{
    [Tooltip("Manageable Angle (degrees). The torch stays steady while the camera turns within this angle of it.")]
    [Range(0f, 90f)]
    public float MAngle = 15f;

    Quaternion restLocalRotation;
    Quaternion heldRotation;     

    void Start()
    {
        restLocalRotation = transform.localRotation;
        heldRotation = transform.rotation;
    }

    void LateUpdate()
    {

        Quaternion target = transform.parent.rotation * restLocalRotation;

        if (Quaternion.Angle(heldRotation, target) > MAngle)
        {
            heldRotation = Quaternion.RotateTowards(target, heldRotation, MAngle);
        }

        transform.rotation = heldRotation;
    }
}