using UnityEngine;
using TMPro;

public class RoundUI : MonoBehaviour
{
    [SerializeField] private NetworkGameManager gameManager;
    [SerializeField] private TMP_Text timerText;
    [SerializeField] private TMP_Text roundStatusText;
    [SerializeField] private TMP_Text roundResultText;

    //store whats currently displayed to avoid unnecessary UI updates
    private int lastDisplayedSeconds = -1;
    private string lastStatus;
    private string lastResult;

    private void Update()
    {
        if (gameManager == null)
            return;

        if (!gameManager.IsSpawned)
        {
            UpdateDisplay(0, "not connected", "");
            return;
        }

        //only host can restart the round
        if (gameManager.RoundFinished)
        {
            UpdateDisplay(
                0,
                gameManager.IsServer
                    ? "ROUND IS FINISHED: press R to restart"
                    : "ROUND IS FINISHED: waiting for host",
                gameManager.RoundResult
            );
            return;
        }

        //round is currently being played
        if (gameManager.RoundStarted)
        {
            int remainingSeconds = Mathf.CeilToInt(gameManager.RemainingRoundTime);

            UpdateDisplay(remainingSeconds, "ROUND IN PROGRESS", "");

            return;
        }

        //still in the lobby
        UpdateDisplay(0, "waiting for players to ready up", "");
    }

    private void UpdateDisplay(int seconds, string status, string result)
    {
        //only update the timer when the displayed second changes
        if (timerText != null && seconds != lastDisplayedSeconds)
        {
            int minutes = seconds / 60;
            int remainingSeconds = seconds % 60;

            //display
            timerText.text = $"{minutes:00}:{remainingSeconds:00}";
            lastDisplayedSeconds = seconds;
        }

        //same same for status and result text
        if (roundStatusText != null && status != lastStatus)
        {
            roundStatusText.text = status;
            lastStatus = status;
        }

        if (roundResultText != null && result != lastResult)
        {
            roundResultText.text = result;
            lastResult = result;

        }
    }
}