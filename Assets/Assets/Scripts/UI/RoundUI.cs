using UnityEngine;
using TMPro;
//        :3

public class RoundUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //manager + ui refs
    [SerializeField] private NetworkGameManager gameManager;
    [SerializeField] private TMP_Text timerText;
    [SerializeField] private TMP_Text roundStatusText;
    [SerializeField] private TMP_Text roundResultText;
    //refresh
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.1f;
    private float nextRefreshTime;
    //store whats currently displayed (avoids unnecessary ui updates)
    private int lastDisplayedSeconds = -1;
    private string lastDisplayedStatus;
    private string lastDisplayedResult;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void OnEnable()
    {
        //resets cached values so the ui refreshes when enabled
        nextRefreshTime = 0f;
        lastDisplayedSeconds = -1;
        lastDisplayedStatus = null;
        lastDisplayedResult = null;
    }

    private void Update()
    {
        if (gameManager == null)
            return;

        //limits how often game ui is checked
        float currentTime = Time.unscaledTime;

        if (currentTime < nextRefreshTime)
            return;

        nextRefreshTime = currentTime + refreshInterval;
        RefreshRoundDisplay();
    }

    #endregion

    #region refreshing round display

    private void RefreshRoundDisplay()
    {
        //displays connection status IF not in a network session
        if (!gameManager.IsSpawned)
        {
            UpdateDisplay(0, "not connected", string.Empty);
            return;
        }

        //only my host can restart the round
        if (gameManager.RoundFinished)
        {
            UpdateDisplay(0, gameManager.IsServer ? "ROUND IS FINISHED: press R to restart" : "ROUND IS FINISHED: waiting for host", gameManager.RoundResult);
            return;
        }

        //displays synchronized preround countdown
        if (gameManager.RoundCountingDown)
        {
            int countdownSeconds = Mathf.CeilToInt(gameManager.RemainingCountdownTime);

            UpdateDisplay(countdownSeconds, "ROUND STARTING IN...", string.Empty);
            return;
        }

        //round is currently happening
        if (gameManager.RoundStarted)
        {
            int remainingSeconds = Mathf.CeilToInt(gameManager.RemainingRoundTime);
            UpdateDisplay(remainingSeconds, "ROUND IN PROGRESS", string.Empty);
            return;
        }

        //still in the lobby + waiting for players
        UpdateDisplay(0, "waiting for players to ready up", string.Empty);
    }

    #endregion

    #region updating display

    private void UpdateDisplay(int seconds, string status, string result)
    {
        //prevents - timers values
        seconds = Mathf.Max(0, seconds);
        //only updates timer when the displayed second changes
        if (timerText != null && seconds != lastDisplayedSeconds)
        {
            int minutes = seconds / 60;
            int remainingSeconds = seconds % 60;
            //formats timer into minutes + seconds
            timerText.text = $"{minutes:00}:{remainingSeconds:00}";
            lastDisplayedSeconds = seconds;
        }

        //status + result text
        if (roundStatusText != null && status != lastDisplayedStatus)
        {
            roundStatusText.text = status;
            lastDisplayedStatus = status;
        }

        if (roundResultText != null && result != lastDisplayedResult)
        {
            roundResultText.text = result;
            lastDisplayedResult = result;
        }
    }

    #endregion
}