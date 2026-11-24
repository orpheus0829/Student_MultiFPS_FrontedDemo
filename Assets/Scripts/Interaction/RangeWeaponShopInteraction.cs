using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RangeWeaponShopInteraction : MonoBehaviour, IWorldInteraction
{
    private const string TabletResourceId = "ui.bomb_shop.tablet";
    private const string CatalogResourceId = "weapon.catalog";

    private readonly Dictionary<GameObject, Session> _sessions =
        new Dictionary<GameObject, Session>();
    private readonly List<GameObject> _sessionKeys = new List<GameObject>();

    public bool CanInteract(GameObject interactor)
    {
        return enabled && interactor && !_sessions.ContainsKey(interactor) &&
            interactor.GetComponent<PlayerWeaponWorldInteractionCtrl>();
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor))
        {
            return;
        }
        Session session = new Session(this, interactor);
        _sessions.Add(interactor, session);
        session.Open();
    }

    private void Update()
    {
        if (_sessions.Count == 0 || !InputMgr.instance ||
            !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings) ||
            !RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity localPlayer))
        {
            return;
        }
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            if (IsInteractorOwnedBy(entry.Key, localPlayer))
            {
                entry.Value.RequestClose();
                return;
            }
        }
    }

    private void OnDisable()
    {
        CloseAllImmediately();
    }

    private void OnDestroy()
    {
        CloseAllImmediately();
    }

    /// <summary>兼容既有调用：只关闭本地玩家自己的商店。</summary>
    public void CloseShop()
    {
        if (!RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity localPlayer))
        {
            return;
        }
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            if (IsInteractorOwnedBy(entry.Key, localPlayer))
            {
                entry.Value.RequestClose();
                return;
            }
        }
    }

    private bool IsSessionCurrent(Session session)
    {
        return session != null && session.Interactor &&
            _sessions.TryGetValue(session.Interactor, out Session current) &&
            ReferenceEquals(current, session);
    }

    private void BeginSessionClose(Session session)
    {
        if (IsSessionCurrent(session))
        {
            _sessions.Remove(session.Interactor);
        }
    }

    private void CloseAllImmediately()
    {
        _sessionKeys.Clear();
        foreach (KeyValuePair<GameObject, Session> entry in _sessions)
        {
            _sessionKeys.Add(entry.Key);
        }
        for (int i = 0; i < _sessionKeys.Count; i++)
        {
            if (_sessions.TryGetValue(_sessionKeys[i], out Session session))
            {
                session.Dispose();
            }
        }
        _sessions.Clear();
    }

    private static bool IsInteractorOwnedBy(
        GameObject interactor,
        RoomPlayerIdentity player)
    {
        if (!interactor || !player)
        {
            return false;
        }
        if (interactor == player.gameObject)
        {
            return true;
        }
        return interactor.GetComponentInParent<RoomPlayerIdentity>() == player;
    }

    private static BombShopColumn ResolveColumn(string resourceId)
    {
        if (resourceId == "weapon.x18.data" ||
            resourceId == "weapon.m1911.data" ||
            resourceId == "weapon.dgl-50.data" ||
            resourceId == "weapon.viper-357.data" ||
            resourceId == "weapon.kolibri.data")
        {
            return BombShopColumn.Pistol;
        }
        if (resourceId == "weapon.mps5.data" ||
            resourceId == "weapon.striker-v.data" ||
            resourceId == "weapon.kxg-12.data" ||
            resourceId == "weapon.drake-12.data")
        {
            return BombShopColumn.Light;
        }
        if (resourceId == "weapon.pdw90.data" ||
            resourceId == "weapon.mx16a4.data" ||
            resourceId == "weapon.ak.data" ||
            resourceId == "weapon.g3.data")
        {
            return BombShopColumn.Medium;
        }
        return BombShopColumn.Heavy;
    }

    private static string GetDisplayName(string resourceId)
    {
        string id = resourceId.Substring(
            "weapon.".Length,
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

    private sealed class Session : IDisposable
    {
        private const int MinimumLoadingMilliseconds = 500;
        private const int CloseAnimationMilliseconds = 280;

        private readonly RangeWeaponShopInteraction _owner;
        private readonly GameplayModalSession _modal;
        private readonly PlayerWeaponInventoryCtrl _inventory;
        private readonly PlayerWeaponWorldInteractionCtrl _weapons;
        private readonly PlayerArmorCtrl _armor;
        private readonly List<BombEconomyService.ShopItem> _items =
            new List<BombEconomyService.ShopItem>();
        private readonly Dictionary<string, string> _resourceIds =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _sprites =
            new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _spriteResourceIds =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private GameObject _tabletInstance;
        private BombShopTabletView _tablet;
        private BombShopPreviewStage _previewStage;
        private bool _opening;
        private bool _open;
        private bool _closing;
        private bool _purchasing;
        private bool _disposed;
        private int _generation;

        public GameObject Interactor { get; private set; }

        public Session(RangeWeaponShopInteraction owner, GameObject interactor)
        {
            _owner = owner;
            Interactor = interactor;
            _inventory = interactor.GetComponent<PlayerWeaponInventoryCtrl>();
            _weapons = interactor.GetComponent<PlayerWeaponWorldInteractionCtrl>();
            _armor = interactor.GetComponent<PlayerArmorCtrl>();
            if (!_armor)
            {
                _armor = interactor.AddComponent<PlayerArmorCtrl>();
            }
            _modal = new GameplayModalSession(this, interactor);
        }

        public async void Open()
        {
            if (_opening || _open || _closing || _disposed)
            {
                return;
            }
            _opening = true;
            int generation = ++_generation;
            _modal.Acquire();
            Task minimumLoading = Task.Delay(MinimumLoadingMilliseconds);
            try
            {
                ResourceMgr resources = ResourceMgr.instance;
                GameObject tabletInstance = await resources.InstantiateAsync(
                    TabletResourceId);
                if (!IsCurrent(generation))
                {
                    if (tabletInstance)
                    {
                        resources.ReleaseInstance(tabletInstance);
                    }
                    return;
                }

                _tabletInstance = tabletInstance;
                _tablet = _tabletInstance
                    ? _tabletInstance.GetComponent<BombShopTabletView>()
                    : null;
                if (!_tablet)
                {
                    throw new InvalidOperationException(
                        "爆破商店平板缺少 BombShopTabletView。");
                }
                _tablet.ItemClicked += HandleItemClicked;
                _tablet.ItemHovered += HandleItemHovered;
                _tablet.ItemHoverExited += HandleItemHoverExited;
                _tablet.SetBalanceText(string.Empty);
                _tablet.Open(true, true);
                _open = true;

                await BuildCatalogAsync(generation);
                if (!IsCurrent(generation))
                {
                    return;
                }
                _tablet.BindItems(_items, _sprites, false);
                _ = LoadSilhouettesAsync(generation);

                BombShopPreviewStage previewStage = new BombShopPreviewStage(
                    _inventory,
                    _armor,
                    null);
                _previewStage = previewStage;
                bool previewReady = await previewStage.OpenAsync();
                await minimumLoading;
                if (!IsCurrent(generation))
                {
                    previewStage.Close();
                    if (ReferenceEquals(_previewStage, previewStage))
                    {
                        _previewStage = null;
                    }
                    return;
                }
                if (previewReady && previewStage.Texture)
                {
                    _tablet.SetMonitorTexture(previewStage.Texture);
                }
                _tablet.FinishLoading();
            }
            catch (Exception exception)
            {
                if (IsCurrent(generation))
                {
                    Debug.LogWarning(
                        "靶场武器商店打开失败：" + exception.Message,
                        _owner);
                    RequestClose();
                }
            }
            finally
            {
                if (!_disposed && generation == _generation)
                {
                    _opening = false;
                }
            }
        }

        public void RequestClose()
        {
            if (_closing || _disposed)
            {
                return;
            }
            _closing = true;
            _open = false;
            _opening = false;
            _generation++;
            _owner.BeginSessionClose(this);
            _previewStage?.Close();
            _previewStage = null;
            _modal.Release();
            if (_tablet)
            {
                _tablet.Close(false);
                _ = DisposeAfterCloseAnimationAsync();
            }
            else
            {
                Dispose();
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _open = false;
            _opening = false;
            _closing = true;
            _generation++;
            _owner.BeginSessionClose(this);
            _modal.Release();
            _previewStage?.Close();
            _previewStage = null;
            if (_tablet)
            {
                _tablet.ItemClicked -= HandleItemClicked;
                _tablet.ItemHovered -= HandleItemHovered;
                _tablet.ItemHoverExited -= HandleItemHoverExited;
            }
            _tablet = null;

            ResourceMgr resources = ResourceMgr.instance;
            if (resources)
            {
                foreach (KeyValuePair<string, string> entry in _spriteResourceIds)
                {
                    resources.Release<Sprite>(entry.Value);
                }
                if (_tabletInstance)
                {
                    resources.ReleaseInstance(_tabletInstance);
                }
            }
            _tabletInstance = null;
            _spriteResourceIds.Clear();
            _sprites.Clear();
            _resourceIds.Clear();
            _items.Clear();
            Interactor = null;
        }

        private async Task DisposeAfterCloseAnimationAsync()
        {
            await Task.Delay(CloseAnimationMilliseconds);
            Dispose();
        }

        private async Task BuildCatalogAsync(int generation)
        {
            ResourceMgr resources = ResourceMgr.instance;
            WeaponCatalogSO catalog = await resources.LoadAsync<WeaponCatalogSO>(
                CatalogResourceId);
            if (!catalog)
            {
                throw new InvalidOperationException(
                    "找不到全武器目录 weapon.catalog");
            }
            try
            {
                if (!IsCurrent(generation))
                {
                    return;
                }
                for (int i = 0; i < catalog.WeaponResourceIds.Count; i++)
                {
                    string resourceId = catalog.WeaponResourceIds[i];
                    if (string.IsNullOrWhiteSpace(resourceId) ||
                        resourceId == "weapon.melee-fist.data")
                    {
                        continue;
                    }
                    string itemId = resourceId;
                    BombShopColumn column = ResolveColumn(resourceId);
                    _items.Add(new BombEconomyService.ShopItem(
                        itemId,
                        GetDisplayName(resourceId),
                        resourceId,
                        0,
                        column == BombShopColumn.Pistol
                            ? BombShopItemKind.Sidearm
                            : BombShopItemKind.Primary,
                        column));
                    _resourceIds[itemId] = resourceId;
                }
                AddEquipmentItem(
                    "armor",
                    "胸甲",
                    "equipment.armor.data",
                    BombShopItemKind.Armor);
                AddEquipmentItem(
                    "helmet",
                    "头盔",
                    "equipment.helmet.data",
                    BombShopItemKind.Helmet);
            }
            finally
            {
                resources.Release<WeaponCatalogSO>(CatalogResourceId);
            }
        }

        private async Task LoadSilhouettesAsync(int generation)
        {
            ResourceMgr resources = ResourceMgr.instance;
            for (int i = 0; i < _items.Count; i++)
            {
                if (!IsCurrent(generation))
                {
                    return;
                }
                BombEconomyService.ShopItem item = _items[i];
                string silhouetteId = item.Kind == BombShopItemKind.Armor
                    ? "ui.equipment.armor.silhouette"
                    : item.Kind == BombShopItemKind.Helmet
                        ? "ui.equipment.helmet.silhouette"
                        : item.ResourceId.Substring(
                            0,
                            item.ResourceId.Length - ".data".Length) +
                            ".silhouette";
                try
                {
                    Sprite sprite = await resources.LoadAsync<Sprite>(silhouetteId);
                    if (!IsCurrent(generation))
                    {
                        if (sprite)
                        {
                            resources.Release<Sprite>(silhouetteId);
                        }
                        return;
                    }
                    if (!sprite)
                    {
                        continue;
                    }
                    _sprites[item.ItemId] = sprite;
                    _spriteResourceIds[item.ItemId] = silhouetteId;
                    if (_tablet)
                    {
                        _tablet.BindItems(_items, _sprites, false);
                    }
                }
                catch (Exception exception)
                {
                    if (IsCurrent(generation))
                    {
                        Debug.LogWarning(
                            "靶场商店剪影加载失败（" + item.ItemId + "）：" +
                            exception.Message,
                            _owner);
                    }
                }
            }
        }

        private async void HandleItemClicked(string itemId)
        {
            if (_purchasing || !_weapons || !_open ||
                !_resourceIds.TryGetValue(itemId, out string resourceId))
            {
                return;
            }
            _purchasing = true;
            try
            {
                if (itemId == "armor" || itemId == "helmet")
                {
                    await EquipProtectionAsync(resourceId);
                }
                else
                {
                    await _weapons.TryAcquireWeaponAsync(resourceId);
                }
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
                equipment = await resources.LoadAsync<BombEquipmentDefinitionSO>(
                    resourceId);
                if (!equipment || !_armor)
                {
                    return;
                }
                if (equipment.Kind == BombEquipmentKind.Armor)
                {
                    _armor.EquipArmor(
                        equipment.ArmorCapacity,
                        equipment.BodyAbsorption);
                }
                else
                {
                    _armor.EquipHelmet(equipment.HeadAbsorption);
                }
                if (!_disposed && _open)
                {
                    _previewStage?.RefreshDefault();
                }
            }
            finally
            {
                if (equipment)
                {
                    resources.Release<BombEquipmentDefinitionSO>(resourceId);
                }
            }
        }

        private void AddEquipmentItem(
            string itemId,
            string displayName,
            string resourceId,
            BombShopItemKind kind)
        {
            _items.Add(new BombEconomyService.ShopItem(
                itemId,
                displayName,
                resourceId,
                0,
                kind,
                BombShopColumn.Protection));
            _resourceIds[itemId] = resourceId;
        }

        private void HandleItemHovered(string itemId)
        {
            if (_previewStage == null || !_open)
            {
                return;
            }
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(
                        _items[i].ItemId,
                        itemId,
                        StringComparison.Ordinal))
                {
                    _previewStage.SetHoveredItem(_items[i]);
                    return;
                }
            }
        }

        private void HandleItemHoverExited()
        {
            if (_open)
            {
                _previewStage?.RefreshDefault();
            }
        }

        private bool IsCurrent(int generation)
        {
            return !_disposed && !_closing && generation == _generation &&
                _owner && _owner.isActiveAndEnabled &&
                _owner.IsSessionCurrent(this);
        }
    }
}
