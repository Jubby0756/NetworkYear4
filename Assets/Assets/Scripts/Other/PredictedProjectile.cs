using UnityEngine;
//   :P

public class PredictedProjectile : MonoBehaviour
{
    //////// class member declarations ///////// 

    #region private fields

    //projectile
    [SerializeField, Min(0f)] private float moveSpeed = 10f;
    [SerializeField, Min(0.1f)] private float lifetime = 3f;
    //reconciliation
    [SerializeField, Min(0.1f)] private float correctionSpeed = 15f;
    [SerializeField, Min(0.1f)] private float snapDistance = 3f;
    //projectiles state
    private float despawnTime;
    private PlayerWeapon ownerWeapon;
    private int shotId;
    //reconciliation state
    private Transform authoritativeTarget;
    private bool isMatched;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Update()
    {
        //follow the authoritative projectile once its matched
        if (isMatched)
        {
            if (authoritativeTarget == null)
            {
                Destroy(gameObject);
                return;
            }
            ApplyVisualCorrection();
            return;
        }

        //predict movement BEFORE receiving server confirmation
        transform.position += transform.right * moveSpeed * Time.deltaTime;
        //cleanup predictions that never received confirmation
        if (Time.time >= despawnTime)
        {
            Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        //remove projectile from the owners prediction registry
        if (ownerWeapon != null)
        {
            ownerWeapon.RemovePredictedShot(shotId);
        }
    }

    #endregion

    #region projectile initialization

    public void Initialise(PlayerWeapon weapon, int id, WeaponData weaponData)
    {
        //storess the ref and unique shot id
        ownerWeapon = weapon;
        shotId = id;
        //applies the selected weapons projectile stats
        if (weaponData != null)
        {
            moveSpeed = weaponData.ProjectileSpeed;
            lifetime = weaponData.ProjectileLifetime;
        }
        //calculates the predictions expiry time
        despawnTime = Time.time + lifetime;
    }

    #endregion

    #region projectile reconcilliation

    public void SetAuthoritativeTarget(Transform target)
    {
        if (target == null)
            return;
        //matches the locals prediction with the servers projectile
        authoritativeTarget = target;
        isMatched = true;
    }

    private void ApplyVisualCorrection()
    {
        Vector3 targetPosition = authoritativeTarget.position;
        //uses ^2 distance to avoid any square root calculations
        float distanceSquared = (transform.position - targetPosition).sqrMagnitude;
        //immediately correct large positional discrepancies
        if (distanceSquared > snapDistance * snapDistance)
        {
            transform.SetPositionAndRotation(targetPosition, authoritativeTarget.rotation);
            return;
        }

        //calculates a frame rate independency smoothing factor
        float smoothAmount = 1f - Mathf.Exp(-correctionSpeed * Time.deltaTime);
        //corrects the predicted pso
        transform.position = Vector3.Lerp(transform.position, targetPosition, smoothAmount);

        //will smoothly correct the predicted rotation
        transform.rotation = Quaternion.Slerp(transform.rotation, authoritativeTarget.rotation, smoothAmount);
    }

    #endregion

    #region projectile despawn for cleanup

    public void ConfirmServerDespawn()
    {
        //removes locals prediction following server de spawn
        Destroy(gameObject);
    }

    #endregion
}
