using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class AccessoryMountPoint
{
    [SerializeField, InspectorName("角色骨骼")] private HumanBodyBones _bone = HumanBodyBones.UpperChest;
    [SerializeField, InspectorName("标准化位置")] private Vector3 _position;
    [SerializeField, InspectorName("旋转")] private Vector3 _eulerAngles;
    [SerializeField, InspectorName("底座缩放")] private Vector3 _socketScale = Vector3.one;
    [SerializeField, InspectorName("出绳方向旋转")] private Vector3 _cordExitEulerAngles;
    [SerializeField, Min(0f), InspectorName("绳长（米，零沿用挂件）")] private float _cordLength;
    [SerializeField, Min(0f), InspectorName("绳子直径（米，零沿用挂件）")] private float _cordWidth;
    [SerializeField, Range(0.01f, 100f), InspectorName("挂件大小倍数")] private float _accessoryScale = 1f;

    public HumanBodyBones Bone { get { return _bone; } }
    public Vector3 Position { get { return _position; } }
    public Vector3 EulerAngles { get { return _eulerAngles; } }
    public Vector3 SocketScale
    {
        get
        {
            if (!IsFinite(_socketScale))
            {
                return Vector3.one;
            }
            return new Vector3(Mathf.Clamp(_socketScale.x, 0.01f, 1000f),
                Mathf.Clamp(_socketScale.y, 0.01f, 1000f), Mathf.Clamp(_socketScale.z, 0.01f, 1000f));
        }
    }
    public Vector3 CordExitEulerAngles { get { return IsFinite(_cordExitEulerAngles) ? _cordExitEulerAngles : Vector3.zero; } }
    public float CordLength { get { return _cordLength; } }
    public float CordWidth { get { return _cordWidth; } }
    public float AccessoryScale { get { return _accessoryScale; } }
    public bool IsValid
    {
        get
        {
            return _bone >= 0 && _bone < HumanBodyBones.LastBone &&
                IsFinite(_position) && IsFinite(_eulerAngles) && IsFinite(_socketScale) &&
                IsFinite(_cordExitEulerAngles) && float.IsFinite(_cordLength) && float.IsFinite(_cordWidth) &&
                _cordLength >= 0f && _cordLength <= 10f && _cordWidth >= 0f && _cordWidth <= 0.1f &&
                float.IsFinite(_accessoryScale) && _accessoryScale >= 0.01f && _accessoryScale <= 100f &&
                _socketScale.x > 0f && _socketScale.y > 0f && _socketScale.z > 0f;
        }
    }

    public AccessoryMountPoint Clone()
    {
        return new AccessoryMountPoint
        {
            _bone = _bone,
            _position = _position,
            _eulerAngles = _eulerAngles,
            _socketScale = _socketScale,
            _cordExitEulerAngles = _cordExitEulerAngles,
            _cordLength = _cordLength,
            _cordWidth = _cordWidth,
            _accessoryScale = _accessoryScale
        };
    }

    public void SetBone(HumanBodyBones bone)
    {
        if (bone < 0 || bone >= HumanBodyBones.LastBone)
        {
            throw new ArgumentOutOfRangeException(nameof(bone));
        }
        _bone = bone;
    }

    public void SetPose(Vector3 position, Vector3 eulerAngles)
    {
        _position = position;
        _eulerAngles = eulerAngles;
    }

    public void SetSocketPose(Vector3 scale, Vector3 exitEulerAngles)
    {
        if (!IsFinite(scale) || !IsFinite(exitEulerAngles) || scale.x <= 0f || scale.y <= 0f || scale.z <= 0f)
        {
            throw new ArgumentException("底座缩放必须大于零，出绳方向必须是有效旋转。");
        }
        _socketScale = scale;
        _cordExitEulerAngles = exitEulerAngles;
    }

    public void SetAccessoryScale(float scale)
    {
        if (!float.IsFinite(scale) || scale < 0.01f || scale > 100f)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "挂件大小倍数须在0.01至100之间。");
        }
        _accessoryScale = scale;
    }

    public void SetCordDimensions(float length, float width)
    {
        if (!float.IsFinite(length) || !float.IsFinite(width) || length < 0f || length > 10f ||
            width < 0f || width > 0.1f)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "绳长须在0至10米之间，直径须在0至0.1米之间。");
        }
        _cordLength = length;
        _cordWidth = width;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}

