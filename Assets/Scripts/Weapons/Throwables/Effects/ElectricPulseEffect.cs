using System.Collections.Generic;
using UnityEngine;

public sealed class ElectricPulseEffect : ThrowableEffectBase
{
    protected override void Detonate()
    {
        ElectricPulseDefinitionSO data = Definition as ElectricPulseDefinitionSO;
        float radius = data ? data.PulseRadius : Definition.EffectRadius;
        bool allowFriendlyFire = ShouldAffectTeammates(radius);
        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int i = 0; i < actors.Count; i++)
        {
            CharacterHealth target = actors[i];
            if (Vector3.Distance(transform.position, target ? target.transform.position : Vector3.zero) > radius ||
                !CanAffectTarget(target, allowFriendlyFire))
            {
                continue;
            }
            PlayerWeaponWorldInteractionCtrl weapons = target.GetComponent<PlayerWeaponWorldInteractionCtrl>();
            if (weapons)
            {
                _ = weapons.TryDropPrimaryForElectrocutionAsync(3f);
            }
        }
        CreatePulseVisual(data ? data.VisualDuration : 0.8f, radius);
        Destroy(gameObject);
    }

    private void CreatePulseVisual(float duration, float radius)
    {
        GameObject pulse = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        pulse.name = "电能脉冲范围";
        pulse.transform.position = transform.position;
        pulse.transform.localScale = Vector3.one * (radius * 2f);
        Collider collider = pulse.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        Renderer renderer = pulse.GetComponent<Renderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (!shader)
        {
            shader = Shader.Find("Sprites/Default");
        }
        Material material = new Material(shader);
        material.SetColor("_BaseColor", new Color(0.1f, 0.65f, 1f, 0.28f));
        renderer.sharedMaterial = material;
        Destroy(material, duration);
        Destroy(pulse, duration);
    }

}



