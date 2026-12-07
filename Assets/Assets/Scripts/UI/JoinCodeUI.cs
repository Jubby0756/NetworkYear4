using UnityEngine;
using Unity.Netcode;
using TMPro;

[DisallowMultipleComponent]
public class JoinCodeUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    [SerializeField] private TMP_Text joinCodeText;
    [SerializeField] private RelayManager relayManager;

    #endregion






    ////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        //only display the code when hosting
        bool showJoinCode =
                            manager != null &&
                            manager.IsHost &&
                            manager.IsListening &&
                            relayManager != null &&
                            !string.IsNullOrEmpty(relayManager.JoinCode);

        if (joinCodeText == null)
            return;

        if (showJoinCode)
        {
            string displayText = $"Join Code: {relayManager.JoinCode}";

            if (joinCodeText.text != displayText)
                joinCodeText.text = displayText;
        }

        if (joinCodeText.enabled != showJoinCode)
            joinCodeText.enabled = showJoinCode;
    }

    private void OnDisable()
    {
        if (joinCodeText != null)
            joinCodeText.enabled = false;
    }

    #endregion
}