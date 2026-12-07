using UnityEngine;
using Unity.Netcode;
//              \(*_*)
//                ))z
//                /\



[RequireComponent(typeof(NetworkObject))]
public class NetworkDoor : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //refs
    [SerializeField] private SpriteRenderer doorVisual;
    [SerializeField] private BoxCollider2D doorCollider;
    //settings
    [SerializeField, Min(0.1f)] private float interactionRange = 2f;
    [SerializeField] private Color closedColour = Color.red;
    [SerializeField] private Color openColour = Color.green;
    //cached ref
    private NetworkGameManager gameManager;

    #endregion

    #region network variables

    //server controls the door state + synchronizes it across all clients
    private readonly NetworkVariable<bool> isOpen = new(false);

    #endregion

    #region public properties

    public bool IsOpen => isOpen.Value;

    #endregion


    //////// now the rest of the code ////////////////////

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        //subscribes to changes in the doors networked state
        isOpen.OnValueChanged += OnDoorStateChanged;
        //only the server needs to handle round resets
        if (IsServer && gameManager != null)
        {
            gameManager.OnRoundStateChanged += OnRoundStateChanged;
        }
        //applies the current state for new plus late joining clients
        ApplyDoorState(isOpen.Value);
    }

    public override void OnNetworkDespawn()
    {
        //cleanups event subscriptions
        isOpen.OnValueChanged -= OnDoorStateChanged;
        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged -= OnRoundStateChanged;
        }
    }

    #endregion

    #region try interaction

    public void TryInteract(PlayerNetworkData player)
    {
        //only the server can change the doors state
        if (!IsSpawned || !IsServer)
            return;

        //preventss interaction outside an active game
        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //validates the players current state
        if (player == null || !player.IsSpawned || !player.IsAlive.Value)
            return;

        //uses ^2 distance to avoid square root calculations
        float distanceSquared = (player.transform.position - transform.position).sqrMagnitude;

        //server checks the player is actually within the range
        if (distanceSquared > interactionRange * interactionRange)
            return;

        //prevents closing the door on a player
        if (isOpen.Value && IsDoorwayOccupied())
            return;

        //toggles the networked door state
        isOpen.Value = !isOpen.Value;
    }

    #endregion

    #region is doorway occupied

    private bool IsDoorwayOccupied()
    {
        //defaults to occupied only if the collider ref is missing
        if (doorCollider == null)
            return true;

        Transform colliderTransform = doorCollider.transform;

        //converts local collider offset into world space
        Vector2 doorCentre = colliderTransform.TransformPoint(doorCollider.offset);
        Vector3 scale = colliderTransform.lossyScale;

        //accounts for colliders world scale
        Vector2 doorSize = new Vector2(doorCollider.size.x * Mathf.Abs(scale.x), doorCollider.size.y * Mathf.Abs(scale.y));
        float doorAngle = colliderTransform.eulerAngles.z;
        //checks doorway even when its collider isnt enabled
        Collider2D[] overlappingColliders = Physics2D.OverlapBoxAll(doorCentre, doorSize, doorAngle);

        foreach (Collider2D hitCollider in overlappingColliders)
        {
            PlayerNetworkData player = hitCollider.GetComponentInParent<PlayerNetworkData>();
            //only living + spawned players prevent the door shutting
            if (player != null && player.IsSpawned && player.IsAlive.Value)
            {
                return true;
            }
        }
        return false;
    }

    #endregion

    #region door + round state callbacks

    private void OnDoorStateChanged(bool previousState, bool newState)
    {
        ApplyDoorState(newState);
    }

    private void OnRoundStateChanged()
    {
        //resets door before the next game starts
        if (gameManager.CurrentRoundState == RoundState.Countdown)
        {
            ResetDoor();
        }
    }

    #endregion

    #region applying door state

    private void ApplyDoorState(bool open)
    {
        //disables collision when the doors open
        if (doorCollider != null)
        {
            doorCollider.enabled = !open;
        }

        //updates the visual to match its networked state
        if (doorVisual != null)
        {
            doorVisual.color = open ? openColour : closedColour;
        }
    }

    #endregion

    #region reset door

    public void ResetDoor()
    {
        if (!IsSpawned || !IsServer)
            return;

        //avoids trapping any players when resetting the door
        if (IsDoorwayOccupied())
            return;
        isOpen.Value = false;
    }

    #endregion
}