using System;
using System.Collections.Generic;

[Serializable]
public sealed class AccountAccessoryData
{
    public List<AccessoryEquipmentData> Bindings = new List<AccessoryEquipmentData>();
    public List<AccessoryHostEquipmentData> Hosts = new List<AccessoryHostEquipmentData>();

    public AccountAccessoryData Clone()
    {
        AccountAccessoryData copy = new AccountAccessoryData();
        if (Bindings != null)
        {
            foreach (AccessoryEquipmentData binding in Bindings)
            {
                copy.Bindings.Add(binding == null ? null : binding.Clone());
            }
        }
        if (Hosts != null)
        {
            foreach (AccessoryHostEquipmentData host in Hosts)
            {
                copy.Hosts.Add(host == null ? null : host.Clone());
            }
        }
        return copy;
    }

    public List<AccessoryEquipmentData> GetEffectiveBindings(AccessoryTargets target, string hostId)
    {
        List<AccessoryEquipmentData> source = Bindings;
        if (Hosts != null && !string.IsNullOrWhiteSpace(hostId))
        {
            string normalizedId = hostId.Trim();
            foreach (AccessoryHostEquipmentData host in Hosts)
            {
                if (host != null && host.Target == target && string.Equals(host.HostId, normalizedId, StringComparison.Ordinal))
                {
                    source = host.Bindings;
                    break;
                }
            }
        }
        List<AccessoryEquipmentData> result = new List<AccessoryEquipmentData>();
        if (source == null)
        {
            return result;
        }
        foreach (AccessoryEquipmentData binding in source)
        {
            if (binding != null && binding.Target == target)
            {
                result.Add(binding.Clone());
            }
        }
        return result;
    }

    public static bool TryCreateEquipment(AccountAccessoryData source, out AccountAccessoryData accessories)
    {
        accessories = null;
        if (source == null || !TryCreate(source.Bindings, out AccountAccessoryData next))
        {
            return false;
        }
        if (source.Hosts == null)
        {
            accessories = next;
            return true;
        }
        HashSet<string> hostIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (AccessoryHostEquipmentData host in source.Hosts)
        {
            if (host == null || string.IsNullOrWhiteSpace(host.HostId) ||
                (host.Target != AccessoryTargets.Character && host.Target != AccessoryTargets.Weapon) ||
                !hostIds.Add((int)host.Target + ":" + host.HostId.Trim()) ||
                !TryCreate(host.Bindings, out AccountAccessoryData bindings))
            {
                return false;
            }
            foreach (AccessoryEquipmentData binding in bindings.Bindings)
            {
                if (binding.Target != host.Target)
                {
                    return false;
                }
            }
            next.Hosts.Add(new AccessoryHostEquipmentData
            {
                Target = host.Target,
                HostId = host.HostId.Trim(),
                Bindings = bindings.Bindings
            });
        }
        accessories = next;
        return true;
    }

    public static bool TryCreate(List<AccessoryEquipmentData> bindings, out AccountAccessoryData accessories)
    {
        accessories = null;
        if (bindings == null)
        {
            return false;
        }
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        AccountAccessoryData next = new AccountAccessoryData();
        foreach (AccessoryEquipmentData binding in bindings)
        {
            if (binding == null || string.IsNullOrWhiteSpace(binding.BindingId) ||
                string.IsNullOrWhiteSpace(binding.DefinitionResourceId) ||
                (binding.Target != AccessoryTargets.Character && binding.Target != AccessoryTargets.Weapon) ||
                (!string.IsNullOrEmpty(binding.MountId) && string.IsNullOrWhiteSpace(binding.MountId)) ||
                !ids.Add(binding.BindingId.Trim()))
            {
                return false;
            }
            AccessoryEquipmentData copy = binding.Clone();
            copy.BindingId = copy.BindingId.Trim();
            copy.DefinitionResourceId = copy.DefinitionResourceId.Trim();
            copy.MountId = string.IsNullOrEmpty(copy.MountId) ? null : copy.MountId.Trim();
            next.Bindings.Add(copy);
        }
        accessories = next;
        return true;
    }
}

[Serializable]
public sealed class AccessoryHostEquipmentData
{
    public AccessoryTargets Target;
    public string HostId;
    public List<AccessoryEquipmentData> Bindings = new List<AccessoryEquipmentData>();

    public AccessoryHostEquipmentData Clone()
    {
        AccessoryHostEquipmentData copy = new AccessoryHostEquipmentData { Target = Target, HostId = HostId };
        if (Bindings != null)
        {
            foreach (AccessoryEquipmentData binding in Bindings)
            {
                copy.Bindings.Add(binding == null ? null : binding.Clone());
            }
        }
        return copy;
    }
}

[Serializable]
public sealed class AccessoryEquipmentData
{
    public string BindingId;
    public string DefinitionResourceId;
    public AccessoryTargets Target;
    public string MountId;

    public AccessoryEquipmentData Clone()
    {
        return new AccessoryEquipmentData
        {
            BindingId = BindingId,
            DefinitionResourceId = DefinitionResourceId,
            Target = Target,
            MountId = MountId
        };
    }
}
