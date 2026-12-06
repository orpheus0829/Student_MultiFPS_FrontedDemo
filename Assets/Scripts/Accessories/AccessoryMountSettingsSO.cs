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
    public bool IsValid
    {
        get
        {
            return _bone >= 0 && _bone < HumanBodyBones.LastBone &&
                IsFinite(_position) && IsFinite(_eulerAngles) && IsFinite(_socketScale) &&
                IsFinite(_cordExitEulerAngles) &&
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
            _cordExitEulerAngles = _cordExitEulerAngles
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

    public string Id { get { return _id; } }
    public string DisplayName { get { return _displayName; } }
    public AccessoryTargets Target { get { return _target; } }
    public AccessoryKind Kind { get { return _kind; } }
    public AccessoryMountPoint Point { get { return _point; } }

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
}

[CreateAssetMenu(fileName = "SharedMountSettings", menuName = "Gun Demo/装扮/共用附着位置")]
public sealed class AccessoryMountSettingsSO : ScriptableObject, ISerializationCallbackReceiver
{
    public const string DefaultResourceId = "character.accessory.mount_settings";

    [SerializeField, InspectorName("共用安装点")] private List<AccessoryMountSlot> _slots = new List<AccessoryMountSlot>();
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
