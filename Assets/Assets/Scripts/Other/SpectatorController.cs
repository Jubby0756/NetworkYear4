using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
using System.Collections.Generic;
//      :D

[RequireComponent(typeof(PlayerNetworkData))]
public class SpectatorController : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //spectator
    [SerializeField, Min(0.1f)] private float targetRefreshInterval = 0.25f;
    //cached refs
    private PlayerNetworkData playerData;
    private PlayerNetworkData spectatedPlayer;
    private CameraFollow cameraFollow;
    private NetworkGameManager gameManager;
    //reuse list instead of creating a new one every single refresh
    private readonly List<PlayerNetworkData> availableTargets = new(4);
    //spectator state
    private float nextTargetRefreshTime;
    private bool isSpectating;

    #endregion

    #region public fields

    public bool IsSpectating => isSpectating;
    public PlayerNetworkData SpectatedPlayer => spectatedPlayer;

    #endregion

    #region private bool

    //only eliminated players can spectate peeps
    private bool ShouldSpectate =>
                                playerData != null &&
                                playerData.IsEliminated &&
                                !playerData.IsAlive.Value &&
                                gameManager != null &&
                                gameManager.RoundStarted;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        playerData = GetComponent<PlayerNetworkData>();
    }

    private void Update()
    {
        //spectator controls are only needed by local player
        if (!IsSpawned || !IsOwner || cameraFollow == null)
            return;

        if (!ShouldSpectate)
        {
            if (isSpectating)
            {
                StopSpectating();
            }
            return;
        }
        float currentTime = Time.unscaledTime;

        if (!isSpectating)
        {
            StartSpectating(currentTime);
        }

        //refresh targets at set intervals instead of everyframe
        if (currentTime >= nextTargetRefreshTime)
        {
            nextTargetRefreshTime = currentTime + targetRefreshInterval;
            RefreshTargets();
            //switch targets if current player aint no longer valid
            if (!IsValidTarget(spectatedPlayer))
            {
                SelectTarget(1);
            }
        }
        HandleSpectatorInput();
    }

    #endregion

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        //only the owner needs access to my local camera
        if (!IsOwner)
            return;

        cameraFollow = FindFirstObjectByType<CameraFollow>();
        gameManager = FindFirstObjectByType<NetworkGameManager>();

        if (cameraFollow != null)
        {
            cameraFollow.SetTarget(transform);
        }
    }

    public override void OnNetworkDespawn()
    {
        if (!IsOwner)
            return;

        ClearSpectatorState();
        //removes camera target when disconnecting
        if (cameraFollow != null)
        {
            cameraFollow.SetTarget(null);
        }
        cameraFollow = null;
        gameManager = null;
    }

    #endregion

    #region spectator state

    private void StartSpectating(float currentTime)
    {
        isSpectating = true;
        RefreshTargets();
        SelectTarget(1);
        //prevents refreshing the list twice on the sameframe
        nextTargetRefreshTime = currentTime + targetRefreshInterval;
    }

    private void StopSpectating()
    {
        ClearSpectatorState();
        //returns the cameras control to the local player
        cameraFollow.SetTarget(transform);
    }

    private void ClearSpectatorState()
    {
        isSpectating = false;
        spectatedPlayer = null;
        nextTargetRefreshTime = 0f;
        availableTargets.Clear();
    }

    #endregion

    #region handle spectator input

    private void HandleSpectatorInput()
    {
        //zont switch targets whilst typing in chat
        if (ChatUI.IsTyping)
            return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;
        if (keyboard.rightArrowKey.wasPressedThisFrame)
        {
            RefreshTargets();
            SelectTarget(1);
        }
        else if (keyboard.leftArrowKey.wasPressedThisFrame)
        {
            RefreshTargets();
            SelectTarget(-1);
        }
    }

    #endregion

    #region tergets

    private void RefreshTargets()
    {
        availableTargets.Clear();
        if (NetworkManager == null || NetworkManager.SpawnManager == null)
            return;

        //uses netcodes existing collection INSTEAD of searching the scene
        foreach (NetworkObject networkObject in NetworkManager.SpawnManager.SpawnedObjectsList)
        {
            if (networkObject == null || !networkObject.IsSpawned || !networkObject.IsPlayerObject)
            {
                continue;
            }

            //only add players that are still alive
            if (networkObject.TryGetComponent(out PlayerNetworkData potentialTarget) &&
                IsValidTarget(potentialTarget))
            {
                availableTargets.Add(potentialTarget);
            }
        }
        //consistent target order based on the client id
        availableTargets.Sort(CompareTargets);
    }

    private static int CompareTargets(PlayerNetworkData a, PlayerNetworkData b)
    {
        return a.OwnerClientId.CompareTo(b.OwnerClientId);
    }

    private bool IsValidTarget(PlayerNetworkData potentialTarget)
    {
        //makes it so u cant spectate yourself or eliminated players
        return potentialTarget != null &&
               potentialTarget != playerData &&
               potentialTarget.IsSpawned &&
               potentialTarget.IsAlive.Value &&
               !potentialTarget.IsEliminated;
    }

    #endregion

    #region select target

    private void SelectTarget(int direction)
    {
        //checks for no remaining players available to spectate
        if (availableTargets.Count == 0)
        {
            spectatedPlayer = null;
            cameraFollow.SetTarget(null);
            return;
        }
        int currentIndex = availableTargets.IndexOf(spectatedPlayer);

        //wrap around when reaching end of the list
        int nextIndex = currentIndex < 0 ? 0 : (currentIndex + direction + availableTargets.Count) % availableTargets.Count;
        PlayerNetworkData nextTarget = availableTargets[nextIndex];

        //avoids switching camera if the target hasnt changed
        if (spectatedPlayer == nextTarget)
            return;
        spectatedPlayer = nextTarget;
        cameraFollow.SetTarget(spectatedPlayer.transform);
    }

    #endregion
}