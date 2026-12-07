using UnityEngine;
using TMPro;

[DisallowMultipleComponent]
public class ConnectionStatusUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui + relay refs
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private RelayManager relayManager;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void OnEnable()
    {
        if (relayManager == null)
            return;
        //subscribes to connection status changes
        relayManager.OnStatusChanged += UpdateStatus;
        //display the current status when the menu opens
        UpdateStatus(relayManager.StatusMessage);
    }

    private void OnDisable()
    {
        //remove subscriptions when menu closes
        if (relayManager != null)
        {
            relayManager.OnStatusChanged -= UpdateStatus;
        }
    }

    #endregion

    #region status display

    private void UpdateStatus(string message)
    {
        if (statusText == null)
            return;

        message ??= string.Empty;

        //only update tmp if the message is dif
        if (statusText.text != message)
        {
            statusText.text = message;
        }
    }

    #endregion
}