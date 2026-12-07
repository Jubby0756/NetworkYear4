using UnityEngine;
using System.Collections.Generic;
//            (~o~)

public class SpawnManager : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //spawn point refs
    [SerializeField] private Transform[] spawnPoints;
    //cached list of valid spawn points
    private readonly List<Transform> validSpawnPoints = new();

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        CacheSpawnPoints();
    }

    #endregion

    #region cache spawn points

    private void CacheSpawnPoints()
    {
        validSpawnPoints.Clear();
        if (spawnPoints == null)
        {
            Debug.LogWarning("spawn manager---> no spawn points configured :((");
            return;
        }

        //cache valid spawn points so it doesnt check the whole array every spawn
        foreach (Transform spawnPoint in spawnPoints)
        {
            if (spawnPoint != null)
            {
                validSpawnPoints.Add(spawnPoint);
            }
        }

        if (validSpawnPoints.Count == 0)
        {
            Debug.LogWarning("spawn manager---> no valid spawn points");
        }
    }

    #endregion

    #region get random spawn position

    public Vector3 GetRandomSpawnPosition()
    {
        //fallback to world origin if theres nowhere to spawn
        if (validSpawnPoints.Count == 0)
        {
            return Vector3.zero;
        }

        int randomIndex = Random.Range(0, validSpawnPoints.Count);
        Transform selectedSpawnPoint = validSpawnPoints[randomIndex];

        //spawn points coukd have been destroyed since caching ?
        if (selectedSpawnPoint == null)
        {
            //rebuild the cache + check if any valid points remain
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

    #endregion
}