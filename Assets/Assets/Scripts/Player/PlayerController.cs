using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
//   (^_^)v

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(PlayerNetworkData))]
public class PlayerController : NetworkBehaviour
{
    //////// class member declarations /////////

    #region inspector settings
    //speed
    [SerializeField, Min(0f)] private float moveSpeed = 5f;
    //movement networking
    [SerializeField, Min(0.01f)] private float movementRefreshInterval = 0.1f;
    [SerializeField, Min(0.1f)] private float idleMovementRefreshInterval = 0.2f;
    [SerializeField, Min(0.1f)] private float movementTimeout = 0.5f;
    //aim
    [SerializeField] private float aimAngleOffset = 0f;
    //aim networking
    [SerializeField, Min(0.01f)] private float aimUpdateInterval = 0.05f;
    [SerializeField, Min(0.1f)] private float aimRefreshInterval = 0.5f;
    [SerializeField, Range(0f, 180f)] private float aimChangeThreshold = 2f;
    //playervisual
    [SerializeField] private Transform playerVisual;

    #endregion

    #region private fields

    //the cached component references
    private Rigidbody2D rb;
    private PlayerNetworkData playerData;
    private Camera playerCamera;
    private NetworkGameManager gameManager;
    private PlayerAbilities playerAbilities;
    //movements
    private Vector2 movementInput;
    private Vector2 serverMovementInput;
    private Vector2 lastSentMovementInput;
    //movement networking timers
    private float nextMovementRefreshTime;
    private float lastServerMovementTime;
    //aim state
    private float lastSentAimAngle;
    private bool hasSentAim;
    //aiming networking timers
    private float nextAimUpdateTime;
    private float nextAimRefreshTime;

    #endregion

    #region properties

    //prevents movement + aiming when dead OR round has ended
    private bool CanControlPlayer =>
                    playerData.IsAlive.Value &&
                    gameManager != null &&
                    !gameManager.RoundFinished;

    #endregion




    //////// now the rest of the code ////////////////////


    #region unity + network lifecycle

    private void Awake()
    {
        //cache component references during thee initialization
        rb = GetComponent<Rigidbody2D>();
        playerData = GetComponent<PlayerNetworkData>();
        playerAbilities = GetComponent<PlayerAbilities>();
    }

    public override void OnNetworkSpawn()
    {
        //only the server simulates the players physics
        rb.simulated = IsServer;
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        ResetInputState();

        //subscribes to synchronized aiming changes
        playerData.FacingAngle.OnValueChanged += OnFacingAngleChanged;

        //applies the initial synchronized rotation
        ApplyFacingAngle(playerData.FacingAngle.Value);

        //cache the camera only for locally controlled player
        if (IsOwner)
        {
            playerCamera = Camera.main;
        }
    }

    public override void OnNetworkDespawn()
    {
        //unsubscribe from the network variable changes
        playerData.FacingAngle.OnValueChanged -= OnFacingAngleChanged;

        //clears input state + local camera reference
        ResetInputState();
        playerCamera = null;
    }

    private void Update()
    {
        //only processs input for locally controlled player
        if (!IsSpawned || !IsOwner)
            return;

        //stops movement when player control is disabled
        if (!CanControlPlayer)
        {
            StopMovement();
            return;
        }

        //prevents movement + aiming whilst typing in chat
        if (ChatUI.IsTyping)
        {
            movementInput = Vector2.zero;
            SendMovementIfNeeded();
            return;
        }

        //processs local movement + the aiming input
        ReadMovementInput();
        SendMovementIfNeeded();
        HandleAiming();
    }

    private void FixedUpdate()
    {
        //only the server processes the players physics
        if (!IsSpawned || !IsServer)
            return;

        //stops movement when player control is disabled
        if (!CanControlPlayer)
        {
            serverMovementInput = Vector2.zero;
            rb.linearVelocity = Vector2.zero;
            return;
        }

        //stops movement if server has not received a recent input
        if (Time.time - lastServerMovementTime > movementTimeout)
        {
            serverMovementInput = Vector2.zero;
        }

        //dash will temporarily overrides standard movement
        if (playerAbilities != null && playerAbilities.IsDashing)
        {
            Vector2 dashPosition = rb.position +
                        playerAbilities.DashDirection *
                        playerAbilities.DashSpeed *
                        Time.fixedDeltaTime;
            rb.MovePosition(dashPosition);
            return;
        }

        //clears residual velocity to prevent any drifting
        if (serverMovementInput == Vector2.zero)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        //calculates movement speed using any active powerup *
        float adjustedMoveSpeed =
            moveSpeed * playerData.SpeedMultiplier.Value;

        //applies the server authoritative movement
        Vector2 newPosition = rb.position +
                    serverMovementInput *
                    adjustedMoveSpeed *
                    Time.fixedDeltaTime;
        rb.MovePosition(newPosition);
    }

    #endregion


    #region movement

