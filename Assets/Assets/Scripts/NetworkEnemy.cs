using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(Rigidbody2D))]
public class NetworkEnemy : NetworkBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed = 2f;
    [SerializeField, Min(1)] private int maxHealth = 30;
    public NetworkVariable<int> Health = new(30);
    private Rigidbody2D rb;
    private NetworkGameManager gameManager;



    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        //only the server handles enemy physics
        rb.simulated = IsServer;
        if (IsServer)
        {
            Health.Value = maxHealth;
            gameManager = FindFirstObjectByType<NetworkGameManager>();
        }
    }

    public override void OnNetworkDespawn()
    {
        rb.simulated = false;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer)
            return;
        PlayerNetworkData target = FindNearestPlayer();

        if (target == null)
            return;

        //shpuld move towards the closest living player
        Vector2 direction = ((Vector2)target.transform.position - rb.position).normalized;
        rb.MovePosition(rb.position + direction * moveSpeed * Time.fixedDeltaTime);
    }

    private PlayerNetworkData FindNearestPlayer()
    {
        PlayerNetworkData nearest = null;
        float nearestDistance = float.PositiveInfinity;

        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            if (!client.PlayerObject.TryGetComponent(out PlayerNetworkData player))
                continue;

            //ignore dead players
            if (!player.IsAlive.Value)
                continue;

            //squared distance avoids an unnecessary square root
            float distance = ((Vector2)player.transform.position - rb.position).sqrMagnitude;

            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = player;
            }
        }
        return nearest;
    }

    public bool TakeDamage(int damage)
    {
        if (!IsSpawned || !IsServer || damage <= 0 || Health.Value <= 0)
            return false;

        //stops health going >0
        Health.Value = Mathf.Max(0, Health.Value - damage);

        if (Health.Value == 0)
        {
            ///ask the game manager to spawn another enemy after the delay
            if (gameManager != null)
            {
                gameManager.ScheduleEnemyRespawn();
            }
            NetworkObject.Despawn(true);
            return true;
        }

        return false;
    }
}