using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DefaultExecutionOrder(1500)]
[DisallowMultipleComponent]
public sealed class CharacterAccessoryCtrl : MonoBehaviour
{
    private sealed class EquipmentVisual
    {
        public AccessoryEquipmentData Equipment;
        public AccessoryDisplayCtrl Primary;
        public AccessoryDisplayCtrl Secondary;
    }

    [SerializeField, ResourceId(typeof(AccessoryDefinitionSO)), InspectorName("角色挂件数据 ID")]
    private string _definitionResourceId;
    [SerializeField, InspectorName("战斗角色模型")] private PlayerCharacterModelCtrl _player;
    [SerializeField, InspectorName("大厅角色模型")] private LobbyCharacterModelCtrl _lobby;

    private PlayerWeaponViewCtrl _weapons;
    private PlayerControlAuthorityCtrl _authority;
    private PlayerInputCtrl _playerInput;
    private LobbyPlayerInputCtrl _lobbyInput;
    private AccountDataService _account;
    private AccountAccessoryData _equipment = new AccountAccessoryData();
    private readonly List<EquipmentVisual> _visuals = new List<EquipmentVisual>();
    private AccessoryDisplayCtrl _bodyDisplay;
    private AccessoryDisplayCtrl _armsDisplay;
    private Animator _body;
    private Animator _arms;
    private SkinnedMeshRenderer _skin;
    private GameObject _firstWeapon;
    private GameObject _thirdWeapon;
    private string _modelId;
    private string _weaponId;
    private string _equipmentJson;
    private int _accountRevision = -1;
    private int _version;
    private int _characterVersion;
    private int _weaponVersion;
    private bool _manualEquipment;
    private bool _followActiveAccount;
    private bool _started;
    private ResourceScope _preloadResources;
    private readonly Dictionary<string, Task> _preloads = new Dictionary<string, Task>();
    private Task _preparationTask = Task.CompletedTask;
    private Task _characterPreparationTask = Task.CompletedTask;
    private Task _weaponPreparationTask = Task.CompletedTask;

    public string DefinitionResourceId
    {
        get { return _definitionResourceId; }
    }
    public string AccountId
    {
        get { return _account == null ? string.Empty : _account.AccountId; }
    }
    public Task PreparationTask
    {
        get { return Task.WhenAll(_preparationTask, _characterPreparationTask, _weaponPreparationTask); }
    }

    private void Awake()
    {
        if (!_player)
        {
            TryGetComponent(out _player);
        }
        if (!_lobby)
        {
            TryGetComponent(out _lobby);
        }
        TryGetComponent(out _weapons);
        TryGetComponent(out _authority);
        TryGetComponent(out _playerInput);
        TryGetComponent(out _lobbyInput);
    }

    private void OnEnable()
    {
        if (_authority)
        {
            _authority.AuthorityChanged += HandleAuthorityChanged;
        }
        if (_started)
        {
            if (_manualEquipment)
            {
                _preparationTask = ApplyEquipmentAsync(_equipment);
            }
            else
            {
                RefreshControllerAccount(true);
            }
        }
    }

    private void Start()
    {
        _started = true;
        if (_manualEquipment)
        {
            return;
        }
        RefreshControllerAccount();
    }

    private void LateUpdate()
    {
        RefreshAccount();
        RefreshPresentation();
        bool ready = _player ? _player.IsBodyReady : _lobby && _lobby.CurrentBodyAnimator;
        for (int i = 0; i < _visuals.Count; i++)
        {
            EquipmentVisual visual = _visuals[i];
            bool visible = visual.Equipment.Target == AccessoryTargets.Weapon || ready;
            if (visual.Primary)
            {
                visual.Primary.SetVisible(visible);
            }
            if (visual.Secondary)
            {
                visual.Secondary.SetVisible(visible);
            }
        }
    }

