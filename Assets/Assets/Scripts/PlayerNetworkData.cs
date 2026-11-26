using UnityEngine;
using Unity.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine.InputSystem;
using Unity.Netcode.Components;
using UnityEngine.UI;

public class PlayerNetworkData : NetworkBehaviour
{
    [SerializeField, Min(0.1f)] private float respawnDelay = 3f;
    [SerializeField, Min(0f)] private float invulnerabilityDuration = 3f;
    [SerializeField] private GameObject playerVisual;
    [SerializeField] private TMP_Text playerInfoText;
    [SerializeField] private Slider healthBar;

    public NetworkVariable<FixedString64Bytes> PlayerName = new("Player");
    public NetworkVariable<int> Health = new(100);
    public NetworkVariable<bool> IsAlive = new(true);
    public NetworkVariable<float> RespawnTime = new(0f);
    public NetworkVariable<int> Score = new(0);
    public NetworkVariable<float> FacingAngle = new(0f);
    public NetworkVariable<bool> IsReady = new(false);
    public NetworkVariable<bool> IsInvulnerable = new(false);
    private const int MaxHealth = 100;//priv
    public NetworkVariable<int> Kills = new(0);
    public NetworkVariable<int> Deaths = new(0);
    private double invulnerabilityEndTime;//priv
    private NetworkTransform networkTransform;//priv
    private NetworkGameManager gameManager;//priv
    private SpawnManager spawnManager;//priv

    private void Awake()
    {
        networkTransform = GetComponent<NetworkTransform>();
    }

    public override void OnNetworkSpawn()
    {
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged += UpdatePlayerInfo;
        }

        //update UI when network values change (^o^)
        PlayerName.OnValueChanged += OnPlayerNameChanged;
        Health.OnValueChanged += OnHealthChanged;
        Score.OnValueChanged += OnScoreChanged;
        IsAlive.OnValueChanged += OnIsAliveChanged;
        IsReady.OnValueChanged += OnReadyChanged;
        IsInvulnerable.OnValueChanged += OnInvulnerabilityChanged;

        if (IsServer)
        {
            spawnManager = FindFirstObjectByType<SpawnManager>();
            invulnerabilityEndTime = 0;
            IsInvulnerable.Value = false;
        }

        if (IsOwner)
        {
            RegisterLocalPlayer();
        }


