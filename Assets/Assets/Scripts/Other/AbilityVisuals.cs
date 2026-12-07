using UnityEngine;
using Unity.Netcode;
//     (x x)
//      |0|
//       -

[RequireComponent(typeof(PlayerAbilities))]
public class AbilityVisuals : NetworkBehaviour
{
    //////// class member declarations /////////

    #region private fields

    //visual refs
    [SerializeField] private GameObject shieldVisual;
    //cached ability ref
    private PlayerAbilities playerAbilities;

    #endregion




    //////// now the rest of the code ////////////////////

    #region unity lifecycle

    private void Awake()
    {
        playerAbilities = GetComponent<PlayerAbilities>();
    }

    private void Update()
    {
        //only update visuals for the spawned players
        if (!IsSpawned)
            return;
        UpdateVisuals();
    }

    #endregion

    #region network lifecycle

    public override void OnNetworkSpawn()
    {
        //applies current ability state when spawning
        UpdateVisuals();
    }

    public override void OnNetworkDespawn()
    {
        //hides any leftover ability visuals when they de spawen
        SetShieldVisibility(false);
    }

    #endregion

    #region visuals

    private void UpdateVisuals()
    {
        if (playerAbilities == null)
            return;
        //uses existing synchronized ability state
        SetShieldVisibility(playerAbilities.IsShieldActive);
    }

    private void SetShieldVisibility(bool showShield)
    {
        if (shieldVisual == null)
            return;
        //only changes visibility if the state is dif
        if (shieldVisual.activeSelf != showShield)
        {
            shieldVisual.SetActive(showShield);
        }
    }

    #endregion
}