    private void OnDisable()
    {
        if (_authority)
        {
            _authority.AuthorityChanged -= HandleAuthorityChanged;
        }
        ClearVisuals();
        ReleasePreloads();
    }

    public Task<bool> ShowAsync(string definitionResourceId)
    {
        _manualEquipment = true;
        _followActiveAccount = false;
        _account = null;
        AccountAccessoryData data = new AccountAccessoryData();
        if (!string.IsNullOrWhiteSpace(definitionResourceId))
        {
            data.Bindings.Add(new AccessoryEquipmentData
            {
                BindingId = "manual.character",
                DefinitionResourceId = definitionResourceId,
                Target = AccessoryTargets.Character
            });
        }
        Task<bool> task = ApplyEquipmentAsync(data);
        _preparationTask = task;
        return task;
    }

    public void Clear()
    {
        ApplyEquipmentSnapshot(new AccountAccessoryData());
    }

    public void UseLocalAccount()
    {
        _manualEquipment = false;
        _followActiveAccount = true;
        _account = AccountDataService.Current;
        _accountRevision = _account.AccessoryRevision;
        _preparationTask = ApplyEquipmentAsync(_account.Accessories);
    }

    public void BindAccount(string accountId)
    {
        _manualEquipment = false;
        _followActiveAccount = false;
        _account = string.IsNullOrWhiteSpace(accountId) ? null : AccountDataService.ForAccount(accountId);
        _accountRevision = _account == null ? -1 : _account.AccessoryRevision;
        _preparationTask = ApplyEquipmentAsync(_account == null ? new AccountAccessoryData() : _account.Accessories);
    }

    public void ApplyEquipmentSnapshot(AccountAccessoryData data)
    {
        if (data != null && !AccountAccessoryData.TryCreateEquipment(data, out _))
        {
            Debug.LogError("挂件装备配置无效，保留当前表现。", this);
            return;
        }
        _manualEquipment = true;
        _followActiveAccount = false;
        _account = null;
        _preparationTask = ApplyEquipmentAsync(data ?? new AccountAccessoryData());
    }

    public AccountAccessoryData CaptureEquipment()
    {
        RefreshAccount();
        return _equipment.Clone();
    }

    public Task PrepareCurrentPresentationAsync()
    {
        RefreshAccount();
        RefreshPresentation();
        return PreparationTask;
    }

    private void RefreshPresentation()
    {
        bool ready = _player ? _player.IsBodyReady : _lobby && _lobby.CurrentBodyAnimator;
        Animator body = ready ? (_player ? _player.CurrentBodyAnimator : _lobby.CurrentBodyAnimator) : null;
        Animator arms = ready && _player ? _player.FirstPersonAnimator : null;
        SkinnedMeshRenderer skin = ready && _player ? _player.GetCurrentArmsRenderer() : null;
        string modelId = _player ? _player.CurrentModelId : _lobby ? _lobby.CurrentModelId : null;
        if (body != _body || arms != _arms || skin != _skin || modelId != _modelId)
        {
            _characterPreparationTask = RefreshCharactersAsync();
        }
        if (_weapons && (_weapons.FirstPersonWeapon != _firstWeapon || _weapons.ThirdPersonWeapon != _thirdWeapon ||
            GetWeaponId() != _weaponId))
        {
            _weaponPreparationTask = RefreshWeaponsAsync();
        }
    }

    private void RefreshControllerAccount(bool force = false)
    {
        if (GameplaySimulation.IsReplay(this))
        {
            return;
        }
        bool local = _authority ? _authority.IsLocallyControlled :
            (_playerInput && _playerInput.enabled) || (_lobbyInput && _lobbyInput.enabled);
        if (local)
        {
            if (force || !_followActiveAccount || _account == null || _account.AccountId != AccountDataService.ActiveAccountId)
            {
                UseLocalAccount();
            }
            else
            {
                RefreshAccount();
            }
        }
        else if (_account != null || _equipment.Bindings.Count > 0 || _equipment.Hosts.Count > 0 || _manualEquipment)
        {
            BindAccount(null);
        }
    }