[Serializable]
public sealed class AccessoryMountSlot
{
    [SerializeField, InspectorName("固定 ID")] private string _id;
    [SerializeField, InspectorName("名称")] private string _displayName;
    [SerializeField, InspectorName("附着对象")] private AccessoryTargets _target;
    [SerializeField, InspectorName("安装类型")] private AccessoryKind _kind;
    [SerializeField, InspectorName("安装点")] private AccessoryMountPoint _point;
    [SerializeField, InspectorName("大厅安装点")] private AccessoryMountPoint _lobbyPoint;

    public string Id { get { return _id; } }
    public string DisplayName { get { return _displayName; } }
    public AccessoryTargets Target { get { return _target; } }
    public AccessoryKind Kind { get { return _kind; } }
    public AccessoryMountPoint Point { get { return _point; } }

    public AccessoryMountPoint GetPoint(AccessoryCharacterPresentation presentation)
    {
        if (_target != AccessoryTargets.Character || presentation != AccessoryCharacterPresentation.LobbyBody)
        {
            return _point;
        }
        if (_lobbyPoint == null)
        {
            _lobbyPoint = _point == null ? new AccessoryMountPoint() : _point.Clone();
        }
        return _lobbyPoint;
    }

    public AccessoryMountSlot(string id, string displayName, AccessoryTargets target, AccessoryKind kind,
        AccessoryMountPoint point)
    {
        _id = id;
        _displayName = displayName;
        _target = target;
        _kind = kind;
        _point = point;
    }

    public void SetDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("安装点名称不能为空。", nameof(displayName));
        }
        _displayName = displayName.Trim();
    }

    public AccessoryMountSlot Clone()
    {
        AccessoryMountSlot copy = new AccessoryMountSlot(_id, _displayName, _target, _kind,
            _point == null ? new AccessoryMountPoint() : _point.Clone());
        AccessoryMountPoint lobby = _lobbyPoint ?? _point;
        copy._lobbyPoint = lobby == null ? new AccessoryMountPoint() : lobby.Clone();
        return copy;
    }

    public void SetPoint(AccessoryCharacterPresentation presentation, AccessoryMountPoint point)
    {
        if (point == null || !point.IsValid)
        {
            throw new ArgumentException("安装点数据无效。", nameof(point));
        }
        if (_target == AccessoryTargets.Character && presentation == AccessoryCharacterPresentation.LobbyBody)
        {
            _lobbyPoint = point.Clone();
        }
        else
        {
            _point = point.Clone();
        }
    }
}

[Serializable]
public sealed class AccessoryMountHost
{
    public AccessoryTargets Target;
    public string HostId;
    public List<AccessoryMountSlot> Slots = new List<AccessoryMountSlot>();
}

[CreateAssetMenu(fileName = "SharedMountSettings", menuName = "Gun Demo/装扮/角色与武器安装位置")]
public sealed class AccessoryMountSettingsSO : ScriptableObject, ISerializationCallbackReceiver
{
    public const string DefaultResourceId = "character.accessory.mount_settings";
    public const string DefaultWeaponHostId = "ak";
    public const string DefaultCharacterHostId = "character.anbi";

    [SerializeField, InspectorName("默认模板（武器来自AK，角色来自安比）")] private List<AccessoryMountSlot> _slots = new List<AccessoryMountSlot>();
    [SerializeField, InspectorName("各角色与武器的独立安装点")] private List<AccessoryMountHost> _hosts = new List<AccessoryMountHost>();
    [SerializeField, HideInInspector] private bool _slotsMigrated;
    [SerializeField, HideInInspector] private AccessoryMountPoint _characterSuspended;
    [SerializeField, HideInInspector] private AccessoryMountPoint _characterWear;
    [SerializeField, HideInInspector] private AccessoryMountPoint _weaponSuspended;
    [SerializeField, HideInInspector] private AccessoryMountPoint _weaponWear;

