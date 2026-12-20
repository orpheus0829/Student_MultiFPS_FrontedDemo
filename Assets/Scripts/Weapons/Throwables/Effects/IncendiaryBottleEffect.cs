using System.Collections;
using UnityEngine;

public sealed class IncendiaryBottleEffect : ThrowableEffectBase
{
    private const float GroundProbeAbove = 2.5f;
    private const float GroundProbeDistance = 20f;
    private IncendiaryFlameSpreadVisual _flameVisual;

    protected override void Detonate()
    {
        HideProjectile();
        if (!CreateBurnArea())
        {
            CreateAirburstFlame();
            Destroy(gameObject);
            return;
        }
        StartCoroutine(BurnArea());
    }

    private void CreateAirburstFlame()
    {
        GameObject visualRoot = new GameObject("燃烧弹空爆火苗");
        visualRoot.transform.SetPositionAndRotation(transform.position, Quaternion.identity);
        IncendiaryFlameSpreadVisual visual = visualRoot.AddComponent<IncendiaryFlameSpreadVisual>();
        visual.InitializeAirburst(Definition as IncendiaryBottleDefinitionSO, this);
        ThrowableEffectLifetime.Attach(visualRoot, 2f, this, "throwable_incendiary_airburst");
    }

    protected override void OnCollisionEnter(Collision collision)
    {
        DetonateNow();
    }

    private bool CreateBurnArea()
    {
        Vector3 origin = transform.position;
        float probeDistance = Mathf.Min(GroundProbeDistance, Definition.EffectRadius);
        if (!Physics.Raycast(origin + Vector3.up * 0.1f, Vector3.down,
            out RaycastHit groundHit, probeDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            return false;
        }

        origin = groundHit.point;
        transform.position = origin;
        GameObject visualRoot = new GameObject("燃烧火焰特效");
        visualRoot.transform.SetPositionAndRotation(origin, Quaternion.identity);
        _flameVisual = visualRoot.AddComponent<IncendiaryFlameSpreadVisual>();
        _flameVisual.Initialize(Definition as IncendiaryBottleDefinitionSO, this);
        IncendiaryBottleDefinitionSO data = Definition as IncendiaryBottleDefinitionSO;
        float lifetime = data ? data.BurnDuration + 1f : 5f;
        ThrowableEffectLifetime.Attach(visualRoot, lifetime, this, "throwable_incendiary_visual");
        return true;
    }

    private IEnumerator BurnArea()
    {
        IncendiaryBottleDefinitionSO data = Definition as IncendiaryBottleDefinitionSO;
        float duration = data ? data.BurnDuration : 4f;
        float interval = Mathf.Max(0.05f, data ? data.TickInterval : 0.5f);
        float spreadSpeed = data ? data.FlameSpreadSpeed : Definition.EffectRadius / duration;
        float multiplier = data ? data.TickDamageMultiplier : 0.18f;
        float elapsed = 0f;
        float nextDamageTime = interval;

        while (elapsed < duration)
        {
            yield return null;
            elapsed = Mathf.Min(duration, elapsed + Mathf.Max(0f, GameplaySimulation.DeltaTime(this)));
            float spreadRadius = Mathf.Min(Definition.EffectRadius, elapsed * spreadSpeed);
            if (_flameVisual)
            {
                _flameVisual.SetSpreadRadius(spreadRadius);
            }

            while (nextDamageTime <= elapsed)
            {
                float damageRadius = Mathf.Min(Definition.EffectRadius, nextDamageTime * spreadSpeed);
                ApplyUniformRadiusDamage(damageRadius, multiplier);
                nextDamageTime += interval;
            }
        }

        Destroy(gameObject);
    }
}

