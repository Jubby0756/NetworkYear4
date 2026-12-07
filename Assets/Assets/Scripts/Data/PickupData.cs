using UnityEngine;
// >('-')<

public enum PickupType
{
    Health,
    SpeedBoost,
    DamageBoost
}

[CreateAssetMenu(fileName = "NewPickup", menuName = "Pickups/Pickup Data")]
public class PickupData : ScriptableObject
{
    //////// class member declarations /////////

    #region private fields

    //pickup identity plus the type
    [SerializeField] private string pickupName = "Pickup";
    [SerializeField] private PickupType pickupType;
    //colour
    [SerializeField] private Color pickupColour = Color.green;
    //effect strength + duration
    [SerializeField, Min(0f)] private float effectAmount = 25f;
    [SerializeField, Min(0f)] private float effectDuration = 10f;

    #endregion

    #region public fields

    //READONLY access to pickup data
    public string PickupName => pickupName;
    public PickupType Type => pickupType;
    public Color PickupColour => pickupColour;
    public float EffectAmount => effectAmount;
    public float EffectDuration => effectDuration;

    #endregion
}