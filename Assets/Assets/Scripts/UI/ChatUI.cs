using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using TMPro;
//      o.O

public class ChatUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui refs
    [SerializeField] private TMP_Text chatMessages;
    [SerializeField] private TMP_InputField chatInput;
    //chat
    [SerializeField, Range(1, 20)] private int maxMessages = 6;
    //stores messages in the order its received
    private readonly Queue<string> messages = new();
    //cached manager ref
    private NetworkGameManager gameManager;
    private int lastChatClosedFrame = -1;

    #endregion

    #region constants

    private const int MaxMessageLength = 100;

    #endregion

    #region public fields

    //allows other scripts to block gameplay input whilst ur typing
    public static bool IsTyping { get; private set; }

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        ConfigureChat();
    }

    private void OnEnable()
    {
        SubscribeToEvents();
        messages.Clear();
        RefreshDisplay();
    }

    private void OnDisable()
    {
        //cleanup subscriptions to prevent cntrl D callbacks
        UnsubscribeFromEvents();
        IsTyping = false;
        if (chatInput != null)
        {
            chatInput.DeactivateInputField();
            chatInput.SetTextWithoutNotify(string.Empty);
        }
        messages.Clear();
        RefreshDisplay();
    }

    private void Update()
    {
        //clears chat + resets input IF disconnected
        if (gameManager == null || !gameManager.IsSpawned)
        {
            if (IsTyping)
                CloseChat();
            if (messages.Count > 0)
            {
                messages.Clear();
                RefreshDisplay();
            }
            return;
        }
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        //prevents enter reopening chat on same frame its closed
        if (!IsTyping && Time.frameCount != lastChatClosedFrame && keyboard.enterKey.wasPressedThisFrame)
        {
            OpenChat();
        }
    }

    #endregion

    #region configure chat

    private void ConfigureChat()
    {
        //disables rich text so players cant inject the tmp format
        if (chatMessages != null)
        {
            chatMessages.richText = false;
        }

        if (chatInput == null)
            return;

        if (chatInput.textComponent != null)
        {
            chatInput.textComponent.richText = false;
        }

        //restricts message length + prevents multiline inputs displayed
        chatInput.characterLimit = MaxMessageLength;
        chatInput.lineType = TMP_InputField.LineType.SingleLine;
    }

    #endregion

    #region subscribe to events

    private void SubscribeToEvents()
    {
        //network message callbacks
        if (gameManager != null)
        {
            gameManager.OnChatMessageReceived += HandleChatMessage;
            gameManager.OnNotificationReceived += HandleNotification;
            gameManager.OnKillFeedReceived += HandleKillFeed;
        }

        //local input callbacks
        if (chatInput != null)
        {
            chatInput.onSelect.AddListener(HandleInputSelected);
            chatInput.onDeselect.AddListener(HandleInputDeselected);
            chatInput.onSubmit.AddListener(SubmitMessage);
        }
    }

    private void UnsubscribeFromEvents()
    {
        if (gameManager != null)
        {
            gameManager.OnChatMessageReceived -= HandleChatMessage;
            gameManager.OnNotificationReceived -= HandleNotification;
            gameManager.OnKillFeedReceived -= HandleKillFeed;
        }

        if (chatInput != null)
        {
            chatInput.onSelect.RemoveListener(HandleInputSelected);
            chatInput.onDeselect.RemoveListener(HandleInputDeselected);
            chatInput.onSubmit.RemoveListener(SubmitMessage);
        }
    }

    #endregion

    #region opening + closing chat

    private void OpenChat()
    {
        if (chatInput == null)
            return;
        IsTyping = true;
        //focuss input field so the player can type immediately
        chatInput.Select();
        chatInput.ActivateInputField();
    }

    private void CloseChat()
    {
        IsTyping = false;
        lastChatClosedFrame = Time.frameCount;
        if (chatInput == null)
            return;
        chatInput.DeactivateInputField();
        EventSystem eventSystem = EventSystem.current;

        //removes ui focus so gameplay input can resume
        if (eventSystem != null && eventSystem.currentSelectedGameObject == chatInput.gameObject)
        {
            eventSystem.SetSelectedGameObject(null);
        }
    }

    #endregion

    #region input callbacks

    private void HandleInputSelected(string value)
    {
        IsTyping = true;
    }

    private void HandleInputDeselected(string value)
    {
        IsTyping = false;
        lastChatClosedFrame = Time.frameCount;
    }

    #endregion

    #region submitting messages

    private void SubmitMessage(string message)
    {
        //only send valid messages whilst being connected
        if (gameManager != null && gameManager.IsSpawned &&
            !string.IsNullOrWhiteSpace(message))
        {
            gameManager.SendChatMessage(message.Trim());
        }

        //clears input without triggering anymore callbacks
        if (chatInput != null)
        {
            chatInput.SetTextWithoutNotify(string.Empty);
        }
        CloseChat();
    }

    #endregion

    #region handling network messages

    private void HandleChatMessage(string senderName, string message)
    {
        AddMessage($"{senderName}: {message}");
    }

    private void HandleNotification(string playerName, NotificationType notificationType)
    {
        //displays dif messages depending on notification type
        switch (notificationType)
        {
            case NotificationType.Joined: AddMessage($"{playerName} joined the game.");
                break;

            case NotificationType.Disconnected: AddMessage($"{playerName} left the game.");
                break;

            case NotificationType.Reconnected: AddMessage($"{playerName} reconnected.");
                break;
        }
    }

    private void HandleKillFeed(string message)
    {
        AddMessage(message);
    }

    #endregion

    #region add message

    private void AddMessage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        messages.Enqueue(message);
        int messageLimit = Mathf.Max(1, maxMessages);

        //removing old messages to keep the chat within limits
        while (messages.Count > messageLimit)
        {
            messages.Dequeue();
        }
        RefreshDisplay();
    }

    #endregion

    #region refreshing display

    private void RefreshDisplay()
    {
        if (chatMessages == null)
            return;

        //combines stored messages into 1 display string
        string displayText = string.Join("\n", messages);

        //only update tmp if the contents have  in factchanged
        if (chatMessages.text != displayText)
        {
            chatMessages.text = displayText;
        }
    }

    #endregion
}