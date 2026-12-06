using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AccessoryDisplayCtrl : MonoBehaviour
{
    [Header("显示配置")]
    [SerializeField, ResourceId(typeof(AccessoryDefinitionSO)), InspectorName("挂件数据 ID")] private string _definitionResourceId;
    [SerializeField, InspectorName("附着对象")] private AccessoryTargets _target = AccessoryTargets.Character;
    [SerializeField, InspectorName("角色 Animator")] private Animator _character;
    [SerializeField, InspectorName("角色表现")] private AccessoryCharacterPresentation _characterPresentation;
    [SerializeField, InspectorName("第一人称手臂网格")] private SkinnedMeshRenderer _firstPersonSkin;
    [SerializeField, InspectorName("可见性来源")] private Renderer _visibilitySource;
    [SerializeField, InspectorName("武器模型根")] private Transform _weapon;
    [SerializeField, InspectorName("武器枪口")] private Transform _muzzle;

    private ResourceScope _resources;
    private GameObject _visualRoot;
    private AccessoryMountBinding _binding;
    private string _mountId;
    private int _version;
    private bool _visible = true;

    private void OnEnable()
    {
        if (!string.IsNullOrWhiteSpace(_definitionResourceId))
        {
            _ = ShowConfiguredAsync();
        }
    }

    private void OnDisable()
    {
        Clear();
    }

    private void LateUpdate()
    {
        if (_binding != null && !_binding.IsValid)
        {
            Clear();
        }
    }

    public Task<bool> ShowOnCharacterAsync(string definitionResourceId, Animator character)
    {
        return ShowOnCharacterAsync(definitionResourceId, character, null);
    }

    public Task<bool> ShowOnCharacterAsync(string definitionResourceId, Animator character, Renderer visibilitySource)
    {
        _mountId = null;
        _definitionResourceId = definitionResourceId;
        _target = AccessoryTargets.Character;
        _character = character;
        _characterPresentation = AccessoryCharacterPresentation.BattleBody;
        _firstPersonSkin = null;
        _visibilitySource = visibilitySource;
        return ShowConfiguredAsync();
    }

    public Task<bool> ShowOnFirstPersonAsync(string definitionResourceId, Animator character, SkinnedMeshRenderer skin)
    {
        _mountId = null;
        _definitionResourceId = definitionResourceId;
        _target = AccessoryTargets.Character;
        _character = character;
        _characterPresentation = AccessoryCharacterPresentation.FirstPersonArms;
        _firstPersonSkin = skin;
        _visibilitySource = skin;
        return ShowConfiguredAsync();
    }

    public Task<bool> ShowOnWeaponAsync(string definitionResourceId, Transform weapon, Transform muzzle = null)
    {
        _mountId = null;
        _definitionResourceId = definitionResourceId;
        _target = AccessoryTargets.Weapon;
        _weapon = weapon;
        _muzzle = muzzle;
        _visibilitySource = null;
        return ShowConfiguredAsync();
    }

    public Task<bool> ShowEquipmentOnCharacterAsync(AccessoryEquipmentData equipment, Animator character, Renderer visibilitySource)
    {
        _definitionResourceId = equipment.DefinitionResourceId;
        _mountId = equipment.MountId;
        _target = AccessoryTargets.Character;
        _character = character;
        _characterPresentation = AccessoryCharacterPresentation.BattleBody;
        _firstPersonSkin = null;
        _visibilitySource = visibilitySource;
        return ShowConfiguredAsync();
    }

    public Task<bool> ShowEquipmentOnFirstPersonAsync(AccessoryEquipmentData equipment, Animator character, SkinnedMeshRenderer skin)
    {
        _definitionResourceId = equipment.DefinitionResourceId;
        _mountId = equipment.MountId;
        _target = AccessoryTargets.Character;
        _character = character;
        _characterPresentation = AccessoryCharacterPresentation.FirstPersonArms;
        _firstPersonSkin = skin;
        _visibilitySource = skin;
        return ShowConfiguredAsync();
    }

    public Task<bool> ShowEquipmentOnWeaponAsync(AccessoryEquipmentData equipment, Transform weapon, Transform muzzle, Renderer visibilitySource)
    {
        _definitionResourceId = equipment.DefinitionResourceId;
        _mountId = equipment.MountId;
        _target = AccessoryTargets.Weapon;
        _weapon = weapon;
        _muzzle = muzzle;
        _visibilitySource = visibilitySource;
        return ShowConfiguredAsync();
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_visualRoot)
        {
            _visualRoot.SetActive(visible);
        }
    }

    public void Clear()
    {
        _version++;
        _resources?.Dispose();
        _resources = null;
        _binding = null;
        if (_visualRoot)
        {
            _visualRoot.SetActive(false);
            DestroyVisual(_visualRoot);
        }
        _visualRoot = null;
    }

    private async Task<bool> ShowConfiguredAsync()
    {
        Clear();
        if (!isActiveAndEnabled || string.IsNullOrWhiteSpace(_definitionResourceId))
        {
            return false;
        }
        int version = _version;
        string mountId = _mountId;
        ResourceScope resources = null;
        GameObject root = null;
        try
        {
            AccessoryMountBinding binding = _target == AccessoryTargets.Character
                ? _characterPresentation == AccessoryCharacterPresentation.FirstPersonArms
                    ? AccessoryMountBinding.CreateFirstPerson(_character, _firstPersonSkin)
                    : AccessoryMountBinding.CreateCharacter(_character)
                : AccessoryMountBinding.CreateWeapon(_weapon, _muzzle);
            binding.SetVisibilitySource(_visibilitySource);
            _binding = binding;
            resources = new ResourceScope(ResourceMgr.instance);
            _resources = resources;
            AccessoryDefinitionSO definition = await resources.LoadAsync<AccessoryDefinitionSO>(_definitionResourceId);
            if (!CanCompleteRequest(version, resources, binding))
            {
                return false;
            }
            if (!definition || !definition.Supports(_target))
            {
                throw new InvalidOperationException("挂件数据缺失或不支持当前附着对象。");
            }
            AccessoryMountSettingsSO mounts = await resources.LoadAsync<AccessoryMountSettingsSO>(AccessoryMountSettingsSO.DefaultResourceId);
            Material material = definition.Kind == AccessoryKind.Suspended
                ? await resources.LoadAsync<Material>(definition.CordMaterialResourceId) : null;
            if (!CanCompleteRequest(version, resources, binding))
            {
                return false;
            }
            AccessoryMountPoint mount = ResolveMount(mounts, mountId, _target, definition.Kind);
            if (mount == null || (definition.Kind == AccessoryKind.Suspended && !material))
            {
                throw new InvalidOperationException("挂件安装点不存在、类型不匹配或绳子材质缺失。");
            }
            root = new GameObject("装扮_" + definition.DisplayName);
            root.transform.SetParent(transform, false);
            root.SetActive(false);
            GameObject wrapper = new GameObject("模型位姿");
            wrapper.transform.SetParent(root.transform, false);
            GameObject model = await resources.InstantiateAsync(definition.PrefabResourceId, wrapper.transform);
            if (!CanCompleteRequest(version, resources, binding))
            {
                if (root)
                {
                    DestroyVisual(root);
                }
                return false;
            }
            if (!model)
            {
                throw new InvalidOperationException("挂件模型加载失败。");
            }
            Transform socket = null;
            if (definition.Kind == AccessoryKind.Suspended)
            {
                GameObject socketWrapper = new GameObject("绳座位姿");
                socketWrapper.transform.SetParent(root.transform, false);
                GameObject socketModel = await resources.InstantiateAsync(
                    definition.SocketPrefabResourceId, socketWrapper.transform);
                if (!CanCompleteRequest(version, resources, binding))
                {
                    if (root)
                    {
                        DestroyVisual(root);
                    }
                    return false;
                }
                if (!socketModel)
                {
                    throw new InvalidOperationException("挂件金属半球底座加载失败。");
                }
                socket = socketWrapper.transform;
            }
            SetLayer(root.transform, binding.Layer);
            TubePathRenderer cord = root.AddComponent<TubePathRenderer>();
            cord.SharedMaterial = material;
            AccessoryVisualCtrl visual = root.AddComponent<AccessoryVisualCtrl>();
            visual.Initialize(definition, wrapper.transform, root.transform, cord);
            visual.BindSocket(socket);
            visual.BindMount(binding, mount);
            _visualRoot = root;
            root.SetActive(_visible);
            return true;
        }
        catch (Exception exception)
        {
            resources?.Dispose();
            if (root)
            {
                DestroyVisual(root);
            }
            if (this && version == _version)
            {
                _resources = null;
                _binding = null;
                Debug.LogError("挂件显示失败：" + exception.Message, this);
            }
            return false;
        }
    }

    private static AccessoryMountPoint ResolveMount(AccessoryMountSettingsSO settings, string mountId,
        AccessoryTargets target, AccessoryKind kind)
    {
        if (!string.IsNullOrEmpty(mountId))
        {
            AccessoryMountSlot slot = settings ? settings.FindSlot(mountId) : null;
            if (slot == null || slot.Target != target || slot.Kind != kind)
            {
                return null;
            }
            return slot.Point != null && slot.Point.IsValid ? slot.Point.Clone() : null;
        }
        AccessoryMountPoint point = settings ? settings.GetPoint(target, kind) : null;
        return point != null && point.IsValid ? point.Clone() : null;
    }

    private bool CanCompleteRequest(int version, ResourceScope resources, AccessoryMountBinding binding)
    {
        if (!this || version != _version || resources.IsDisposed)
        {
            return false;
        }
        if (!binding.IsValid)
        {
            Clear();
            return false;
        }
        return true;
    }

    private static void DestroyVisual(GameObject visual)
    {
        if (Application.isPlaying)
        {
            Destroy(visual);
        }
        else
        {
            DestroyImmediate(visual);
        }
    }

    private static void SetLayer(Transform root, int layer)
    {
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
        {
            SetLayer(root.GetChild(i), layer);
        }
    }
}
