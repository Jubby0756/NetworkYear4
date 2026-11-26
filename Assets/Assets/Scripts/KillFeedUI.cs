using UnityEngine;
using System.Collections.Generic;
using System.Text;
using TMPro;

public class KillFeedUI : MonoBehaviour
{
    [SerializeField] private NetworkGameManager gameManager;
    [SerializeField] private TMP_Text killFeedText;
    [SerializeField, Min(1)] private int maxMessages = 5;
    [SerializeField, Min(0.1f)] private float messageLifetime = 5f;

    //stores message and when itll disappear
    private struct FeedEntry
    {
        public string Message;
        public float ExpiryTime;
    }

    private readonly Queue<FeedEntry> messages = new();
    private readonly StringBuilder feedBuilder = new();

    private void OnEnable()
    {
        if (gameManager != null)
        {
            gameManager.OnKillFeedReceived += AddMessage;
            gameManager.OnRoundStateChanged += OnRoundStateChanged;
        }
        ClearFeed();
    }

    private void OnDisable()
    {
        //unsubscribe so we dont end up with alot of the same message
        if (gameManager != null)
        {
            gameManager.OnKillFeedReceived -= AddMessage;
            gameManager.OnRoundStateChanged -= OnRoundStateChanged;
        }
        ClearFeed();
    }

    private void Update()
    {
        if (messages.Count == 0)
            return;

        if (gameManager == null || !gameManager.IsSpawned)
        {
            ClearFeed();//should clear any leftover messages if disconnected
            return;
        }
        bool changed = false;

        while (messages.Count > 0 && messages.Peek().ExpiryTime <= Time.unscaledTime)
        {
            messages.Dequeue();//get rid of expired messages (oldest ones 1st)
            changed = true;
        }

        if (changed)
        {
            RefreshFeed();//no point updating the text if nothings changed
        }
    }

    private void AddMessage(string message)
    {
        while (messages.Count >= maxMessages)//stops the feed taking up too much of the screen
        {
            messages.Dequeue();
        }

        messages.Enqueue(new FeedEntry
        {
            Message = message,
            ExpiryTime = Time.unscaledTime + messageLifetime
        });

        RefreshFeed();
    }


    private void RefreshFeed()
    {
        if (killFeedText == null)
            return;
        feedBuilder.Clear();

        foreach (FeedEntry entry in messages)
        {
            feedBuilder.AppendLine(entry.Message);
        }

        killFeedText.text = feedBuilder.ToString();
    }

    private void OnRoundStateChanged()
    {
        if (!gameManager.RoundStarted && !gameManager.RoundFinished)
        {
            ClearFeed();//clears feed when goes back to the ready lobby
        }
    }

    private void ClearFeed()
    {
        messages.Clear();
        if (killFeedText != null)
        {
            killFeedText.text = string.Empty;
        }
    }
}