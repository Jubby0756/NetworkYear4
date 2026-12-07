using UnityEngine;
using Unity.Netcode;
///     <(") <-penguin

[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkProjectile : NetworkBehaviour
{
    //////// class member declarations /////////
    
    #region inspector settings
    //projectile
    [SerializeField, Min(0f)] private float moveSpeed = 10f;
    [SerializeField, Min(0.1f)] private float lifetime = 3f;
    [SerializeField, Min(1)] private int damage = 10;
    //visual
    [SerializeField] private SpriteRenderer projectileVisual;
    //new collision 
    [SerializeField] private LayerMask blockingLayers;

    #endregion

    #region network variables

    //synchronized identifiers (being used for projectile reconciliation)
    private readonly NetworkVariable<ulong> syncedShooterClientId = new();
    private readonly NetworkVariable<int> syncedShotId = new();

    #endregion

    #region private fields

    //the cached component ref
    private Rigidbody2D rb;
    private NetworkGameManager gameManager;
    //projectile lifetime + its collision state
    private float despawnTime;
    private bool hasHit;
    //authoritative shooter id
    private ulong shooterClientId;
    private bool shooterAssigned;
    private int pendingShotId;
    //clients projectile reconciliation
    private PredictedProjectile matchedPredictedProjectile;

    #endregion





    //////// now the rest of the code ////////////////////

    #region unity + network lifecycle

    private void Awake()
    {
        //cache the Rigidbody2D 
        rb = GetComponent<Rigidbody2D>();
    }

    public override void OnNetworkSpawn()
    {
        //only server simulates projectile physics
        rb.simulated = IsServer;
        hasHit = false;

        if (IsServer)
        {
            //cache game manager ref
            gameManager = FindFirstObjectByType<NetworkGameManager>();
            //initialize projectile lifetime
            despawnTime = Time.time + lifetime;
            //synchronize id for projectile reconciliation
            syncedShooterClientId.Value = shooterClientId;
            syncedShotId.Value = pendingShotId;
        }

        //will attempt to match the corresponding pp
        MatchPredictedProjectile();

        //hides visual when a predicted version exists
        if (projectileVisual != null)
        {
            projectileVisual.enabled =
                matchedPredictedProjectile == null;
        }
    }

    public override void OnNetworkDespawn()
    {
        //notifies the pp of authoritative de spawning
        if (matchedPredictedProjectile != null)
        {
            matchedPredictedProjectile.ConfirmServerDespawn();
        }

        //clears reconciliation + teh collision state
        matchedPredictedProjectile = null;
        hasHit = false;
        shooterAssigned = false;
    }
    private void Update()
    {
        //only the server manages authoritative projectile life span
        if (!IsSpawned || !IsServer)
            return;

        //de spawn the projectile when its lifetime expires X
        if (Time.time >= despawnTime)
        {
            DespawnProjectile();
        }
    }

    private void FixedUpdate()
    {
        //only server will simulate projectile movement
        if (!IsSpawned || !IsServer || hasHit)
            return;

        //move the projectile in its firing direction ->
        rb.MovePosition(
                    rb.position +
                    (Vector2)transform.right *
                    moveSpeed *
                    Time.fixedDeltaTime);
    }

    private void LateUpdate()
    {
        //only manage projectile visibility on remote the clients
        if (!IsSpawned || IsServer || projectileVisual == null)
            return;
        //display the authoritative projectile if theres no pp
        bool shouldBeVisible = matchedPredictedProjectile == null;
        //only update visibility IF necessary
        if (projectileVisual.enabled != shouldBeVisible)
        {
            projectileVisual.enabled = shouldBeVisible;
        }
    }

    #endregion

    #region projectiles config

    public void ConfigureProjectile(WeaponData weapon, float damageMultiplier = 1f)
    {
        if (weapon == null)
            return;
        //calc damage using the weapons base damage + active the *
        damage = Mathf.Max(1, Mathf.RoundToInt(weapon.Damage * damageMultiplier));
        //apply the selected weapons projectile stats
        moveSpeed = weapon.ProjectileSpeed;
        lifetime = weapon.ProjectileLifetime;
    }

    public void SetShooter(ulong clientId, int shotId)
    {
        //only allow the server to assign shooter info
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer)
            return;
        //prevent the reassignment or modification after its spawned in the network
        if (shooterAssigned || IsSpawned)
            return;
        //stores client shooter + projectiles id
        shooterClientId = clientId;
        pendingShotId = shotId;

        shooterAssigned = true;
    }

    #endregion

    #region collision + damage

    private void OnTriggerEnter2D(Collider2D other)
    {
        //only process valid collisions in the server
        if (!IsSpawned || !IsServer || hasHit || !shooterAssigned)
            return;
        //prevents damage outside an active game
        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //belows the destructible objects in the game
        NetworkDestructible destructible = other.GetComponentInParent<NetworkDestructible>();
        if (destructible != null && destructible.IsSpawned)
        {
            if (destructible.TakeDamage(damage))
            {
                hasHit = true;
                DespawnProjectile();
            }
            return;
        }

        //enemy collisionss
        NetworkEnemy enemy = other.GetComponentInParent<NetworkEnemy>();
        if (enemy != null && enemy.IsSpawned)
        {
            hasHit = true;
            bool enemyKilled = enemy.TakeDamage(damage);

            if (enemyKilled)
            {
                AwardKillPoint("Enemy");//award point if projctile kills an enemy
            }
            DespawnProjectile();
            return;
        }

        //environment colisions
        if (!other.isTrigger && (blockingLayers.value & (1 << other.gameObject.layer)) != 0)
        
        {
            hasHit = true;
            DespawnProjectile();//despawns when hits a solid collider (on a blocking layer ofc)
            return;
        }

        //player collisions
        PlayerNetworkData target = other.GetComponentInParent<PlayerNetworkData>();
        if (!IsValidTarget(target))
            return;
        //prevents projectile from causing additional hits
        hasHit = true;
        bool wasAlive = target.IsAlive.Value;
        target.TakeDamage(damage);

        //awards a kill ONLY if the projectile caused the players death (XoX)
        if (wasAlive && !target.IsAlive.Value)
        {
            AwardKillPoint(target.PlayerName.Value, true);
        }
        DespawnProjectile();
    }

    private bool IsValidTarget(PlayerNetworkData target)
    {
        //Makes certain target exists + is network spawned
        if (target == null || !target.IsSpawned)
            return false;

        //prevents damage to any eliminated players
        if (!target.IsAlive.Value)
            return false;

        //makes sure the projectile has an assigned shooter
        if (!shooterAssigned)
            return false;

        //prevents players from hurting themselves
        if (target.OwnerClientId == shooterClientId)
            return false;

        return true;
    }

    #endregion

    #region scoring

    private void AwardKillPoint(Unity.Collections.FixedString64Bytes victimName, bool playerKill = false)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null)
            return;

        //will make sure the shooter is in fact still connected
        if (!manager.ConnectedClients.TryGetValue(shooterClientId, out NetworkClient shooterClient))
        {
            return;
        }

        //retrieve the shooters networked Player Data
        PlayerNetworkData shooter = shooterClient.PlayerObject?.GetComponent<PlayerNetworkData>();
        if (shooter == null || !shooter.IsSpawned)
            return;

        //only awards a point during an active game
        if (gameManager == null || !gameManager.RoundStarted)
            return;

        //announces the kill before awarding the point (needed as reaching the score limit could preumtavely end the round)
        //WORKS
        gameManager.AnnounceKill(shooter.PlayerName.Value, victimName);
        shooter.AwardPoint(playerKill);
    }

    #endregion

    #region projectile reconciliation

    private void MatchPredictedProjectile()
    {
        //the server doesnt require local pp
        if (IsServer)
            return;

        //9nly matches projectiles fired by the local client
        if (syncedShooterClientId.Value != NetworkManager.LocalClientId)
            return;

        //gets the locally controlled player
        NetworkObject localPlayer = NetworkManager.SpawnManager.GetLocalPlayerObject();
        if (localPlayer == null)
            return;
        if (!localPlayer.TryGetComponent(out PlayerWeapon weapon))
            return;

        //finds the pp using its synchronized shot id
        matchedPredictedProjectile = weapon.FindPredictedShot(syncedShotId.Value);
        if (matchedPredictedProjectile == null)
            return;

        //allows the pp to correct towards the authoritative projectiles pos
        matchedPredictedProjectile.SetAuthoritativeTarget(transform);
    }

    #endregion

    #region projectile despawn for cleanup

    private void DespawnProjectile()
    {
        //only server can de spawn an active network projectile
        if (!IsServer || !IsSpawned)
            return;
        //de spawn the authoritative projectile across all of the clients
        NetworkObject.Despawn();
    }

    #endregion

}