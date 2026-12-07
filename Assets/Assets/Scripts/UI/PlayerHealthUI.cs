using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;
using TMPro;
//         <o_o>

[DisallowMultipleComponent]
public class PlayerHealthUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //health
    [SerializeField] private Slider localHealthBar;
    [SerializeField] private TMP_Text healthValueText;
    //cached local player ref
    private PlayerNetworkData localPlayer;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        //configure health bar 1 time during initialization
        if (localHealthBar != null)
        {
            localHealthBar.minValue = 0;
            localHealthBar.maxValue = PlayerNetworkData.MaxHealth;
        }
    }

    private void OnEnable()
    {
        RefreshHealth(0);
        SubscribeToEvents();
        TryBindExistingPlayer();
    }

    private void OnDisable()
    {
        UnsubscribeFromEvents();
        ClearPlayer();
        RefreshHealth(0);
    }

    #endregion

    #region subscribe + unsubscribe

    private void SubscribeToEvents()
    {
        //listen for local player spawning + de spawning
        PlayerNetworkData.LocalPlayerSpawned += BindPlayer;
        PlayerNetworkData.LocalPlayerDespawned += UnbindPlayer;
    }

    private void UnsubscribeFromEvents()
    {
        //cleanup static event subscriptions
        PlayerNetworkData.LocalPlayerSpawned -= BindPlayer;
        PlayerNetworkData.LocalPlayerDespawned -= UnbindPlayer;
    }

    #endregion

    #region local player binding

    private void TryBindExistingPlayer()
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null || !manager.IsConnectedClient || manager.SpawnManager == null)
        {
            return;
        }

        //handle cases where player is already spawned
        NetworkObject playerObject = manager.SpawnManager.GetLocalPlayerObject();
        if (playerObject == null || !playerObject.IsSpawned)
            return;
        if (playerObject.TryGetComponent(out PlayerNetworkData player))
        {
            BindPlayer(player);
        }
    }

    private void BindPlayer(PlayerNetworkData player)
    {
        //only bind to valid LOCAl player
        if (player == null || !player.IsSpawned || !player.IsOwner)
        {
            return;
        }

        //prevents cntrl D subscriptions to same player
        if (localPlayer == player)
            return;
        ClearPlayer();
        localPlayer = player;
        //only refresh  ui when networked health changes
        localPlayer.Health.OnValueChanged += OnHealthChanged;
        //displays current health when 1st binding
        RefreshHealth(localPlayer.Health.Value);
    }

    private void UnbindPlayer(PlayerNetworkData player)
    {
        //ignores de spawn events from different players
        if (localPlayer != player)
            return;
        ClearPlayer();
        RefreshHealth(0);
    }

    private void ClearPlayer()
    {
        if (localPlayer != null)
        {
            localPlayer.Health.OnValueChanged -= OnHealthChanged;
        }
        localPlayer = null;
    }

    #endregion

    #region on health changed

    private void OnHealthChanged(int previousValue, int newValue)
    {
        RefreshHealth(newValue);
    }

    #endregion

    #region refresh health

    private void RefreshHealth(int currentHealth)
    {
        //keep displayed health within valid range
        currentHealth = Mathf.Clamp(currentHealth, 0, PlayerNetworkData.MaxHealth);

        if (localHealthBar != null)
        {
            //update slider without triggering own events
            localHealthBar.SetValueWithoutNotify(currentHealth);
        }

        if (healthValueText != null)
        {
            string displayText = $"{currentHealth} / {PlayerNetworkData.MaxHealth}";

            //only update tmp if displayed value is dif
            if (healthValueText.text != displayText)
            {
                healthValueText.text = displayText;
            }
        }
    }

    #endregion
}