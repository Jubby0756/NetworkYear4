using UnityEngine;
using Unity.Netcode;
using TMPro;
//       \('o')/

public class WeaponUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui refs
    [SerializeField] private TMP_Text currentWeaponText;
    [SerializeField] private TMP_Text weaponControlsText;
    //refresh
    [SerializeField, Min(0.05f)] private float bindInterval = 0.25f;
    //cached local weapon ref
    private PlayerWeapon localWeapon;
    private float nextBindTime;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void OnEnable()
    {
        nextBindTime = 0f;
        SetVisibility(false);
    }

    private void Update()
    {
        NetworkManager manager = NetworkManager.Singleton;
        //hide weapon ui + cleanup if ur disconnected
        if (manager == null || !manager.IsConnectedClient)
        {
            UnbindLocalPlayer();
            SetVisibility(false);
            return;
        }

        //noneed to search again if already bound to a valid weapon *pewpew*
        if (localWeapon != null && localWeapon.IsSpawned && localWeapon.IsOwner)
        {
            return;
        }

        UnbindLocalPlayer();
        SetVisibility(false);
        float currentTime = Time.unscaledTime;

        //limits how often we try to find local player
        if (currentTime < nextBindTime)
            return;

        nextBindTime = currentTime + bindInterval;
        TryBindLocalPlayer(manager);
    }

    private void OnDisable()
    {
        //cleanup subscriptions to prevent cntrl D callbacks
        UnbindLocalPlayer();
        SetVisibility(false);
    }

    #endregion

    #region local player binding

    private void TryBindLocalPlayer(NetworkManager manager)
    {
        if (manager.SpawnManager == null)
            return;

        NetworkObject localPlayer = manager.SpawnManager.GetLocalPlayerObject();

        if (localPlayer == null || !localPlayer.IsSpawned)
            return;

        if (!localPlayer.TryGetComponent(out PlayerWeapon weapon))
            return;

        if (!weapon.IsSpawned || !weapon.IsOwner)
            return;

        localWeapon = weapon;
        //only update text when selected weapon changes
        localWeapon.OnWeaponChanged += UpdateWeaponText;
        //displays currently equipped weapon when first binding
        UpdateWeaponText(localWeapon.CurrentWeapon);
        SetVisibility(true);
    }

    private void UnbindLocalPlayer()
    {
        if (localWeapon != null)
        {
            localWeapon.OnWeaponChanged -= UpdateWeaponText;
        }
        localWeapon = null;
    }

    #endregion

    #region update weapon text

    private void UpdateWeaponText(WeaponData weapon)
    {
        if (currentWeaponText == null)
            return;

        string displayText = weapon != null ? $"Equipped: {weapon.WeaponName}" : "No weapon equipped";

        //only update tmp if the displayed weapon is dif
        if (currentWeaponText.text != displayText)
        {
            currentWeaponText.text = displayText;
        }
    }

    #endregion

    #region set visibility

    private void SetVisibility(bool isVisible)
    {
        //only change visibility when needed
        if (currentWeaponText != null && currentWeaponText.gameObject.activeSelf != isVisible)
        {
            currentWeaponText.gameObject.SetActive(isVisible);
        }

        if (weaponControlsText != null && weaponControlsText.gameObject.activeSelf != isVisible)
        {
            weaponControlsText.gameObject.SetActive(isVisible);
        }
    }

    #endregion
}