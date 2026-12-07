using UnityEngine;
//      (-_-;)

[CreateAssetMenu(fileName = "NewWeapon", menuName = "Weapons/Weapon Data")]
public class WeaponData : ScriptableObject
{
    //////// class member declarations /////////

    #region private fields

    //weapons name + visual
    [SerializeField] private string weaponName = "Pistol";
    [SerializeField] private Sprite weaponSprite;
    //weapon stats
    [SerializeField, Min(1)] private int damage = 10;
    [SerializeField, Min(0.01f)] private float fireInterval = 0.25f;
    //projectile stats
    [SerializeField, Min(0.1f)] private float projectileSpeed = 10f;
    [SerializeField, Min(0.1f)] private float projectileLifetime = 3f;
    //multiple projectiles + spread for teh 3 dif weapon types
    [SerializeField, Range(1, 16)] private int projectileCount = 1;
    [SerializeField, Range(0f, 90f)] private float spreadAngle = 0f;

    #endregion

    #region public fields

    //allows other scripts to read weapon data without chaning it
    public string WeaponName => weaponName;
    public Sprite WeaponSprite => weaponSprite;
    public int Damage => damage;
    public float FireInterval => fireInterval;
    public float ProjectileSpeed => projectileSpeed;
    public float ProjectileLifetime => projectileLifetime;
    public int ProjectileCount => projectileCount;
    public float SpreadAngle => spreadAngle;

    #endregion
}