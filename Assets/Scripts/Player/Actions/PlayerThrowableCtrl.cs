using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerThrowableCtrl : MonoBehaviour
{
    [Header("投掷物数据")]
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("战术道具数据 ID")]
    private string _tacticalThrowableResourceId;
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("伤害道具数据 ID")]
    private string _damageThrowableResourceId;
    [SerializeField, Min(0), InspectorName("战术道具数量")] private int _tacticalCount = 2;
    [SerializeField, Min(0), InspectorName("伤害道具数量")] private int _damageCount = 2;
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("震撼弹数据 ID")]
    private string _stunResourceId = "weapon.throwable.stun.data";
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("燃烧瓶数据 ID")]
    private string _incendiaryResourceId = "weapon.throwable.incendiary.data";
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("战术副道具数据 ID")]
    private string _electricPulseResourceId = "weapon.throwable.electric_pulse.data";
    [SerializeField, ResourceId(typeof(ThrowableWeaponDefinitionSO)), InspectorName("伤害副道具数据 ID")]
    private string _impactGrenadeResourceId = "weapon.throwable.impact.data";
    [SerializeField, Min(0), InspectorName("电能弹数量")] private int _electricPulseCount = 2;
    [SerializeField, Min(0), InspectorName("冲击手雷数量")] private int _impactGrenadeCount = 2;
    [SerializeField, Min(0), InspectorName("震撼弹数量")] private int _stunCount = 2;
    [SerializeField, Min(0), InspectorName("燃烧瓶数量")] private int _incendiaryCount = 2;
    [SerializeField, ResourceId(typeof(ThrowableAnimationSO)), InspectorName("投掷动作配置 ID")]
    private string _animationResourceId = "weapon.throwable.animation.data";

    private ResourceScope _resources;
    private ResourceMgr _resourceMgr;
    private PlayerActionCtrl _action;
    private PlayerInfo _playerInfo;
    private PlayerLifeCtrl _life;
    private WeaponActionCtrl _weaponAction;
    private PlayerWeaponInventoryCtrl _inventory;
    private PlayerThrowableAnimationCtrl _presentation;
    private Camera _aimCamera;
    private ThrowableWeaponDefinitionSO _tacticalThrowable;
    private ThrowableWeaponDefinitionSO _damageThrowable;
    private ThrowableWeaponDefinitionSO _electricPulse;
    private ThrowableWeaponDefinitionSO _stun;
    private ThrowableWeaponDefinitionSO _incendiary;
    private ThrowableWeaponDefinitionSO _impactGrenade;
    private ThrowableAnimationSO _animation;
    private AnimationClip _clip;
    private GameObject _rigPrefab;
    private GameObject _projectile;
    private ThrowableWeaponDefinitionSO _activeDefinition;
    private GJInputAction _activeAction;
    private float _elapsed;
    private int _nextTacticalIndex;
    private int _nextDamageIndex;
    private int _activeThrowableIndex;
    private int _version;
    private bool _isPrepared;
    private bool _isThrowing;
    private bool _started;
    private GJInputAction _pendingThrow;

    public int TacticalCount { get { return _tacticalCount; } }
    public int DamageCount { get { return _damageCount; } }
    public int ElectricPulseCount { get { return _electricPulseCount; } }
    public int StunCount { get { return _stunCount; } }
    public int IncendiaryCount { get { return _incendiaryCount; } }
    public int ImpactGrenadeCount { get { return _impactGrenadeCount; } }
    public bool IsThrowing { get { return _isThrowing; } }
    public WeaponDataSO ActiveThrowableWeapon { get { return _isThrowing ? _activeDefinition : null; } }

    private void Awake()
    {
        TryGetComponent(out _action);
        TryGetComponent(out _playerInfo);
        TryGetComponent(out _life);
        TryGetComponent(out _weaponAction);
        TryGetComponent(out _inventory);
        TryGetComponent(out _presentation);
        FirstPersonCameraCtrl cameraCtrl = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        _aimCamera = cameraCtrl ? cameraCtrl.ViewCamera : null;
    }

    private void OnEnable()
    {
        if (_started)
        {
            Prepare();
        }
    }

    private void Start()
    {
        _started = true;
        Prepare();
    }

    private void Update()
    {
        if (!_isThrowing)
        {
            return;
        }
        if (_life && _life.IsDead)
        {
            CancelThrow();
            return;
        }
        if (!_presentation.IsActive)
        {
            return;
        }
        _elapsed += Time.deltaTime;
        float releaseAt = _animation.HolsterDuration + _animation.ReleaseTime;
        if (!_presentation.HasReleased && _elapsed >= releaseAt)
        {
            _presentation.SetElapsed(releaseAt);
            ReleaseProjectile();
        }
        _presentation.SetElapsed(_elapsed);
        if (_elapsed >= _animation.HolsterDuration + _animation.Duration)
        {
            FinishThrow(true);
        }
    }

    private void OnDisable()
    {
        _version++;
        CancelThrow();
        _resources?.Dispose();
        _resources = null;
        _isPrepared = false;
        _pendingThrow = default;
    }

    public bool TryThrow(GJInputAction action)
    {
        if (!IsThrowAction(action) ||
            _isThrowing || !_presentation || _life && _life.IsDead ||
            _action && (_action.IsOperationLocked || _action.IsPunching) ||
            _inventory && (_inventory.IsSwitching || _inventory.IsBombSelected))
        {
            return false;
        }
        if (!_isPrepared && !HasCategoryCount(action))
        {
            return false;
        }
        if (!_isPrepared)
        {
            _pendingThrow = action;
            return true;
        }
        if (!TrySelectThrowable(action, out _activeDefinition, out _activeThrowableIndex))
        {
            return false;
        }
        _activeAction = action;
        _isThrowing = true;
        _action.BeginThrowableAction();
        _ = BeginThrowAsync(_version);
        return true;
    }

    private void Prepare()
    {
        _resourceMgr = ResourceMgr.instance;
        if (!_resourceMgr)
        {
            Debug.LogError($"{name} 找不到资源管理器。", this);
            return;
        }
        _resources = new ResourceScope(_resourceMgr);
        _ = PrepareThrowablesAsync(_resources, ++_version);
    }

    private async Task PrepareThrowablesAsync(ResourceScope scope, int version)
    {
        try
        {
            _tacticalThrowable = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(_tacticalThrowableResourceId);
            _damageThrowable = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(_damageThrowableResourceId);
            _electricPulse = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(_electricPulseResourceId);
            _stun = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(_stunResourceId);
            _incendiary = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(_incendiaryResourceId);
            _impactGrenade = await scope.LoadAsync<ThrowableWeaponDefinitionSO>(_impactGrenadeResourceId);
            _animation = await scope.LoadAsync<ThrowableAnimationSO>(_animationResourceId);
            if (!this || version != _version || scope.IsDisposed || !_animation)
            {
                return;
            }
            _clip = await scope.LoadAsync<AnimationClip>(_animation.FirstPersonClipResourceId);
            _rigPrefab = await scope.LoadAsync<GameObject>(_animation.FirstPersonRigResourceId);
            if (!this || version != _version || scope.IsDisposed)
            {
                return;
            }
            _isPrepared = _tacticalThrowable && _damageThrowable && _electricPulse && _impactGrenade &&
                _stun && _incendiary && _clip && _rigPrefab &&
                _tacticalThrowable.Category == ThrowableCategory.Tactical &&
                _damageThrowable.Category == ThrowableCategory.Damage &&
                _electricPulse.Category == ThrowableCategory.Tactical &&
                _stun.Category == ThrowableCategory.Tactical &&
                _incendiary.Category == ThrowableCategory.Damage &&
                _impactGrenade.Category == ThrowableCategory.Damage;
            if (!_isPrepared)
            {
                Debug.LogError($"{name} 的投掷物或动画配置不完整。", this);
                return;
            }
            GJInputAction pending = _pendingThrow;
            _pendingThrow = default;
            if (IsThrowAction(pending))
            {
                TryThrow(pending);
            }
        }
        catch (System.Exception exception)
        {
            if (this && version == _version)
            {
                Debug.LogException(exception, this);
            }
        }
    }

    private async Task BeginThrowAsync(int version)
    {
        GameObject projectile = null;
        try
        {
            ResourceMgr manager = _resourceMgr;
            projectile = await manager.InstantiateAsync(_activeDefinition.ProjectilePrefabResourceId,
                transform.position, Quaternion.identity);
            if (!this || version != _version || !isActiveAndEnabled || !_isThrowing ||
                _life && _life.IsDead)
            {
                if (projectile && manager)
                {
                    manager.ReleaseInstance(projectile);
                }
                return;
            }
            _projectile = projectile;
            _elapsed = 0f;
            if (!_presentation.Begin(_animation, _clip, _rigPrefab, _activeDefinition, projectile))
            {
                CancelThrow();
            }
        }
        catch (System.Exception exception)
        {
            if (this && version == _version)
            {
                Debug.LogException(exception, this);
                CancelThrow();
            }
            else if (projectile && _resourceMgr)
            {
                _resourceMgr.ReleaseInstance(projectile);
            }
        }
    }

    private void ReleaseProjectile()
    {
        if (!_projectile || !_projectile.TryGetComponent(out ThrowableEffectBase effect))
        {
            CancelThrow();
            return;
        }
        Pose pose = _presentation.GetReleasePose();
        _projectile.transform.SetPositionAndRotation(pose.position, pose.rotation);
        _projectile.transform.localScale = Vector3.one * _activeDefinition.ModelScale;
        _projectile.SetActive(true);
        Transform aim = _aimCamera ? _aimCamera.transform : transform;
        float radians = _animation.ThrowPitch * Mathf.Deg2Rad;
        Vector3 velocity = (aim.forward * Mathf.Cos(radians) + aim.up * Mathf.Sin(radians)) * _animation.ThrowSpeed;
        effect.Launch(_activeDefinition, _playerInfo, velocity);
        _projectile = null;
        _presentation.MarkReleased();
        if (_activeAction == GJInputAction.ThrowTactical)
        {
            DecrementTacticalCount(_activeThrowableIndex);
            _nextTacticalIndex = (_activeThrowableIndex + 1) % 3;
        }
        else
        {
            DecrementDamageCount(_activeThrowableIndex);
            _nextDamageIndex = (_activeThrowableIndex + 1) % 3;
        }
    }

    private bool HasCategoryCount(GJInputAction action)
    {
        return action == GJInputAction.ThrowTactical
            ? _tacticalCount + _stunCount + _electricPulseCount > 0
            : _damageCount + _incendiaryCount + _impactGrenadeCount > 0;
    }

    private bool TrySelectThrowable(GJInputAction action,
        out ThrowableWeaponDefinitionSO definition, out int selectedIndex)
    {
        bool tactical = action == GJInputAction.ThrowTactical;
        int start = tactical ? _nextTacticalIndex : _nextDamageIndex;
        for (int offset = 0; offset < 3; offset++)
        {
            int index = (start + offset) % 3;
            ThrowableWeaponDefinitionSO candidate = GetCategoryDefinition(tactical, index);
            if (!candidate || GetCategoryCount(tactical, index) <= 0)
            {
                continue;
            }
            definition = candidate;
            selectedIndex = index;
            return true;
        }
        definition = null;
        selectedIndex = -1;
        return false;
    }

    private ThrowableWeaponDefinitionSO GetCategoryDefinition(bool tactical, int index)
    {
        if (tactical)
        {
            switch (index)
            {
                case 0: return _tacticalThrowable;
                case 1: return _stun;
                default: return _electricPulse;
            }
        }
        switch (index)
        {
            case 0: return _damageThrowable;
            case 1: return _incendiary;
            default: return _impactGrenade;
        }
    }

    private int GetCategoryCount(bool tactical, int index)
    {
        if (tactical)
        {
            switch (index)
            {
                case 0: return _tacticalCount;
                case 1: return _stunCount;
                default: return _electricPulseCount;
            }
        }
        switch (index)
        {
            case 0: return _damageCount;
            case 1: return _incendiaryCount;
            default: return _impactGrenadeCount;
        }
    }

    private void DecrementTacticalCount(int index)
    {
        switch (index)
        {
            case 0: _tacticalCount = Mathf.Max(0, _tacticalCount - 1); break;
            case 1: _stunCount = Mathf.Max(0, _stunCount - 1); break;
            default: _electricPulseCount = Mathf.Max(0, _electricPulseCount - 1); break;
        }
    }

    private void DecrementDamageCount(int index)
    {
        switch (index)
        {
            case 0: _damageCount = Mathf.Max(0, _damageCount - 1); break;
            case 1: _incendiaryCount = Mathf.Max(0, _incendiaryCount - 1); break;
            default: _impactGrenadeCount = Mathf.Max(0, _impactGrenadeCount - 1); break;
        }
    }
    private static bool IsThrowAction(GJInputAction action)
    {
        return action == GJInputAction.ThrowTactical || action == GJInputAction.ThrowDamage;
    }
    private void CancelThrow()
    {
        if (_projectile && _resourceMgr)
        {
            _resourceMgr.ReleaseInstance(_projectile);
        }
        _projectile = null;
        FinishThrow();
    }

    private void FinishThrow(bool playEquip = false)
    {
        if (!_isThrowing)
        {
            return;
        }
        _isThrowing = false;
        _presentation.Finish();
        if (playEquip && _weaponAction && !_weaponAction.IsBusy)
        {
            _weaponAction.TryStartAction(WeaponActionType.Equip);
        }
        _action.EndThrowableAction();
        _activeDefinition = null;
    }
}









