using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RangeWeaponShopInteraction : MonoBehaviour, IWorldInteraction
{
    private const string TabletResourceId = "ui.bomb_shop.tablet";
    private const string CatalogResourceId = "weapon.catalog";

    private readonly List<BombEconomyService.ShopItem> _items =
        new List<BombEconomyService.ShopItem>();
    private readonly Dictionary<string, string> _resourceIds =
        new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<string, Sprite> _sprites =
        new Dictionary<string, Sprite>(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _spriteResourceIds =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private GameObject _player;
    private PlayerInputCtrl _input;
    private PlayerActionCtrl _actions;
    private PlayerMoveCtrl _move;
    private PlayerWeaponInventoryCtrl _inventory;
    private PlayerWeaponWorldInteractionCtrl _weapons;
    private PlayerArmorCtrl _armor;
    private GameObject _tabletInstance;
    private BombShopTabletView _tablet;
    private BombShopPreviewStage _previewStage;
    private bool _open;
    private bool _opening;
    private bool _purchasing;

    public bool CanInteract(GameObject interactor)
    {
        return !_open && !_opening && interactor &&
            interactor.GetComponent<PlayerWeaponWorldInteractionCtrl>();
    }

    public async void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        _player = interactor;
        _input = interactor.GetComponent<PlayerInputCtrl>();
        _actions = interactor.GetComponent<PlayerActionCtrl>();
        _move = interactor.GetComponent<PlayerMoveCtrl>();
        _inventory = interactor.GetComponent<PlayerWeaponInventoryCtrl>();
        _weapons = interactor.GetComponent<PlayerWeaponWorldInteractionCtrl>();
        _armor = interactor.GetComponent<PlayerArmorCtrl>();
        if (!_armor) _armor = interactor.AddComponent<PlayerArmorCtrl>();
        _opening = true;
        SetPlayerLocked(true);
        try
        {
            await EnsureTabletAsync();
            if (!this || !_tablet)
            {
                CloseShop();
                return;
            }
            _tablet.SetBalanceText(string.Empty);
            _tablet.Open(true, true);
            _open = true;

            Task minimumLoading = Task.Delay(500);
            await BuildCatalogAsync();
            if (!this || !_open) return;
            _tablet.BindItems(_items, _sprites, false);
            _ = LoadSilhouettesAsync();

            _previewStage = new BombShopPreviewStage(_inventory, _armor, null);
            bool previewReady = await _previewStage.OpenAsync();
            await minimumLoading;
            if (!this || !_open) return;
            if (previewReady)
                _tablet.SetMonitorTexture(_previewStage.Texture);
            _tablet.FinishLoading();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("靶场武器商店打开失败：" + exception.Message, this);
            CloseShop();
        }
        finally
        {
            _opening = false;
        }
    }

    private void Update()
    {
        if (_open && InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
        {
            CloseShop();
        }
    }

    private void OnDisable()
    {
        if (_open || _opening) CloseShop();
    }

    private void OnDestroy()
    {
        ReleasePresentation();
        ReleaseSprites();
    }

    private async Task EnsureTabletAsync()
    {
        if (_tablet) return;
        _tabletInstance = await ResourceMgr.instance.InstantiateAsync(TabletResourceId);
        if (!this || !_tabletInstance) return;
        _tablet = _tabletInstance.GetComponent<BombShopTabletView>();
        if (!_tablet) return;
        _tablet.ItemClicked += HandleItemClicked;
        _tablet.ItemHovered += HandleItemHovered;
        _tablet.ItemHoverExited += HandleItemHoverExited;
    }

    private async Task BuildCatalogAsync()
    {
        if (_items.Count > 0) return;
        ResourceMgr resources = ResourceMgr.instance;
        WeaponCatalogSO catalog = await resources.LoadAsync<WeaponCatalogSO>(CatalogResourceId);
        if (!catalog) throw new InvalidOperationException("找不到全武器目录 weapon.catalog");
        try
        {
            for (int i = 0; i < catalog.WeaponResourceIds.Count; i++)
            {
                string resourceId = catalog.WeaponResourceIds[i];
                if (string.IsNullOrWhiteSpace(resourceId) ||
                    resourceId == "weapon.melee-fist.data") continue;
                string itemId = resourceId;
                BombShopColumn column = ResolveColumn(resourceId);
                _items.Add(new BombEconomyService.ShopItem(
                    itemId, GetDisplayName(resourceId), resourceId, 0,
                    column == BombShopColumn.Pistol
                        ? BombShopItemKind.Sidearm : BombShopItemKind.Primary,
                    column));
                _resourceIds[itemId] = resourceId;
            }
            AddEquipmentItem("armor", "胸甲", "equipment.armor.data",
                BombShopItemKind.Armor);
            AddEquipmentItem("helmet", "头盔", "equipment.helmet.data",
                BombShopItemKind.Helmet);
        }
        finally
        {
            resources.Release<WeaponCatalogSO>(CatalogResourceId);
        }
    }

    private async Task LoadSilhouettesAsync()
    {
        ResourceMgr resources = ResourceMgr.instance;
        for (int i = 0; i < _items.Count; i++)
        {
            BombEconomyService.ShopItem item = _items[i];
            if (_sprites.ContainsKey(item.ItemId)) continue;
            string silhouetteId = item.Kind == BombShopItemKind.Armor
                ? "ui.equipment.armor.silhouette"
                : item.Kind == BombShopItemKind.Helmet
                    ? "ui.equipment.helmet.silhouette"
                    : item.ResourceId.Substring(
                        0, item.ResourceId.Length - ".data".Length) + ".silhouette";
            try
            {
                Sprite sprite = await resources.LoadAsync<Sprite>(silhouetteId);
                if (!this || !sprite) continue;
                _sprites[item.ItemId] = sprite;
                _spriteResourceIds[item.ItemId] = silhouetteId;
                if (_open && _tablet) _tablet.BindItems(_items, _sprites, false);
            }
            catch (Exception exception)
            {
                if (this) Debug.LogWarning(
                    $"靶场商店剪影加载失败（{item.ItemId}）：{exception.Message}", this);
            }
        }
    }

    private async void HandleItemClicked(string itemId)
    {
        if (_purchasing || !_weapons || !_resourceIds.TryGetValue(itemId, out string resourceId))
            return;
        _purchasing = true;
        try
        {
            if (itemId == "armor" || itemId == "helmet")
                await EquipProtectionAsync(resourceId);
            else
                await _weapons.TryAcquireWeaponAsync(resourceId);
        }
        finally
        {
            _purchasing = false;
        }
    }

    private async Task EquipProtectionAsync(string resourceId)
    {
        ResourceMgr resources = ResourceMgr.instance;
        BombEquipmentDefinitionSO equipment = null;
        try
        {
            equipment = await resources.LoadAsync<BombEquipmentDefinitionSO>(resourceId);
            if (!this || !equipment || !_armor) return;
            if (equipment.Kind == BombEquipmentKind.Armor)
                _armor.EquipArmor(equipment.ArmorCapacity, equipment.BodyAbsorption);
            else
                _armor.EquipHelmet(equipment.HeadAbsorption);
            _previewStage?.RefreshDefault();
        }
        finally
        {
            if (equipment) resources.Release<BombEquipmentDefinitionSO>(resourceId);
        }
    }

    private void AddEquipmentItem(
        string itemId,
        string displayName,
        string resourceId,
        BombShopItemKind kind)
    {
        _items.Add(new BombEconomyService.ShopItem(
            itemId, displayName, resourceId, 0, kind, BombShopColumn.Protection));
        _resourceIds[itemId] = resourceId;
    }

    private void HandleItemHovered(string itemId)
    {
        if (_previewStage == null) return;
        for (int i = 0; i < _items.Count; i++)
        {
            if (string.Equals(_items[i].ItemId, itemId, StringComparison.Ordinal))
            {
                _previewStage.SetHoveredItem(_items[i]);
                return;
            }
        }
    }

    private void HandleItemHoverExited()
    {
        _previewStage?.RefreshDefault();
    }

    public void CloseShop()
    {
        _open = false;
        _opening = false;
        if (_tablet) _tablet.Close(false);
        _previewStage?.Close();
        _previewStage = null;
        SetPlayerLocked(false);
    }

    private void SetPlayerLocked(bool locked)
    {
        _input?.SetGameplayInputBlocked(this, locked);
        _actions?.SetGameplayInputBlocked(this, locked);
        _move?.SetExternalLock(this, locked);
        if (locked)
        {
            CameraControlAuthority.Acquire(this);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            CameraControlAuthority.Release(this);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void ReleasePresentation()
    {
        if (_tablet)
        {
            _tablet.ItemClicked -= HandleItemClicked;
            _tablet.ItemHovered -= HandleItemHovered;
            _tablet.ItemHoverExited -= HandleItemHoverExited;
        }
        _tablet = null;
        if (_tabletInstance)
        {
            ResourceMgr.instance.ReleaseInstance(_tabletInstance);
            _tabletInstance = null;
        }
    }

    private void ReleaseSprites()
    {
        ResourceMgr resources = ResourceMgr.instance;
        foreach (KeyValuePair<string, string> entry in _spriteResourceIds)
            resources.Release<Sprite>(entry.Value);
        _sprites.Clear();
        _spriteResourceIds.Clear();
    }

    private static BombShopColumn ResolveColumn(string resourceId)
    {
        if (resourceId == "weapon.x18.data" ||
            resourceId == "weapon.m1911.data" ||
            resourceId == "weapon.dgl-50.data" ||
            resourceId == "weapon.viper-357.data" ||
            resourceId == "weapon.kolibri.data") return BombShopColumn.Pistol;
        if (resourceId == "weapon.mps5.data" ||
            resourceId == "weapon.striker-v.data" ||
            resourceId == "weapon.kxg-12.data" ||
            resourceId == "weapon.drake-12.data") return BombShopColumn.Light;
        if (resourceId == "weapon.pdw90.data" ||
            resourceId == "weapon.mx16a4.data" ||
            resourceId == "weapon.ak.data" ||
            resourceId == "weapon.g3.data") return BombShopColumn.Medium;
        return BombShopColumn.Heavy;
    }

    private static string GetDisplayName(string resourceId)
    {
        string id = resourceId.Substring("weapon.".Length,
            resourceId.Length - "weapon.".Length - ".data".Length);
        switch (id)
        {
            case "as-val": return "AS Val";
            case "dgl-50": return "DGL50";
            case "drake-12": return "Drake-12";
            case "kar98k": return "Kar98k";
            case "kolibri": return "Kolibri";
            case "kxg-12": return "KXG12";
            case "l96x": return "L96X";
            case "m1911": return "M1911";
            case "mgx5": return "MGX5";
            case "mk14-ebr": return "Mk14 EBR";
            case "mps5": return "MPS5";
            case "mx16a4": return "MX16A4";
            case "pdw90": return "PDW90";
            case "striker-v": return "Striker-V";
            case "svd": return "SVD";
            case "viper-357": return "Viper-357";
            case "x18": return "X18";
            default: return id.ToUpperInvariant();
        }
    }
}