    private void ReadMovementInput()
    {
        if (Keyboard.current == null)
        {
            movementInput = Vector2.zero;
            return;
        }

        Vector2 direction = Vector2.zero;

        if (Keyboard.current.wKey.isPressed) direction.y += 1f;
        if (Keyboard.current.sKey.isPressed) direction.y -= 1f;
        if (Keyboard.current.aKey.isPressed) direction.x -= 1f;
        if (Keyboard.current.dKey.isPressed) direction.x += 1f;
        //normalize input to prevent faster /\ movement
        movementInput = direction.normalized;
    }

    private void SendMovementIfNeeded()
    {
        //checks whether movement input has changed ?
        bool directionChanged = movementInput != lastSentMovementInput;
        //every so often refreshs movement input to handle the packet loss
        bool refreshDue = Time.time >= nextMovementRefreshTime;
        //avoids unnecessary network messages
        if (!directionChanged && !refreshDue)
            return;

        SubmitMovementRpc(movementInput);
        lastSentMovementInput = movementInput;

        //reduces network traffic whilst player is stadning still
        nextMovementRefreshTime = Time.time + (movementInput == Vector2.zero ? idleMovementRefreshInterval : movementRefreshInterval);
    }

    private void StopMovement()
    {
        movementInput = Vector2.zero;
        //avoids consatnlt sending stationary input
        if (lastSentMovementInput == Vector2.zero)
            return;

        SubmitMovementRpc(Vector2.zero);
        lastSentMovementInput = Vector2.zero;
    }

    public Vector2 GetServerMovementDirection()
    {
        //only exposes authoritative movement on the server
        if (!IsSpawned || !IsServer)
            return Vector2.zero;

        //prevents outdated movement input from being used
        if (Time.time - lastServerMovementTime > movementTimeout)
            return Vector2.zero;
        return serverMovementInput;
    }

    #endregion


    #region aiming

    private void HandleAiming()
    {
        if (playerVisual == null || playerCamera == null || Mouse.current == null)
            return;

        //converts mouse position into world coords
        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Vector3 mouseWorldPosition = playerCamera.ScreenToWorldPoint(mousePosition);
        Vector2 aimDirection = (Vector2)(mouseWorldPosition - transform.position);

        //ignores aiming when mouse is close to player
        if (aimDirection.sqrMagnitude < 0.001f)
            return;

        float angle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;

        //apply rotation locally for responsive aiming
        ApplyFacingAngle(angle);

        //determines whether  rotation has changed alot
        float angleDifference = Mathf.Abs(Mathf.DeltaAngle(lastSentAimAngle, angle));

        bool angleChanged = !hasSentAim || angleDifference >= aimChangeThreshold;

        //every so often refreshs the synchronized aiming state
        bool refreshDue = Time.time >= nextAimRefreshTime;

        //limits unneeded aiming rpcs
        if ((!angleChanged && !refreshDue) ||
            Time.time < nextAimUpdateTime)
        {
            return;
        }
        SubmitAimRpc(angle);

        //updatea aiming state + networking timers
        lastSentAimAngle = angle;
        nextAimUpdateTime = Time.time + aimUpdateInterval;
        nextAimRefreshTime = Time.time + aimRefreshInterval;
        hasSentAim = true;
    }

    private void OnFacingAngleChanged(float previousAngle, float newAngle)
    {
        //owner already applies rotation locally
        if (!IsOwner)
        {
            ApplyFacingAngle(newAngle);
        }
    }

    private void ApplyFacingAngle(float angle)
    {
        if (playerVisual == null)
            return;

        //apply rotation with the configured sprite orientation offset
        playerVisual.localRotation = Quaternion.Euler(0f, 0f, angle + aimAngleOffset);
    }

    #endregion


    #region server RPCs

    [Rpc(SendTo.Server,Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
    private void SubmitMovementRpc(Vector2 direction)
    {
        if (!IsSpawned || !IsServer)
            return;

        //reject movement when player control is infact disabled
        if (!CanControlPlayer)
        {
            serverMovementInput = Vector2.zero;
            return;
        }

        //reject invalid values supplied by client
        if (!IsFinite(direction.x) || !IsFinite(direction.y))
        {
            serverMovementInput = Vector2.zero;
            return;
        }

        //prevents clients from going over the permitted movement magnitude
        serverMovementInput = Vector2.ClampMagnitude(direction, 1f);

        //record when the server last received valid movement input
        lastServerMovementTime = Time.time;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SubmitAimRpc(float angle)
    {
        if (!IsSpawned || !IsServer || !CanControlPlayer)
            return;

        //reject invalid values
        if (!IsFinite(angle))
            return;

        //normalize the angle before synchronizing across clients
        playerData.FacingAngle.Value = Mathf.Repeat(angle, 360f);
    }

    #endregion


    #region the utility methods

    private void ResetInputState()
    {
        //reset movement input state
        movementInput = Vector2.zero;
        serverMovementInput = Vector2.zero;
        lastSentMovementInput = Vector2.zero;
        //reset movement networking timers
        nextMovementRefreshTime = 0f;
        lastServerMovementTime = Time.time;
        // reset aiming state
        lastSentAimAngle = 0f;
        hasSentAim = false;
        //reset aiming networking timers
        nextAimUpdateTime = 0f;
        nextAimRefreshTime = 0f;
    }

    private static bool IsFinite(float value)
    {
        //reject invalid fp values
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    #endregion
}