    private void RefreshAccount()
    {
        if (_followActiveAccount && (_account == null || _account.AccountId != AccountDataService.ActiveAccountId))
        {
            UseLocalAccount();
        }
        else if (_account != null && _accountRevision != _account.AccessoryRevision)
        {
            _accountRevision = _account.AccessoryRevision;
            _preparationTask = ApplyEquipmentAsync(_account.Accessories);
        }
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        RefreshControllerAccount();
    }

    public Task PrepareWeaponPresentationAsync()
    {
        if (!_weapons || !isActiveAndEnabled)
        {
            return Task.CompletedTask;
        }
        if (!_manualEquipment)
        {
            RefreshControllerAccount();
        }
        RefreshAccount();
        if (_firstWeapon != _weapons.FirstPersonWeapon || _thirdWeapon != _weapons.ThirdPersonWeapon || _weaponId != GetWeaponId())
        {
            _weaponPreparationTask = RefreshWeaponsAsync();
        }
        return _weaponPreparationTask;
    }

    public Task PreloadWeaponAsync(WeaponDefinitionSO definition)
    {
        if (!definition || !isActiveAndEnabled)
        {
            return Task.CompletedTask;
        }
        if (!_manualEquipment)
        {
            RefreshControllerAccount();
        }
        RefreshAccount();
        List<Task> tasks = new List<Task>();
        foreach (AccessoryEquipmentData equipment in _equipment.GetEffectiveBindings(AccessoryTargets.Weapon, definition.Basic.WeaponId))
        {
            if (!_preloads.TryGetValue(equipment.DefinitionResourceId, out Task task))
            {
                if (_preloadResources == null)
                {
                    _preloadResources = new ResourceScope(ResourceMgr.instance);
                }
                task = PreloadDefinitionAsync(_preloadResources, equipment.DefinitionResourceId);
                _preloads.Add(equipment.DefinitionResourceId, task);
            }
            tasks.Add(task);
        }
        return Task.WhenAll(tasks);
    }

    private static async Task PreloadDefinitionAsync(ResourceScope resources, string resourceId)
    {
        AccessoryDefinitionSO definition = await resources.LoadAsync<AccessoryDefinitionSO>(resourceId);
        if (!definition || resources.IsDisposed)
        {
            return;
        }
        List<Task> tasks = new List<Task>
        {
            resources.LoadAsync<AccessoryMountSettingsSO>(AccessoryMountSettingsSO.DefaultResourceId),
            resources.LoadAsync<GameObject>(definition.PrefabResourceId)
        };
        if (definition.Kind == AccessoryKind.Suspended)
        {
            tasks.Add(resources.LoadAsync<GameObject>(definition.SocketPrefabResourceId));
            tasks.Add(resources.LoadAsync<Material>(definition.CordMaterialResourceId));
        }
        await Task.WhenAll(tasks);
    }

    private void ReleasePreloads()
    {
        _preloadResources?.Dispose();
        _preloadResources = null;
        _preloads.Clear();
    }

    private Task<bool> ApplyEquipmentAsync(AccountAccessoryData data)
    {
        if (!AccountAccessoryData.TryCreateEquipment(data, out AccountAccessoryData copy))
        {
            Debug.LogError("挂件装备配置无效，保留当前表现。", this);
            return Task.FromResult(false);
        }
        string json = JsonUtility.ToJson(copy);
        if (_equipmentJson != json && !GameplaySimulation.IsReplay(this))
        {
            GameplaySimulation.RecordOperation(this, new GameplayOperation
            {
                Kind = GameplayOperationKind.AccessoryEquipment,
                StringValue = json
            });
        }
        ReleasePreloads();
        ClearVisuals();
        _equipment = copy;
        _equipmentJson = json;
        return RefreshAllAsync();
    }

