using UnityEngine;

public class PredictedProjectile : MonoBehaviour
{
    //for the projectile
    [SerializeField, Min(0f)] private float moveSpeed = 10f;
    [SerializeField, Min(0.1f)] private float lifetime = 3f;
    //visuals correction
    [SerializeField, Min(0f)] private float correctionSpeed = 5f;
    [SerializeField, Min(0f)] private float compensationTime = 0.5f;

    private float despawnTime;
    private PlayerWeapon ownerWeapon;
    private int shotId;
    private Transform authoritativeTarget;

    public void Initialise(PlayerWeapon weapon, int id)
    {
        ownerWeapon = weapon;
        shotId = id;
    }

    public void SetAuthoritativeTarget(Transform target)
    {
        authoritativeTarget = target;
    }

    public void ConfirmServerDespawn()
    {
        Destroy(gameObject);
    }

    private void Start()
    {
        despawnTime = Time.time + lifetime;
    }

    private void Update()
    {
        //move the bullet locally without waiting for server
        transform.position += transform.right * moveSpeed * Time.deltaTime;

        ApplyVisualCorrection();

        if (Time.time >= despawnTime)
        {
            Destroy(gameObject);
        }
    }

    private void ApplyVisualCorrection()
    {
        //server bullet hasnt been matched yet XX
        if (authoritativeTarget == null)
            return;

        //estimate where the server bullet should be using the compensation time
        Vector3 compensatedPosition = authoritativeTarget.position +
            authoritativeTarget.right * moveSpeed * compensationTime;

        float alpha = Mathf.Clamp01(correctionSpeed * Time.deltaTime);

        //smooth out the correction rather than snapping to the position
        transform.position = Vector3.Lerp(transform.position, compensatedPosition, alpha);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerNetworkData player = other.GetComponentInParent<PlayerNetworkData>();

        if (player == null)
            return;

        //ignore our own player and anyone already dead
        if (player.IsOwner)
            return;

        if (!player.IsAlive.Value)
            return;

        //visual only, actual damage is handled by the server bullet
        Destroy(gameObject);

    }

    private void OnDestroy()
    {
        //remove reference from weapons dictionary
        if (ownerWeapon != null)
        {
            ownerWeapon.RemovePredictedShot(shotId);
        }
    }

}