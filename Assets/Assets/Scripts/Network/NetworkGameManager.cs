using UnityEngine;
using Unity.Netcode;
using TMPro;
using System.Collections.Generic;
using System;
using Unity.Collections;
using UnityEngine.InputSystem;
using System.Text;
using UnityEngine.UI;

//this script manages the multiplayer game session
//it includes connections, reconnections, round progression, chat and enemyspawning
//the gameplay decisions are handled by the server to keep the game state consistent across connected clientss
// (^o^)/

public class NetworkGameManager : NetworkBehaviour
{
    #region fields and properties

    /////////////////// basic networking ///////////////////////

    [SerializeField] private TMP_InputField playerNameInput;
    private NetworkManager subscribedManager;
    private string localPlayerName = string.Empty;
    private const int MaxPlayerNameBytes = 24;

    //relay + connection ui refs
    [SerializeField] private RelayManager relayManager;
    [SerializeField] private TMP_InputField joinCodeInput;
    [SerializeField] private Button hostButton;
    [SerializeField] private Button joinButton;
    private bool isConnecting;
    private bool localConnectionEstablished;
    private bool manualDisconnect;


    ///////////////////// player sessions ///////////////////

    //separate active connections from disconnected session
    //the client IDs can change when reconnecting (to be persistent),the session IDs is used to restore player statistics
    private readonly Dictionary<ulong, PlayerData> connectedPlayers = new();
    private readonly Dictionary<string, PlayerData> savedSessions = new();
    private string sessionId;
    private const int MaxSavedSessions = 32;
    //tracks the oldest saved session so itll be removed when the session storage limit is reached
    private readonly LinkedList<string> savedSessionOrder = new();


    ////////////////////// round settings //////////////////////

    [SerializeField, Min(10f)] private float roundDuration = 300f;
    [SerializeField, Min(1)] private int scoreLimit = 10;
    [SerializeField, Min(1f)] private float countdownDuration = 5f;
    [SerializeField, Min(2)] private int minimumPlayers = 2;
    private bool roundCleanupPending;



    ///////////////// networked round state ///////////////////

    private readonly NetworkVariable<RoundState> roundState = new(RoundState.Waiting);
    private readonly NetworkVariable<FixedString128Bytes> roundResult = new();
    public string RoundResult => roundResult.Value.ToString();
    public RoundState CurrentRoundState => roundState.Value;
    public bool RoundStarted => CurrentRoundState == RoundState.Playing;
    public bool RoundFinished => CurrentRoundState == RoundState.Finished;
    public bool RoundCountingDown => CurrentRoundState == RoundState.Countdown;
    public event Action OnRoundStateChanged;


    ////////////////  timers //////////////////

    //synchronise the countdown end timestamp so not sending a new countdown value every frame
    private readonly NetworkVariable<double> countdownEndTime = new(0d);
    //client player calculate the remaining duration using server time minimising the need for continuous timer updates
    private readonly NetworkVariable<double> roundEndTime = new(0d);

    public float RemainingRoundTime
    {
        get
        {
            if (!IsSpawned || !RoundStarted)
                return 0f;
            //uses server time so all players have same countdown
            return Mathf.Max(0f, (float)(
                roundEndTime.Value - NetworkManager.ServerTime.Time));
        }
    }

    public float RemainingCountdownTime
    {
        get
        {
            if (!IsSpawned || !RoundCountingDown)
                return 0f;
            return Mathf.Max(0f, (float)(
                countdownEndTime.Value - NetworkManager.ServerTime.Time));
        }
    }


    /////////////////////// enemy spawning //////////////////////

    [SerializeField] private NetworkObject[] enemyPrefabs;
    [SerializeField, Min(0.1f)] private float enemyRespawnDelay = 3f;
    [SerializeField, Min(1)] private int maxActiveEnemies = 3;
    private SpawnManager spawnManager;
    private int activeEnemyCount;
    private float nextEnemySpawnTime;


    ///////////////////// killfeed and notifications ////////////////////

    public event Action<string> OnKillFeedReceived;
    public event Action<string, NotificationType> OnNotificationReceived;



    //////////////////// player visual ////////////////

    private int selectedBodyIndex;
    private int selectedFaceIndex;
    public int SelectedBodyIndex => selectedBodyIndex;
    public int SelectedFaceIndex => selectedFaceIndex;


    //////////////// chat box ///////////////////