    private async Task<bool> RefreshAllAsync()
    {
        int version = _version;
        Task<bool> characters = RefreshCharactersAsync();
        Task<bool> weapons = RefreshWeaponsAsync();
        _characterPreparationTask = characters;
        _weaponPreparationTask = weapons;
        bool[] results = await Task.WhenAll(characters, weapons);
        return this && isActiveAndEnabled && version == _version && AllSucceeded(results);
    }

    private async Task<bool> RefreshCharactersAsync()
    {
        int version = ++_characterVersion;
        _body = _player && _player.IsBodyReady ? _player.CurrentBodyAnimator : _lobby ? _lobby.CurrentBodyAnimator : null;
        _arms = _body && _player ? _player.FirstPersonAnimator : null;
        _skin = _body && _player ? _player.GetCurrentArmsRenderer() : null;
        _modelId = _player ? _player.CurrentModelId : _lobby ? _lobby.CurrentModelId : null;
        RefreshTargetEquipment(AccessoryTargets.Character, _modelId);
        _bodyDisplay = null;
        _armsDisplay = null;
        _definitionResourceId = string.Empty;
        List<Task<bool>> tasks = new List<Task<bool>>();
        Renderer visibility = _body ? FindBodyRenderer() : null;
        for (int i = 0; i < _visuals.Count; i++)
        {
            EquipmentVisual visual = _visuals[i];
            if (visual.Equipment.Target != AccessoryTargets.Character)
            {
                continue;
            }
            if (string.IsNullOrEmpty(_definitionResourceId))
            {
                _definitionResourceId = visual.Equipment.DefinitionResourceId;
            }
            if (!_body || !isActiveAndEnabled)
            {
                continue;
            }
            visual.Primary = CreateDisplay(visual.Equipment.BindingId + "_身体");
            visual.Primary.SetHostIdentity(_modelId);
            tasks.Add(_lobby ? visual.Primary.ShowEquipmentOnLobbyCharacterAsync(visual.Equipment, _body, visibility)
                : visual.Primary.ShowEquipmentOnCharacterAsync(visual.Equipment, _body, visibility));
            if (!_bodyDisplay)
            {
                _bodyDisplay = visual.Primary;
            }
            if (_arms && _skin)
            {
                visual.Secondary = CreateDisplay(visual.Equipment.BindingId + "_手臂");
                visual.Secondary.SetHostIdentity(_modelId);
                tasks.Add(visual.Secondary.ShowEquipmentOnFirstPersonAsync(visual.Equipment, _arms, _skin));
                if (!_armsDisplay)
                {
                    _armsDisplay = visual.Secondary;
                }
            }
        }
        bool[] results = await Task.WhenAll(tasks);
        return this && isActiveAndEnabled && version == _characterVersion && AllSucceeded(results);
    }

    private async Task<bool> RefreshWeaponsAsync()
    {
        int version = ++_weaponVersion;
        _firstWeapon = _weapons ? _weapons.FirstPersonWeapon : null;
        _thirdWeapon = _weapons ? _weapons.ThirdPersonWeapon : null;
        _weaponId = GetWeaponId();
        RefreshTargetEquipment(AccessoryTargets.Weapon, _weaponId);
        List<Task<bool>> tasks = new List<Task<bool>>();
        Renderer firstVisibility = FindRenderer(_firstWeapon);
        Renderer thirdVisibility = FindRenderer(_thirdWeapon);
        for (int i = 0; i < _visuals.Count; i++)
        {
            EquipmentVisual visual = _visuals[i];
            if (visual.Equipment.Target != AccessoryTargets.Weapon)
            {
                continue;
            }
            if (!isActiveAndEnabled)
            {
                continue;
            }
            if (_firstWeapon)
            {
                visual.Primary = CreateDisplay(visual.Equipment.BindingId + "_第一人称枪");
                visual.Primary.SetHostIdentity(_weaponId);
                tasks.Add(visual.Primary.ShowEquipmentOnWeaponAsync(visual.Equipment, _firstWeapon.transform,
                    _weapons.MuzzlePoint, firstVisibility));
            }
            if (_thirdWeapon)
            {
                visual.Secondary = CreateDisplay(visual.Equipment.BindingId + "_第三人称枪");
                visual.Secondary.SetHostIdentity(_weaponId);
                tasks.Add(visual.Secondary.ShowEquipmentOnWeaponAsync(visual.Equipment, _thirdWeapon.transform,
                    _weapons.ThirdPersonMuzzlePoint, thirdVisibility));
            }
        }
        bool[] results = await Task.WhenAll(tasks);
        return this && isActiveAndEnabled && version == _weaponVersion && AllSucceeded(results);
    }

