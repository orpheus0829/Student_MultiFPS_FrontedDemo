using System.Collections;
using UnityEngine;

public sealed class IncendiaryBottleEffect : ThrowableEffectBase
{
    private Material _areaMaterial;

    private void OnDestroy()
    {
        if (_areaMaterial)
        {
            Destroy(_areaMaterial);
        }
    }

    protected override void Detonate()
    {
        HideProjectile();
        CreateBurnArea();
        StartCoroutine(BurnArea());
    }

    private void CreateBurnArea()
    {
        Vector3 origin = transform.position;
        if (Physics.Raycast(origin + Vector3.up * 0.1f, Vector3.down,
            out RaycastHit hit, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            origin = hit.point;
        }
        transform.position = origin;
        GameObject area = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        area.name = "燃烧范围";
        area.transform.SetParent(transform, false);
        area.transform.localPosition = Vector3.up * 0.025f;
        area.transform.localScale = new Vector3(Definition.EffectRadius * 2f, 0.015f, Definition.EffectRadius * 2f);
        Collider collider = area.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader)
        {
            shader = Shader.Find("Sprites/Default");
        }
        _areaMaterial = new Material(shader);
        _areaMaterial.SetColor("_BaseColor", new Color(1f, 0.025f, 0.015f, 1f));
        area.GetComponent<Renderer>().sharedMaterial = _areaMaterial;
    }

    private IEnumerator BurnArea()
    {
        IncendiaryBottleDefinitionSO data = Definition as IncendiaryBottleDefinitionSO;
        float duration = data ? data.BurnDuration : 4f;
        float interval = data ? data.TickInterval : 0.5f;
        float multiplier = data ? data.TickDamageMultiplier : 0.18f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            ApplyRadiusDamage(multiplier);
            float step = Mathf.Min(interval, duration - elapsed);
            yield return new WaitForSeconds(step);
            elapsed += step;
        }
        Destroy(gameObject);
    }
}

