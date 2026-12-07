using UnityEngine;
using Unity.Netcode;
//     (9o9)
[DisallowMultipleComponent]
public class MinimapUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //minimap camera + panel refs
    [SerializeField] private Camera minimapCamera;
    [SerializeField] private GameObject minimapPanel;
    //cached network manager ref
    private NetworkManager networkManager;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        //hide da minimap until connected
        SetMinimapVisible(false);
    }

    private void OnEnable()
    {
        networkManager = NetworkManager.Singleton;
        if (networkManager == null)
            return;
        SubscribeToEvents();
        //apply current connection state
        SetMinimapVisible(networkManager.IsConnectedClient);
    }

    private void OnDisable()
    {
        UnsubscribeFromEvents();
        SetMinimapVisible(false);
        networkManager = null;
    }

    #endregion


    #region event subscriptions

    private void SubscribeToEvents()
    {
        //listen for connection + disconnection events
        networkManager.OnClientConnectedCallback += OnClientConnected;
        networkManager.OnClientStopped += OnClientStopped;
    }

    private void UnsubscribeFromEvents()
    {
        if (networkManager == null)
            return;
        //cleanups subscriptions to prevent cntrl d callbacks
        networkManager.OnClientConnectedCallback -= OnClientConnected;
        networkManager.OnClientStopped -= OnClientStopped;
    }

    #endregion

    #region on client connected + disconnected

    private void OnClientConnected(ulong clientId)
    {
        //ignores connections from other players
        if (clientId != networkManager.LocalClientId)
            return;
        SetMinimapVisible(true);
    }

    private void OnClientStopped(bool wasHost)
    {
        //hides minimap when leaving game
        SetMinimapVisible(false);
    }

    #endregion

    #region set minimap visibility

    private void SetMinimapVisible(bool isVisible)
    {
        //only renders minimap whilst connected
        if (minimapCamera != null && minimapCamera.enabled != isVisible)
        {
            minimapCamera.enabled = isVisible;
        }
        //only update panel visibility if the state is different
        if (minimapPanel != null && minimapPanel.activeSelf != isVisible)
        {
            minimapPanel.SetActive(isVisible);
        }
    }

    #endregion
}