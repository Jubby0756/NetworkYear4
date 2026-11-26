using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerNetworkData))]
public class PlayerWeapon : NetworkBehaviour
{
    [SerializeField, Min(0.01f)] private float fireInterval = 0.25f;
    [SerializeField, Min(0f)] private float projectileSpawnOffset = 0.65f;
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private GameObject predictedProjectilePrefab;

    private PlayerNetworkData playerData;
    private NetworkGameManager gameManager;
    private NetworkProjectile projectileComponent;
    private NetworkObject projectileNetworkObject;
    private float nextFireTime;
    private float nextServerFireTime;

    //newww keep track of predicted shots using their ids
    private int nextShotId;
    private readonly Dictionary<int, PredictedProjectile> predictedShots = new();

    private void Awake()
    {
        playerData = GetComponent<PlayerNetworkData>();
    }

    public override void OnNetworkSpawn()
    {
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        nextFireTime = 0f;
        nextShotId = 0;
        nextServerFireTime = 0f;

        if (IsServer)
        {
            ValidateProjectilePrefab();
        }
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner)
            return;

        //no shooting in the lobby or after the round ends
        if (gameManager == null || !gameManager.RoundStarted)
        {
            if (predictedShots.Count > 0)
            {
                ClearPredictedProjectiles();
            }

            return;
        }

        if (!playerData.IsAlive.Value)
            return;

        if (Mouse.current == null)
            return;

        if (!Mouse.current.leftButton.isPressed)
            return;

        //local firing cooldown
        if (Time.time < nextFireTime)
            return;
        nextFireTime = Time.time + fireInterval;

        int shotId = nextShotId++;
        //host doesnt need a predicted bullet
        if (!IsServer)
        {
            SpawnPredictedProjectile(shotId);
        }

        RequestFireRpc(shotId);
    }

    private void ValidateProjectilePrefab()
    {
        projectileComponent = null;
        projectileNetworkObject = null;

        /*if (projectilePrefab == null)
        {
            Debug.LogError("no projectile prefab assigned :((");
            return;
        }
        */

        //check the prefab has everything it needs before firing
        if (!projectilePrefab.TryGetComponent(out projectileComponent))
        {
            Debug.LogError("projectile prefab is missingggg");
        }

        if (!projectilePrefab.TryGetComponent(out projectileNetworkObject))
        {
            Debug.LogError("projectile prefab is missing");
        }
    }

    [Rpc(SendTo.Server)]
    private void RequestFireRpc(int shotId)
    {
        if (!IsSpawned || !IsServer)
            return;

        if (gameManager == null || !gameManager.RoundStarted)
            return;

        if (!playerData.IsAlive.Value)
            return;

        if (projectilePrefab == null ||
            projectileComponent == null ||
            projectileNetworkObject == null)
            return;

        //separate server cooldown so clients cant bypass the fire rate
        if (Time.time < nextServerFireTime)
            return;

        float angle = playerData.FacingAngle.Value;

        if (float.IsNaN(angle) || float.IsInfinity(angle))
            return;

        nextServerFireTime = Time.time + fireInterval;
        SpawnProjectile(angle, shotId);
    }

    private void CalculateProjectileSpawn(float angle, out Vector3 position,
                                          out Quaternion rotation)
    {
        rotation = Quaternion.Euler(0f, 0f, angle);

        //spawn the bullet slightly in front of the player
        position = transform.position + rotation * Vector3.right * projectileSpawnOffset;
    }

    //predicted projectiles (from lab 9)

    private void SpawnPredictedProjectile(int shotId)
    {
        if (predictedProjectilePrefab == null)
            return;

        Camera playerCamera = Camera.main;

        if (playerCamera == null || Mouse.current == null)
            return;

        Vector3 mouseWorldPosition =
            playerCamera.ScreenToWorldPoint(Mouse.current.position.ReadValue());

        Vector2 aimDirection = mouseWorldPosition - transform.position;

        float angle = playerData.FacingAngle.Value;

        //use the current mouse position rather than waiting for the synced angle
        if (aimDirection.sqrMagnitude >= 0.001f)
        {
            angle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;
        }

        CalculateProjectileSpawn(angle, out Vector3 spawnPosition, out Quaternion spawnRotation);

        GameObject predicted = Instantiate(predictedProjectilePrefab, spawnPosition, spawnRotation);

        if (predicted.TryGetComponent(out PredictedProjectile predictedScript))
        {
            //the server bullet uses the same id to find this one later
            predictedShots[shotId] = predictedScript;
            predictedScript.Initialise(this, shotId);
        }
        else
        {
            Destroy(predicted);
        }
    }

    public PredictedProjectile FindPredictedShot(int shotId)
    {
        predictedShots.TryGetValue(shotId, out PredictedProjectile shot);

        return shot;
    }


    public void RemovePredictedShot(int shotId)
    {
        predictedShots.Remove(shotId);
    }

    public override void OnNetworkDespawn()
    {
        ClearPredictedProjectiles();
    }

    //the actual network projectile

    private void SpawnProjectile(float angle, int shotId)
    {
        CalculateProjectileSpawn(angle, out Vector3 spawnPosition, out Quaternion spawnRotation);

        GameObject projectile = Instantiate(projectilePrefab, spawnPosition, spawnRotation);

        NetworkProjectile projectileScript = projectile.GetComponent<NetworkProjectile>();
        NetworkObject networkObject = projectile.GetComponent<NetworkObject>();

        if (projectileScript == null || networkObject == null)
        {
            Debug.LogError("PlayerWeapon: Spawned projectile is missing required components.");

            Destroy(projectile);
            return;
        }

        //assign the shooter and shotid before spawning across the network
        projectileScript.SetShooter(OwnerClientId, shotId);
        networkObject.Spawn();
    }

    private void ClearPredictedProjectiles()
    {
        //remove any local bullets left over from the round or connection
        foreach (PredictedProjectile shot in predictedShots.Values)
        {
            if (shot != null)
            {
                Destroy(shot.gameObject);
            }
        }

        predictedShots.Clear();
    }
}