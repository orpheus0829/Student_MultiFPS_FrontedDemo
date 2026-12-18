using UnityEngine;

[CreateAssetMenu(fileName = "IncendiaryBottle", menuName = "Gun Demo/武器/投掷物/燃烧瓶")]
public sealed class IncendiaryBottleDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("燃烧区域")]
    [SerializeField, Min(0.1f)] private float _burnDuration = 4f;
    [SerializeField, Min(0.05f)] private float _tickInterval = 0.5f;
    [SerializeField, Min(0f)] private float _tickDamageMultiplier = 0.18f;
    public float BurnDuration { get { return _burnDuration; } }
    public float TickInterval { get { return _tickInterval; } }
    public float TickDamageMultiplier { get { return _tickDamageMultiplier; } }
}
