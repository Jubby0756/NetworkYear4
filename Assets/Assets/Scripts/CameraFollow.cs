using UnityEngine;

public class CameraFollow : MonoBehaviour
{
    [SerializeField, Min(0.01f)]
    private float followSpeed = 5f;
    private Transform target;

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;

        if (target == null)
            return;
        //snap straight to the player when they spawn :p
        SnapToTarget();
    }

    private void LateUpdate()
    {
        if (target == null)
            return;

        Vector3 targetPosition = GetTargetPosition();

        //keeps the camera smoothing consistent at different fps
        float smoothingFactor = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);

        transform.position = Vector3.Lerp(transform.position, targetPosition, smoothingFactor);
    }

    private Vector3 GetTargetPosition()
    {
        //follow the players x+y but keep the cameras z
        return new Vector3(target.position.x, target.position.y, transform.position.z);
    }

    private void SnapToTarget()
    {
        transform.position = GetTargetPosition();
    }
}