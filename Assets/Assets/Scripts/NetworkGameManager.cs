using UnityEngine;
using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine.InputSystem;
using System.Collections;
using Unity.Collections;

public class NetworkGameManager : NetworkBehaviour
{
    [SerializeField] private TMP_InputField playerNameInput;

    //currently connected players and players who have left
    private readonly Dictionary<ulong, PlayerData> connectedPlayers = new();
    private readonly Dictionary<string, PlayerData> savedSessions = new();


    private NetworkManager subscribedManager;
    private string sessionId;


    private readonly NetworkVariable<bool> roundStarted = new(false);
    private readonly NetworkVariable<FixedString128Bytes> roundResult = new();


    public string RoundResult => roundResult.Value.ToString();
    public bool RoundStarted => roundStarted.Value;


    public event Action OnRoundStateChanged;
    public event Action<string> OnKillFeedReceived;


    [SerializeField, Min(10f)] private float roundDuration = 300f;
    [SerializeField, Min(1)] private int scoreLimit = 10;

    private readonly NetworkVariable<double> roundEndTime = new(0d);
    private readonly NetworkVariable<bool> roundFinished = new(false);

    public bool RoundFinished => roundFinished.Value;

    public float RemainingRoundTime
    {
        get
        {
            if (!IsSpawned || !RoundStarted)
                return 0f;

            //use server time so everyone has the same countdown
            return Mathf.Max(0f, (float)(roundEndTime.Value - NetworkManager.ServerTime.Time));
        }
    }

    [SerializeField] private NetworkObject enemyPrefab;
    [SerializeField, Min(0.1f)] private float enemyRespawnDelay = 3f;

    private Coroutine enemyRespawnCoroutine;
    private bool roundCleanupPending;

    private void Awake()
    {
        //will keep the same session id when reconnecting
        sessionId = Guid.NewGuid().ToString();
    }

    private void OnEnable()
    {
        SubscribeToNetworkEvents();
    }

    private void Start()
    {
        //try again in case the network manager wasnt ready in OnEnable
        SubscribeToNetworkEvents();
    }

    public override void OnNetworkSpawn()
    {
        roundStarted.OnValueChanged += OnRoundStartedChanged;
        roundFinished.OnValueChanged += OnRoundStartedChanged;

        if (IsServer)
        {
            roundStarted.Value = false;
            roundFinished.Value = false;
            roundEndTime.Value = 0d;
            roundResult.Value = default;
        }
    }


    private void OnRoundStartedChanged(bool previousValue, bool newValue)
    {
        OnRoundStateChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        roundStarted.OnValueChanged -= OnRoundStartedChanged;
        roundFinished.OnValueChanged -= OnRoundStartedChanged;

        roundCleanupPending = false;

        if (enemyRespawnCoroutine != null)
        {
            StopCoroutine(enemyRespawnCoroutine);
            enemyRespawnCoroutine = null;
        }
    }


    private void OnDisable()
    {
        UnsubscribeFromNetworkEvents();
    }

    private void SubscribeToNetworkEvents()
    {
        NetworkManager manager = NetworkManager.Singleton;

        //avoid subscribing to the same events a second time
        if (manager == null || subscribedManager == manager)
            return;

        UnsubscribeFromNetworkEvents();

        manager.OnClientConnectedCallback += OnPlayerConnected;
        manager.OnClientDisconnectCallback += OnPlayerDisconnected;
        subscribedManager = manager;
    }

    private void UnsubscribeFromNetworkEvents()
    {
        if (subscribedManager == null)
            return;

        subscribedManager.OnClientConnectedCallback -= OnPlayerConnected;
        subscribedManager.OnClientDisconnectCallback -= OnPlayerDisconnected;
        subscribedManager = null;
    }

    private PlayerData GetOrCreatePlayer(ulong clientId)
    {
        if (!connectedPlayers.TryGetValue(clientId, out PlayerData player))
        {
            player = new PlayerData
            {
                PlayerName = $"Player {clientId}"
            };
            connectedPlayers.Add(clientId, player);
        }
        return player;
    }

    private void OnPlayerConnected(ulong clientId)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            return;

        PlayerData player = GetOrCreatePlayer(clientId);

