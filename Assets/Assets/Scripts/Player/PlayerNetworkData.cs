using UnityEngine;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
//    \(^o^)/

[DisallowMultipleComponent]
public class PlayerNetworkData : NetworkBehaviour
{
    //////// class member declarations /////////
    #region inspector gadget(or settings whatever)

    //respawn
    [SerializeField, Min(0.1f)] private float respawnDelay = 3f;
    [SerializeField, Min(0f)] private float invulnerabilityDuration = 3f;
    //lives
    [SerializeField, Min(1)] private int maxLives = 3;
    //playervisual
    [SerializeField] private GameObject playerVisual;
    //UI
    [SerializeField] private TMP_Text playerInfoText;
    [SerializeField] private Slider healthBar;
    //collider
    [SerializeField] private Collider2D playerCollider;
    //respawn UI
    [SerializeField, Min(0.05f)] private float respawnUIRefreshInterval = 0.1f;

    #endregion

    #region network variables

    //player name
    public NetworkVariable<FixedString64Bytes> PlayerName = new("Player");
    //health + player state
    public NetworkVariable<int> Health = new(100);
    public NetworkVariable<bool> IsAlive = new(true);
    public NetworkVariable<bool> IsReady = new(false);
    public NetworkVariable<bool> IsInvulnerable = new(false);
    public NetworkVariable<float> RespawnTime = new(0f);
    //player stats
    public NetworkVariable<int> Score = new(0);
    public NetworkVariable<int> Kills = new(0);
    public NetworkVariable<int> Deaths = new(0);
    //player facing angle
    public NetworkVariable<float> FacingAngle = new(0f);
    //powerups
    public NetworkVariable<float> SpeedMultiplier = new(1f);
    public NetworkVariable<float> DamageMultiplier = new(1f);
    //synchronized powerups expiration dates
    public NetworkVariable<double> SpeedBoostEndTime = new(0d);
    public NetworkVariable<double> DamageBoostEndTime = new(0d);

    #endregion

    #region the events

    public static event System.Action<PlayerNetworkData> LocalPlayerSpawned;
    public static event System.Action<PlayerNetworkData> LocalPlayerDespawned;

    #endregion

    #region private fields

    //cached component ref
    private NetworkTransform networkTransform;
    private NetworkGameManager gameManager;
    private SpawnManager spawnManager;
    private PlayerAbilities playerAbilities;
    //end time
    private double invulnerabilityEndTime;
    //UI refresh + text caching
    private float nextRespawnUIRefreshTime;
    private string lastPlayerInfoText = string.Empty;

    #endregion

    #region properties + constants

    public const int MaxHealth = 100;

    public int RemainingLives => Mathf.Max(0, maxLives - Deaths.Value);

    public bool IsEliminated => RemainingLives == 0;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity + network lifecycle

    private void Awake()
    {
        //cache component references during the initialization
        networkTransform = GetComponent<NetworkTransform>();
        playerAbilities = GetComponent<PlayerAbilities>();
    }

    public override void OnNetworkSpawn()
    {
        //retrieves the game manager + subscribes to round state changes
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged += UpdatePlayerInfo;
        }

        //subscribes to network variable changes
        Deaths.OnValueChanged += OnDeathsChanged;
        PlayerName.OnValueChanged += OnPlayerNameChanged;
        Health.OnValueChanged += OnHealthChanged;
        Score.OnValueChanged += OnScoreChanged;
        IsAlive.OnValueChanged += OnIsAliveChanged;
        IsReady.OnValueChanged += OnReadyChanged;
        IsInvulnerable.OnValueChanged += OnInvulnerabilityChanged;

        //will initialize a server authoritative player state
        if (IsServer)
        {
            spawnManager = FindFirstObjectByType<SpawnManager>();
            invulnerabilityEndTime = 0d;
            IsInvulnerable.Value = false;
            IsReady.Value = false;
        }

