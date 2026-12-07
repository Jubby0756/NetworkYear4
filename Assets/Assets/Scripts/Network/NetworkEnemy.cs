using UnityEngine;
using Unity.Netcode;
//          (o_0)

[RequireComponent(typeof(Rigidbody2D))]
public class NetworkEnemy : NetworkBehaviour
{
    //////// class member declarations /////////
    
    #region private fields
    //enemy
    [SerializeField] private EnemyData enemyData;
    [SerializeField] private SpriteRenderer enemyVisual;
    //target
    [SerializeField, Min(0.1f)] private float targetRefreshInterval = 0.25f;
    //health
    public NetworkVariable<int> Health = new(30);
    //component ref
    private Rigidbody2D rb;
    private NetworkGameManager gameManager;
    //cached target + the behaviour timers
    private PlayerNetworkData currentTarget;
    private float nextTargetSearchTime;
    private float nextAttackTime;
    //all available enemy behaviour states
    private enum EnemyState
    {
        Idle,
        Chase,
        Attack
    }

    private EnemyState currentState = EnemyState.Idle;

    #endregion



    //////// now the rest of the code ////////////////////

    #region unity + network lifecycle

    private void Awake()
    {
        //cache the physics component
        rb = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        //only the server simulates enemies physics
        rb.simulated = IsServer;
        if (enemyData == null)
        {
            Debug.LogError("AAAAAA enemy data is missing");
            return;
        }

        //applies the configured enemy visual locally
        if (enemyVisual != null)
        {
            enemyVisual.color = enemyData.EnemyColour;
        }

        if (IsServer)
        {
            //initialize authoritative enemy health
            Health.Value = enemyData.MaxHealth;
            gameManager = FindFirstObjectByType<NetworkGameManager>();
            //initialize enemies behaviour state
            currentTarget = null;
            currentState = EnemyState.Idle;
            nextTargetSearchTime = 0f;
            nextAttackTime = 0f;
        }
    }

    public override void OnNetworkDespawn()
    {
        //will disable physics simulation following network de spawn
        rb.simulated = false;
    }

    #endregion

    #region managing enemies state

    private void FixedUpdate()
    {
        //only processs enemy behaviour on the server
        if (!IsSpawned || !IsServer || enemyData == null)
            return;
        //disables enemy behaviour outside an active game
        if (gameManager == null || !gameManager.RoundStarted)
        {
            currentState = EnemyState.Idle;
            currentTarget = null;
            return;
        }

        //refreshs the cached target everysooften instead of searching for players during every single physics update
        if (Time.time >= nextTargetSearchTime)
        {
            currentTarget = FindNearestPlayer();
            nextTargetSearchTime = Time.time + targetRefreshInterval;
        }
        UpdateEnemyState();

        //executes the behaviour associated with the current state
        switch (currentState)
        {
            case EnemyState.Idle:
                break;

            case EnemyState.Chase:
                ChaseTarget();
                break;

            case EnemyState.Attack:
                AttackTarget();
                break;
        }
    }

    private void UpdateEnemyState()
    {
        //returns to idle when no valid target is available
        if (!IsTargetValid())
        {
            currentState = EnemyState.Idle;
            return;
        }

        //uses ^2 distances to avoid square root calculations
        float distanceSquared = ((Vector2)currentTarget.transform.position - rb.position) .sqrMagnitude;
        float detectionRangeSquared = enemyData.DetectionRange * enemyData.DetectionRange;
        float attackRangeSquared = enemyData.AttackRange * enemyData.AttackRange;
        //stops tracking targets outside detection range
        if (distanceSquared > detectionRangeSquared)
        {
            currentTarget = null;
            currentState = EnemyState.Idle;
        }
        //attacks targets within attack range
        else if (distanceSquared <= attackRangeSquared)
        {
            currentState = EnemyState.Attack;
        }
        //ELSE continue chasing target
        else
        {
            currentState = EnemyState.Chase;
        }
    }

    #endregion

    #region managing the target

    private bool IsTargetValid()
    {
        //makes ure the cached target 1exists 2is spawned + 3is alive
        return currentTarget != null && currentTarget.IsSpawned && currentTarget.IsAlive.Value;
    }

    private PlayerNetworkData FindNearestPlayer()
    {
        PlayerNetworkData nearest = null;
        float nearestDistance = enemyData.DetectionRange * enemyData.DetectionRange;

        //look for connected players for the closest valid target
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;
            if (!client.PlayerObject.TryGetComponent(out PlayerNetworkData player))
                continue;
            //ignores the eliminated OR de spawned players
            if (!player.IsSpawned || !player.IsAlive.Value)
                continue;
            //compares ^2 distances to avoid square roots
            float distanceSquared = ((Vector2)player.transform.position - rb.position).sqrMagnitude;

            if (distanceSquared < nearestDistance)
            {
                nearestDistance = distanceSquared;
                nearest = player;
            }
        }
        return nearest;
    }

    #endregion

    #region enemy behaviour

    private void ChaseTarget()
    {
        if (!IsTargetValid())
            return;
        //calculates a normalized direction towards the target
        Vector2 direction = ((Vector2)currentTarget.transform.position - rb.position).normalized;

        //moves using the servers simulated rigidbody
        rb.MovePosition(rb.position + direction * enemyData.MoveSpeed * Time.fixedDeltaTime);
    }

    private void AttackTarget()
    {
        //validates server authority plus targets availability
        if (!IsServer || !IsTargetValid())
            return;

        //enforces the configured attack interval
        if (Time.time < nextAttackTime)
            return;

        nextAttackTime = Time.time + enemyData.AttackInterval;
        //appllies damage on the server
        currentTarget.TakeDamage(enemyData.AttackDamage);
    }

    #endregion

    #region damage + death

    public bool TakeDamage(int damage)
    {
        //reject invalid damage requests + eliminated enemies
        if (!IsSpawned || !IsServer || damage <= 0 || Health.Value <= 0)
            return false;
        //prevents health from falling below 0
        Health.Value = Mathf.Max(0, Health.Value - damage);

        if (Health.Value == 0)
        {
            //notify the game manager to schedule enemy respawns
            if (gameManager != null)
            {
                gameManager.NotifyEnemyDeath();
            }
            //this will despawn + destroy the enemy across the network
            NetworkObject.Despawn(true);

            return true;
        }
        return false;
    }

    #endregion
}