    private Renderer FindBodyRenderer()
    {
        Renderer[] renderers = _player ? _player.GetCurrentBodyRenderers() : _body.GetComponentsInChildren<Renderer>(true);
        return FindRenderer(renderers);
    }

    private string GetWeaponId()
    {
        WeaponDefinitionSO definition = _weapons ? _weapons.CurrentWeaponData : null;
        return definition && definition.Basic != null ? definition.Basic.WeaponId : null;
    }

    private void RefreshTargetEquipment(AccessoryTargets target, string hostId)
    {
        for (int i = _visuals.Count - 1; i >= 0; i--)
        {
            EquipmentVisual visual = _visuals[i];
            if (visual.Equipment.Target == target)
            {
                DestroyDisplay(visual.Primary);
                DestroyDisplay(visual.Secondary);
                _visuals.RemoveAt(i);
            }
        }
        List<AccessoryEquipmentData> bindings = _equipment.GetEffectiveBindings(target, hostId);
        for (int i = 0; i < bindings.Count; i++)
        {
            _visuals.Add(new EquipmentVisual { Equipment = bindings[i] });
        }
    }

    private static Renderer FindRenderer(GameObject root)
    {
        return root ? FindRenderer(root.GetComponentsInChildren<Renderer>(true)) : null;
    }

    private static Renderer FindRenderer(Renderer[] renderers)
    {
        Renderer fallback = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (!renderers[i] || renderers[i].GetComponentInParent<AccessoryVisualCtrl>())
            {
                continue;
            }
            if (!fallback)
            {
                fallback = renderers[i];
            }
            if (renderers[i].enabled && renderers[i].gameObject.activeInHierarchy)
            {
                return renderers[i];
            }
        }
        return fallback;
    }

    private AccessoryDisplayCtrl CreateDisplay(string displayName)
    {
        GameObject root = new GameObject("装扮_" + displayName);
        root.transform.SetParent(transform, false);
        return root.AddComponent<AccessoryDisplayCtrl>();
    }

    private void ClearVisuals()
    {
        _version++;
        _characterVersion++;
        _weaponVersion++;
        for (int i = 0; i < _visuals.Count; i++)
        {
            DestroyDisplay(_visuals[i].Primary);
            DestroyDisplay(_visuals[i].Secondary);
        }
        _visuals.Clear();
        _bodyDisplay = null;
        _armsDisplay = null;
        _body = null;
        _arms = null;
        _skin = null;
        _firstWeapon = null;
        _thirdWeapon = null;
        _modelId = null;
        _weaponId = null;
        _definitionResourceId = string.Empty;
    }

    private static void DestroyDisplay(AccessoryDisplayCtrl display)
    {
        if (!display)
        {
            return;
        }
        display.Clear();
        display.gameObject.SetActive(false);
        if (Application.isPlaying)
        {
            Destroy(display.gameObject);
        }
        else
        {
            DestroyImmediate(display.gameObject);
        }
    }

    private static bool AllSucceeded(bool[] results)
    {
        for (int i = 0; i < results.Length; i++)
        {
            if (!results[i])
            {
                return false;
            }
        }
        return true;
    }
}
