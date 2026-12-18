using UnityEngine;

public enum ThrowableCategory
{
    [InspectorName("战术道具")] Tactical = 0,
    [InspectorName("伤害道具")] Damage = 1
}

public enum ThrowableEffectType
{
    [InspectorName("破片手雷")] Fragmentation = 0,
    [InspectorName("燃烧瓶")] Incendiary = 1,
    [InspectorName("闪光弹")] Flash = 2,
    [InspectorName("震撼弹")] Stun = 3,
    [InspectorName("电能弹")] ElectricPulse = 4
}

[CreateAssetMenu(fileName = "ThrowableWeapon", menuName = "Gun Demo/武器/投掷物数据")]
public class ThrowableWeaponDefinitionSO : WeaponDataSO
{
    [Header("投掷物")]
    [SerializeField] private ThrowableCategory _category;
    [SerializeField] private ThrowableEffectType _effectType;
    [SerializeField, Min(0), InspectorName("最大携带数量")] private int _carryCount = 2;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("投掷物模型资源 ID")]
    private string _modelResourceId;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("投掷物预制体资源 ID")]
    private string _projectilePrefabResourceId;
    [SerializeField, Min(0.1f), InspectorName("引爆延迟（秒）")]
    private float _fuseDuration = 2.5f;
    [SerializeField, Min(0f), InspectorName("基础伤害")]
    private float _damage = 100f;
    [SerializeField, Min(0.1f), InspectorName("效果半径")]
    private float _effectRadius = 4f;
    [SerializeField, Min(0f), InspectorName("状态持续时间（秒）")]
    private float _statusDuration = 1f;

    [Header("手掌附着")]
    [SerializeField] private Vector3 _firstPersonGripPosition = new Vector3(-0.05f, 0.06f, 0f);
    [SerializeField] private Vector3 _firstPersonGripRotation = new Vector3(0f, 0f, -102.26f);
    [SerializeField] private Vector3 _thirdPersonGripPosition;
    [SerializeField] private Vector3 _thirdPersonGripRotation;
    [SerializeField, Min(0.01f)] private float _modelScale = 0.3f;
    public Vector3 FirstPersonGripPosition { get { return _firstPersonGripPosition; } }
    public Vector3 FirstPersonGripRotation { get { return _firstPersonGripRotation; } }
    public Vector3 ThirdPersonGripPosition { get { return _thirdPersonGripPosition; } }
    public Vector3 ThirdPersonGripRotation { get { return _thirdPersonGripRotation; } }
    public float ModelScale { get { return _modelScale; } }
    public int CarryCount
    {
        get { return _carryCount; }
    }

    public ThrowableCategory Category
    {
        get
        {
            return _category;
        }
    }

    public ThrowableEffectType EffectType
    {
        get
        {
            return _effectType;
        }
    }

    public string ModelResourceId
    {
        get
        {
            return _modelResourceId;
        }
    }

    public string ProjectilePrefabResourceId
    {
        get
        {
            return _projectilePrefabResourceId;
        }
    }

    public float FuseDuration
    {
        get
        {
            return _fuseDuration;
        }
    }

    public float Damage
    {
        get
        {
            return _damage;
        }
    }

    public float EffectRadius
    {
        get
        {
            return _effectRadius;
        }
    }

    public float StatusDuration
    {
        get
        {
            return _statusDuration;
        }
    }
}





