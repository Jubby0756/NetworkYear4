using UnityEngine;
using Unity.Netcode;
//       XD

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(Collider2D))]
public class NetworkPickup : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //pickup data + visual
    [SerializeField] private PickupData pickupData;
    [SerializeField] private SpriteRenderer pickupVisual;
    //cached manager ref
    private NetworkGameManager gameManager;
    //collection state
    private bool isCollected;

    #endregion

    #region private fields

    //checks if the pickup can currently be collected or not
    private bool CanCollect =>
                                IsSpawned &&
                                IsServer &&
                                !isCollected &&
                                pickupData != null &&
                                gameManager != null &&
                                gameManager.RoundStarted;

    #endregion




    //////// now the rest of the code ////////////////////

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        //resets collection state when player is spanwed
        isCollected = false;

        if (pickupData == null)
        {
            Debug.LogError("network pickup------> missing pickup data");
            return;
        }

        ApplyVisual();

        //only server requires the manager ref for collection
        if (IsServer)
        {
            gameManager = FindFirstObjectByType<NetworkGameManager>();
        }
    }

    #endregion

    #region apply visuals

    private void ApplyVisual()
    {
        //each client applies the visuals locally (no need to send colour data over the network)
        if (pickupVisual != null)
        {
            pickupVisual.color = pickupData.PickupColour;
        }
    }

    #endregion

    #region on trigger enter 2d

    private void OnTriggerEnter2D(Collider2D otherCollider)
    {
        //only the server can approve the collection
        if (!CanCollect)
            return;

        PlayerNetworkData player = otherCollider.GetComponentInParent<PlayerNetworkData>();

        //ignores the non player objects + dead OR unspawned players
        if (player == null || !player.IsSpawned || !player.IsAlive.Value)
            return;

        //locks pickup to prevent more than 1 player picking it up
        isCollected = true;

        if (!ApplyEffect(player))
        {
            //unlock if the effect failed so it could be collected again
            isCollected = false;
            return;
        }

        //de spawn + destroy the pickup across ALL connected clients
        NetworkObject.Despawn(true);
    }

    #endregion

    #region applying effects

    private bool ApplyEffect(PlayerNetworkData player)
    {
        //applies dif effects depending on pickup type
        switch (pickupData.Type)
        {
            case PickupType.Health:
                return player.TryHeal(Mathf.RoundToInt(pickupData.EffectAmount));

            case PickupType.SpeedBoost:
                return player.TryApplySpeedBoost(pickupData.EffectAmount, pickupData.EffectDuration);

            case PickupType.DamageBoost:
                return player.TryApplyDamageBoost(pickupData.EffectAmount, pickupData.EffectDuration);

            default:
                return false;
        }
    }

    #endregion
}