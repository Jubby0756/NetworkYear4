using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using System.Collections.Generic;
using System.Text;
using TMPro;

public class ScoreboardUI : MonoBehaviour
{
    [SerializeField] private GameObject scoreboardPanel;
    [SerializeField] private TMP_Text scoreboardText;
    [SerializeField, Min(0.1f)] private float refreshInterval = 0.25f;

    private float nextRefreshTime;
    
    private readonly List<PlayerNetworkData> players = new();
    private readonly StringBuilder scoreboardBuilder = new();
    //reuse these rather than creating new ones every refresh^^^

    private void Start()
    {
        scoreboardPanel.SetActive(false);
    }

    private void Update()
    {
        if (scoreboardPanel == null || scoreboardText == null)
            return;
        NetworkManager manager = NetworkManager.Singleton;

        //hold TAB to view the scoreboard while connected
        bool showScoreboard = manager != null &&
                              manager.IsConnectedClient &&
                              Keyboard.current != null &&
                              Keyboard.current.tabKey.isPressed;

        if (scoreboardPanel.activeSelf != showScoreboard)
        {
            scoreboardPanel.SetActive(showScoreboard);

            //refresh straight away when opening it
            if (showScoreboard)
            {
                RefreshScoreboard();
                nextRefreshTime = Time.unscaledTime + refreshInterval;
            }
        }

        //no point updating it if nobody can see it
        if (!showScoreboard)
            return;

        //refresh every 0.25? seconds rather than every frame
        if (Time.unscaledTime >= nextRefreshTime)
        {
            RefreshScoreboard();
            nextRefreshTime = Time.unscaledTime + refreshInterval;
        }
    }

    private void RefreshScoreboard()
    {
        players.Clear();
        PlayerNetworkData[] activePlayers =
            FindObjectsByType<PlayerNetworkData>(FindObjectsSortMode.None);

        //only include players currently spawned in the game
        foreach (PlayerNetworkData player in activePlayers)
        {
            if (player.IsSpawned)
            {
                players.Add(player);
            }
        }

        players.Sort(ComparePlayers);
        scoreboardBuilder.Clear();
        scoreboardBuilder.AppendLine("<b>SCOREBOARD</b>");
        scoreboardBuilder.AppendLine();
        scoreboardBuilder.AppendLine("RANK | PLAYER | SCORE | KILLS | DEATHS");
        scoreboardBuilder.AppendLine();

        //build a row for each player in ranking order
        for (int i = 0; i < players.Count; i++)
        {
            PlayerNetworkData player = players[i];

            scoreboardBuilder.AppendLine(
                $"{i + 1} | " +
                $"{player.PlayerName.Value} | " +
                $"{player.Score.Value} | " +
                $"{player.Kills.Value} | " +
                $"{player.Deaths.Value}");
        }

        scoreboardBuilder.AppendLine();
        scoreboardBuilder.AppendLine("release TAB to close");

        scoreboardText.text = scoreboardBuilder.ToString();
    }

    //sorting the scoreboard now

    private static int ComparePlayers(PlayerNetworkData a, PlayerNetworkData b)
    {
        //highest score 1st
        int scoreComparison = b.Score.Value.CompareTo(a.Score.Value);

        if (scoreComparison != 0)
            return scoreComparison;

        //if scores are tied compare da kills
        int killComparison = b.Kills.Value.CompareTo(a.Kills.Value);
        if (killComparison != 0)
            return killComparison;

        //fewer deaths ranks higher
        int deathComparison = a.Deaths.Value.CompareTo(b.Deaths.Value);
        if (deathComparison != 0)
            return deathComparison;

        //newnew keeps order consistent if all stats are the same
        return a.OwnerClientId.CompareTo(b.OwnerClientId);
    }
}