using UnityEngine;
using Unity.Netcode;
using TMPro;
//      (^^)

public class PowerUpUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui ref
    [SerializeField] private TMP_Text powerUpText;
    //refresh
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.1f;
    //cached local player ref
    private PlayerNetworkData playerData;
    //next refresh timing
    private float nextRefreshTime;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void OnEnable()
    {
        ResetDisplay();
    }

    private void Update()
    {
        if (powerUpText == null)
            return;

        NetworkManager manager = NetworkManager.Singleton;

        //clear cached data + ui when ur disconnected
        if (manager == null || !manager.IsConnectedClient)
        {
            playerData = null;
            ResetDisplay();
            return;
        }

        //find local player if the cached ref aint invalid
        if (playerData == null || !playerData.IsSpawned || !playerData.IsOwner)
        {
            playerData = null;
            if (!TryCacheLocalPlayer(manager))
            {
                ResetDisplay();
                return;
            }
        }

        //right away clear powerup info when dead
        if (!playerData.IsAlive.Value)
        {
            ResetDisplay();
            return;
        }

        //use synced server time for consistent countdowns
        double serverTime = manager.ServerTime.Time;
        double speedTimeRemaining = playerData.SpeedBoostEndTime.Value - serverTime;
        double damageTimeRemaining = playerData.DamageBoostEndTime.Value - serverTime;

        //skip the countdown updates if both effects are expired
        if (speedTimeRemaining <= 0d && damageTimeRemaining <= 0d)
        {
            ResetDisplay();
            return;
        }

        float currentTime = Time.unscaledTime;
        //limit how often countdown text refreshes
        if (currentTime < nextRefreshTime)
            return;
        nextRefreshTime = currentTime + refreshInterval;
        RefreshDisplay(speedTimeRemaining, damageTimeRemaining);
    }

    private void OnDisable()
    {
        playerData = null;
        ResetDisplay();
    }

    #endregion

    #region ltry cache local player

    private bool TryCacheLocalPlayer(NetworkManager manager)
    {
        if (manager.SpawnManager == null)
            return false;

        NetworkObject localPlayer = manager.SpawnManager.GetLocalPlayerObject();

        if (localPlayer == null || !localPlayer.IsSpawned)
            return false;

        if (!localPlayer.TryGetComponent(out PlayerNetworkData player))
            return false;

        //only display powerups belonging to local player
        if (!player.IsSpawned || !player.IsOwner)
            return false;
        playerData = player;
        return true;
    }

    #endregion

    #region refresh display

    private void RefreshDisplay(double speedTimeRemaining, double damageTimeRemaining)
    {
        string displayText = string.Empty;
        //display remaining speed boost amount
        if (speedTimeRemaining > 0d)
        {
            displayText =
                $"<color=#60A5FA>Speed Boost: {speedTimeRemaining:F1}s</color>";
        }

        //display remaining damage boost amount
        if (damageTimeRemaining > 0d)
        {
            //only addon a new line if both effects are active
            if (displayText.Length > 0)
            {
                displayText += "\n";
            }

            displayText += $"<color=#FACC15>Damage Boost: {damageTimeRemaining:F1}s</color>";
        }
        SetDisplayText(displayText);
    }

    #endregion

    #region ui helpss

    private void ResetDisplay()
    {
        nextRefreshTime = 0f;
        SetDisplayText(string.Empty);
    }

    private void SetDisplayText(string displayText)
    {
        if (powerUpText == null)
            return;
        //only update tmp if the displayed text is different
        if (powerUpText.text != displayText)
        {
            powerUpText.text = displayText;
        }
    }

    #endregion
}