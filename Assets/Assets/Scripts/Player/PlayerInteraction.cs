using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;
//                /\___/\
//               (=^ . ^=)
//                (") (")_/

[RequireComponent(typeof(PlayerNetworkData))]
public class PlayerInteraction : NetworkBehaviour
{
    //////// class member declarations ///////////

    #region private fields

    //interaction
    [SerializeField, Min(0.1f)] private float interactionRange = 2f;
    [SerializeField, Min(0.1f)] private float interactionCooldown = 0.25f;
    [SerializeField] private LayerMask interactableLayers;
    //cached refs
    private PlayerNetworkData playerData;
    private NetworkGameManager gameManager;
    //local + server cooldowns
    private float nextLocalInteractionTime;
    private float nextServerInteractionTime;

    #endregion

    #region private properties

    //checks if the player is or isnt currently allowed to interact
    private bool CanInteract =>
                IsSpawned &&
                playerData.IsAlive.Value &&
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
        //only the owner can process local interaction input
        if (!IsOwner || !CanInteract || ChatUI.IsTyping)
            return;
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null || !keyboard.eKey.wasPressedThisFrame)
            return;

        //local cooldown reduces any unnecessary rpc requests
        if (Time.time < nextLocalInteractionTime)
            return;
        nextLocalInteractionTime = Time.time + interactionCooldown;
        RequestInteractionRpc();
    }

    #endregion

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        //caches manager instead of constattly searching for it
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        //resets cooldowns when spawning
        nextLocalInteractionTime = 0f;
        nextServerInteractionTime = 0f;
    }

    #endregion

    #region server interaction

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestInteractionRpc()
    {
        //server validates the players current state
        if (!IsServer || !CanInteract)
            return;

        //servers side cooldown stops clients spamming
        if (Time.time < nextServerInteractionTime)
            return;
        nextServerInteractionTime = Time.time + interactionCooldown;
        NetworkDoor nearestDoor = FindNearestDoor();

        if (nearestDoor != null)
        {
            nearestDoor.TryInteract(playerData);
        }
    }

    #endregion

    #region finding any nearby interactables

    private NetworkDoor FindNearestDoor()
    {
        //cache position for the distance comparisons
        Vector3 playerPosition = transform.position;
        //only searches within range + on the interactable layers
        Collider2D[] nearbyColliders = Physics2D.OverlapCircleAll(
                                    playerPosition,
                                    interactionRange,
                                    interactableLayers);
                                    NetworkDoor nearestDoor = null;
                                    float nearestDistanceSquared = float.MaxValue;

        foreach (Collider2D nearbyCollider in nearbyColliders)
        {
            NetworkDoor door = nearbyCollider.GetComponentInParent<NetworkDoor>();
            //ignores missing OR unspawned network doors
            if (door == null || !door.IsSpawned)
                continue;
            //uses ^2 distance to avoid square root calculations
            float distanceSquared = (door.transform.position - playerPosition).sqrMagnitude;

            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearestDoor = door;
            }
        }
        return nearestDoor;
    }

    #endregion
}