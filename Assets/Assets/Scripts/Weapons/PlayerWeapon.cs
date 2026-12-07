using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using System;
//    (' __ ')

[RequireComponent(typeof(PlayerNetworkData))]
public class PlayerWeapon : NetworkBehaviour
{
    //////// class member declarations /////////

    #region inspector settings
    //projectile
    [SerializeField, Min(0f)] private float projectileSpawnOffset = 0.65f;
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private GameObject predictedProjectilePrefab;
    //weapon
    [SerializeField] private WeaponData[] availableWeapons;
    [SerializeField] private SpriteRenderer weaponSpriteRenderer;

    #endregion

    #region network variables

    //weapon selection
    private readonly NetworkVariable<int> selectedWeaponIndex = new(0);

    #endregion

    #region private fields

    //cached component references
    private PlayerNetworkData playerData;
    private NetworkGameManager gameManager;
    //projectile
    private NetworkProjectile projectileComponent;
    private NetworkObject projectileNetworkObject;
    //fire time
    private float nextFireTime;
    private float nextServerFireTime;
    //projectile identification + validation
    private int nextShotId;
    private int lastAcceptedShotId = -1;
    //track predicted projectiles by ids
    private readonly Dictionary<int, PredictedProjectile> predictedShots = new();

    #endregion

    #region events

    public event Action<WeaponData> OnWeaponChanged;

    #endregion

    #region properties

    //retrieve selected weapon without Cntrl D weapon data
    public WeaponData CurrentWeapon =>
        availableWeapons != null &&
        selectedWeaponIndex.Value >= 0 &&
        selectedWeaponIndex.Value < availableWeapons.Length ? availableWeapons[selectedWeaponIndex.Value] : null;

    #endregion




    //////// now the rest of the code ////////////////////


    #region unity + network lifecycle

    private void Awake()
    {
        playerData = GetComponent<PlayerNetworkData>();
    }

    public override void OnNetworkSpawn()
    {
        //cache  game manager reference
        gameManager = FindFirstObjectByType<NetworkGameManager>();
        //initialize client + server firing cooldowns
        nextFireTime = 0f;
        nextServerFireTime = 0f;
        //reset projectile ID state
        nextShotId = 0;
        lastAcceptedShotId = -1;
        //subscribe to synchronized weapon selection changes
        selectedWeaponIndex.OnValueChanged += HandleWeaponChanged;
        //apply the initial weapon visual
        UpdateWeaponVisual();
        //validate the authoritative projectile prefab on server
        if (IsServer)
        {
            ValidateProjectilePrefab();
        }
    }

    public override void OnNetworkDespawn()
    {
        //unsubscribe from weapon selection changes
        selectedWeaponIndex.OnValueChanged -= HandleWeaponChanged;

        //remove any of the remaining locally predicted projectiles
        ClearPredictedProjectiles();
    }

    private void Update()
    {
        //only process input for locallly controlled player
        if (!IsSpawned || !IsOwner)
            return;

        //stop weapon input while typing in chat
        if (ChatUI.IsTyping)
            return;

        HandleWeaponSelection();

        //prevents firing outside any active rounds
        if (gameManager == null || !gameManager.RoundStarted)
        {
            //removes any remaining predicted projectiles
            if (predictedShots.Count > 0)
            {
                ClearPredictedProjectiles();
            }
            return;
        }

        //prevenst the dead players from firing
        if (!playerData.IsAlive.Value)
            return;
        if (Mouse.current == null)
            return;
        if (!Mouse.current.leftButton.isPressed)
            return;
        WeaponData weapon = CurrentWeapon;

        if (weapon == null)
            return;

        //enforces local firing cooldown
        if (Time.time < nextFireTime)
            return;
        nextFireTime = Time.time + weapon.FireInterval;

        //reserves unique shot ids for every projectile
        int firstShotId = nextShotId;
        nextShotId += weapon.ProjectileCount;
        float fireAngle = GetLocalFireAngle();

        //provides firing feedback for remote clients
        if (!IsServer)
        {
            SpawnPredictedProjectile(
                firstShotId,
                weapon,
                fireAngle);
        }

        //requestfirerpc spawning on the server
        RequestFireRpc(
                        firstShotId,
                        selectedWeaponIndex.Value,
                        fireAngle);
    }

    #endregion


    #region weapons

