using UnityEngine;
using System.Collections.Generic;


public class SpawnManager : MonoBehaviour
{
    [SerializeField] private Transform[] spawnPoints;
    private readonly List<Transform> validSpawnPoints = new();




    private void Awake()
    {
        CacheSpawnPoints();
    }

    private void CacheSpawnPoints()
    {
        validSpawnPoints.Clear();

        if (spawnPoints == null)
        {
            Debug.LogWarning("spawn manager-> no spawn points configured XXX");
            return;
        }

        //cache valid spawn points so it wont have to check the whole array every time
        foreach (Transform spawnPoint in spawnPoints)
        {
            if (spawnPoint != null)
            {
                validSpawnPoints.Add(spawnPoint);
            }
        }

        /*
        if (validSpawnPoints.Count == 0)
        {
            Debug.LogWarning("spawn manager ------> NO VALID SPAWN POINTS");
        }
        */
    }

    public Vector3 GetRandomSpawnPosition()
    {
        //fall back to world origin if theres nowhere to spawn
        if (validSpawnPoints.Count == 0)
        {
            return Vector3.zero;
        }

        int randomIndex = Random.Range(0, validSpawnPoints.Count);
        Transform selectedSpawnPoint = validSpawnPoints[randomIndex];

        //a spawn point might have been destroyed since i cached it
        if (selectedSpawnPoint == null)
        {
            CacheSpawnPoints();

            if (validSpawnPoints.Count == 0)
            {
                return Vector3.zero;
            }

            randomIndex = Random.Range(0, validSpawnPoints.Count);
            selectedSpawnPoint = validSpawnPoints[randomIndex];
        }

        return selectedSpawnPoint.position;
    }
}