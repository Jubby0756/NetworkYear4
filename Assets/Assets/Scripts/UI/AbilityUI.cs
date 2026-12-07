using UnityEngine;
using Unity.Netcode;
using TMPro;
//              (^ w ^)

public class AbilityUI : MonoBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //ui refs
    [SerializeField] private TMP_Text shieldText;
    [SerializeField] private TMP_Text dashText;
    [SerializeField] private TMP_Text teleportText;
    //refresh interval
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.1f;
    //cachs local players abilities
    private PlayerAbilities localAbilities;
    private float nextRefreshTime;

    #endregion

    #region label

    //ability labels
    private const string ShieldLabel = "[Q] Shield";
    private const string DashLabel = "[SHIFT] Dash";
    private const string TeleportLabel = "[F] Teleport";

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Update()
    {
        //limits ui refreshes instead of updating every single frame
        float currentTime = Time.unscaledTime;

        if (currentTime < nextRefreshTime)
            return;

        nextRefreshTime = currentTime + refreshInterval;

        if (!TryCacheLocalAbilities())
        {
            ClearDisplay();
            return;
        }
        RefreshAbilityDisplay();
    }

    #endregion

    #region try cache local abilities

    private bool TryCacheLocalAbilities()
    {
        NetworkManager manager = NetworkManager.Singleton;

        //clear cached ref if its disconnected
        if (manager == null || !manager.IsListening)
        {
            localAbilities = null;
            return false;
        }

        //reuse the cached ref if still valid
        if (localAbilities != null && localAbilities.IsSpawned)
            return true;

        //retrieve local player instead of searching the scene
        NetworkObject localPlayer = manager.SpawnManager.GetLocalPlayerObject();
        if (localPlayer == null)
            return false;
        return localPlayer.TryGetComponent(out localAbilities);
    }

    #endregion

    #region refresh ability display

    private void RefreshAbilityDisplay()
    {
        //abilities are unavailable outside a valid gameplay states
        if (!localAbilities.CanUseAbilities)
        {
            SetUnavailable(shieldText, ShieldLabel);
            SetUnavailable(dashText, DashLabel);
            SetUnavailable(teleportText, TeleportLabel);
            return;
        }

        //shield status + remaining cooldown
        UpdateAbilityText(
                            shieldText,
                            ShieldLabel,
                            localAbilities.ShieldCooldownRemaining,
                            localAbilities.IsShieldActive);

        //dash status + remaining cooldown
        UpdateAbilityText(
                            dashText,
                            DashLabel,
                            localAbilities.DashCooldownRemaining,
                            localAbilities.IsDashing);

        //teleport cooldown
        UpdateAbilityText(
                            teleportText,
                            TeleportLabel,
                            localAbilities.TeleportCooldownRemaining);
    }

    #endregion

    #region update ability status

    private void UpdateAbilityText(
                                    TMP_Text target,
                                    string abilityName,
                                    float cooldownRemaining,
                                    bool isActive = false)
    {
        if (target == null)
            return;

        string status;
        Color colour;

        //active abilities take priority > cooldowns
        if (isActive)
        {
            status = "ACTIVE";
            colour = Color.cyan;
        }
        else if (cooldownRemaining > 0f)
        {
            status = $"{cooldownRemaining:F1}s";
            colour = Color.yellow;
        }
        else
        {
            status = "READY";
            colour = Color.green;
        }

        SetDisplay(target, $"{abilityName}\n{status}", colour);
    }

    private void SetUnavailable(TMP_Text target, string abilityName)
    {
        SetDisplay(target, $"{abilityName}\nUNAVAILABLE", Color.gray);
    }

    #endregion

    #region updating ui 

    private void SetDisplay(TMP_Text target, string displayText, Color colour)
    {
        if (target == null)
            return;

        //only update text + colour if theyve really changed
        if (target.text != displayText)
            target.text = displayText;

        if (target.color != colour)
            target.color = colour;
    }

    #endregion

    #region clearing display and text

    private void ClearDisplay()
    {
        ClearText(shieldText);
        ClearText(dashText);
        ClearText(teleportText);
    }

    private static void ClearText(TMP_Text target)
    {
        //avoid repeatedly clearing text that is already empty
        if (target != null && !string.IsNullOrEmpty(target.text))
        {
            target.text = string.Empty;
        }
    }

    #endregion
}