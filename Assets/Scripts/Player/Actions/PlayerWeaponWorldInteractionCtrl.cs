using System;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerWeaponWorldInteractionCtrl : MonoBehaviour
{
    [Header("交互")]
    [SerializeField, Min(0f), InspectorName("丢出前向速度")] private float _dropForwardSpeed = 2f;
    [SerializeField, Min(0f), InspectorName("丢出向上速度")] private float _dropUpSpeed = 0.6f;
    [SerializeField, InspectorName("抛出角度 XYZ")] private Vector3 _throwEuler =
        new Vector3(45f, 45f, 45f);
    [SerializeField, InspectorName("原地放下角度 XYZ")] private Vector3 _placeEuler =
        new Vector3(45f, 45f, 45f);
    [SerializeField, InspectorName("禁止丢弃手枪")] private bool _preventSidearmDrop = true;

    private PlayerActionCtrl _actionCtrl;
    private PlayerWeaponInventoryCtrl _inventory;
    private WeaponActionCtrl _weaponAction;
    private WeaponCombatCtrl _combat;
    private PlayerWeaponViewCtrl _view;
    private PlayerLifeCtrl _life;
    private bool _transactionBusy;

    public bool IsBusy { get { return _transactionBusy; } }

    private void Awake()
    {
        TryGetComponent(out _actionCtrl);
        TryGetComponent(out _inventory);
        TryGetComponent(out _weaponAction);
        TryGetComponent(out _combat);
        TryGetComponent(out _view);
        TryGetComponent(out _life);
        if (!_actionCtrl || !_inventory || !_weaponAction || !_combat || !_view)
        {
            Debug.LogError($"{name} 的武器丢拾组件缺少玩家武器依赖。", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived += HandleCommand;
        }
    }

    private void OnDisable()
    {
        if (_actionCtrl)
        {
            _actionCtrl.CommandReceived -= HandleCommand;
        }
    }

    public void Configure(
        bool preventSidearmDrop,
        float pickupDistance,
        float dropForwardSpeed,
        float dropUpSpeed)
    {
        // 手枪和左轮是所有模式的保底副武器，模式配置不能解除这条保护。
        _preventSidearmDrop = true;
        _dropForwardSpeed = Mathf.Max(0f, dropForwardSpeed);
        _dropUpSpeed = Mathf.Max(0f, dropUpSpeed);
    }

    public async Task<bool> TryAcquireWeaponAsync(
        string weaponResourceId,
        int magazineAmmo = -1,
        int reserveAmmo = -1)
    {
        if (_transactionBusy || string.IsNullOrWhiteSpace(weaponResourceId))
        {
            return false;
        }

        _transactionBusy = true;
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO newWeapon = null;
        DroppedWeaponEntity replacedDrop = null;
        try
        {
            newWeapon = await resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId);
            if (!this || !newWeapon)
            {
                return false;
            }

            bool isSidearm = IsSidearm(newWeapon.Basic.Category);
            int slot = _inventory.GetSlotForCategory(newWeapon.Basic.Category);
            string replacedResourceId = _inventory.GetWeaponResourceId(slot);
            bool shouldDropReplaced = !string.IsNullOrWhiteSpace(replacedResourceId) &&
                !string.Equals(replacedResourceId, weaponResourceId, StringComparison.Ordinal) &&
                !(isSidearm && _preventSidearmDrop);
            if (shouldDropReplaced)
            {
                replacedDrop = await PrepareWeaponDropAsync(
                replacedResourceId,
                    GetWeaponDropPlacement(WorldDropMode.Throw, GetDropPosition()));
                if (!replacedDrop)
                {
                    return false;
                }
            }

            bool loaded = await _inventory.AddOrReplaceWeaponAtAsync(
                weaponResourceId,
                slot);
            if (!this || !loaded)
            {
                if (replacedDrop)
                {
                    Destroy(replacedDrop.gameObject);
                }
                return false;
            }

            if (magazineAmmo >= 0 || reserveAmmo >= 0)
            {
                _combat.SetCurrentAmmo(
                    magazineAmmo >= 0 ? magazineAmmo : newWeapon.Ammo.MagazineCapacity,
                    reserveAmmo >= 0 ? reserveAmmo : newWeapon.Ammo.StartingReserveAmmo);
            }
            if (replacedDrop)
            {
                replacedDrop.Publish();
            }
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"取得武器 {weaponResourceId} 失败：{exception.Message}", this);
            if (replacedDrop)
            {
                Destroy(replacedDrop.gameObject);
            }
            return false;
        }
        finally
        {
            if (newWeapon)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
            _transactionBusy = false;
        }
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (command.Phase != PlayerInputPhase.Started || _transactionBusy)
        {
            return;
        }

        if (command.Action == GJInputAction.DropWeapon)
        {
            _ = TryDropCurrentAsync();
        }
    }

    public void DropPrimaryOnDeath(bool transferOwnership)
    {
        if (!_inventory || !_combat || !_view || !_life || !_life.IsDead ||
            string.IsNullOrWhiteSpace(_inventory.PrimaryWeaponResourceId))
        {
            return;
        }

        _ = DropPrimaryOnDeathAsync(transferOwnership);
    }

    private async Task DropPrimaryOnDeathAsync(bool transferOwnership)
    {
        string primaryId = _inventory.PrimaryWeaponResourceId;
        DroppedWeaponEntity dropped = null;
        try
        {
            dropped = await PrepareWeaponDropAsync(primaryId,
                GetWeaponDropPlacement(WorldDropMode.Place,
                    transform.position + Vector3.up * 0.35f));
            if (!this || !_life || !_life.IsDead)
            {
                if (dropped) Destroy(dropped.gameObject);
                return;
            }
            if (dropped)
            {
                dropped.Publish();
                if (transferOwnership) _inventory.ClearPrimaryOwnership();
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"{name} 死亡掉落主武器失败：{exception.Message}", this);
        }
    }

    private async Task TryDropCurrentAsync()
    {
        if (_inventory.IsBombSelected || _weaponAction.IsBusy ||
            !_weaponAction.CurrentWeaponData ||
            !_view.ThirdPersonWeapon)
        {
            return;
        }

        WeaponCategory category = _weaponAction.CurrentWeaponData.Basic.Category;
        if (category == WeaponCategory.Melee ||
            IsSidearm(category))
        {
            return;
        }

        string resourceId = _inventory.CurrentWeaponResourceId;
        _transactionBusy = true;
        DroppedWeaponEntity dropped = null;
        try
        {
            dropped = await PrepareWeaponDropAsync(
                resourceId,
                GetWeaponDropPlacement(WorldDropMode.Throw, GetDropPosition()));
            if (!dropped)
            {
                return;
            }

            if (!this || _inventory.CurrentWeaponResourceId != resourceId)
            {
                Destroy(dropped.gameObject);
                return;
            }

            bool removed = await _inventory.RemoveCurrentWeaponAsync();
            if (!this || !removed)
            {
                if (dropped) Destroy(dropped.gameObject);
                return;
            }

            if (dropped) dropped.Publish();
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"丢弃武器 {resourceId} 失败：{exception.Message}", this);
            if (dropped && !dropped.gameObject.activeSelf)
                Destroy(dropped.gameObject);
        }
        finally
        {
            _transactionBusy = false;
        }
    }

    private async Task<DroppedWeaponEntity> PrepareWeaponDropAsync(
        string weaponResourceId,
        WorldDropPlacement placement)
    {
        ResourceMgr resources = ResourceMgr.instance;
        WeaponDefinitionSO weaponData = null;
        try
        {
            weaponData = await resources.LoadAsync<WeaponDefinitionSO>(weaponResourceId);
            if (!weaponData)
            {
                return null;
            }

            _combat.TryGetAmmo(weaponData, out int magazineAmmo, out int reserveAmmo);
            return await DroppedWeaponEntity.CreateFromResourceAsync(
                weaponResourceId, magazineAmmo, reserveAmmo,
                placement, false);
        }
        finally
        {
            if (weaponData)
            {
                resources.Release<WeaponDefinitionSO>(weaponResourceId);
            }
        }
    }

    private WorldDropPlacement GetWeaponDropPlacement(
        WorldDropMode mode,
        Vector3 position)
    {
        if (mode == WorldDropMode.Place)
        {
            return WorldDropPlacement.Place(
                position, transform.rotation, _placeEuler);
        }

        return WorldDropPlacement.Throw(
            position, transform.rotation, _throwEuler, GetDropImpulse());
    }

    private Vector3 GetDropPosition()
    {
        return transform.position + Vector3.up * 1.1f + transform.forward * 0.7f;
    }

    private Vector3 GetDropImpulse()
    {
        return transform.forward * _dropForwardSpeed + Vector3.up * _dropUpSpeed;
    }

    private static bool IsSidearm(WeaponCategory category)
    {
        return category == WeaponCategory.Pistol || category == WeaponCategory.Revolver;
    }
}
