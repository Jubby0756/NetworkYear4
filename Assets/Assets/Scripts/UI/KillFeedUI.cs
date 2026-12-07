using UnityEngine;
using System.Collections.Generic;
using System.Text;
using TMPro;
//            :-)

public class KillFeedUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui + manager refs
    [SerializeField] private NetworkGameManager gameManager;
    [SerializeField] private TMP_Text killFeedText;
    //message feed
    [SerializeField, Min(1)] private int maxMessages = 5;
    [SerializeField, Min(0.1f)] private float messageLifetime = 5f;
    //reuse collections to mimimise memory allocations
    private readonly Queue<FeedEntry> messages = new();
    private readonly StringBuilder feedBuilder = new(512);

    #endregion

    #region structs

    //stores the message + when it disappears
    private struct FeedEntry
    {
        public string Message;
        public float ExpiryTime;
    }

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void OnEnable()
    {
        //subscribes to incoming kills + notifications
        if (gameManager != null)
        {
            gameManager.OnKillFeedReceived += AddMessage;
            gameManager.OnNotificationReceived += AddNotification;
        }

        ClearFeed();
    }

    private void OnDisable()
    {
        //unsubscribes so i dont end up with multiple messages
        if (gameManager != null)
        {
            gameManager.OnKillFeedReceived -= AddMessage;
            gameManager.OnNotificationReceived -= AddNotification;
        }
        ClearFeed();
    }

    private void Update()
    {
        //no point processing an empty feed
        if (messages.Count == 0)
            return;

        //clear any leftover messages if disconnected
        if (gameManager == null || !gameManager.IsSpawned)
        {
            ClearFeed();
            return;
        }

        RemoveExpiredMessages();
    }

    #endregion

    #region remove expired messages

    private void RemoveExpiredMessages()
    {
        float currentTime = Time.unscaledTime;
        bool messagesRemoved = false;

        //get rids of expired messages starting with the oldest
        while (messages.Count > 0 && messages.Peek().ExpiryTime <= currentTime)
        {
            messages.Dequeue();
            messagesRemoved = true;
        }

        //only refreshs text if messages have been removed
        if (messagesRemoved)
        {
            RefreshFeed();
        }
    }

    #endregion

    #region add notifications

    private void AddNotification(string playerName, NotificationType notificationType)
    {
        //prevents player names interfering with the tmp format
        playerName = playerName
                    .Replace('<', '[')
                    .Replace('>', ']')
                    .Replace('\n', ' ')
                    .Replace('\r', ' ');

        //dif colours depending on the notification type
        switch (notificationType)
        {
            case NotificationType.Joined: AddMessage($"<color=#86EFAC>{playerName} joined the game.</color>");
                break;

            case NotificationType.Disconnected: AddMessage($"<color=#FACC15>{playerName} disconnected.</color>");
                break;

            case NotificationType.Reconnected: AddMessage($"<color=#93C5FD>{playerName} reconnected.</color>");
                break;
        }
    }

    #endregion

    #region adding messages

    private void AddMessage(string message)
    {
        if (string.IsNullOrEmpty(message))
            return;
        int messageLimit = Mathf.Max(1, maxMessages);

        //stops feed taking up too much of scene
        while (messages.Count >= messageLimit)
        {
            messages.Dequeue();
        }

        //stores new message as well as its expiry time
        messages.Enqueue(new FeedEntry
        {
            Message = message,
            ExpiryTime = Time.unscaledTime + messageLifetime
        });//works
        RefreshFeed();
    }

    #endregion

    #region refreshing feed

    private void RefreshFeed()
    {
        if (killFeedText == null)
            return;

        //reuses builder instead of creating many strings
        feedBuilder.Clear();
        foreach (FeedEntry feedEntry in messages)
        {
            feedBuilder.AppendLine(feedEntry.Message);
        }
        killFeedText.text = feedBuilder.ToString();
    }

    #endregion

    #region clearing the feed

    private void ClearFeed()
    {
        messages.Clear();
        //avoids clearing text thats already empty
        if (killFeedText != null && !string.IsNullOrEmpty(killFeedText.text))
        {
            killFeedText.text = string.Empty;
        }
    }

    #endregion
}