    public IReadOnlyList<AccessoryMountSlot> Slots
    {
        get
        {
            EnsureSlots();
            return _slots.AsReadOnly();
        }
    }

    public IReadOnlyList<AccessoryMountHost> Hosts { get { return _hosts.AsReadOnly(); } }

    public IReadOnlyList<AccessoryMountSlot> GetHostSlots(AccessoryTargets target, string hostId)
    {
        EnsureSlots();
        AccessoryMountHost host = FindHost(target, hostId);
        if (host != null)
        {
            return host.Slots.AsReadOnly();
        }
        List<AccessoryMountSlot> defaults = new List<AccessoryMountSlot>();
        foreach (AccessoryMountSlot slot in _slots)
        {
            if (slot != null && slot.Target == target)
            {
                defaults.Add(slot);
            }
        }
        return defaults.AsReadOnly();
    }

    public bool HasHostSettings(AccessoryTargets target, string hostId)
    {
        return FindHost(target, hostId) != null;
    }

    public AccessoryMountSlot FindHostSlot(AccessoryTargets target, string hostId, string slotId)
    {
        foreach (AccessoryMountSlot slot in GetHostSlots(target, hostId))
        {
            if (slot != null && string.Equals(slot.Id, slotId, StringComparison.Ordinal))
            {
                return slot;
            }
        }
        return null;
    }

    public AccessoryMountSlot GetEditableHostSlot(AccessoryTargets target, string hostId, string slotId)
    {
        AccessoryMountHost host = EnsureHost(target, hostId);
        foreach (AccessoryMountSlot slot in host.Slots)
        {
            if (slot != null && string.Equals(slot.Id, slotId, StringComparison.Ordinal))
            {
                return slot;
            }
        }
        return null;
    }

    public bool SaveHostPoint(AccessoryTargets target, string hostId, string slotId,
        AccessoryCharacterPresentation presentation, AccessoryMountPoint point)
    {
        if (point == null || !point.IsValid || FindHostSlot(target, hostId, slotId) == null)
        {
            return false;
        }
        GetEditableHostSlot(target, hostId, slotId).SetPoint(presentation, point);
        return true;
    }

