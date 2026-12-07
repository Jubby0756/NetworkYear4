using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using System.Collections.Generic;
using System.Text;
using TMPro;
//           0(^_^)0

public class ScoreboardUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //scoreboard refs
    [SerializeField] private GameObject scoreboardPanel;
    [SerializeField] private TMP_Text scoreboardText;
    //refresh
    [SerializeField, Min(0.1f)] private float refreshInterval = 0.25f;
    private float nextRefreshTime;
    private string lastScoreboardContent = string.Empty;
    //reuse collections to reduce memory allocations
    private readonly List<PlayerNetworkData> players = new(4);
    private readonly StringBuilder scoreboardBuilder = new(512);

    #endregion



    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Start()
    {
        //hide scoreboard until player holds tab
        if (scoreboardPanel != null)
        {
            scoreboardPanel.SetActive(false);
        }
    }

    private void Update()
    {
        if (scoreboardPanel == null || scoreboardText == null)
            return;

        NetworkManager manager = NetworkManager.Singleton;
        Keyboard keyboard = Keyboard.current;

        //HOLD TAB to view scoreboard whilst connected AND not typing
        bool showScoreboard =
                            manager != null &&
                            manager.IsConnectedClient &&
                            !ChatUI.IsTyping &&
                            keyboard != null &&
                            keyboard.tabKey.isPressed;
        float currentTime = Time.unscaledTime;

        //only change panel visibility when necessary
        if (scoreboardPanel.activeSelf != showScoreboard)
        {
            scoreboardPanel.SetActive(showScoreboard);

            if (showScoreboard)
            {
                RefreshScoreboard(manager);
                nextRefreshTime = currentTime + refreshInterval;
            }
        }

        //avoid processing whilst scoreboard is hidden
        if (!showScoreboard)
            return;

        //limits how often scoreboard refreshes
        if (currentTime >= nextRefreshTime)
        {
            RefreshScoreboard(manager);
            nextRefreshTime = currentTime + refreshInterval;
        }
    }

    #endregion

    #region collecting players data

    private void CollectPlayers(NetworkManager manager)
    {
        //reuse the existing list instead of creating a new one
        players.Clear();

        //uses netcodes existing collection instead of searching the scene
        foreach (NetworkObject networkObject in manager.SpawnManager.SpawnedObjectsList)
        {
            //ignore unspawned objects + non player objects
            if (networkObject == null || !networkObject.IsSpawned || !networkObject.IsPlayerObject)
            {
                continue;
            }

            if (networkObject.TryGetComponent(out PlayerNetworkData player))
            {
                players.Add(player);
            }
        }
        //sorts players based on the current stats
        players.Sort(ComparePlayers);
    }

    #endregion

    #region refreshs scoreboard

    private void RefreshScoreboard(NetworkManager manager)
    {
        if (manager == null || manager.SpawnManager == null)
            return;

        CollectPlayers(manager);

        string updatedContent = BuildScoreboardContent();

        //avoids unnecessary tmp updates if nothings changed
        if (updatedContent != lastScoreboardContent)
        {
            scoreboardText.text = updatedContent;
            lastScoreboardContent = updatedContent;
        }
    }

    #endregion

    #region build scoreboard content

    private string BuildScoreboardContent()
    {
        //reuse string builder to reduce temporary string allocations
        scoreboardBuilder.Clear();
        scoreboardBuilder.AppendLine("<b>SCOREBOARD</b>");
        scoreboardBuilder.AppendLine();
        scoreboardBuilder.AppendLine("RANK | PLAYER | SCORE | KILLS | DEATHS");
        scoreboardBuilder.AppendLine();

        for (int i = 0; i < players.Count; i++)
        {
            PlayerNetworkData player = players[i];

            //prevents player names from being interpreted as tmp tags
            string safePlayerName = player.PlayerName.Value
                                    .ToString()
                                    .Replace('<', '[')
                                    .Replace('>', ']')
                                    .Replace('\n', ' ')
                                    .Replace('\r', ' ');

            //append directly instead of creating separate row strings
            scoreboardBuilder
                            .Append(i + 1)
                            .Append(" | ")
                            .Append(safePlayerName)
                            .Append(" | ")
                            .Append(player.Score.Value)
                            .Append(" | ")
                            .Append(player.Kills.Value)
                            .Append(" | ")
                            .Append(player.Deaths.Value)
                            .AppendLine();
        }
        scoreboardBuilder.AppendLine();
        scoreboardBuilder.AppendLine("release TAB to close");
        return scoreboardBuilder.ToString();
    }

    #endregion

    #region compare players

    private static int ComparePlayers(PlayerNetworkData a, PlayerNetworkData b)
    {
        //top score 1st
        int scoreComparison = b.Score.Value.CompareTo(a.Score.Value);
        if (scoreComparison != 0)
            return scoreComparison;

        //if scores match prioritize most kills
        int killComparison = b.Kills.Value.CompareTo(a.Kills.Value);
        if (killComparison != 0)
            return killComparison;

        //if kills match prioritize least deaths
        int deathComparison = a.Deaths.Value.CompareTo(b.Deaths.Value);
        if (deathComparison != 0)
            return deathComparison;

        //consistent ordering if all the stats match
        return a.OwnerClientId.CompareTo(b.OwnerClientId);
    }

    #endregion
}