        Debug.Log($"Player {player.PlayerName} registered " +
                  $"Total players: {connectedPlayers.Count}");
    }

    private void OnPlayerDisconnected(ulong clientId)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            return;

        if (!connectedPlayers.TryGetValue(clientId, out PlayerData player))
            return;

        //save their stats before removing them from the connected players
        if (!string.IsNullOrEmpty(player.SessionId))
        {
            savedSessions[player.SessionId] = player;
            Debug.Log($"Saved session for {player.PlayerName}, " +
                      $"Score: {player.Score}");//?
        }

        connectedPlayers.Remove(clientId);
        Debug.Log($"player {player.PlayerName} disconnected. " +
                  $"connected players: {connectedPlayers.Count}");
    }

    public void UpdatePlayerRecord(ulong clientId, string playerName, int score, int kills, int deaths)
    {
        if (!IsSpawned || !IsServer)
            return;

        PlayerData player = GetOrCreatePlayer(clientId);

        player.PlayerName = playerName;
        player.Score = score;
        player.Kills = kills;
        player.Deaths = deaths;

        //round can end early if someone reaches the score limit
        if (RoundStarted && score >= scoreLimit)
        {
            EndRound();
        }
    }

    public void AnnounceKill(FixedString64Bytes killerName, FixedString64Bytes victimName)
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;
        ReceiveKillFeedRpc(killerName, victimName);

    }

    //send the kill message to everyone including host
    [Rpc(SendTo.ClientsAndHost)]
    private void ReceiveKillFeedRpc(FixedString64Bytes killerName, FixedString64Bytes victimName)
    {
        OnKillFeedReceived?.Invoke($"{killerName} eliminated {victimName}");
    }

    public void RegisterPlayerSession(ulong clientId, string newSessionId, string requestedName)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsServer)
            return;

        if (string.IsNullOrWhiteSpace(newSessionId))
        {
            Debug.LogWarning("rejected empty session ID");
            return;
        }

        if (!manager.ConnectedClients.TryGetValue(clientId, out var client))
        {
            return;
        }

        PlayerNetworkData networkData = client.PlayerObject?.GetComponent<PlayerNetworkData>();

        if (networkData == null)
            return;

        PlayerData player = GetOrCreatePlayer(clientId);

        //dont let a connected player switch to another session XX
        if (!string.IsNullOrEmpty(player.SessionId))
        {
            if (player.SessionId == newSessionId)
                return;

            Debug.LogWarning($"Client {clientId} attempted to change sessions");
            return;
        }

        //check that nobody else is already using this session
        foreach (var entry in connectedPlayers)
        {
            if (entry.Key != clientId && entry.Value.SessionId == newSessionId)
            {
                Debug.LogWarning("Session is already active");
                return;//worked
            }
        }

        player.SessionId = newSessionId;

        //returning player give them back theyre previous stats
        if (savedSessions.TryGetValue(newSessionId, out PlayerData savedPlayer))
        {
            player.PlayerName = savedPlayer.PlayerName;
            player.Score = savedPlayer.Score;
            player.Kills = savedPlayer.Kills;
            player.Deaths = savedPlayer.Deaths;

            networkData.RestorePlayerName(player.PlayerName);
            networkData.RestoreScore(player.Score);
            networkData.RestoreStatistics(player.Kills, player.Deaths);

            savedSessions.Remove(newSessionId);
            Debug.Log($"Restored player: {player.PlayerName}");
        }
        else
        {
            // new player, use a default name if they didnt enter one
            player.PlayerName = string.IsNullOrWhiteSpace(requestedName)
                ? $"Player {clientId}"
                : requestedName;

            networkData.RestorePlayerName(player.PlayerName);
            Debug.Log($"Registered new player: {player.PlayerName}");
        }

    }

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        //check if round has run out of time
        if (IsSpawned && IsServer && RoundStarted)
        {
            if (manager.ServerTime.Time >= roundEndTime.Value)
            {
                EndRound();
            }
        }

        if (Keyboard.current == null)
            return;

        //ONLY the host can restart once the round is over
        if (IsSpawned && IsServer && RoundFinished &&
            Keyboard.current.rKey.wasPressedThisFrame)
        {
            ResetRound();
        }

        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (manager.IsClient && !manager.IsHost)
            {
                manager.Shutdown();
            }
        }
    }

    public void StartHost()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || manager.IsListening)
            return;

        if (!manager.StartHost())
        {
            Debug.LogError("failed to start host X");
        }
    }

    public void StartClient()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || manager.IsListening)
            return;

        if (!manager.StartClient())
        {
            Debug.LogError("failed to start client");
        }
    }

    public void StopConnection()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager != null && manager.IsListening)
        {
            manager.Shutdown();
        }
    }

    public string GetPlayerName()
    {
        return playerNameInput != null ? playerNameInput.text : string.Empty;
    }

    public string GetSessionId()
    {
        return sessionId;
    }

    public bool TryGetSavedSession(string requestedSessionId, out PlayerData player)
    {
        if (string.IsNullOrWhiteSpace(requestedSessionId))
        {
            player = null;
            return false;
        }

        return savedSessions.TryGetValue(requestedSessionId, out player);
    }

    //NEWNEWNEW round management

    public void CheckAllPlayersReady()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsServer || !IsSpawned ||
            RoundStarted || RoundFinished)
            return;

        //need at least 2 players to start
        if (manager.ConnectedClients.Count < 2)
            return;

        //wait until everyones ready
        foreach (NetworkClient client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                return;

            PlayerNetworkData player = client.PlayerObject.GetComponent<PlayerNetworkData>();

            if (player == null || !player.IsReady.Value)
                return;
        }

        StartRound();//works
    }

    private void StartRound()
    {
        if (!IsSpawned || !IsServer || RoundStarted || RoundFinished)
            return;

        roundResult.Value = default;

        roundEndTime.Value = NetworkManager.ServerTime.Time + roundDuration;
        roundStarted.Value = true;

        Debug.Log("Round has started peeps :)");
        SpawnEnemy();
    }

    private void EndRound()
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;

        roundResult.Value = new FixedString128Bytes(DetermineRoundResult());
        roundFinished.Value = true;
        roundStarted.Value = false;

        //stops any enemies waiting to respawn
        if (enemyRespawnCoroutine != null)
        {
            StopCoroutine(enemyRespawnCoroutine);
            enemyRespawnCoroutine = null;
        }

        //clean up later so the winning bullet can finish its collision
        roundCleanupPending = true;
        Debug.Log($"round finished guyssssss {RoundResult}");
    }

    private void ResetRound()
    {
        if (!IsSpawned || !IsServer || !RoundFinished)
            return;

        if (roundCleanupPending)
            return;

        //reset players without disconnecting them
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            if (client.PlayerObject.TryGetComponent(out PlayerNetworkData player))
            {
                player.ResetForNewRound();
            }
        }

        foreach (PlayerData player in connectedPlayers.Values)
        {
            player.Score = 0;
            player.Kills = 0;
            player.Deaths = 0;
        }

        //reset disconnected players too so deosnt bring back old scores
        foreach (PlayerData player in savedSessions.Values)
        {
            player.Score = 0;
            player.Kills = 0;
            player.Deaths = 0;
        }

        roundEndTime.Value = 0d;
        roundResult.Value = default;
        roundFinished.Value = false;

        Debug.Log("round reset <3 we waiting for players fam");
    }

    private string DetermineRoundResult()
    {
        int highestScore = -1;
        string winnerName = string.Empty;
        bool isDraw = false;

        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            if (!client.PlayerObject.TryGetComponent(out PlayerNetworkData player))
                continue;

            int score = player.Score.Value;

            if (score > highestScore)
            {
                highestScore = score;
                winnerName = player.PlayerName.Value.ToString();
                isDraw = false;
            }
            else if (score == highestScore)
            {
                isDraw = true;
            }
        }

        if (highestScore < 0)
            return "no winner";

        if (isDraw)
            return $"DRAW!!! Score: {highestScore}";

        return $"{winnerName} wins! Score: {highestScore}";
    }

    // enemy spawning and respawning

    private void SpawnEnemy()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null || !manager.IsServer)
            return;

        if (enemyPrefab == null)
        {
            Debug.LogError("enemy prefabaint been assigned");
            return;
        }

        SpawnManager spawnManager = FindFirstObjectByType<SpawnManager>();

        if (spawnManager == null)
        {
            Debug.LogError("spawnManager not found");
            return;
        }

        Vector3 spawnPosition = spawnManager.GetRandomSpawnPosition();

        NetworkObject enemy = Instantiate(enemyPrefab, spawnPosition, Quaternion.identity);
        enemy.Spawn();
    }

    public void ScheduleEnemyRespawn()
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;

        //dont start another coroutine if ones already running
        if (enemyRespawnCoroutine != null)
            return;
        enemyRespawnCoroutine = StartCoroutine(RespawnEnemyAfterDelay());
    }

    private IEnumerator RespawnEnemyAfterDelay()
    {
        yield return new WaitForSeconds(enemyRespawnDelay);
        enemyRespawnCoroutine = null;

        //round couldve ended while waiting
        if (!IsSpawned || !IsServer || !RoundStarted)
            yield break;
        SpawnEnemy();
    }

    private void LateUpdate()
    {
        if (!IsSpawned || !IsServer || !roundCleanupPending)
            return;

        roundCleanupPending = false;
        CleanupRoundObjects();
    }

    private void CleanupRoundObjects()
    {
        //removes any enemies and bullets left over
        NetworkEnemy[] enemies = FindObjectsByType<NetworkEnemy>(FindObjectsSortMode.None);

        foreach (NetworkEnemy enemy in enemies)
        {
            if (enemy != null && enemy.IsSpawned)
            {
                enemy.NetworkObject.Despawn();
            }
        }

        NetworkProjectile[] projectiles = FindObjectsByType<NetworkProjectile>(FindObjectsSortMode.None);

        foreach (NetworkProjectile projectile in projectiles)
        {
            if (projectile != null && projectile.IsSpawned)
            {
                projectile.NetworkObject.Despawn();
            }
        }
    }
}