    [SerializeField, Min(0.1f)] private float chatMessageInterval = 0.75f;
    private const int MaxChatMessageLength = 100;
    //stores when each player allowed to send a message next
    private readonly Dictionary<ulong, double> nextAllowedChatTime = new();
    public event Action<string, string> OnChatMessageReceived;

    #endregion

    #region network lifecycle

    /////////////// initialization /////////////

    private void Awake()
    {
        //will keep the same session id when reconecting
        sessionId = Guid.NewGuid().ToString();
    }
    private void OnEnable()
    {
        SubscribeToNetworkEvents();
    }
    private void Start()
    {
        //trys again in case network manager wasnt ready
        SubscribeToNetworkEvents();
    }



    //////////////// subscribing to network events //////////////////

    private void SubscribeToNetworkEvents()
    {
        NetworkManager manager = NetworkManager.Singleton;
        //avoid subscribing to same events a 2nd time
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



    //////////////////// networks initialization ////////////////////

    public override void OnNetworkSpawn()
    {
        roundState.OnValueChanged += HandleRoundStateChanged;

        if (IsServer)
        {
            //previously searched scene whenever enemys spawned caching to avoid repeated scene searches
            //https://docs.unity3d.com/6000.2/Documentation/ScriptReference/Object.FindFirstObjectByType.html 
            //  --O-O--
            spawnManager = FindFirstObjectByType<SpawnManager>();
            //initialize the round state and the timers on the server
            roundState.Value = RoundState.Waiting;
            countdownEndTime.Value = 0d;
            roundEndTime.Value = 0d;
            roundResult.Value = default;
        }
    }


    ////////////////// network state changes ///////////////////

    private void HandleRoundStateChanged(
        RoundState previousState, RoundState newState)
    {
        //notifies subscribed systems when the round state is changed
        OnRoundStateChanged?.Invoke();
    }


    /////////////// network cleanup /////////////////

    public override void OnNetworkDespawn()
    {
        roundState.OnValueChanged -= HandleRoundStateChanged;
        roundCleanupPending = false;
        activeEnemyCount = 0;
        nextEnemySpawnTime = 0f;
        //clears records when the entire network session ends, individual disconnects are handled separately so this means the players are still able to reconnect during an active game
        connectedPlayers.Clear();
        savedSessions.Clear();
        savedSessionOrder.Clear();
        nextAllowedChatTime.Clear();
        spawnManager = null;
    }
    private void OnDisable()
    {
        UnsubscribeFromNetworkEvents();
    }

    #endregion

    #region player connection management

    /////////// get or create player ///////////////

    private PlayerData GetOrCreatePlayer(ulong clientId)
    {
        //only creates new record if the client has not already registered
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


    ////////////// player connected /////////////////

    private void OnPlayerConnected(ulong clientId)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null)
            return;

        //confirm when the local player has successfully connected
        if (clientId == manager.LocalClientId)
        {
            localConnectionEstablished = true;
            SetConnectionPending(false);
            relayManager?.SetStatus(string.Empty);
        }

        //only the server manages connected player records
        if (!manager.IsServer)
            return;

        PlayerData player = GetOrCreatePlayer(clientId);

        Debug.Log($"player {player.PlayerName} registered ;) " +  $"total players --> {connectedPlayers.Count}");
    }


    //////////////////// updating the players record ////////////////////

    public void UpdatePlayerRecord(ulong clientId, string playerName, int score, int kills, int deaths)
    {
        if (!IsSpawned || !IsServer)
            return;
        PlayerData player = GetOrCreatePlayer(clientId);
        player.PlayerName = playerName;
        player.Score = score;
        player.Kills = kills;
        player.Deaths = deaths;
        //round can end early if someone reaches the score limit set
        if (RoundStarted && score >= scoreLimit)
        {
            EndRound();
        }
    }



    /////////////// player disconnected //////////////

    private void OnPlayerDisconnected(ulong clientId)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        //handle local disconnections + failed connection attempts
        if (clientId == manager.LocalClientId)
        {
            if (manualDisconnect)
            {
                relayManager?.SetStatus(string.Empty);
            }
            else if (localConnectionEstablished)
            {
                relayManager?.SetStatus(
                    "disconnected from the game");
            }
            else
            {
                relayManager?.SetStatus(
                    "unable to connect, please try again");
            }

            localConnectionEstablished = false;
            manualDisconnect = false;

            SetConnectionPending(false);
        }

