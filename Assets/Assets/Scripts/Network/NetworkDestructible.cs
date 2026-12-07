using UnityEngine;
using Unity.Netcode;
//        []-[]

[RequireComponent(typeof(NetworkObject))]
public class NetworkDestructible : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //max health
    [SerializeField, Min(1)] private int maxHealth = 50;
    //visual + collider refs
    [SerializeField] private SpriteRenderer objectVisual;
    [SerializeField] private Collider2D objectCollider;
    //dif colours depending on remaining health
    [SerializeField] private Color healthyColour = new Color(0.65f, 0.4f, 0.2f);
    [SerializeField] private Color damagedColour = new Color(0.3f, 0.15f, 0.08f);
    //cached manager ref
    private NetworkGameManager gameManager;

    #endregion

    #region network variable

    //only the server can modify health + all clients can read it
    private readonly NetworkVariable<int> currentHealth = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    #endregion

    #region public field

    public bool IsDestroyed => currentHealth.Value <= 0;

    #endregion




    //////// now the rest of the code ////////////////////

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        //ONLY server needs to manage health + game resets
        if (IsServer)
        {
            gameManager = FindFirstObjectByType<NetworkGameManager>();
            currentHealth.Value = Mathf.Max(1, maxHealth);

            if (gameManager != null)
            {
                gameManager.OnRoundStateChanged += OnRoundStateChanged;
            }
        }

        //all of the clients need to respond to any health changes
        currentHealth.OnValueChanged += OnHealthChanged;
        //applies current state for late joining clients
        ApplyVisualState(currentHealth.Value);
    }

    public override void OnNetworkDespawn()
    {
        //cleanup subscriptions to prevent cntrl D callbacks
        currentHealth.OnValueChanged -= OnHealthChanged;

        if (gameManager != null)
        {
            gameManager.OnRoundStateChanged -= OnRoundStateChanged;
        }
        gameManager = null;
    }

    #endregion

    #region damage

    public bool TakeDamage(int damage)
    {
        //only the server can damage a spawned + fully intact object
        if (!IsSpawned || !IsServer || IsDestroyed || damage <= 0)
            return false;

        //prevents damage outside of an active game
        if (gameManager == null || !gameManager.RoundStarted)
            return false;

        //prevents health dropping under 0
        currentHealth.Value = Mathf.Max(0, currentHealth.Value - damage);
        return true;
    }

    private void OnHealthChanged(int previousHealth, int newHealth)
    {
        ApplyVisualState(newHealth);
    }

    #endregion

    #region apply visual state

    private void ApplyVisualState(int health)
    {
        bool isBroken = health <= 0;

        //destroyed objects can no longer block players or their projectiles
        if (objectCollider != null)
        {
            objectCollider.enabled = !isBroken;
        }

        if (objectVisual == null)
            return;
        objectVisual.enabled = !isBroken;

        //there is no point calculating the colour if the object is hidden
        if (isBroken)
            return;

        //calc remaining health (value between 0 + 1)
        float healthRatio = Mathf.Clamp01((float)health / Mathf.Max(1, maxHealth));

        //slowly changes colour as the object takes damage
        objectVisual.color = Color.Lerp(damagedColour, healthyColour, healthRatio);
    }

    #endregion

    #region round reset

    private void OnRoundStateChanged()
    {
        //restores destructible objects before the next game starts
        if (gameManager.CurrentRoundState == RoundState.Countdown)
        {
            ResetDestructible();
        }
    }

    public void ResetDestructible()
    {
        if (!IsSpawned || !IsServer)
            return;

        //restores health which also restores collider + visual
        currentHealth.Value = Mathf.Max(1, maxHealth);
    }

    #endregion
}