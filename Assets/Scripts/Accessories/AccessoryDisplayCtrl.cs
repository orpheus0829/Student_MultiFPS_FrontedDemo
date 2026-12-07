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
    private string _hostId;
    private int _version;
    private bool _visible = true;
    private PlayerCharacterModelCtrl _collisionPlayer;
    private PlayerWeaponViewCtrl _collisionWeapons;
    private AccessoryVisualCtrl _collisionVisual;
    private Animator _collisionAnimator;
    private GameObject _collisionGun;
    private bool _collisionSourcesCached;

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
        if (_collisionVisual)
        {
            RefreshCollisionSources(_collisionVisual);
        }
    }

    public Task<bool> ShowOnCharacterAsync(string definitionResourceId, Animator character)
    {
        return ShowOnCharacterAsync(definitionResourceId, character, null);
    }

    public Task<bool> ShowOnCharacterAsync(string definitionResourceId, Animator character, Renderer visibilitySource)
    {
        return ShowEquipmentOnCharacterAsync(new AccessoryEquipmentData { DefinitionResourceId = definitionResourceId },
            character, visibilitySource);
    }

    public Task<bool> ShowOnFirstPersonAsync(string definitionResourceId, Animator character, SkinnedMeshRenderer skin)
    {
        return ShowEquipmentOnFirstPersonAsync(new AccessoryEquipmentData { DefinitionResourceId = definitionResourceId },
            character, skin);
    }

    public Task<bool> ShowOnWeaponAsync(string definitionResourceId, Transform weapon, Transform muzzle = null)
    {
        return ShowEquipmentOnWeaponAsync(new AccessoryEquipmentData { DefinitionResourceId = definitionResourceId },
            weapon, muzzle, null);
    }

    public Task<bool> ShowEquipmentOnCharacterAsync(AccessoryEquipmentData equipment, Animator character, Renderer visibilitySource)
    {
        return ShowCharacterEquipmentAsync(equipment, character, visibilitySource, AccessoryCharacterPresentation.BattleBody);
    }

    public Task<bool> ShowEquipmentOnLobbyCharacterAsync(AccessoryEquipmentData equipment, Animator character, Renderer visibilitySource)
    {
        return ShowCharacterEquipmentAsync(equipment, character, visibilitySource, AccessoryCharacterPresentation.LobbyBody);
    }

    private Task<bool> ShowCharacterEquipmentAsync(AccessoryEquipmentData equipment, Animator character, Renderer visibilitySource,
        AccessoryCharacterPresentation presentation)
    {
        _definitionResourceId = equipment.DefinitionResourceId;
        _mountId = equipment.MountId;
        _target = AccessoryTargets.Character;
        _character = character;
        _characterPresentation = presentation;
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

    public void SetHostIdentity(string hostId)
    {
        _hostId = hostId;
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
        _collisionVisual = null;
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
            Task<AccessoryMountSettingsSO> mountsTask = resources.LoadAsync<AccessoryMountSettingsSO>(AccessoryMountSettingsSO.DefaultResourceId);
            Task<Material> materialTask = definition.Kind == AccessoryKind.Suspended
                ? resources.LoadAsync<Material>(definition.CordMaterialResourceId) : Task.FromResult<Material>(null);
            await Task.WhenAll(mountsTask, materialTask);
            AccessoryMountSettingsSO mounts = mountsTask.Result;
            Material material = materialTask.Result;
            if (!CanCompleteRequest(version, resources, binding))
            {
                return false;
            }
            AccessoryMountPoint mount = ResolveMount(mounts, mountId, _target, definition.Kind, _characterPresentation, _hostId);
            if (mount == null || (definition.Kind == AccessoryKind.Suspended && !material))
            {
                throw new InvalidOperationException("挂件安装点不存在、类型不匹配或绳子材质缺失。");
            }
            root = new GameObject("装扮_" + definition.DisplayName);
            root.transform.SetParent(transform, false);
            root.SetActive(false);
            GameObject wrapper = new GameObject("模型位姿");
            wrapper.transform.SetParent(root.transform, false);
            Transform socket = null;
            if (definition.Kind == AccessoryKind.Suspended)
            {
                GameObject socketWrapper = new GameObject("绳座位姿");
                socketWrapper.transform.SetParent(root.transform, false);
                socket = socketWrapper.transform;
            }
            Task<GameObject> modelTask = resources.InstantiateAsync(definition.PrefabResourceId, wrapper.transform);
            Task<GameObject> socketTask = socket ? resources.InstantiateAsync(definition.SocketPrefabResourceId, socket)
                : Task.FromResult<GameObject>(null);
            await Task.WhenAll(modelTask, socketTask);
            if (!CanCompleteRequest(version, resources, binding))
            {
                if (root)
                {
                    DestroyVisual(root);
                }
                return false;
            }
            if (!modelTask.Result || (socket && !socketTask.Result))
            {
                throw new InvalidOperationException("挂件模型或金属半球底座加载失败。");
            }
            SetLayer(root.transform, binding.Layer);
            TubePathRenderer cord = root.AddComponent<TubePathRenderer>();
            cord.SharedMaterial = material;
            AccessoryVisualCtrl visual = root.AddComponent<AccessoryVisualCtrl>();
            visual.Initialize(definition, wrapper.transform, root.transform, cord);
            visual.BindSocket(socket);
            visual.BindMount(binding, mount);
            if (definition.Kind == AccessoryKind.Suspended)
            {
                ConfigureCollisionSources(visual);
            }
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
        AccessoryTargets target, AccessoryKind kind, AccessoryCharacterPresentation presentation, string hostId)
    {
        if (!string.IsNullOrEmpty(mountId))
        {
            AccessoryMountSlot slot = settings ? settings.FindHostSlot(target, hostId, mountId) : null;
            if (slot == null || slot.Target != target || slot.Kind != kind)
            {
                return null;
            }
            AccessoryMountPoint selected = slot.GetPoint(presentation);
            return selected != null && selected.IsValid ? selected.Clone() : null;
        }
        AccessoryMountPoint point = null;
        if (settings)
        {
            foreach (AccessoryMountSlot slot in settings.GetHostSlots(target, hostId))
            {
                if (slot != null && slot.Target == target && slot.Kind == kind)
                {
                    point = slot.GetPoint(presentation);
                    break;
                }
            }
        }
        return point != null && point.IsValid ? point.Clone() : null;
    }

    private void ConfigureCollisionSources(AccessoryVisualCtrl visual)
    {
        if (!_collisionSourcesCached)
        {
            _collisionPlayer = GetComponentInParent<PlayerCharacterModelCtrl>();
            _collisionWeapons = GetComponentInParent<PlayerWeaponViewCtrl>();
            _collisionSourcesCached = true;
        }
        _collisionVisual = visual;
        _collisionAnimator = null;
        _collisionGun = null;
        RefreshCollisionSources(visual, true);
    }

    private void RefreshCollisionSources(AccessoryVisualCtrl visual, bool force = false)
    {
        PlayerCharacterModelCtrl player = _collisionPlayer;
        PlayerWeaponViewCtrl weapons = _collisionWeapons;
        bool firstPerson = _target == AccessoryTargets.Character
            ? _characterPresentation == AccessoryCharacterPresentation.FirstPersonArms
            : weapons && _weapon && weapons.FirstPersonWeapon && _weapon == weapons.FirstPersonWeapon.transform;
        Animator animator = player ? (firstPerson ? player.FirstPersonAnimator : player.CurrentBodyAnimator) : _character;
        GameObject gun = weapons ? (firstPerson ? weapons.FirstPersonWeapon : weapons.ThirdPersonWeapon) : null;
        if (!force && animator == _collisionAnimator && gun == _collisionGun)
        {
            return;
        }
        _collisionAnimator = animator;
        _collisionGun = gun;
        AccessoryMountBinding body = null;
        if (animator)
        {
            SkinnedMeshRenderer skin = firstPerson && player ? player.GetCurrentArmsRenderer() : _firstPersonSkin;
            body = _binding != null && _binding.Root == animator.transform ? _binding :
                firstPerson && skin ? AccessoryMountBinding.CreateFirstPerson(animator, skin) :
                animator.isHuman ? AccessoryMountBinding.CreateCharacter(animator) : null;
        }
        AccessoryMountBinding weapon = gun ? (_binding != null && _binding.Root == gun.transform
            ? _binding : AccessoryMountBinding.CreateWeapon(gun.transform)) : null;
        visual.ConfigureCollisionSources(body, weapon);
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
