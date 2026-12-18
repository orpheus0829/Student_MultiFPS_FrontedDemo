using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public abstract class ThrowableEffectBase : MonoBehaviour, IThrowableEffect
{
    [SerializeField] private Rigidbody _rigidbody;
    [SerializeField] private Collider[] _colliders;

    protected ThrowableWeaponDefinitionSO Definition { get { return _definition; } }
    private ThrowableWeaponDefinitionSO _definition;
    private PlayerInfo _instigator;
    private bool _hasDetonated;

    private void Awake()
    {
        if (!_rigidbody)
        {
            TryGetComponent(out _rigidbody);
        }
        if (_colliders == null || _colliders.Length == 0)
        {
            _colliders = GetComponentsInChildren<Collider>(true);
        }
    }

    public void Launch(
        ThrowableWeaponDefinitionSO definition,
        PlayerInfo instigator,
        Vector3 velocity)
    {
        if (!definition || !_rigidbody)
        {
            Debug.LogError($"{name} 缺少投掷物数据或 Rigidbody。", this);
            return;
        }

        StopAllCoroutines();
        _definition = definition;
        _instigator = instigator;
        _hasDetonated = false;
        _rigidbody.isKinematic = false;
        _rigidbody.linearVelocity = velocity;
        IgnoreInstigatorCollisions();
        StartCoroutine(DetonateAfterFuse());
    }

    protected void ApplyRadiusDamage(float damageScale = 1f)
    {
        if (!_definition)
        {
            return;
        }

        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int index = 0; index < actors.Count; index++)
        {
            CharacterHealth target = actors[index];
            if (!CombatDamage.CanDamage(target, _instigator))
            {
                continue;
            }

            float distance = Vector3.Distance(transform.position, target.transform.position);
            if (distance > _definition.EffectRadius)
            {
                continue;
            }

            float falloff = 1f - distance / _definition.EffectRadius;
            DamageRequest request = new DamageRequest(target, _definition.Damage * falloff * damageScale)
            {
                Instigator = _instigator,
                SourceId = _definition.Basic.WeaponId,
                SourceName = _definition.Basic.WeaponName,
                SourceWeaponCategory = WeaponCategory.Throwable,
                HitDistance = distance,
                HitPoint = target.transform.position,
                HitDirection = (target.transform.position - transform.position).normalized,
                BaseHitScore = 10f,
                KillBonus = 100f
            };
            CombatDamage.Apply(request);
        }
    }

    protected void ApplyExposure(float holdDuration, float moveMultiplier = 1f, float lookMultiplier = 1f, float initialOpacity = 1f)
    {
        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int index = 0; index < actors.Count; index++)
        {
            CharacterHealth target = actors[index];
            if (!target || !target.isActiveAndEnabled || target.IsDead ||
                _instigator && !GameplaySimulation.SameWorld(_instigator, target) ||
                Vector3.Distance(transform.position, target.transform.position) > _definition.EffectRadius)
            {
                continue;
            }
            if (target.TryGetComponent(out PlayerThrowableStatusCtrl status))
            {
                status.Apply(_definition.StatusDuration, holdDuration, moveMultiplier, lookMultiplier, initialOpacity);
            }
        }
    }

    protected void HideProjectile()
    {
        _rigidbody.linearVelocity = Vector3.zero;
        _rigidbody.isKinematic = true;
        foreach (Collider collider in _colliders)
        {
            if (collider)
            {
                collider.enabled = false;
            }
        }
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>())
        {
            renderer.enabled = false;
        }
    }
    protected void DestroyAfter(float duration)
    {
        Destroy(gameObject, Mathf.Max(0.1f, duration));
    }

    protected abstract void Detonate();

    private IEnumerator DetonateAfterFuse()
    {
        yield return new WaitForSeconds(_definition.FuseDuration);
        if (_hasDetonated)
        {
            yield break;
        }

        _hasDetonated = true;
        Detonate();
    }

    private void IgnoreInstigatorCollisions()
    {
        if (!_instigator)
        {
            return;
        }

        Collider[] instigatorColliders = _instigator.GetComponentsInChildren<Collider>(true);
        for (int throwableIndex = 0; throwableIndex < _colliders.Length; throwableIndex++)
        {
            Collider throwableCollider = _colliders[throwableIndex];
            if (!throwableCollider)
            {
                continue;
            }

            for (int playerIndex = 0; playerIndex < instigatorColliders.Length; playerIndex++)
            {
                Collider playerCollider = instigatorColliders[playerIndex];
                if (playerCollider)
                {
                    Physics.IgnoreCollision(throwableCollider, playerCollider);
                }
            }
        }
    }

}


