using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

public static class AccessoryAccountAuthoring
{
    public static bool TrySetSlot(AccountDataService account, AccessoryMountSettingsSO settings,
        AccessoryTargets target, string hostId, string mountId, string definitionResourceId, out string error)
    {
        error = null;
        if (account == null || !account.CanSave)
        {
            error = "账户无法保存，请先检查账户存档。";
            return false;
        }
        if ((target != AccessoryTargets.Character && target != AccessoryTargets.Weapon) ||
            string.IsNullOrWhiteSpace(hostId))
        {
            error = "请选择一个角色或枪械。";
            return false;
        }
        AccessoryMountSlot slot = settings ? settings.FindHostSlot(target, hostId, mountId) : null;
        if (slot == null || slot.Target != target)
        {
            error = "这个挂载点不存在，或不属于当前对象。";
            return false;
        }
        bool clearSlot = string.IsNullOrEmpty(definitionResourceId);
        string resourceId = clearSlot ? null : definitionResourceId.Trim();
        if (!clearSlot)
        {
            AccessoryDefinitionSO definition = LoadRegisteredDefinition(resourceId);
            if (!definition)
            {
                error = "挂件数据未作为正式资源登记，或资源类型不正确。";
                return false;
            }
            if (definition.Kind != slot.Kind || !definition.Supports(target))
            {
                error = "这个挂件的安装方式或适用对象与挂载点不匹配。";
                return false;
            }
        }
        List<AccessoryEquipmentData> bindings = account.Accessories.GetEffectiveBindings(target, hostId);
        string bindingId = null;
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            if (IsBoundToSlot(settings.GetHostSlots(target, hostId), slot, bindings[i]))
            {
                bindingId = bindings[i].BindingId;
                bindings.RemoveAt(i);
            }
        }
        if (!clearSlot)
        {
            bindings.Add(new AccessoryEquipmentData
            {
                BindingId = string.IsNullOrWhiteSpace(bindingId) ? Guid.NewGuid().ToString("N") : bindingId,
                DefinitionResourceId = resourceId,
                Target = target,
                MountId = slot.Id
            });
        }
        if (!account.SetAccessoryHostBindings(target, hostId.Trim(), bindings))
        {
            error = "账户挂件配置保存失败，原有装备已保留。";
            return false;
        }
        return true;
    }

    public static string GetSlotDefinitionResourceId(AccessoryMountSettingsSO settings, AccessoryMountSlot slot,
        IReadOnlyList<AccessoryEquipmentData> bindings)
    {
        if (!settings || slot == null || bindings == null)
        {
            return null;
        }
        for (int i = 0; i < bindings.Count; i++)
        {
            if (IsBoundToSlot(settings.Slots, slot, bindings[i]))
            {
                return bindings[i].DefinitionResourceId;
            }
        }
        return null;
    }

    public static string GetHostSlotDefinitionResourceId(AccessoryMountSettingsSO settings, AccessoryTargets target,
        string hostId, AccessoryMountSlot slot, IReadOnlyList<AccessoryEquipmentData> bindings)
    {
        if (!settings || slot == null || bindings == null)
        {
            return null;
        }
        foreach (AccessoryEquipmentData binding in bindings)
        {
            if (IsBoundToSlot(settings.GetHostSlots(target, hostId), slot, binding))
            {
                return binding.DefinitionResourceId;
            }
        }
        return null;
    }

    private static bool IsBoundToSlot(IReadOnlyList<AccessoryMountSlot> slots, AccessoryMountSlot slot,
        AccessoryEquipmentData binding)
    {
        if (binding == null || binding.Target != slot.Target)
        {
            return false;
        }
        if (!string.IsNullOrEmpty(binding.MountId))
        {
            return string.Equals(binding.MountId, slot.Id, StringComparison.Ordinal);
        }
        AccessoryDefinitionSO definition = LoadRegisteredDefinition(binding.DefinitionResourceId);
        if (!definition || definition.Kind != slot.Kind)
        {
            return false;
        }
        for (int i = 0; i < slots.Count; i++)
        {
            AccessoryMountSlot current = slots[i];
            if (current != null && current.Target == slot.Target && current.Kind == slot.Kind)
            {
                return string.Equals(current.Id, slot.Id, StringComparison.Ordinal);
            }
        }
        return false;
    }

    private static AccessoryDefinitionSO LoadRegisteredDefinition(string resourceId)
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (!settings || string.IsNullOrWhiteSpace(resourceId))
        {
            return null;
        }
        string path = null;
        for (int i = 0; i < settings.groups.Count; i++)
        {
            AddressableAssetGroup group = settings.groups[i];
            if (!group)
            {
                continue;
            }
            foreach (AddressableAssetEntry entry in group.entries)
            {
                if (entry != null && string.Equals(entry.address, resourceId, StringComparison.Ordinal))
                {
                    if (path != null)
                    {
                        return null;
                    }
                    path = AssetDatabase.GUIDToAssetPath(entry.guid);
                }
            }
        }
        if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/SO/", StringComparison.Ordinal))
        {
            return null;
        }
        return AssetDatabase.LoadAssetAtPath<AccessoryDefinitionSO>(path);
    }
}