        //only the server manages player session records
        if (!manager.IsServer)
            return;

        if (!connectedPlayers.TryGetValue(clientId, out PlayerData player))
            return;

        //saves the stats before removing them from connected players
        if (!string.IsNullOrEmpty(player.SessionId))
        {
            SaveDisconnectedSession(player);

            Debug.Log($"Saved session for {player.PlayerName}, " +
                $"Score: {player.Score}");
        }

        connectedPlayers.Remove(clientId);

        Debug.Log($"player {player.PlayerName} has disconnected :(" +
            $"connected players --> {connectedPlayers.Count}");

        //remove chat cooldown as the player isnt connected now
        nextAllowedChatTime.Remove(clientId);

        if (IsSpawned && IsServer && !manager.ShutdownInProgress)
        {
            ReceiveNotificationRpc(
                new FixedString64Bytes(player.PlayerName),
                NotificationType.Disconnected);

            //someone disconnecting might leave all remaining players ready?
            CheckAllPlayersReady();
        }
    }



    /////////// saving disconnected sessions //////////

    private void SaveDisconnectedSession(PlayerData player)
    {
        if (string.IsNullOrEmpty(player.SessionId))
            return;

        //move returning sessions to end of the list
        savedSessionOrder.Remove(player.SessionId);
        savedSessions[player.SessionId] = player;
        savedSessionOrder.AddLast(player.SessionId);

        //prevent session records from growing continuously WHILE the host remains online
        while (savedSessions.Count > MaxSavedSessions)
        {
            string oldestSessionId = savedSessionOrder.First.Value;
            savedSessions.Remove(oldestSessionId);
            savedSessionOrder.RemoveFirst();
        }
    }

    #endregion

    #region chat and notifications

    ///////////////// killfeed ////////////

    public void AnnounceKill(FixedString64Bytes killerName, FixedString64Bytes victimName)
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;
        ReceiveKillFeedRpc(killerName, victimName);
    }

    //only the server can broadcast forsure kills + prevents clients from creating fake kill notifications
    //https://docs-multiplayer.unity3d.com/netcode/current/advanced-topics/message-system/rpc/
    // --O-O--

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void ReceiveKillFeedRpc(FixedString64Bytes killerName, FixedString64Bytes victimName)
    {
        OnKillFeedReceived?.Invoke(
            $"{killerName} eliminated {victimName}");
    }


    ////////////// notifications //////////////

    //broadcasts connection+reconnection notifications from the server to all  of the connected players
    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]

    private void ReceiveNotificationRpc(FixedString64Bytes playerName,NotificationType notificationType)
    {
        OnNotificationReceived?.Invoke(playerName.ToString(), notificationType);
    }


    ////////////////// send chat messages ////////////

    public void SendChatMessage(string message)
    {
        if (!IsSpawned || !IsClient)
            return;

        //validates locally before sending unneeded network requests
        if (string.IsNullOrWhiteSpace(message))
            return;
        message = message.Trim();

        if (message.Length > MaxChatMessageLength)
            return;
        RequestChatMessageRpc(new FixedString512Bytes(message));
    }



    //////////////// requests chatmessagesRPC /////////////////

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]

    private void RequestChatMessageRpc(FixedString512Bytes message, RpcParams rpcParams = default)
    {
        if (!IsSpawned || !IsServer)
            return;
        //retrieves actual sender from the RPC parameters rather than just trusting a client supplied identity
        ulong senderClientId = rpcParams.Receive.SenderClientId;

        if (!connectedPlayers.TryGetValue(senderClientId, out PlayerData player))
            return;
        double serverTime = NetworkManager.ServerTime.Time;

        //rejects messages sent too quickly before performing string conversions + sanitization
        if (nextAllowedChatTime.TryGetValue(senderClientId, out double nextChatTime) && serverTime < nextChatTime)
            return;

        //removes any line breaks to prevent disruption to the chats visuals
        string cleanMessage = message.ToString()
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();

        //validates once again on the server as the client checks can be bypassed
        if (string.IsNullOrWhiteSpace(cleanMessage) || cleanMessage.Length > MaxChatMessageLength)
            return;

        //records when this client can next send a message
        nextAllowedChatTime[senderClientId] = serverTime + chatMessageInterval;
        ReceiveChatMessageRpc(new FixedString64Bytes(player.PlayerName), new FixedString512Bytes(cleanMessage));
    }


    //////////////////// receive chat messages ////////////////////

    //only the server can broadcast any validated chat messages
    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]

    private void ReceiveChatMessageRpc(FixedString64Bytes senderName, FixedString512Bytes message)
    {
        //notifies the subscribed chat on UI
        OnChatMessageReceived?.Invoke(senderName.ToString(), message.ToString());
    }

    #endregion

    #region player sessions

    public void RegisterPlayerSession(ulong clientId, string newSessionId, string requestedName, int requestedBodyIndex, int requestedFaceIndex)
    {
        //server validation
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsServer)
            return;

        //sessionID validation
        if (!Guid.TryParseExact(newSessionId, "D", out Guid parsedSessionId))
        {
            Debug.LogWarning("aaa rejected invalid session ID X(");
            return;
        }

        newSessionId = parsedSessionId.ToString("D");
        //retrieve connected player
        if (!manager.ConnectedClients.TryGetValue(clientId, out var client))
            return;

        PlayerNetworkData playerNetworkData = client.PlayerObject?.GetComponent<PlayerNetworkData>();
        if (playerNetworkData == null)
            return;

        PlayerAppearance appearance =client.PlayerObject.GetComponent<PlayerAppearance>();
        if (appearance == null)
        {
            Debug.LogWarning("the playerappearance component is missing");
            return;
        }

        PlayerData player = GetOrCreatePlayer(clientId);
        //prevents connected players from switching sessions

        if (!string.IsNullOrEmpty(player.SessionId))
        {
            if (player.SessionId == newSessionId)
                return;
            Debug.LogWarning($"client {clientId} is trying to change sessions");
            return;
        }

        //prevents duplicate sessions
        foreach (var sessionEntry in connectedPlayers)
        {
            if (sessionEntry.Key != clientId &&
                sessionEntry.Value.SessionId == newSessionId)
            {
                Debug.LogWarning("session IS already active");
                return;
            }
        }
        player.SessionId = newSessionId;

        //restores returning player
        if (savedSessions.TryGetValue(newSessionId, out PlayerData savedPlayerData))
        {
            player.PlayerName = savedPlayerData.PlayerName;
            player.Score = savedPlayerData.Score;
            player.Kills = savedPlayerData.Kills;
            player.Deaths = savedPlayerData.Deaths;
            playerNetworkData.RestorePlayerName(player.PlayerName);
            playerNetworkData.RestoreScore(player.Score);
            playerNetworkData.RestoreStatistics(player.Kills, player.Deaths);

            //restores the saved appearance
            appearance.RestoreAppearance(savedPlayerData.BodyIndex, savedPlayerData.FaceIndex);
            player.BodyIndex = appearance.BodyIndex;
            player.FaceIndex = appearance.FaceIndex;

            //removes restored session from saved storage
            savedSessions.Remove(newSessionId);
            savedSessionOrder.Remove(newSessionId);
            Debug.Log($"restored player--> {player.PlayerName}");

            ReceiveNotificationRpc(new FixedString64Bytes(player.PlayerName), NotificationType.Reconnected);
        }
        else
        {
            //registers new player
            player.PlayerName = ValidatePlayerName(requestedName, clientId);
            playerNetworkData.RestorePlayerName(player.PlayerName);

            //apply requested appearance
            appearance.RestoreAppearance(requestedBodyIndex, requestedFaceIndex);

            player.BodyIndex = appearance.BodyIndex;
            player.FaceIndex = appearance.FaceIndex;

            Debug.Log($"registered NEW player--> {player.PlayerName}");

            ReceiveNotificationRpc(new FixedString64Bytes(player.PlayerName), NotificationType.Joined);
        }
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
        return savedSessions.TryGetValue(
            requestedSessionId, out player);
    }

    #endregion

    #region game l00p

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null)
            return;

        //updates the server authoritative round countdown
        if (IsSpawned && IsServer && RoundCountingDown)
        {
            UpdateCountdown();
        }

        //manages active round progression
        if (IsSpawned && IsServer && RoundStarted)
        {
            //ends the round when the time expires or if all players have been eliminated
            if (manager.ServerTime.Time >= roundEndTime.Value || AreAllPlayersEliminated())
            {
                EndRound();
            }
            else
            {
                UpdateEnemyPopulation();
            }
        }

        //prevents gameplay input while typing in chat
        if (Keyboard.current == null || ChatUI.IsTyping)
            return;

        //allowa ONLY the host to restart a completed round
        if (IsSpawned && IsServer && RoundFinished &&
            Keyboard.current.rKey.wasPressedThisFrame)
        {
            ResetRound();
        }

        //allows clients to disconnect without shutting down the hosts game
        if (Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (manager.IsClient && !manager.IsHost)
            {
                StopConnection();
            }
        }
    }

    #endregion

    #region local server connection

    public async void StartHost()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (!CanStartConnection(manager))
            return;

        localConnectionEstablished = false;
        manualDisconnect = false;
        SetConnectionPending(true);

        try
        {
            CachePlayerName();
            //configure relay before starting host
            bool relayReady = await relayManager.ConfigureHostRelay();

            if (!relayReady)
            {
                SetConnectionPending(false);
                return;
            }

            if (!manager.StartHost())
            {
                relayManager.SetStatus("cant start host");
                SetConnectionPending(false);
                Debug.LogError("bro it failed to start the host *sigh*");
                return;
            }
            Debug.Log($"host started join code --> {relayManager.JoinCode}");
        }
        catch (Exception exception)
        {
            relayManager.SetStatus("hosting failed, pleaseeee try again");
            SetConnectionPending(false);
            Debug.LogError($"host connection failedddd {exception.Message}");
        }
    }

    public async void StartClient()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (!CanStartConnection(manager))
            return;

        //checks join code is typed
        if (joinCodeInput == null || string.IsNullOrWhiteSpace(joinCodeInput.text))
        {
            relayManager.SetStatus("please enter join code");
            Debug.LogWarning("enter a join code first");
            return;
        }

        localConnectionEstablished = false;
        manualDisconnect = false;
        SetConnectionPending(true);

        try
        {
            CachePlayerName();
            //connects to the hosts relay allocation
            bool relayReady = await relayManager.ConfigureClientRelay(joinCodeInput.text);

            if (!relayReady)
            {
                SetConnectionPending(false);
                return;
            }

            if (!manager.StartClient())
            {
                relayManager.SetStatus("unable to start client");
                SetConnectionPending(false);
                Debug.LogError("failed to start clientt");
                return;
            }
            //waiting for the network callback to confirm connection
            Debug.Log($"client connection started -----> {relayManager.JoinCode}");
        }
        catch (Exception exception)
        {
            relayManager.SetStatus("connection failed, NOW try again!!");
            SetConnectionPending(false);
            Debug.LogError($"client connection failed------> {exception.Message}");
        }
    }

    private bool CanStartConnection(NetworkManager manager)
    {
        //prevent cntrl D connection attempts
        if (isConnecting)
            return false;

        if (relayManager == null)
        {
            Debug.LogWarning("relay manager missing");
            return false;
        }

        if (manager == null)
        {
            relayManager.SetStatus("network manager mot aavailable at all");
            return false;
        }

        if (manager.IsListening || manager.ShutdownInProgress)
            return false;

        if (!relayManager.IsInitialized)
        {
            relayManager.SetStatus("US isnt ready");
            return false;
        }
        return true;
    }

    private void SetConnectionPending(bool pending)
    {
        isConnecting = pending;

        //disables both buttons during teh connection attempts
        if (hostButton != null)
            hostButton.interactable = !pending;

        if (joinButton != null)
            joinButton.interactable = !pending;
    }

    public void StopConnection()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager != null && manager.IsListening)
        {
            manualDisconnect = true;
            relayManager?.SetStatus(string.Empty);
            manager.Shutdown();
        }
    }

    #endregion

    #region local players settings

    public string GetPlayerName()
    {
        return localPlayerName;
    }

    public void SetSelectedAppearance(int bodyIndex, int faceIndex)
    {
        NetworkManager manager = NetworkManager.Singleton;
        //prevents local appearance change during any active connection
        if (manager != null && manager.IsListening)
            return;

        selectedBodyIndex = Mathf.Max(0, bodyIndex);
        selectedFaceIndex = Mathf.Max(0, faceIndex);
    }

    private void CachePlayerName()
    {
        string requestedName = playerNameInput != null ? playerNameInput.text : string.Empty;
        //validates the name before the network registration
        localPlayerName = ValidatePlayerName(requestedName, 0);

        Debug.Log($"cached local player name--> {localPlayerName}");
    }

    private static string ValidatePlayerName(string requestedName, ulong clientId)
    {
        //provides fallback name when no valid name is supplied
        if (string.IsNullOrWhiteSpace(requestedName))
            return $"Player {clientId}";

        //removes format tags and line breaks
        string cleanName = requestedName.Trim().Replace("<", "").Replace(">", "").Replace("\n", "").Replace("\r", "");

        //validates byte length against fixedstring length(capaticity)
        if (string.IsNullOrWhiteSpace(cleanName) || Encoding.UTF8.GetByteCount(cleanName) > MaxPlayerNameBytes)
        {
            return $"Player {clientId}";
        }
        return cleanName;
    }

    #endregion

    #region round management


    ///////// the players readiness //////

    public void CheckAllPlayersReady()
    {
        if (!IsSpawned || !IsServer)
            return;

        if (CurrentRoundState != RoundState.Waiting)
            return;

        if (!AreAllPlayersReady())
            return;
        StartCountdown();
    }

    private bool AreAllPlayersReady()
    {
        NetworkManager manager = NetworkManager.Singleton;
        //ensures the minimum player requirement has been met
        if (manager == null || manager.ConnectedClients.Count < minimumPlayers)
            return false;

        //verifies that every connected player is ready :)
        foreach (NetworkClient client in manager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                return false;

            if (!client.PlayerObject.TryGetComponent(
                out PlayerNetworkData player))
                return false;

            if (!player.IsReady.Value)
                return false;
        }
        return true;
    }



    ///////// managing countdown /////////////

    private void StartCountdown()
    {
        if (!IsSpawned || !IsServer || CurrentRoundState != RoundState.Waiting)
            return;

        //uses the synchronized server time for the countdown
        countdownEndTime.Value = NetworkManager.ServerTime.Time + countdownDuration;
        roundState.Value = RoundState.Countdown;
    }

    private void UpdateCountdown()
    {
        if (!IsSpawned || !IsServer || !RoundCountingDown)
            return;

        //will cancel if a player disconnects or becomes NOT READY
        if (!AreAllPlayersReady())
        {
            CancelCountdown();
            return;
        }

        if (NetworkManager.ServerTime.Time >= countdownEndTime.Value)
        {
            StartRound();
        }
    }

    private void CancelCountdown()
    {
        if (!IsServer || !RoundCountingDown)
            return;
        countdownEndTime.Value = 0d;
        roundState.Value = RoundState.Waiting;
    }



    /////////// round lifecycle /////////////

    private void StartRound()
    {
        if (!IsSpawned || !IsServer || !RoundCountingDown)
            return;

        //initialize the new rounds state + timer
        countdownEndTime.Value = 0d;
        roundResult.Value = default;
        roundEndTime.Value =NetworkManager.ServerTime.Time + roundDuration;
        roundState.Value = RoundState.Playing;
        Debug.Log("round has started peeps :)");

        //initialize enemies
        activeEnemyCount = 0;
        nextEnemySpawnTime = Time.time;

        for (int i = 0; i < maxActiveEnemies; i++)
        {
            SpawnEnemy();
        }
    }

    private void EndRound()
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;
        //calculate+synchronize the final rounds result
        roundResult.Value = new FixedString128Bytes(DetermineRoundResult());
        roundState.Value = RoundState.Finished;

        //postpones cleanup until LateUpdate() so projectile responsible for ending the round can finish processing
        //its collision before network objects are despawned
        roundCleanupPending = true;
        Debug.Log($"round finished guyssssss {RoundResult}");
    }

    private void ResetRound()
    {
        if (!IsSpawned || !IsServer || !RoundFinished)
            return;

        //ensure previous round cleanup is completed
        if (roundCleanupPending)
            return;

        //resets connected players without having to disconnecting them
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            if (client.PlayerObject.TryGetComponent(
                out PlayerNetworkData player))
            {
                player.ResetForNewRound();
            }
        }

        //resets connected player stats
        foreach (PlayerData player in connectedPlayers.Values)
        {
            player.Score = 0;
            player.Kills = 0;
            player.Deaths = 0;
        }

        //resets saved stats to prevent returning players from restoring their scores from a previous round
        foreach (PlayerData player in savedSessions.Values)
        {
            player.Score = 0;
            player.Kills = 0;
            player.Deaths = 0;
        }

        //returns game to its initial waiting state
        countdownEndTime.Value = 0d;
        roundEndTime.Value = 0d;
        roundResult.Value = default;
        roundState.Value = RoundState.Waiting;

        Debug.Log("round reset <3 we waiting for players fam");
    }



    /////////////// the rounds results /////////////////

    private string DetermineRoundResult()
    {
        int highestScore = -1;
        string winnerName = string.Empty;
        bool isDraw = false;

        //identifies the top scoring player
        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            if (!client.PlayerObject.TryGetComponent(
                out PlayerNetworkData player))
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

        //handles empty rounds, draws and individual winners woop woop
        if (highestScore < 0)
            return "no winners";

        if (isDraw)
            return $"ITS A DRAW!!! Score--> {highestScore}";

        return $"{winnerName} WINS!!! Score--> {highestScore}";
    }


    //////////////// player elimination ///////////

    private bool AreAllPlayersEliminated()
    {
        if (!IsSpawned || !IsServer)
            return false;

        bool hasPlayers = false;

        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            if (!client.PlayerObject.TryGetComponent(out PlayerNetworkData player))
                continue;
            hasPlayers = true;

            //ends check early if a player is still alive
            if (!player.IsEliminated)
                return false;
        }

        //prevents an empty lobby from triggering a death/elimination
        return hasPlayers;
    }

    #endregion

    #region round cleanup

    private void LateUpdate()
    {
        if (!IsSpawned || !IsServer || !roundCleanupPending)
            return;

        //postpone cleanup until collision processing has definetly been completed
        roundCleanupPending = false;
        CleanupRoundObjects();
    }

    private void CleanupRoundObjects()
    {
        //despawn remaining enemies
        NetworkEnemy[] enemies =FindObjectsByType<NetworkEnemy>(FindObjectsSortMode.None);

        foreach (NetworkEnemy enemy in enemies)
        {
            if (enemy != null && enemy.IsSpawned)
            {
                enemy.NetworkObject.Despawn();
            }
        }

        //despawn remaining projectiles
        NetworkProjectile[] projectiles = FindObjectsByType<NetworkProjectile>(FindObjectsSortMode.None);

        foreach (NetworkProjectile projectile in projectiles)
        {
            if (projectile != null && projectile.IsSpawned)
            {
                projectile.NetworkObject.Despawn();
            }
        }
    }

    #endregion

    #region enemy management

    private void SpawnEnemy()
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;

        //validates enemy prefabs
        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogError("aint no enemy prefabs assigned");
            return;
        }

        //enforce the max enemy population
        if (activeEnemyCount >= maxActiveEnemies)
            return;

        //only the server selects which enemy type to spawn
        int randomIndex = UnityEngine.Random.Range(0, enemyPrefabs.Length);
        NetworkObject selectedEnemyPrefab = enemyPrefabs[randomIndex];

        if (selectedEnemyPrefab == null)
        {
            Debug.LogWarning("boi selected enemy prefab is missing");
            return;
        }

        if (spawnManager == null)
        {
            Debug.LogError("spawnmanager not been found");
            return;
        }

        //retrieves a spawn position + instantiate the enemy
        Vector3 spawnPosition = spawnManager.GetRandomSpawnPosition();

        NetworkObject enemy = Instantiate(selectedEnemyPrefab, spawnPosition, Quaternion.identity);

        //spawn + synchronize the enemy across clients
        enemy.Spawn();
        activeEnemyCount++;
    }

    public void NotifyEnemyDeath()
    {
        if (!IsSpawned || !IsServer)
            return;

        //prevents the enemy count from becoming negativee
        activeEnemyCount = Mathf.Max(0, activeEnemyCount - 1);

        if (!RoundStarted)
            return;

        //schedules a replacement when the population 1st drops below its max capacity
        if (activeEnemyCount == maxActiveEnemies - 1)
        {
            nextEnemySpawnTime = Time.time + enemyRespawnDelay;
        }
    }

    private void UpdateEnemyPopulation()
    {
        if (!IsSpawned || !IsServer || !RoundStarted)
            return;

        if (activeEnemyCount >= maxActiveEnemies)
            return;

        //enforces the delay between enemy replacemants
        if (Time.time < nextEnemySpawnTime)
            return;

        nextEnemySpawnTime = Time.time + enemyRespawnDelay;
        SpawnEnemy();
    }

    #endregion
}