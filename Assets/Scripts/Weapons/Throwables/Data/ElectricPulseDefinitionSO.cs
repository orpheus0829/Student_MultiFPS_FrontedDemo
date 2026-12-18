using UnityEngine;

[CreateAssetMenu(fileName = "ElectricPulse", menuName = "Gun Demo/武器/投掷物/电能弹")]
public sealed class ElectricPulseDefinitionSO : ThrowableWeaponDefinitionSO
{
    [Header("电能脉冲")]
    [SerializeField, Min(0.1f)] private float _pulseRadius = 6f;
    [SerializeField, Min(0.1f)] private float _visualDuration = 0.8f;
    public float PulseRadius { get { return _pulseRadius; } }
    public float VisualDuration { get { return _visualDuration; } }
}
