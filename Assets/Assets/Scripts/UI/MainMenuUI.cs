using UnityEngine;
using Unity.Netcode;
//     {O o O}

[DisallowMultipleComponent]
public class MainMenuUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //menu ref
    [SerializeField] private GameObject mainMenuPanel;
    //cached network manager ref
    private NetworkManager networkManager;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Start()
    {
        networkManager = NetworkManager.Singleton;
        if (networkManager == null)
        {
            Debug.LogWarning("main menu ui----> network manager aint found");
            return;
        }
        SubscribeToEvents();
        //shows menu if the local player isnt connected
        SetMenuVisible(!networkManager.IsConnectedClient);
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
    }

    #endregion

    #region event subscriptions

    private void SubscribeToEvents()
    {
        //listen for connection AND disconnection events
        networkManager.OnClientConnectedCallback += OnClientConnected;
        networkManager.OnClientStopped += OnClientStopped;
    }

    private void UnsubscribeFromEvents()
    {
        if (networkManager == null)
            return;
        //cleanup subscriptions when the uis destroyed
        networkManager.OnClientConnectedCallback -= OnClientConnected;
        networkManager.OnClientStopped -= OnClientStopped;
    }

    #endregion

    #region on client connected + stopped

    private void OnClientConnected(ulong clientId)
    {
        //ignore connections from other players
        if (clientId != networkManager.LocalClientId)
            return;
        SetMenuVisible(false);
    }

    private void OnClientStopped(bool wasHost)
    {
        //restores menu after leaving the session
        SetMenuVisible(true);
    }

    #endregion

    #region menu visibility

    private void SetMenuVisible(bool isVisible)
    {
        if (mainMenuPanel == null)
            return;
        //only changes visibility if the state is different
        if (mainMenuPanel.activeSelf != isVisible)
        {
            mainMenuPanel.SetActive(isVisible);
        }
    }

    #endregion
}