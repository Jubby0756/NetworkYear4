using UnityEngine;
using Unity.Netcode;
using TMPro;
//     im running out of faces :)

public class SpectatorUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui refs
    [SerializeField] private TMP_Text livesText;
    [SerializeField] private TMP_Text spectatorText;
    //refresh
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.1f;
    //cached local player + spectator refs
    private PlayerNetworkData localPlayer;
    private SpectatorController spectatorController;
    //next refresh timing
    private float nextRefreshTime;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void OnEnable()
    {
        nextRefreshTime = 0f;
        ClearDisplay();
    }

    private void Update()
    {
        float currentTime = Time.unscaledTime;
        //limits how often the ui refreshesssss
        if (currentTime < nextRefreshTime)
            return;

        nextRefreshTime = currentTime + refreshInterval;
        NetworkManager manager = NetworkManager.Singleton;
        //clear cached refs + ui when disconnected
        if (manager == null || !manager.IsConnectedClient)
        {
            ClearPlayerReferences();
            ClearDisplay();
            return;
        }

        //find local player if the cached ref is no longer valid
        if (localPlayer == null || !localPlayer.IsSpawned || !localPlayer.IsOwner)
        {
            ClearPlayerReferences();
            if (!TryCacheLocalPlayer(manager))
            {
                ClearDisplay();
                return;
            }
        }
        UpdateLivesDisplay();
        UpdateSpectatorDisplay();
    }

    private void OnDisable()
    {
        ClearPlayerReferences();
        ClearDisplay();
    }

    #endregion

    #region local player caching

    private bool TryCacheLocalPlayer(NetworkManager manager)
    {
        if (manager.SpawnManager == null)
            return false;
        NetworkObject playerObject = manager.SpawnManager.GetLocalPlayerObject();

        if (playerObject == null || !playerObject.IsSpawned)
            return false;
        if (!playerObject.TryGetComponent(out PlayerNetworkData player))
            return false;
        //only use data belonging to local player
        if (!player.IsSpawned || !player.IsOwner)
            return false;
        localPlayer = player;

        //cache spectator controller along with player data
        playerObject.TryGetComponent(out spectatorController);
        return true;
    }

    private void ClearPlayerReferences()
    {
        localPlayer = null;
        spectatorController = null;
    }

    #endregion

    #region update lives display

    private void UpdateLivesDisplay()
    {
        int remainingLives = localPlayer.RemainingLives;
        //this changes colour depending on remaining lives
        Color colour = remainingLives > 1
                       ? Color.green
                       : remainingLives == 1
                       ? Color.yellow
                       : Color.red;
        SetText(livesText, $"Lives: {remainingLives}", colour);
    }

    #endregion

    #region update spectator display

    private void UpdateSpectatorDisplay()
    {
        //only display spectator info if spectating
        if (spectatorController == null ||
            !spectatorController.IsSpectating)
        {
            SetText(spectatorText, string.Empty, Color.white);
            return;
        }

        PlayerNetworkData spectatedPlayer = spectatorController.SpectatedPlayer;
        //check IF current target is still in fact valid
        bool isTargetValid = spectatedPlayer != null && spectatedPlayer.IsSpawned && spectatedPlayer.IsAlive.Value; string displayText;

        if (isTargetValid)
        {
            displayText = $"ELIMINATED\nWatching: {spectatedPlayer.PlayerName.Value}\n" + "Left / Right Arrow to switch";
        }
        else
        {
            displayText = "ELIMINATED\nNo surviving players to spectate";
        }
        SetText(spectatorText, displayText, Color.white);
    }

    #endregion

    #region ui helpers

    private void SetText(TMP_Text targetText, string displayText, Color colour)
    {
        if (targetText == null)
            return;

        //only update tmp if displayed text or colours are dif
        if (targetText.text != displayText)
        {
            targetText.text = displayText;
        }

        if (targetText.color != colour)
        {
            targetText.color = colour;
        }
    }

    private void ClearDisplay()
    {
        SetText(livesText, string.Empty, Color.white);
        SetText(spectatorText, string.Empty, Color.white);
    }

    #endregion
}