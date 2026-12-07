using UnityEngine;
//          (@o@)

public class CameraFollow : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //camera
    [SerializeField, Min(0.01f)] private float followSpeed = 5f;
    //target
    private Transform target;

    #endregion




    ////////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void LateUpdate()
    {
        if (target == null)
            return;
        Vector3 targetPosition = GetTargetPosition();

        //keeps camera smoothing consistent at dif fps
        float smoothAmount = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, targetPosition, smoothAmount);
    }

    #endregion

    #region set + get target

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        if (target == null)
            return;
        //snaps straight to the player when they spawn :p
        SnapToTarget();
    }

    private Vector3 GetTargetPosition()
    {
        //gets the players pos once instead of accessing it twice
        Vector3 targetPosition = target.position;
        //follow the players x + y but keep the cameras z
        targetPosition.z = transform.position.z;
        return targetPosition;
    }

    #endregion

    #region snap to target

    private void SnapToTarget()
    {
        transform.position = GetTargetPosition();
    }

    #endregion
}