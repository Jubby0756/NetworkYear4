using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

//    :p

public class PickupSpawner : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //pickup prefab + spawn point
    [SerializeField] private NetworkObject[] pickupPrefabs;
    [SerializeField] private Transform[] pickupSpawnPoints;
    //spawn
    [SerializeField, Min(1)] private int maxActivePickups = 3;
    [SerializeField, Min(0.1f)] private float respawnDelay = 5f;
    //cached manager ref
    private NetworkGameManager gameManager;
    //to track which spawn points are currently occupied
    private readonly Dictionary<Transform, NetworkObject> activePickups = new();
    //reuses collections to reduce memory allocations - WORKS
    private readonly List<Transform> availableSpawnPoints = new();
    private readonly List<NetworkObject> validPickupPrefabs = new();
    //spawn timing + round state
    private float nextSpawnTime;
    private bool roundWasActive;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        CachePickupPrefabs();
    }

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        //only the server manages pickup spawning
        if (manager == null || !manager.IsServer)
        {
            if (roundWasActive || activePickups.Count > 0)
            {
                ResetSpawnerState();
            }
            return;
        }

        bool roundActive = gameManager != null && gameManager.RoundStarted;

        //removes leftover pickups when game ends
        if (!roundActive)
        {
            if (roundWasActive)
            {
                ClearPickups();
                ResetSpawnerState();
            }
            return;
        }
        float currentTime = Time.time;

        //spawns initial pickups when a new game begins
        if (!roundWasActive)
        {
            StartRoundSpawning(currentTime);
            return;
        }

        //checks for collected pickups at controlled intervals
        if (currentTime < nextSpawnTime)
            return;
        nextSpawnTime = currentTime + respawnDelay;
        RemoveInactivePickups();
        if (activePickups.Count < maxActivePickups)
        {
            SpawnPickup();
        }
    }

    #endregion

    #region cache pickup prefabs

    private void CachePickupPrefabs()
    {
        validPickupPrefabs.Clear();
        if (pickupPrefabs == null)
            return;

        //ignores any missing prefab refs
        foreach (NetworkObject prefab in pickupPrefabs)
        {
            if (prefab != null)
            {
                validPickupPrefabs.Add(prefab);
            }
        }

        if (validPickupPrefabs.Count == 0)
        {
            Debug.LogWarning("pickup spawner----> no valid pickup prefabs");
        }
    }

    #endregion

    #region start round spawning

    private void StartRoundSpawning(float currentTime)
    {
        roundWasActive = true;
        //this populates the map with pickups at the beginning of the round
        for (int i = 0; i < maxActivePickups; i++)
        {
            //stop trying if theres are no available spawn points
            if (!SpawnPickup())
                break;
        }
        nextSpawnTime = currentTime + respawnDelay;
    }

    #endregion

    #region sollect available spawn points

    private void CollectAvailableSpawnPoints()
    {
        availableSpawnPoints.Clear();
        if (pickupSpawnPoints == null)
            return;
        //only use spawn points without an active pickup
        foreach (Transform spawnPoint in pickupSpawnPoints)
        {
            if (spawnPoint != null && !activePickups.ContainsKey(spawnPoint))
            {
                availableSpawnPoints.Add(spawnPoint);
            }
        }
    }

    #endregion

    #region spawn pickups

    private bool SpawnPickup()
    {
        //prevents spawning if limits already been reached
        if (validPickupPrefabs.Count == 0 ||
            activePickups.Count >= maxActivePickups)
        {
            return false;
        }

        CollectAvailableSpawnPoints();
        if (availableSpawnPoints.Count == 0)
            return false;

        //randomly selects free spawn point
        Transform selectedSpawnPoint = availableSpawnPoints[Random.Range(0, availableSpawnPoints.Count)];

        //randomly selects from valid pickup types
        NetworkObject selectedPickupPrefab = validPickupPrefabs[Random.Range(0, validPickupPrefabs.Count)];

        NetworkObject pickup = Instantiate(selectedPickupPrefab, selectedSpawnPoint.position, Quaternion.identity);

        //spawns pickup across all clients
        pickup.Spawn();

        //marks this spawn point as taken
        activePickups.Add(selectedSpawnPoint, pickup);
        return true;
    }

    #endregion

    #region removing inactive pickups

    private void RemoveInactivePickups()
    {
        //reuses list to temporarily store the non occupied spawn points
        availableSpawnPoints.Clear();
        foreach (var pickupEntry in activePickups)
        {
            if (pickupEntry.Value == null || !pickupEntry.Value.IsSpawned)
            {
                availableSpawnPoints.Add(pickupEntry.Key);
            }
        }

        //removes entries separately to avoid modifying the dictionary whilst iterating through it
        foreach (Transform spawnPoint in availableSpawnPoints)
        {
            activePickups.Remove(spawnPoint);
        }
        availableSpawnPoints.Clear();
    }

    #endregion

    #region clearing pickups + resetting state

    private void ClearPickups()
    {
        //de spawn any remaining pickups when the game finishes
        foreach (NetworkObject pickup in activePickups.Values)
        {
            if (pickup != null && pickup.IsSpawned)
            {
                pickup.Despawn(true);
            }
        }
    }

    private void ResetSpawnerState()
    {
        activePickups.Clear();
        availableSpawnPoints.Clear();
        roundWasActive = false;
        nextSpawnTime = 0f;
    }

    #endregion
}