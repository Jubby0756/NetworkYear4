using UnityEngine;
using Unity.Netcode;

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkProjectile : NetworkBehaviour
{
    [SerializeField, Min(0f)] private float moveSpeed = 10f;
    [SerializeField, Min(0.1f)] private float lifetime = 3f;
    [SerializeField, Min(1)] private int damage = 10;
    [SerializeField] private SpriteRenderer projectileVisual;//newnew

    private Rigidbody2D rb;
    private float despawnTime;
    private ulong shooterClientId;
    private bool hasHit;
    private bool shooterAssigned;
    private NetworkGameManager gameManager;
    private readonly NetworkVariable<ulong> syncedShooterClientId = new();
    private readonly NetworkVariable<int> syncedShotId = new();
    private PredictedProjectile matchedPredictedProjectile;


    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        //server handles the actual bullet phsysics
        rb.simulated = IsServer;
        hasHit = false;

        if (IsServer)
        {
            gameManager = FindFirstObjectByType<NetworkGameManager>();
        }

        if (IsServer)
        {
            despawnTime = Time.time + lifetime;
        }

        //hides the server bullet for the client who fired it otherwise they would see both bullets
        if (projectileVisual != null)
        {
            bool hideVisual = !IsServer &&
                syncedShooterClientId.Value == NetworkManager.LocalClientId;

            projectileVisual.enabled = !hideVisual;
        }
        MatchPredictedProjectile();
    }

    public override void OnNetworkDespawn()
    {
        //removes the predicted bullet as welll
        if (matchedPredictedProjectile != null)
        {
            matchedPredictedProjectile.ConfirmServerDespawn();
        }

        matchedPredictedProjectile = null;
        hasHit = false;
        shooterAssigned = false;
    }

    public void SetShooter(ulong clientId, int shotId)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            return;
        if (shooterAssigned)
            return;
        shooterClientId = clientId;

        //used to match this bullet with the predicted one
        syncedShooterClientId.Value = clientId;
        syncedShotId.Value = shotId;

        shooterAssigned = true;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || hasHit)
            return;

        //dont leave missed bullets travelling forever and ever
        if (Time.time >= despawnTime)
        {
            DespawnProjectile();
            return;
        }

        if (moveSpeed <= 0f)
            return;

        Vector2 direction = transform.right;
        Vector2 newPosition = rb.position + direction * moveSpeed * Time.fixedDeltaTime;
        rb.MovePosition(newPosition);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsSpawned || !IsServer || hasHit || !shooterAssigned)
            return;

        //no damage outside of an active round
        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //checks if we hit an enemy first
        NetworkEnemy enemy = other.GetComponentInParent<NetworkEnemy>();

        if (enemy != null && enemy.IsSpawned)
        {
            hasHit = true;

            bool enemyKilled = enemy.TakeDamage(damage);

            if (enemyKilled)
            {
                AwardKillPoint("Enemy");
            }
            DespawnProjectile();
            return;
        }

        //otherwise check if its another player
        PlayerNetworkData target = other.GetComponentInParent<PlayerNetworkData>();

        if (!IsValidTarget(target))
            return;

        hasHit = true;

        bool wasAlive = target.IsAlive.Value;

        target.TakeDamage(damage);

        //only award point if this shot actually killed em
        if (wasAlive && !target.IsAlive.Value)
        {
            AwardKillPoint(target.PlayerName.Value, true);
        }
        DespawnProjectile();
    }

    private bool IsValidTarget(PlayerNetworkData target)
    {
        if (target == null || !target.IsSpawned)
            return false;

        if (!target.IsAlive.Value)
            return false;

        if (!shooterAssigned)
            return false;

        //stops players shooting themselves XX
        if (target.OwnerClientId == shooterClientId)
            return false;
        return true;
    }

    private void AwardKillPoint(Unity.Collections.FixedString64Bytes victimName,
                                bool playerKill = false)
    {
        NetworkManager manager = NetworkManager.Singleton;

        if (manager == null)
            return;

        //shooter might have disconnected before bullet hits
        if (!manager.ConnectedClients.TryGetValue(shooterClientId, out NetworkClient shooterClient))
        {
            return;
        }

        PlayerNetworkData shooter = shooterClient.PlayerObject?.GetComponent<PlayerNetworkData>();

        if (shooter == null || !shooter.IsSpawned)
            return;

        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //announce the kill before awarding the point as point couldve ended the round
        gameManager.AnnounceKill(shooter.PlayerName.Value, victimName);

        shooter.AwardPoint(playerKill);
    }

    private void DespawnProjectile()
    {
        if (!IsServer || !IsSpawned)
            return;

        NetworkObject.Despawn();
    }

    //projectile prediction (from lab 9)

    private void MatchPredictedProjectile()
    {
        if (IsServer)
            return;

        //only match bullets fired by this client
        if (syncedShooterClientId.Value != NetworkManager.LocalClientId)
            return;

        NetworkObject localPlayer = NetworkManager.SpawnManager.GetLocalPlayerObject();

        if (localPlayer == null)
            return;

        if (!localPlayer.TryGetComponent(out PlayerWeapon weapon))
            return;

        matchedPredictedProjectile = weapon.FindPredictedShot(syncedShotId.Value);

        if (matchedPredictedProjectile == null)
            return;

        //predicted bullet can now correct towards the server bullet
        matchedPredictedProjectile.SetAuthoritativeTarget(transform);
    }
}