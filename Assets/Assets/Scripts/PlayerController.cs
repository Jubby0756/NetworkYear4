using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(PlayerNetworkData))]

public class PlayerController : NetworkBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed = 5f;
    [SerializeField] private Transform playerVisual;
    [SerializeField] private float aimAngleOffset = 0f;
    [SerializeField, Min(0.01f)] private float aimUpdateInterval = 0.05f;
    [SerializeField, Range(0f, 180f)] private float aimChangeThreshold = 2f;
    [SerializeField, Min(0.01f)] private float movementRefreshInterval = 0.1f;
    [SerializeField, Min(0.1f)] private float movementTimeout = 0.5f;

    private Rigidbody2D rb;
    private PlayerNetworkData playerData;
    private Camera playerCamera;
    private NetworkGameManager gameManager;

    //cant move or aim if dead or the round has ended
    private bool CanControlPlayer =>
        playerData.IsAlive.Value &&
        gameManager != null &&
        !gameManager.RoundFinished;

    private Vector2 movementInput;
    private Vector2 serverMovementInput;
    private Vector2 lastSentMovementInput;

    private float lastSentAimAngle;
    private float nextAimUpdateTime;
    private float nextMovementRefreshTime;
    private float lastServerMovementTime;
    private bool hasSentAim;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        playerData = GetComponent<PlayerNetworkData>();
    }

    public override void OnNetworkSpawn()
    {
        //only simulate physics on server
        rb.simulated = IsServer;
        gameManager = FindFirstObjectByType<NetworkGameManager>();

        ResetInputState();
        playerData.FacingAngle.OnValueChanged += OnFacingAngleChanged;
        ApplyFacingAngle(playerData.FacingAngle.Value);

        //camera should only follow player whose screen ur on
        if (IsOwner)
        {
            playerCamera = Camera.main;
            CameraFollow cameraFollow = FindFirstObjectByType<CameraFollow>();

            if (cameraFollow != null)
            {
                cameraFollow.SetTarget(transform);
            }
        }
    }


    public override void OnNetworkDespawn()
    {
        playerData.FacingAngle.OnValueChanged -= OnFacingAngleChanged;

        ResetInputState();

        playerCamera = null;
    }

    private void ResetInputState()
    {
        movementInput = Vector2.zero;
        serverMovementInput = Vector2.zero;
        lastSentMovementInput = Vector2.zero;

        lastSentAimAngle = 0f;
        nextAimUpdateTime = 0f;
        nextMovementRefreshTime = 0f;
        lastServerMovementTime = Time.time;
        hasSentAim = false;
    }

    private void Update()
    {
        //only read input for the player we actually control
        if (!IsSpawned || !IsOwner)
            return;

        if (!CanControlPlayer)
        {
            StopMovement();
            return;
        }

        ReadMovementInput();
        SendMovementIfNeeded();
        HandleAiming();
    }

    //movement beloww

    private void ReadMovementInput()
    {
        if (Keyboard.current == null)
        {
            movementInput = Vector2.zero;
            return;
        }

        Vector2 direction = Vector2.zero;


        if (Keyboard.current.wKey.isPressed)
            direction.y += 1f;

        if (Keyboard.current.sKey.isPressed)
            direction.y -= 1f;

        if (Keyboard.current.aKey.isPressed)
            direction.x -= 1f;

        if (Keyboard.current.dKey.isPressed)
            direction.x += 1f;

        //stops diagonal movement being faster
        movementInput = direction.normalized;//fixed
    }

    private void SendMovementIfNeeded()
    {
        bool directionChanged = movementInput != lastSentMovementInput;

        //lets server know we're still holding a key
        bool refreshDue = movementInput != Vector2.zero && Time.time >= nextMovementRefreshTime;

        //noneed to send movement every frame
        if (!directionChanged && !refreshDue)
            return;

        SubmitMovementRpc(movementInput);
        lastSentMovementInput = movementInput;
        nextMovementRefreshTime = Time.time + movementRefreshInterval;
    }

    private void StopMovement()
    {
        movementInput = Vector2.zero;

        if (lastSentMovementInput == Vector2.zero)
            return;

        SubmitMovementRpc(Vector2.zero);
        lastSentMovementInput = Vector2.zero;
    }

    [Rpc(SendTo.Server)]
    private void SubmitMovementRpc(Vector2 direction)
    {
        if (!IsSpawned || !IsServer)
            return;

        if (!CanControlPlayer)
        {
            serverMovementInput = Vector2.zero;
            return;
        }

        //reject invalid values sent by the client
        if (!IsFinite(direction.x) || !IsFinite(direction.y))
        {
            serverMovementInput = Vector2.zero;
            return;
        }

        //doesnt let cleints send a direction that makes them move faster
        serverMovementInput = Vector2.ClampMagnitude(direction, 1f);
        lastServerMovementTime = Time.time;
    }

    [Rpc(SendTo.Server)]
    private void SubmitAimRpc(float angle)
    {
        if (!IsSpawned || !IsServer || !CanControlPlayer)
            return;

        if (!IsFinite(angle))
            return;

        playerData.FacingAngle.Value = Mathf.Repeat(angle, 360f);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }


    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer)
            return;

        if (!CanControlPlayer)
        {
            serverMovementInput = Vector2.zero;
            rb.linearVelocity = Vector2.zero;
            return;
        }

        //stop moving if server hasnt received input for a while
        if (Time.time - lastServerMovementTime > movementTimeout)
        {
            serverMovementInput = Vector2.zero;
        }

        //lear any leftover velocity to prevent drifting
        if (serverMovementInput == Vector2.zero)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        Vector2 newPosition = rb.position +
            serverMovementInput * moveSpeed * Time.fixedDeltaTime;

        rb.MovePosition(newPosition);
    }

    //aiming nowww

    private void HandleAiming()
    {
        if (playerVisual == null || playerCamera == null || Mouse.current == null)
            return;

        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Vector3 mouseWorldPosition = playerCamera.ScreenToWorldPoint(mousePosition);

        Vector2 aimDirection = (Vector2)(mouseWorldPosition - transform.position);

        //ignore aiming if mouse is basically on top of player
        if (aimDirection.sqrMagnitude < 0.001f)
            return;

        float angle = Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;
        //rotate locally straight away instead of waiting for the server
        ApplyFacingAngle(angle);

        float angleDifference = Mathf.Abs(Mathf.DeltaAngle(lastSentAimAngle, angle));
        bool angleChanged = !hasSentAim || angleDifference >= aimChangeThreshold;

        //only send aim updates if the angle has changed enough and enough time has passed since the last update
        if (!angleChanged || Time.time < nextAimUpdateTime)
            return;

        SubmitAimRpc(angle);

        lastSentAimAngle = angle;
        nextAimUpdateTime = Time.time + aimUpdateInterval;
        hasSentAim = true;
    }

    private void OnFacingAngleChanged(float previousAngle, float newAngle)
    {
        //my own rotation is already handled locally
        if (!IsOwner)
        {
            ApplyFacingAngle(newAngle);
        }
    }

    private void ApplyFacingAngle(float angle)
    {
        if (playerVisual == null)
            return;

        playerVisual.localRotation = Quaternion.Euler(0f, 0f, angle + aimAngleOffset);
    }
}