        //registers the locally owned player
        if (IsOwner)
        {
            RegisterLocalPlayer();
            LocalPlayerSpawned?.Invoke(this);
        }

        //initialize player UI + visibility
        UpdatePlayerInfo();
        UpdateHealthBar();
        UpdatePlayerVisibility(IsAlive.Value);
    }

    protected override void OnNetworkPostSpawn()
    {
        //wait until all network components are spawned before teleporting the player
        if (IsServer)
        {
            MoveToSpawnPoint();
        }
    }

    public override void OnNetworkDespawn()
    {
        //will notify listeners when locally owned player despawns
        if (IsOwner)
        {
            LocalPlayerDespawned?.Invoke(this);
        }

        //unsubscribe from the network variable changes
        Deaths.OnValueChanged -= OnDeathsChanged;
        PlayerName.OnValueChanged -= OnPlayerNameChanged;
        Health.OnValueChanged -= OnHealthChanged;
        Score.OnValueChanged -= OnScoreChanged;
        IsAlive.OnValueChanged -= OnIsAliveChanged;
        IsReady.OnValueChanged -= OnReadyChanged;
        IsInvulnerable.OnValueChanged -= OnInvulnerabilityChanged;

        //unsubscribe from any round state changes
        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged -= UpdatePlayerInfo;
        }
    }

    private void Update()
    {
        if (!IsSpawned)
            return;
        //update powerups
        if (IsServer)
            UpdatePowerUps();

        //allowslocal player to toggle readiness whilst in da lobby
        if (IsOwner &&
            !ChatUI.IsTyping &&
            Keyboard.current != null &&
            Keyboard.current.spaceKey.wasPressedThisFrame &&
            gameManager != null && (gameManager.CurrentRoundState == RoundState.Waiting || gameManager.CurrentRoundState == RoundState.Countdown))
        {
            //removes UI selection to prevent unwanted interaction
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            ToggleReadyRpc();
        }

        //removes spawn protection when server timer will expire
        if (IsServer && IsInvulnerable.Value && NetworkManager.ServerTime.Time >= invulnerabilityEndTime)
        {
            IsInvulnerable.Value = false;
        }

        if (IsAlive.Value)
            return;

        //prevents respawning after rounds finished
        if (gameManager != null && gameManager.RoundFinished)
            return;

        //refreshs respawn countdown at controlled intervals + eliminated players dont require countdown updates
        if (!IsEliminated && Time.unscaledTime >= nextRespawnUIRefreshTime)
        {
            UpdateRespawnDisplay();
            nextRespawnUIRefreshTime = Time.unscaledTime + respawnUIRefreshInterval;
        }

        //only the server can authorize player respawns
        if (IsServer && !IsEliminated && NetworkManager.ServerTime.Time >= RespawnTime.Value)
        {
            Respawn();
        }
    }

    #endregion


    #region player registration now

    private void RegisterLocalPlayer()
    {
        string chosenName = gameManager != null ? gameManager.GetPlayerName().Trim() : string.Empty;

        //provide a fallback name if nothin was entered
        if (string.IsNullOrWhiteSpace(chosenName))
        {
            chosenName = $"player {OwnerClientId}";
        }

        if (gameManager == null)
        {
            Debug.LogWarning("networkgamemanager not found sadly");
            return;
        }

        //send players session details + visuals to the server for registration
        RegisterSessionRpc(
                            new FixedString64Bytes(gameManager.GetSessionId()),
                            new FixedString64Bytes(chosenName),
                            gameManager.SelectedBodyIndex,
                            gameManager.SelectedFaceIndex);
    }

    //postpone local rpc execution so host can finish spawning
    [Rpc(SendTo.Server, DeferLocal = true, InvokePermission = RpcInvokePermission.Owner)]
    private void RegisterSessionRpc(
                            FixedString64Bytes sessionId,
                            FixedString64Bytes requestedName,
                            int requestedBodyIndex,
                            int requestedFaceIndex)
    {
        if (!IsServer || gameManager == null)
            return;

        //this delegates session registration to authoritative gamemanager
        gameManager.RegisterPlayerSession(
                            OwnerClientId,
                            sessionId.ToString(),
                            requestedName.ToString(),
                            requestedBodyIndex,
                            requestedFaceIndex);
    }

    #endregion


    #region damage + scoring

    public void TakeDamage(int damage)
    {
        //only server can apply damage
        if (!IsSpawned || !IsServer)
            return;

        //rejects invalid damage OR damage to dead players
        if (damage <= 0 || !IsAlive.Value)
            return;

        //prevents damage during spawn protection OR an active shield
        if (IsInvulnerable.Value || (playerAbilities != null && playerAbilities.IsShieldActive))
            return;

        //only allows damage during an active game
        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //applies damage without allowing negative health
        Health.Value = Mathf.Max(0, Health.Value - damage);
        if (Health.Value == 0)
        {
            Die();
        }
    }

    public void AwardPoint(bool playerKill = false)
    {
        if (!IsSpawned || !IsServer)
            return;

        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //tells apart player kills from enemy kills
        if (playerKill)
        {
            Kills.Value++;
        }

        //both enemy + player kills contribute towards score
        Score.Value++;

        //synchronizes stats with servers session record
        UpdateServerPlayerRecord();
    }

    public bool TryHeal(int amount)
    {
        if (!IsSpawned || !IsServer || !IsAlive.Value)
            return false;

        //rejects invalid healing or if players are already at full health
        if (amount <= 0 || Health.Value >= MaxHealth)
            return false;

        //restores health without >maximum capacity
        Health.Value = Mathf.Min(MaxHealth, Health.Value + amount);
        return true;
    }

    #endregion


    #region managing sessions data

    public void RestoreScore(int score)
    {
        if (!IsServer)
            return;
        //restores the saved score without allowing any negative values
        Score.Value = Mathf.Max(0, score);
    }

    public void RestoreStatistics(int kills, int deaths)
    {
        if (!IsSpawned || !IsServer)
            return;

        //restore saved player stats
        Kills.Value = Mathf.Max(0, kills);
        Deaths.Value = Mathf.Max(0, deaths);

        //preserves an elimination status when reconnecting the game
        if (IsEliminated)
        {
            Health.Value = 0;
            RespawnTime.Value = 0f;
            IsInvulnerable.Value = false;
            invulnerabilityEndTime = 0d;
            ResetPowerUps();
            IsAlive.Value = false;
        }
        UpdatePlayerInfo();
    }

    public void RestorePlayerName(string name)
    {
        if (!IsServer || string.IsNullOrWhiteSpace(name))
            return;
        PlayerName.Value = new FixedString64Bytes(name);
    }

    private void UpdateServerPlayerRecord()
    {
        if (!IsServer || gameManager == null)
            return;

        //keeps the servers session record uptodate
        gameManager.UpdatePlayerRecord(
                        OwnerClientId,
                        PlayerName.Value.ToString(),
                        Score.Value,
                        Kills.Value,
                        Deaths.Value);
    }

    #endregion


    #region death and respawning

    private void Die()
    {
        if (!IsServer || !IsAlive.Value)
            return;
        Deaths.Value++;
        ResetPowerUps();

        //only schedules a respawn if the player has lives left
        RespawnTime.Value = IsEliminated ? 0f : (float)NetworkManager.ServerTime.Time + respawnDelay;

        //removes spawn protection + marks player as dead
        IsInvulnerable.Value = false;
        IsAlive.Value = false;
        UpdateServerPlayerRecord();
    }

    public void ResetForNewRound()
    {
        if (!IsSpawned || !IsServer)
            return;

        //reset stats while keeping player identity + session
        Score.Value = 0;
        Kills.Value = 0;
        Deaths.Value = 0;
        Health.Value = MaxHealth;
        ResetPowerUps();

        //resets readiness + invulnerability
        IsReady.Value = false;
        IsInvulnerable.Value = false;

        //clear the previous round timers
        RespawnTime.Value = 0f;
        invulnerabilityEndTime = 0d;

        //repositions and reactivates the player
        MoveToSpawnPoint();
        IsAlive.Value = true;

        UpdateServerPlayerRecord();
    }

    private void Respawn()
    {
        if (!IsServer || IsAlive.Value || IsEliminated)
            return;

        MoveToSpawnPoint();

        Health.Value = MaxHealth;

        //provides a temporary spawn protection using server time
        invulnerabilityEndTime = NetworkManager.ServerTime.Time + invulnerabilityDuration;
        IsInvulnerable.Value = invulnerabilityDuration > 0f;
        IsAlive.Value = true;
    }

    private void MoveToSpawnPoint()
    {
        if (!IsServer)
            return;

        //validates required spawning components
        if (spawnManager == null || networkTransform == null)
        {
            Debug.LogWarning("cant spawn players as missing spawnmanager or networktransform");
            return;
        }

        //makes sure server does have authority over the network transform
        if (!networkTransform.CanCommitToTransform)
        {
            Debug.LogWarning("cant teleport player without networktransforms authority");
            return;
        }

        Vector3 spawnPosition = spawnManager.GetRandomSpawnPosition();

        //teleports rather than interpolate across the game
        networkTransform.Teleport(
                        spawnPosition,
                        transform.rotation,
                        transform.localScale);
    }

    #endregion


    #region player UI + visibility

    private void SetPlayerInfoText(string newText)
    {
        if (playerInfoText == null)
            return;

        //wil avoid any unnecessary text updates when the content is unchanged
        if (lastPlayerInfoText == newText && playerInfoText.text == newText)
            return;

        playerInfoText.text = newText;
        lastPlayerInfoText = newText;
    }

    private void UpdatePlayerInfo()
    {
        if (playerInfoText == null)
            return;

        //displays final player stats when round is finished
        if (gameManager != null && gameManager.RoundFinished)
        {
            SetPlayerInfoText(
                $"{PlayerName.Value}\n" +
                $"HP: {Health.Value} | Score: {Score.Value}\n" +
                "ROUND FINISHED");
            return;
        }

        //displays respawn or elimination information for the dead players
        if (!IsAlive.Value)
        {
            UpdateRespawnDisplay();
            return;
        }

        string playerStatus;

        //displays the players current gameplay status
        if (gameManager != null && gameManager.RoundStarted)
        {
            playerStatus = IsInvulnerable.Value
                ? "PROTECTED"
                : "PLAYING";
        }
        else
        {
            playerStatus = IsReady.Value
                ? "READY"
                : "NOT READY";
        }

        SetPlayerInfoText(
            $"{PlayerName.Value}\n" +
            $"HP: {Health.Value} | Score: {Score.Value}\n" +
            playerStatus);
    }

    private void UpdateHealthBar()
    {
        if (healthBar == null)
            return;

        //updates the health bar without triggering a UI callback
        healthBar.maxValue = MaxHealth;
        healthBar.SetValueWithoutNotify(Health.Value);
    }

    private void UpdateRespawnDisplay()
    {
        if (playerInfoText == null || NetworkManager == null)
            return;

        //displays elimination status when no more lives left
        if (IsEliminated)
        {
            SetPlayerInfoText(
                $"{PlayerName.Value}\nELIMINATED");
            return;
        }

        //calculates remaining respawn time using synchronized server time
        float respawnTimeRemaining = Mathf.Max(0f, RespawnTime.Value - (float)NetworkManager.ServerTime.Time);

        SetPlayerInfoText(
                        $"{PlayerName.Value}\n" +
                        $"Respawning in {respawnTimeRemaining:F1}s\n" +
                        $"Lives: {RemainingLives}/{maxLives}");
    }

    private void UpdatePlayerVisibility(bool isAlive)
    {
        //hides player visuals without de spawning the network object
        if (playerVisual != null)
        {
            playerVisual.SetActive(isAlive);
        }

        //prevents dead players from physically interacting with the game
        if (playerCollider != null)
        {
            playerCollider.enabled = isAlive;
        }
    }

    #endregion


    #region network variable callbacks

    private void OnPlayerNameChanged(FixedString64Bytes previousValue, FixedString64Bytes newValue)
    {
        UpdatePlayerInfo();
    }

    private void OnHealthChanged(int previousValue, int newValue)
    {
        UpdatePlayerInfo();
        UpdateHealthBar();
    }

    private void OnScoreChanged(int previousValue, int newValue)
    {
        UpdatePlayerInfo();
    }

    private void OnDeathsChanged(int previousValue, int newValue)
    {
        UpdatePlayerInfo();
    }

    private void OnIsAliveChanged(bool previousValue, bool newValue)
    {
        UpdatePlayerVisibility(newValue);
        UpdatePlayerInfo();
    }

    private void OnReadyChanged(bool previousValue, bool newValue)
    {
        UpdatePlayerInfo();
    }

    private void OnInvulnerabilityChanged(bool previousValue, bool newValue)
    {
        UpdatePlayerInfo();
    }

    #endregion


    #region toggleReadyRpc

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ToggleReadyRpc()
    {
        if (!IsServer)
            return;

        //only allows readiness changes before round begins
        if (gameManager == null ||
            gameManager.RoundStarted ||
            gameManager.RoundFinished)
            return;

        //toggles player synchronized readiness state
        IsReady.Value = !IsReady.Value;

        //check whether all players are ready
        gameManager.CheckAllPlayersReady();
    }

    #endregion


    #region managing powerups

    public bool TryApplySpeedBoost(float multiplier, float duration)
    {
        if (!IsSpawned || !IsServer || !IsAlive.Value)
            return false;

        //rejects invalid multipliers or durations
        if (multiplier <= 1f || duration <= 0f)
            return false;
        SpeedMultiplier.Value = multiplier;

        //calculates expiration using synchronized server time
        SpeedBoostEndTime.Value =
            NetworkManager.ServerTime.Time + duration;
        return true;
    }

    public bool TryApplyDamageBoost(float multiplier, float duration)
    {
        if (!IsSpawned || !IsServer || !IsAlive.Value)
            return false;

        //rejects invalid multipliers or durations
        if (multiplier <= 1f || duration <= 0f)
            return false;
        DamageMultiplier.Value = multiplier;

        //calculates expiration using synchronized server time
        DamageBoostEndTime.Value = NetworkManager.ServerTime.Time + duration;
        return true;
    }

    private void UpdatePowerUps()
    {
        if (!IsSpawned || !IsServer)
            return;
        double serverTime = NetworkManager.ServerTime.Time;

        //restores default movement speed when the boost is expired
        if (SpeedBoostEndTime.Value > 0d && serverTime >= SpeedBoostEndTime.Value)
        {
            SpeedMultiplier.Value = 1f;
            SpeedBoostEndTime.Value = 0d;
        }

        //restores default damage when the boost has expires
        if (DamageBoostEndTime.Value > 0d &&
            serverTime >= DamageBoostEndTime.Value)
        {
            DamageMultiplier.Value = 1f;
            DamageBoostEndTime.Value = 0d;
        }
    }

    private void ResetPowerUps()
    {
        if (!IsServer)
            return;

        //restores default multipliers
        SpeedMultiplier.Value = 1f;
        DamageMultiplier.Value = 1f;

        //clears active powerup timers
        SpeedBoostEndTime.Value = 0d;
        DamageBoostEndTime.Value = 0d;
    }

    #endregion
}