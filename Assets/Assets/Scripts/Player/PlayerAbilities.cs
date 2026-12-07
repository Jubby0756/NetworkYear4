using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
using Unity.Netcode.Components;
//     (n_n)

[RequireComponent(typeof(PlayerNetworkData))]
public class PlayerAbilities : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields
    //shields
    [SerializeField, Min(0.1f)] private float shieldDuration = 3f;
    [SerializeField, Min(0.1f)] private float shieldCooldown = 15f;
    //dash
    [SerializeField, Min(0.1f)] private float dashDuration = 0.15f;
    [SerializeField, Min(0.1f)] private float dashCooldown = 4f;
    [SerializeField, Min(0.1f)] private float dashSpeed = 20f;
    //teleport
    [SerializeField, Min(0.1f)] private float teleportDistance = 4f;
    [SerializeField, Min(0.1f)] private float teleportCooldown = 10f;
    [SerializeField, Min(0.01f)] private float teleportClearance = 0.1f;
    [SerializeField] private LayerMask teleportBlockingLayers;
    //synchronized shield state
    private readonly NetworkVariable<double> shieldEndTime = new(0d);
    private readonly NetworkVariable<double> shieldCooldownEndTime = new(0d);
    //synchronized dash state
    private readonly NetworkVariable<double> dashEndTime = new(0d);
    private readonly NetworkVariable<double> dashCooldownEndTime = new(0d);
    //synchronized teleport cooldown
    private readonly NetworkVariable<double> teleportCooldownEndTime = new(0d);
    //the components ref
    private PlayerNetworkData playerData;
    private PlayerController playerController;
    private NetworkGameManager gameManager;
    private Rigidbody2D rb;
    private NetworkTransform networkTransform;
    //the servers dash direction
    private Vector2 dashDirection;
    //reusable collision buffer (wanted to avoid any repeated array allocations)
    private readonly RaycastHit2D[] teleportHits = new RaycastHit2D[16];
    //abilities availabilities
    public bool CanUseAbilities =>
                                IsSpawned &&
                                playerData.IsAlive.Value &&
                                gameManager != null &&
                                gameManager.RoundStarted;
    //shield states + cooldown
    public bool IsShieldActive =>
                                IsSpawned &&
                                playerData.IsAlive.Value &&
                                NetworkManager.ServerTime.Time < shieldEndTime.Value;

    public float ShieldCooldownRemaining =>
                                IsSpawned ?
                                Mathf.Max(0f, (float)
                                (shieldCooldownEndTime.Value - NetworkManager.ServerTime.Time)) : 0f;
    //dashs state + cooldown
    public bool IsDashing =>
                                CanUseAbilities &&
                                NetworkManager.ServerTime.Time < dashEndTime.Value;

    public float DashCooldownRemaining =>
                                IsSpawned ?
                                Mathf.Max(0f, (float)
                                (dashCooldownEndTime.Value - NetworkManager.ServerTime.Time)) : 0f;

    public Vector2 DashDirection => dashDirection;
    public float DashSpeed => dashSpeed;

    //teleports cooldown
    public float TeleportCooldownRemaining =>
                                IsSpawned ?
                                Mathf.Max(0f, (float)
                                (teleportCooldownEndTime.Value - NetworkManager.ServerTime.Time)) : 0f;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity + network Lifecycle

    private void Awake()
    {
        //cache the required component ref
        playerData = GetComponent<PlayerNetworkData>();
        playerController = GetComponent<PlayerController>();
        rb = GetComponent<Rigidbody2D>();
        networkTransform = GetComponent<NetworkTransform>();
    }

    public override void OnNetworkSpawn()
    {
        //retrieves the Game Manager for round state validation
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        if (IsServer)
        {
            //initializez the authoritative ability state
            ResetAbilities();
            //subscribes to players lives state changes
            playerData.IsAlive.OnValueChanged += OnAliveChanged;
            //subscribe to the rounds state changes
            if (gameManager != null)
            {
                gameManager.OnRoundStateChanged += OnRoundStateChanged;
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        //removes any subscriptions to prevent stale event callbacks
        playerData.IsAlive.OnValueChanged -= OnAliveChanged;
        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged -= OnRoundStateChanged;
        }
    }

    #endregion

    #region the ability inputs

    private void Update()
    {
        //only processs input for the locally owned player when abilities are in fact available
        if (!IsOwner || !CanUseAbilities)
            return;
        //prevents ability activation whilst typing in chat
        if (ChatUI.IsTyping)
            return;
        //makes sure keyboard input is available
        if (Keyboard.current == null)
            return;
        //activating the shield (press Q)
        if (Keyboard.current.qKey.wasPressedThisFrame &&
            ShieldCooldownRemaining <= 0f)
        {
            RequestShieldRpc();
        }
        //making the player dash (press left shift)
        if (Keyboard.current.leftShiftKey.wasPressedThisFrame &&
            DashCooldownRemaining <= 0f)
        {
            RequestDashRpc();
        }
        //teleporting (hit F)
        if (Keyboard.current.fKey.wasPressedThisFrame && TeleportCooldownRemaining <= 0f)
        {
            RequestTeleportRpc();
        }
    }

    #endregion

    #region shield

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestShieldRpc()
    {
        //validates the ability availability on the server
        if (!IsServer || !CanUseAbilities)
            return;
        double serverTime = NetworkManager.ServerTime.Time;

        //prevent it activating during a cooldown OR whilst already active
        if (serverTime < shieldCooldownEndTime.Value || serverTime < shieldEndTime.Value)
            return;

        //sets the authoritative shields expiry time
        shieldEndTime.Value = serverTime + shieldDuration;

        //sets the authoritative cooldown expiry time
        shieldCooldownEndTime.Value = serverTime + shieldCooldown;
    }

    #endregion

    #region dash

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestDashRpc()
    {
        //validate ability availability plus required components
        if (!IsServer || !CanUseAbilities || playerController == null)
            return;
        double serverTime = NetworkManager.ServerTime.Time;

        //prevents it activating during cooldown OR if your currently dashing
        if (serverTime < dashCooldownEndTime.Value || IsDashing)
            return;

        //retrieve the server authoritative direction to move to
        dashDirection = playerController.GetServerMovementDirection();

        //will dash towards the players mouse when not moving
        if (dashDirection.sqrMagnitude < 0.001f)
        {
            float angleRadians = playerData.FacingAngle.Value * Mathf.Deg2Rad;
            dashDirection = new Vector2(Mathf.Cos(angleRadians), Mathf.Sin(angleRadians));
        }

        //will normalize the direction to maintain a consistent speed
        dashDirection.Normalize();
        //sets the dashs expiry time
        dashEndTime.Value = serverTime + dashDuration;
        //set the cooldowns expiry time
        dashCooldownEndTime.Value = serverTime + dashCooldown;
    }

    #endregion

    #region teleport

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestTeleportRpc()
    {
        //validates ability availability + prevents any teleporting during a dash
        if (!IsServer || !CanUseAbilities || IsDashing)
            return;
        //WORKS
        //validates required physics + the networking components
        if (rb == null || networkTransform == null)
            return;
        //makes sure this instance has authority over the network transform
        if (!networkTransform.CanCommitToTransform)
            return;
        double serverTime = NetworkManager.ServerTime.Time;
        //validate the teleport cooldown on the server
        if (serverTime < teleportCooldownEndTime.Value)
            return;
        //calculates teleport direction using the synchronized facing angle
        float angleRadians = playerData.FacingAngle.Value * Mathf.Deg2Rad;
        Vector2 teleportDirection = new Vector2(Mathf.Cos(angleRadians), Mathf.Sin(angleRadians));
        //calculates the max safe teleport distance
        float safeDistance = GetSafeTeleportDistance(teleportDirection);
        //doesnt allow the cooldown when teleportation is blocked
        if (safeDistance <= teleportClearance)
            return;
        Vector2 destination2D = rb.position + teleportDirection * safeDistance;

        //clears existing movement velocity before teleporting
        rb.linearVelocity = Vector2.zero;
        //keeps the players pos on the z axis
        Vector3 teleportPosition = new Vector3(
                                                destination2D.x,
                                                destination2D.y,
                                                transform.position.z);

        //synchronizes the instantaneous pos change across all clients
        networkTransform.Teleport(teleportPosition, transform.rotation, transform.localScale);

        //applies the cooldown following teleportation(if successfully teleports)
        teleportCooldownEndTime.Value = serverTime + teleportCooldown;
    }

    private float GetSafeTeleportDistance(Vector2 teleportDirection)
    {
        //filters collision for any solid environmental obstacles(on environmental layer)
        ContactFilter2D collisionFilter = new ContactFilter2D();
        collisionFilter.SetLayerMask(teleportBlockingLayers);
        collisionFilter.useTriggers = false;

        //casts players attached colliders using reusable results buffer
        int hitCount = rb.Cast(
                                teleportDirection,
                                collisionFilter,
                                teleportHits,
                                teleportDistance);

        //rejects teleportation IF the collision buffer reaches capacity
        if (hitCount >= teleportHits.Length)
            return 0f;
        float safeDistance = teleportDistance;

        //finds the closest blocking obstacle whilst maintaining clearance
        for (int i = 0; i < hitCount; i++)
        {
            float clearDistance = Mathf.Max(0f, teleportHits[i].distance - teleportClearance);
            safeDistance = Mathf.Min(safeDistance, clearDistance);
        }
        return safeDistance;
    }

    #endregion

    #region their state manager

    private void OnAliveChanged(bool previousValue, bool newValue)
    {
        //cancels any active abilities when the player is dead
        if (IsServer && !newValue)
        {
            shieldEndTime.Value = 0d;
            dashEndTime.Value = 0d;
            dashDirection = Vector2.zero;
        }
    }

    private void OnRoundStateChanged()
    {
        //only allows the server to modify the ability state
        if (!IsServer || gameManager == null)
            return;
        //resets all abilities + cooldowns before a new game
        if (gameManager.CurrentRoundState == RoundState.Countdown)
        {
            ResetAbilities();
        }
        //cancels active abilities when the game finishes
        else if (gameManager.RoundFinished)
        {
            shieldEndTime.Value = 0d;
            dashEndTime.Value = 0d;
            dashDirection = Vector2.zero;
        }
    }

    private void ResetAbilities()
    {
        //validates server authority + networks spawn state
        if (!IsServer || !IsSpawned)
            return;

        //resets shield state + cooldown
        shieldEndTime.Value = 0d;
        shieldCooldownEndTime.Value = 0d;

        // Reset dash state, cooldown and direction
        dashEndTime.Value = 0d;
        dashCooldownEndTime.Value = 0d;
        dashDirection = Vector2.zero;

        //resets teleport cooldown
        teleportCooldownEndTime.Value = 0d;
    }

    #endregion
}