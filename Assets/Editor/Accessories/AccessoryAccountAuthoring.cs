using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;

public static class AccessoryAccountAuthoring
{
    public static bool TrySetSlot(AccountDataService account, AccessoryMountSettingsSO settings,
        string hostId, string mountId, string definitionResourceId, out string error)
    {
        error = null;
        if (account == null || !account.CanSave)
        {
            error = "账户无法保存，请先检查账户存档。";
            return false;
        }
        if (string.IsNullOrWhiteSpace(hostId))
        {
            error = "请选择一把枪械。";
            return false;
        }
        AccessoryMountSlot slot = settings ? settings.FindHostSlot(hostId, mountId) : null;
        if (slot == null)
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
        }
        List<AccessoryEquipmentData> bindings = account.Accessories.GetEffectiveBindings(hostId);
        string bindingId = null;
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            if (IsBoundToSlot(settings.GetHostSlots(hostId), slot, bindings[i]))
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
                MountId = slot.Id
            });
        }
        if (!account.SetAccessoryHostBindings(hostId.Trim(), bindings))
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

    public static string GetHostSlotDefinitionResourceId(AccessoryMountSettingsSO settings,
        string hostId, AccessoryMountSlot slot, IReadOnlyList<AccessoryEquipmentData> bindings)
    {
        if (!settings || slot == null || bindings == null)
        {
            return null;
        }
        foreach (AccessoryEquipmentData binding in bindings)
        {
            if (IsBoundToSlot(settings.GetHostSlots(hostId), slot, binding))
            {
                return binding.DefinitionResourceId;
            }
        }
        return null;
    }

    private static bool IsBoundToSlot(IReadOnlyList<AccessoryMountSlot> slots, AccessoryMountSlot slot,
        AccessoryEquipmentData binding)
    {
        if (binding == null)
        {
            return false;
        }
        if (!string.IsNullOrEmpty(binding.MountId))
        {
            return string.Equals(binding.MountId, slot.Id, StringComparison.Ordinal);
        }
        AccessoryDefinitionSO definition = LoadRegisteredDefinition(binding.DefinitionResourceId);
        if (!definition)
        {
            return false;
        }
        for (int i = 0; i < slots.Count; i++)
        {
            AccessoryMountSlot current = slots[i];
            if (current != null)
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