        UpdatePlayerInfo();
        UpdateHealthBar();
        UpdatePlayerVisibility(IsAlive.Value);
    }

    protected override void OnNetworkPostSpawn()
    {
        //wait until network components have spawned before teleporting
        if (IsServer)
        {
            MoveToSpawnPoint();
        }
    }

    public override void OnNetworkDespawn()
    {
        PlayerName.OnValueChanged -= OnPlayerNameChanged;
        Health.OnValueChanged -= OnHealthChanged;
        Score.OnValueChanged -= OnScoreChanged;
        IsAlive.OnValueChanged -= OnIsAliveChanged;
        IsReady.OnValueChanged -= OnReadyChanged;
        IsInvulnerable.OnValueChanged -= OnInvulnerabilityChanged;

        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged -= UpdatePlayerInfo;
        }
    }

    private void Update()
    {
        if (!IsSpawned)
            return;

        //space to ready up
        if (IsOwner && Keyboard.current != null &&
            Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            ToggleReadyRpc();
        }

        //remove spawn protection once the times up
        if (IsServer && IsInvulnerable.Value &&
            NetworkManager.ServerTime.Time >= invulnerabilityEndTime)
        {
            IsInvulnerable.Value = false;
        }

        if (IsAlive.Value)
            return;

        //dont respawn if the round is already over
        if (gameManager != null && gameManager.RoundFinished)
            return;
        UpdateRespawnDisplay();

        if (IsServer && NetworkManager.ServerTime.Time >= RespawnTime.Value)
        {
            Respawn();
        }
    }

    //player registration

    private void RegisterLocalPlayer()
    {
        string chosenName = gameManager != null
            ? gameManager.GetPlayerName().Trim()
            : string.Empty;

        //put default name if nothing was entered
        if (string.IsNullOrWhiteSpace(chosenName))
        {
            chosenName = $"Player {OwnerClientId}";
        }

        if (gameManager == null)
        {
            Debug.LogWarning("NetworkGameManager not found.");
            return;
        }

        RegisterSessionRpc(
            new FixedString64Bytes(gameManager.GetSessionId()),
            new FixedString64Bytes(chosenName)
        );
    }

    //defer the local rpc so the host can finish spawning first
    [Rpc(SendTo.Server, DeferLocal = true)]
    private void RegisterSessionRpc(FixedString64Bytes sessionId,
                                    FixedString64Bytes requestedName)
    {
        if (!IsServer || gameManager == null)
            return;

        gameManager.RegisterPlayerSession(
            OwnerClientId,
            sessionId.ToString(),
            requestedName.ToString()
        );
    }

    //damage and scoring nowww

    public void TakeDamage(int damage)
    {
        if (!IsSpawned || !IsServer)
            return;

        if (damage <= 0 || !IsAlive.Value)
            return;

        //cant take damage during spawn protection
        if (IsInvulnerable.Value)
            return;

        if (gameManager == null || !gameManager.RoundStarted)
            return;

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

        //enemy kills count towards score but not player kills
        if (playerKill)
        {
            Kills.Value++;
        }

        Score.Value++;
        UpdateServerPlayerRecord();
    }

    //restore saved data when reconnecting

    public void RestoreScore(int score)
    {
        if (!IsServer)
            return;

        Score.Value = Mathf.Max(0, score);
    }

    public void RestoreStatistics(int kills, int deaths)
    {
        if (!IsSpawned || !IsServer)
            return;

        Kills.Value = Mathf.Max(0, kills);
        Deaths.Value = Mathf.Max(0, deaths);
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

        //keep saved player stats uptodate
        gameManager.UpdatePlayerRecord(
            OwnerClientId,
            PlayerName.Value.ToString(),
            Score.Value,
            Kills.Value,
            Deaths.Value
        );
    }

    //death and respawning aaa

    private void Die()
    {
        if (!IsServer || !IsAlive.Value)
            return;
        Deaths.Value++;

        //use server time so everyone sees the same respawn countdown
        RespawnTime.Value = (float)NetworkManager.ServerTime.Time + respawnDelay;
        IsInvulnerable.Value = false;
        IsAlive.Value = false;

        UpdateServerPlayerRecord();
    }

    public void ResetForNewRound()
    {
        if (!IsSpawned || !IsServer)
            return;

        //reset stats but keep the player's name and session
        Score.Value = 0;
        Kills.Value = 0;
        Deaths.Value = 0;
        Health.Value = MaxHealth;

        IsReady.Value = false;
        IsInvulnerable.Value = false;

        RespawnTime.Value = 0f;
        invulnerabilityEndTime = 0d;

        MoveToSpawnPoint();//newnew

        IsAlive.Value = true;

        UpdateServerPlayerRecord();//workss
    }

    private void Respawn()
    {
        if (!IsServer || IsAlive.Value)
            return;
        MoveToSpawnPoint();

        Health.Value = MaxHealth;

        //gives player a few seconds to move before taking damage (^w^)
        invulnerabilityEndTime = NetworkManager.ServerTime.Time + invulnerabilityDuration;
        IsInvulnerable.Value = invulnerabilityDuration > 0f;
        IsAlive.Value = true;
    }

    private void MoveToSpawnPoint()
    {
        if (!IsServer)
            return;

        if (spawnManager == null || networkTransform == null)
        {
            Debug.LogWarning("Cannot spawn player: missing SpawnManager or NetworkTransform.");
            return;
        }

        if (!networkTransform.CanCommitToTransform)
        {
            Debug.LogWarning("Cannot teleport player without NetworkTransform authority.");
            return;
        }
        Vector3 spawnPosition = spawnManager.GetRandomSpawnPosition();

        //teleport rather than interpolate across map
        networkTransform.Teleport(spawnPosition, transform.rotation, transform.localScale);
    }

    //player UI below

    private void UpdatePlayerInfo()
    {
        if (playerInfoText == null)
            return;

        if (gameManager != null && gameManager.RoundFinished)
        {
            playerInfoText.text =
                $"{PlayerName.Value}\n" +
                $"HP: {Health.Value} | Score: {Score.Value}\n" +
                "ROUND FINISHED";

            return;
        }


        if (!IsAlive.Value)
        {
            UpdateRespawnDisplay();
            return;
        }

        string readyStatus;

        //shows a dif status depending on whether were in the lobby or playing
        if (gameManager != null && gameManager.RoundStarted)
        {
            readyStatus = IsInvulnerable.Value
                ? "PROTECTED"
                : "PLAYING";
        }
        else
        {
            readyStatus = IsReady.Value
                ? "READY"
                : "NOT READY";
        }

        playerInfoText.text =
            $"{PlayerName.Value}\n" +
            $"HP: {Health.Value} | Score: {Score.Value}\n" +
            readyStatus;
    }

    private void UpdateHealthBar()
    {
        if (healthBar == null)
            return;

        healthBar.maxValue = MaxHealth;
        healthBar.SetValueWithoutNotify(Health.Value);
    }

    private void UpdateRespawnDisplay()
    {
        if (playerInfoText == null || NetworkManager == null)
            return;

        //stops the countdown displaying negative numbers XX
        float remainingTime = Mathf.Max(
            0f, RespawnTime.Value - (float)NetworkManager.ServerTime.Time
        );

        playerInfoText.text =
            $"{PlayerName.Value}\n" +
            $"Respawning in {remainingTime:F1}s";
    }

    private void UpdatePlayerVisibility(bool isAlive)
    {
        //only hide the visuals not whole network object
        if (playerVisual != null)
        {
            playerVisual.SetActive(isAlive);
        }
    }

    //network variable callbacks

    private void OnPlayerNameChanged(FixedString64Bytes previousValue,
                                     FixedString64Bytes newValue)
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

    [Rpc(SendTo.Server)]
    private void ToggleReadyRpc()
    {
        if (!IsServer)
            return;

        //can only change ready status in the lobby
        if (gameManager == null || gameManager.RoundStarted || gameManager.RoundFinished)
            return;

        IsReady.Value = !IsReady.Value;
        gameManager.CheckAllPlayersReady();
    }
}