using UnityEngine;
//       (=_=)

[CreateAssetMenu(fileName = "NewEnemy", menuName = "Enemies/Enemy Data")]
public class EnemyData : ScriptableObject
{
    //////// class member declarations /////////

    #region private fields

    //enemy name + colour
    [SerializeField] private string enemyName = "Enemy";
    [SerializeField] private Color enemyColour = Color.red;
    //enemy stats
    [SerializeField, Min(1)] private int maxHealth = 30;
    [SerializeField, Min(0f)] private float moveSpeed = 2f;
    //combatting settings
    [SerializeField, Min(1)] private int attackDamage = 10;
    [SerializeField, Min(0.1f)] private float attackInterval = 1f;
    [SerializeField, Min(0.1f)] private float attackRange = 1f;
    //range for detecting nearby players
    [SerializeField, Min(0.1f)] private float detectionRange = 10f;

    #endregion

    #region public properties

    //READ ONLY -> so other scripts cant directly modify my enemy data
    public string EnemyName => enemyName;
    public Color EnemyColour => enemyColour;
    public int MaxHealth => maxHealth;
    public float MoveSpeed => moveSpeed;
    public int AttackDamage => attackDamage;
    public float AttackInterval => attackInterval;
    public float AttackRange => attackRange;
    public float DetectionRange => detectionRange;

    #endregion
}