    public AccessoryMountSlot AddHostSlot(AccessoryTargets target, string hostId, AccessoryKind kind, string displayName)
    {
        ValidateTargetAndKind(target, kind);
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("安装点名称不能为空。", nameof(displayName));
        }
        AccessoryMountSlot slot = new AccessoryMountSlot(Guid.NewGuid().ToString("N"), displayName.Trim(),
            target, kind, new AccessoryMountPoint());
        EnsureHost(target, hostId).Slots.Add(slot);
        return slot;
    }

    public bool RemoveHostSlot(AccessoryTargets target, string hostId, string slotId)
    {
        if (FindHostSlot(target, hostId, slotId) == null)
        {
            return false;
        }
        AccessoryMountHost host = EnsureHost(target, hostId);
        for (int i = 0; i < host.Slots.Count; i++)
        {
            if (host.Slots[i] != null && host.Slots[i].Id == slotId)
            {
                host.Slots.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    private AccessoryMountHost FindHost(AccessoryTargets target, string hostId)
    {
        if (_hosts == null)
        {
            _hosts = new List<AccessoryMountHost>();
        }
        if (string.IsNullOrWhiteSpace(hostId))
        {
            return null;
        }
        foreach (AccessoryMountHost host in _hosts)
        {
            if (host != null && host.Target == target && string.Equals(host.HostId, hostId.Trim(), StringComparison.Ordinal))
            {
                return host;
            }
        }
        return null;
    }

    private AccessoryMountHost EnsureHost(AccessoryTargets target, string hostId)
    {
        ValidateTargetAndKind(target, AccessoryKind.Suspended);
        if (string.IsNullOrWhiteSpace(hostId))
        {
            throw new ArgumentException("请选择角色或武器身份。", nameof(hostId));
        }
        AccessoryMountHost host = FindHost(target, hostId);
        if (host == null)
        {
            host = new AccessoryMountHost { Target = target, HostId = hostId.Trim() };
            foreach (AccessoryMountSlot slot in GetHostSlots(target, hostId))
            {
                host.Slots.Add(slot.Clone());
            }
            _hosts.Add(host);
        }
        return host;
    }

    public AccessoryMountSlot FindSlot(string id)
    {
        EnsureSlots();
        if (string.IsNullOrEmpty(id))
        {
            return null;
        }
        foreach (AccessoryMountSlot slot in _slots)
        {
            if (slot != null && string.Equals(slot.Id, id, StringComparison.Ordinal))
            {
                return slot;
            }
        }
        return null;
    }

    public AccessoryMountSlot AddSlot(AccessoryTargets target, AccessoryKind kind, string displayName)
    {
        ValidateTargetAndKind(target, kind);
        if (string.IsNullOrWhiteSpace(displayName))
        {
            throw new ArgumentException("安装点名称不能为空。", nameof(displayName));
        }
        EnsureSlots();
        AccessoryMountSlot slot = new AccessoryMountSlot(Guid.NewGuid().ToString("N"), displayName.Trim(),
            target, kind, new AccessoryMountPoint());
        _slots.Add(slot);
        return slot;
    }

    public bool RemoveSlot(string id)
    {
        EnsureSlots();
        AccessoryMountSlot slot = FindSlot(id);
        return slot != null && _slots.Remove(slot);
    }

    public AccessoryMountPoint GetPoint(AccessoryTargets target, AccessoryKind kind)
    {
        ValidateTargetAndKind(target, kind);
        EnsureSlots();
        foreach (AccessoryMountSlot slot in _slots)
        {
            if (slot != null && slot.Target == target && slot.Kind == kind)
            {
                return slot.Point;
            }
        }
        return null;
    }

    public void OnBeforeSerialize()
    {
    }

    public void OnAfterDeserialize()
    {
        EnsureSlots();
    }

    private void EnsureSlots()
    {
        if (_slots == null)
        {
            _slots = new List<AccessoryMountSlot>();
        }
        if (_slotsMigrated)
        {
            return;
        }
        if (_slots.Count == 0)
        {
            MigratePoint("b9729e531ab94960928f7414184b929d", "角色穿绳点", AccessoryTargets.Character,
                AccessoryKind.Suspended, _characterSuspended);
            MigratePoint("ae607405c9ce4e57a3f1e68e6a38cc91", "角色佩戴点", AccessoryTargets.Character,
                AccessoryKind.Wear, _characterWear);
            MigratePoint("7bd8d23dfe124da29fc826f4a9b5fa96", "武器穿绳点", AccessoryTargets.Weapon,
                AccessoryKind.Suspended, _weaponSuspended);
            MigratePoint("1aa0e15ef3454f8e915edb837e4f6470", "武器佩戴点", AccessoryTargets.Weapon,
                AccessoryKind.Wear, _weaponWear);
        }
        _characterSuspended = null;
        _characterWear = null;
        _weaponSuspended = null;
        _weaponWear = null;
        _slotsMigrated = true;
    }

    private void MigratePoint(string id, string displayName, AccessoryTargets target, AccessoryKind kind,
        AccessoryMountPoint point)
    {
        _slots.Add(new AccessoryMountSlot(id, displayName, target, kind,
            point == null ? new AccessoryMountPoint() : point.Clone()));
    }

    private static void ValidateTargetAndKind(AccessoryTargets target, AccessoryKind kind)
    {
        if (kind != AccessoryKind.Suspended && kind != AccessoryKind.Wear)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }
        if (target != AccessoryTargets.Character && target != AccessoryTargets.Weapon)
        {
            throw new ArgumentOutOfRangeException(nameof(target));
        }
    }
}