    private void HandleWeaponSelection()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        //requestss weapon change using the number keys
        if (keyboard.digit1Key.wasPressedThisFrame)
        {
            RequestWeaponChangeRpc(0);
        }
        else if (keyboard.digit2Key.wasPressedThisFrame)
        {
            RequestWeaponChangeRpc(1);
        }
        else if (keyboard.digit3Key.wasPressedThisFrame)
        {
            RequestWeaponChangeRpc(2);
        }
    }

    private void HandleWeaponChanged(int previousIndex, int newIndex)
    {
        //updates the visual of the selected weapon
        UpdateWeaponVisual();
        //notify subscribed systems of the weapon change
        OnWeaponChanged?.Invoke(CurrentWeapon);
    }

    private void UpdateWeaponVisual()
    {
        if (weaponSpriteRenderer == null)
            return;

        WeaponData weapon = CurrentWeapon;
        //displays the selected weapons sprite
        weaponSpriteRenderer.sprite =
            weapon != null ? weapon.WeaponSprite : null;
    }

    #endregion


    #region validating firing

    private void ValidateProjectilePrefab()
    {
        projectileComponent = null;
        projectileNetworkObject = null;
        if (projectilePrefab == null)
        {
            Debug.LogError("players weapon--> there isnt a projectile prefab assigned (XoX)");
            return;
        }

        //validates the required projectile behaviour
        if (!projectilePrefab.TryGetComponent(out projectileComponent))
        {
            Debug.LogError("player weapon--> projectile prefab is missing!!!");
        }

        //validates required networking component
        if (!projectilePrefab.TryGetComponent(out projectileNetworkObject))
        {
            Debug.LogError("player weapon--> pp is missing!");
        }
    }

    private bool CanFire(int weaponIndex, float angle)
    {
        //prevents firing outside an active round
        if (gameManager == null || !gameManager.RoundStarted)
            return false;

        // prevents dead players from firing
        if (!playerData.IsAlive.Value)
            return false;

        //makes ure the pp has all required components
        if (projectilePrefab == null || projectileComponent == null || projectileNetworkObject == null)
            return false;

        //enforces authoritative server firing cooldown
        if (Time.time < nextServerFireTime)
            return false;

        //rejects invalid values supplied by client
        if (float.IsNaN(angle) || float.IsInfinity(angle))
            return false;

        //makes ure requested weapon matches the server approved weapon
        if (weaponIndex != selectedWeaponIndex.Value)
            return false;
        return CurrentWeapon != null;
    }

    private bool IsValidShotRange(int firstShotId, WeaponData weapon)
    {
        //makes sure weapon has valid projectile count
        if (weapon == null || weapon.ProjectileCount <= 0)
            return false;

        //rejects negative, cntrl D OR previously accepted ids
        if (firstShotId < 0 || firstShotId <= lastAcceptedShotId)
            return false;

        //prevents integer overflow when assigning projectile ids
        if (firstShotId > int.MaxValue - weapon.ProjectileCount)
            return false;
        return true;
    }

    #endregion


    #region server rpcs

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestFireRpc(int firstShotId, int weaponIndex, float angle)
    {
        if (!IsSpawned || !IsServer)
            return;
        WeaponData weapon = CurrentWeapon;

        //validate firing request on the server
        if (!CanFire(weaponIndex, angle))
        {
            //notify remote client to remove rejected predictions
            if (!IsOwner)
            {
                RejectShotRpc(firstShotId, weaponIndex);
            }
            return;
        }

        //validate requested projectile id range
        if (!IsValidShotRange(firstShotId, weapon))
            return;

        //reserve the entire range of accepted projectile IDs
        lastAcceptedShotId = firstShotId + weapon.ProjectileCount - 1;

        //enforce server side firing cooldown
        nextServerFireTime = Time.time + weapon.FireInterval;

        //spawn authoritative projectiles using weapon spread
        for (int i = 0; i < weapon.ProjectileCount; i++)
        {
            float projectileAngle = CalculateSpreadAngle(angle, i, weapon);

            SpawnProjectile(projectileAngle, firstShotId + i, weapon);
        }
    }

    [Rpc(SendTo.Owner)]
    private void RejectShotRpc(int firstShotId, int weaponIndex)
    {
        //only the remote owners need predicted projectile rejection
        if (!IsOwner || IsServer)
            return;

        //validate weapon index
        if (availableWeapons == null || weaponIndex < 0 || weaponIndex >= availableWeapons.Length)
            return;

        WeaponData weapon = availableWeapons[weaponIndex];
        if (weapon == null)
            return;

        //remove all pp belonging to the rejected shot
        for (int i = 0; i < weapon.ProjectileCount; i++)
        {
            int shotId = firstShotId + i;
            if (predictedShots.TryGetValue(
                shotId, out PredictedProjectile shot))
            {
                predictedShots.Remove(shotId);
                if (shot != null)
                {
                    Destroy(shot.gameObject);
                }
            }
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RequestWeaponChangeRpc(int weaponIndex)
    {
        if (!IsSpawned || !IsServer)
            return;

        //prevent dead players from changing their weapons
        if (!playerData.IsAlive.Value)
            return;

        //validate the requested weapon index
        if (availableWeapons == null || weaponIndex < 0 || weaponIndex >= availableWeapons.Length)
            return;

        //makes sure requested weapon do exists
        if (availableWeapons[weaponIndex] == null)
            return;

        //synchronize the server approved weapon selection
        selectedWeaponIndex.Value = weaponIndex;
    }

    #endregion


    #region projectiles

    private void SpawnProjectile(float angle, int shotId, WeaponData weapon)
    {
        //calculate projectiles spawn position + rotation
        CalculateProjectileSpawn(angle, out Vector3 spawnPosition, out Quaternion spawnRotation);

        GameObject projectile = Instantiate(projectilePrefab, spawnPosition, spawnRotation);

        //retrieve required projectile components
        NetworkProjectile projectileScript = projectile.GetComponent<NetworkProjectile>();
        NetworkObject networkObject = projectile.GetComponent<NetworkObject>();

        //prevent invalid projectiles from spawning
        if (projectileScript == null || networkObject == null)
        {
            Debug.LogError("player weapon--> spawned projectile is missing some componenets ugh");
            Destroy(projectile);
            return;
        }

        //configure the projectiles stats using server approved weapon data
        projectileScript.ConfigureProjectile(weapon, playerData.DamageMultiplier.Value);

        //assign shooter ownership information + projectile id
        projectileScript.SetShooter(OwnerClientId, shotId);

        //spawn the authoritative projectile across the network
        networkObject.Spawn();
    }

    #endregion


    #region predicted projectiles(pp)

    private void SpawnPredictedProjectile(int firstShotId, WeaponData weapon, float angle)
    {
        if (predictedProjectilePrefab == null || weapon == null)
            return;

        //spawn the n0 of projectiles specified by selected weapon
        for (int i = 0; i < weapon.ProjectileCount; i++)
        {
            //assign  unique id to each pp
            int shotId = firstShotId + i;

            //calculate the individual projectile spread angle
            float projectileAngle = CalculateSpreadAngle(angle, i, weapon);
            CalculateProjectileSpawn(projectileAngle, out Vector3 spawnPosition, out Quaternion spawnRotation);

            //instantiate a local projectile for immediate feedback
            GameObject predictedObject = Instantiate(predictedProjectilePrefab, spawnPosition, spawnRotation);

            if (predictedObject.TryGetComponent(out PredictedProjectile predictedScript))
            {
                //register projectile for authoritative reconciliation
                predictedShots[shotId] = predictedScript;
                predictedScript.Initialise(this, shotId, weapon);
            }
            else
            {
                //remove invalid pp instances
                Destroy(predictedObject);
            }
        }
    }

    public PredictedProjectile FindPredictedShot(int shotId)
    {
        //retrieve the ppusing its unique id
        predictedShots.TryGetValue(shotId, out PredictedProjectile shot);
        return shot;
    }

    public void RemovePredictedShot(int shotId)
    {
        //remove the projectile from prediction registry
        predictedShots.Remove(shotId);
    }

    private void ClearPredictedProjectiles()
    {
        //destroy remaining locally pps
        foreach (PredictedProjectile shot in predictedShots.Values)
        {
            if (shot != null)
            {
                Destroy(shot.gameObject);
            }
        }

        //clear
        predictedShots.Clear();
    }

    #endregion


    #region utility methods

    private void CalculateProjectileSpawn(float angle, out Vector3 position, out Quaternion rotation)
    {
        //calc projectile rotation
        rotation = Quaternion.Euler(0f, 0f, angle);
        //position the projectile slightly in front ofplayer
        position = transform.position + rotation * Vector3.right * projectileSpawnOffset;
    }

    private float GetLocalFireAngle()
    {
        Camera playerCamera = Camera.main;
        //fall back to the synchronized facing angle if input aint available
        if (playerCamera == null || Mouse.current == null)
            return playerData.FacingAngle.Value;

        //convert mouse pos into world coords
        Vector3 mouseWorldPosition = playerCamera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        Vector2 aimDirection = mouseWorldPosition - transform.position;

        //avoid invalid aiming when mouse is too close to the player
        if (aimDirection.sqrMagnitude < 0.001f) 
            return playerData.FacingAngle.Value;

        return Mathf.Atan2(aimDirection.y, aimDirection.x) * Mathf.Rad2Deg;
    }

    private float CalculateSpreadAngle(float baseAngle, int projectileIndex, WeaponData weapon)
    {
        //single projectile weapons dont require spread calculations
        if (weapon.ProjectileCount <= 1)
            return baseAngle;

        //calc the angular spacing between projectiles
        float spreadStep = weapon.SpreadAngle / (weapon.ProjectileCount - 1);

        //centre the projectile spread around firing direction
        float spreadStartAngle = baseAngle - weapon.SpreadAngle / 2f;

        return spreadStartAngle + spreadStep * projectileIndex;
    }

    #endregion

}