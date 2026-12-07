using UnityEngine;
using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

[DisallowMultipleComponent]
public class RelayManager : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //relay connection settings
    private const int MaxClients = 3;
    private const string ConnectionType = "dtls";
    private bool isConnecting;

    #endregion

    #region public fields

    //getters + setters
    public bool IsInitialized { get; private set; }
    public bool IsConnecting => isConnecting;
    public string JoinCode { get; private set; }
    public string StatusMessage { get; private set; }
    //notify ui when connection status changes
    public event Action<string> OnStatusChanged;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private async void Start()
    {
        await InitializeServices();
    }

    #endregion

    #region service initialisation

    private async Task InitializeServices()
    {
        SetStatus("Connecting to Unity Services...");

        try
        {
            //initialize unity gaming services
            await UnityServices.InitializeAsync();

            //sign in anonymously
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            IsInitialized = true;
            SetStatus(string.Empty);
            Debug.Log("unity services have in deed initialized successfully :XDXDXDXXD");
        }
        catch (Exception exception)
        {
            IsInitialized = false;
            SetStatus("unable to connect to Unity Services");

            Debug.LogError($"unity services initialization failed {exception.Message}");
        }
    }

    #endregion

    #region connection validation

    private bool CanConfigureRelay(NetworkManager manager)
    {
        if (isConnecting)
            return false;

        if (!IsInitialized)
        {
            SetStatus("US aintready.");
            return false;
        }

        if (manager == null)
        {
            SetStatus("network manager not found...NOT");
            return false;
        }

        if (manager.IsListening)
        {
            SetStatus("already hosting OR connected :))");
            return false;
        }
        return true;
    }

    #endregion

    #region configure host relay

    public async Task<bool> ConfigureHostRelay()
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (!CanConfigureRelay(manager))
            return false;

        if (!manager.TryGetComponent(out UnityTransport transport))
        {
            SetStatus("network transport not available.");

            Debug.LogError("unity transport aint been found");
            return false;
        }
        isConnecting = true;
        JoinCode = string.Empty;
        SetStatus("Creating lobby...");

        try
        {
            //allocate relay space for 3 clients plus the host pleaseee
            Allocation hostAllocation = await RelayService.Instance.CreateAllocationAsync(MaxClients);

            //generating join code
            string generatedCode = await RelayService.Instance.GetJoinCodeAsync(hostAllocation.AllocationId);

            //configuring transport to use relay instead of direct ip
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(hostAllocation, ConnectionType));

            JoinCode = generatedCode;
            SetStatus("lobby created :D starting host...");
            Debug.Log($"join code -------> {JoinCode}");
            return true;
        }
        catch (Exception exception)
        {
            SetStatus("unable to create lobby :( please try again");
            Debug.LogError($"host setup failed {exception.Message}");
            return false;
        }
        finally
        {
            isConnecting = false;
        }
    }

    #endregion

    #region relay client setup

    public async Task<bool> ConfigureClientRelay(string joinCode)
    {
        NetworkManager manager = NetworkManager.Singleton;

        //prevent cntrl D connection attempts
        if (!CanConfigureRelay(manager))
            return false;

        //validate + format the supplied code
        if (string.IsNullOrWhiteSpace(joinCode))
        {
            SetStatus("please enter a join code");
            Debug.LogWarning("enter a join code first");
            return false;
        }

        joinCode = joinCode.Trim().ToUpperInvariant();
        if (!manager.TryGetComponent(out UnityTransport transport))
        {
            SetStatus("network transport not available");
            Debug.LogError("unity transport not found");
            return false;
        }

        isConnecting = true;
        JoinCode = string.Empty;
        SetStatus("joining lobby...");

        try
        {
            ///find hosts relay allocation
            JoinAllocation joinAllocation = await RelayService.Instance.JoinAllocationAsync(joinCode);

            //configure client transport
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(joinAllocation, ConnectionType));

            JoinCode = joinCode;
            SetStatus("lobby found, connecting...");
            Debug.Log($"relay client configured --> {JoinCode}");
            return true;
        }
        catch (RelayServiceException exception)
        {
            SetStatus("Unable to join. Check the code or lobby availability");
            Debug.LogWarning($"relay join failed {exception.Message}");
            return false;
        }
        catch (Exception exception)
        {
            SetStatus("connection has failed, please try again");
            Debug.LogError($"failed to join {exception.Message}");
            return false;
        }
        finally
        {
            isConnecting = false;
        }
    }

    #endregion

    #region connection status

    public void SetStatus(string message)
    {
        //ONLY notify UI if the message has changed
        if (StatusMessage == message)
            return;
        StatusMessage = message;
        OnStatusChanged?.Invoke(message);
    }

    #endregion
}