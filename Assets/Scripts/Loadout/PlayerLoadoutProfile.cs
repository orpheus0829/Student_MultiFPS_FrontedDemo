using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class RegularLoadoutPlan
{
    [SerializeField, Min(1), InspectorName("方案编号")] private int _planNumber = 1;
    [SerializeField, InspectorName("手枪资源 ID")] private string _sidearmResourceId = string.Empty;
    [SerializeField, InspectorName("长枪资源 ID")] private string _primaryResourceId = string.Empty;

    public int PlanNumber { get { return _planNumber; } }
    public string DisplayName { get { return "方案" + _planNumber; } }
    public string SidearmResourceId { get { return _sidearmResourceId; } }
    public string PrimaryResourceId { get { return _primaryResourceId; } }

    public RegularLoadoutPlan(int planNumber, string sidearmResourceId, string primaryResourceId)
    {
        _planNumber = Mathf.Clamp(planNumber, 1, PlayerLoadoutProfile.MaximumRegularPlanCount);
        _sidearmResourceId = sidearmResourceId ?? string.Empty;
        _primaryResourceId = primaryResourceId ?? string.Empty;
    }

    public RegularLoadoutPlan CreateCopy()
    {
        return new RegularLoadoutPlan(
            _planNumber,
            _sidearmResourceId,
            _primaryResourceId);
    }

    internal void Configure(string sidearmResourceId, string primaryResourceId)
    {
        _sidearmResourceId = sidearmResourceId ?? string.Empty;
        _primaryResourceId = primaryResourceId ?? string.Empty;
    }
}

[Serializable]
public sealed class PlayerLoadoutSnapshot
{
    [SerializeField, InspectorName("版本")] private int _version = PlayerLoadoutProfile.CurrentVersion;
    [SerializeField, InspectorName("爆破手枪白名单")] private List<string> _bombPistolResourceIds = new List<string>();
    [SerializeField, InspectorName("爆破轻型白名单")] private List<string> _bombLightResourceIds = new List<string>();
    [SerializeField, InspectorName("爆破中型白名单")] private List<string> _bombMediumResourceIds = new List<string>();
    [SerializeField, InspectorName("爆破重型白名单")] private List<string> _bombHeavyResourceIds = new List<string>();
    [SerializeField, InspectorName("常规手枪资源 ID")] private string _regularSidearmResourceId = string.Empty;
    [SerializeField, InspectorName("常规长枪资源 ID")] private string _regularPrimaryResourceId = string.Empty;

    public int Version { get { return _version; } }
    public IReadOnlyList<string> BombPistolResourceIds { get { return _bombPistolResourceIds; } }
    public IReadOnlyList<string> BombLightResourceIds { get { return _bombLightResourceIds; } }
    public IReadOnlyList<string> BombMediumResourceIds { get { return _bombMediumResourceIds; } }
    public IReadOnlyList<string> BombHeavyResourceIds { get { return _bombHeavyResourceIds; } }
    public string RegularSidearmResourceId { get { return _regularSidearmResourceId; } }
    public string RegularPrimaryResourceId { get { return _regularPrimaryResourceId; } }

    public PlayerLoadoutSnapshot(
        IEnumerable<string> bombPistolResourceIds,
        IEnumerable<string> bombLightResourceIds,
        IEnumerable<string> bombMediumResourceIds,
        IEnumerable<string> bombHeavyResourceIds,
        string regularSidearmResourceId,
        string regularPrimaryResourceId)
    {
        _version = PlayerLoadoutProfile.CurrentVersion;
        _bombPistolResourceIds = CopyIds(bombPistolResourceIds);
        _bombLightResourceIds = CopyIds(bombLightResourceIds);
        _bombMediumResourceIds = CopyIds(bombMediumResourceIds);
        _bombHeavyResourceIds = CopyIds(bombHeavyResourceIds);
        _regularSidearmResourceId = regularSidearmResourceId ?? string.Empty;
        _regularPrimaryResourceId = regularPrimaryResourceId ?? string.Empty;
    }

    public bool IsBombWeaponAllowed(BombShopColumn column, string resourceId)
    {
        IReadOnlyList<string> ids = GetBombSelection(column);
        for (int i = 0; i < ids.Count; i++)
        {
            if (string.Equals(ids[i], resourceId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    public string ToJson(bool prettyPrint = false)
    {
        return JsonUtility.ToJson(this, prettyPrint);
    }

    public static PlayerLoadoutSnapshot FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        return JsonUtility.FromJson<PlayerLoadoutSnapshot>(json);
    }

    private IReadOnlyList<string> GetBombSelection(BombShopColumn column)
    {
        switch (column)
        {
            case BombShopColumn.Pistol:
                return _bombPistolResourceIds;
            case BombShopColumn.Light:
                return _bombLightResourceIds;
            case BombShopColumn.Medium:
                return _bombMediumResourceIds;
            case BombShopColumn.Heavy:
                return _bombHeavyResourceIds;
            default:
                return Array.Empty<string>();
        }
    }

    private static List<string> CopyIds(IEnumerable<string> source)
    {
        return source != null ? new List<string>(source) : new List<string>();
    }
}

[Serializable]
public sealed class PlayerLoadoutProfile
{
    public const int CurrentVersion = 1;
    public const int MaximumBombSelectionPerColumn = 3;
    public const int MaximumRegularPlanCount = 5;
    public const string DefaultSidearmResourceId = "weapon.m1911.data";
    public const string DefaultPrimaryResourceId = "weapon.ak.data";
    private const string UnavailableWeaponResourceId = "weapon.kolibri.data";

    [SerializeField, InspectorName("版本")] private int _version = CurrentVersion;
    [SerializeField, InspectorName("爆破手枪白名单")] private List<string> _bombPistolResourceIds = new List<string>();
    [SerializeField, InspectorName("爆破轻型白名单")] private List<string> _bombLightResourceIds = new List<string>();
    [SerializeField, InspectorName("爆破中型白名单")] private List<string> _bombMediumResourceIds = new List<string>();
    [SerializeField, InspectorName("爆破重型白名单")] private List<string> _bombHeavyResourceIds = new List<string>();
    [SerializeField, InspectorName("常规方案")] private List<RegularLoadoutPlan> _regularPlans = new List<RegularLoadoutPlan>();
    [SerializeField, Min(1), InspectorName("启用方案编号")] private int _activeRegularPlanNumber = 1;

    public int Version { get { return _version; } }
    public IReadOnlyList<string> BombPistolResourceIds { get { return _bombPistolResourceIds; } }
    public IReadOnlyList<string> BombLightResourceIds { get { return _bombLightResourceIds; } }
    public IReadOnlyList<string> BombMediumResourceIds { get { return _bombMediumResourceIds; } }
    public IReadOnlyList<string> BombHeavyResourceIds { get { return _bombHeavyResourceIds; } }
    public IReadOnlyList<RegularLoadoutPlan> RegularPlans { get { return _regularPlans; } }
    public int ActiveRegularPlanNumber { get { return _activeRegularPlanNumber; } }

    public static PlayerLoadoutProfile CreateDefault()
    {
        PlayerLoadoutProfile profile = new PlayerLoadoutProfile();
        profile._bombPistolResourceIds.AddRange(new[]
        {
            "weapon.m1911.data",
            "weapon.dgl-50.data",
            "weapon.viper-357.data"
        });
        profile._bombLightResourceIds.AddRange(new[]
        {
            "weapon.mps5.data",
            "weapon.kxg-12.data",
            "weapon.drake-12.data"
        });
        profile._bombMediumResourceIds.AddRange(new[]
        {
            "weapon.pdw90.data",
            "weapon.mx16a4.data",
            "weapon.ak.data"
        });
        profile._bombHeavyResourceIds.AddRange(new[]
        {
            "weapon.as-val.data",
            "weapon.kar98k.data",
            "weapon.l96x.data"
        });
        profile._regularPlans.Add(new RegularLoadoutPlan(
            1,
            "weapon.m1911.data",
            "weapon.ak.data"));
        profile._regularPlans.Add(new RegularLoadoutPlan(
            2,
            "weapon.viper-357.data",
            "weapon.as-val.data"));
        profile._regularPlans.Add(new RegularLoadoutPlan(
            3,
            "weapon.dgl-50.data",
            "weapon.l96x.data"));
        profile._activeRegularPlanNumber = 1;
        return profile;
    }

    public IReadOnlyList<string> GetBombSelection(BombShopColumn column)
    {
        switch (column)
        {
            case BombShopColumn.Pistol:
                return _bombPistolResourceIds;
            case BombShopColumn.Light:
                return _bombLightResourceIds;
            case BombShopColumn.Medium:
                return _bombMediumResourceIds;
            case BombShopColumn.Heavy:
                return _bombHeavyResourceIds;
            default:
                return Array.Empty<string>();
        }
    }

    public RegularLoadoutPlan GetActiveRegularPlan()
    {
        RegularLoadoutPlan active = FindRegularPlan(_activeRegularPlanNumber);
        return active ?? (_regularPlans.Count > 0 ? _regularPlans[0] : null);
    }

    public RegularLoadoutPlan FindRegularPlan(int planNumber)
    {
        for (int i = 0; i < _regularPlans.Count; i++)
        {
            if (_regularPlans[i] != null && _regularPlans[i].PlanNumber == planNumber)
            {
                return _regularPlans[i];
            }
        }
        return null;
    }

    public PlayerLoadoutSnapshot CreateSnapshot()
    {
        RegularLoadoutPlan active = GetActiveRegularPlan();
        return new PlayerLoadoutSnapshot(
            _bombPistolResourceIds,
            _bombLightResourceIds,
            _bombMediumResourceIds,
            _bombHeavyResourceIds,
            active != null ? active.SidearmResourceId : DefaultSidearmResourceId,
            active != null ? active.PrimaryResourceId : DefaultPrimaryResourceId);
    }

    internal void SetBombSelection(BombShopColumn column, IEnumerable<string> orderedResourceIds)
    {
        List<string> destination = GetMutableBombSelection(column);
        if (destination == null)
        {
            return;
        }
        destination.Clear();
        AddUniqueTail(destination, orderedResourceIds, MaximumBombSelectionPerColumn);
    }

    internal bool SetRegularPlan(int planNumber, string sidearmResourceId, string primaryResourceId)
    {
        if (string.IsNullOrWhiteSpace(sidearmResourceId) ||
            string.IsNullOrWhiteSpace(primaryResourceId) ||
            IsUnavailable(sidearmResourceId) || IsUnavailable(primaryResourceId))
        {
            return false;
        }
        RegularLoadoutPlan plan = FindRegularPlan(planNumber);
        if (plan == null)
        {
            return false;
        }
        plan.Configure(sidearmResourceId.Trim(), primaryResourceId.Trim());
        return true;
    }

    internal RegularLoadoutPlan CreateRegularPlan()
    {
        if (_regularPlans.Count >= MaximumRegularPlanCount)
        {
            return null;
        }
        for (int planNumber = 1; planNumber <= MaximumRegularPlanCount; planNumber++)
        {
            if (FindRegularPlan(planNumber) != null)
            {
                continue;
            }
            RegularLoadoutPlan plan = new RegularLoadoutPlan(
                planNumber,
                DefaultSidearmResourceId,
                DefaultPrimaryResourceId);
            _regularPlans.Add(plan);
            _regularPlans.Sort(ComparePlans);
            return plan;
        }
        return null;
    }

    internal bool DeleteRegularPlan(int planNumber)
    {
        if (_regularPlans.Count <= 1)
        {
            return false;
        }
        for (int i = 0; i < _regularPlans.Count; i++)
        {
            if (_regularPlans[i] == null || _regularPlans[i].PlanNumber != planNumber)
            {
                continue;
            }
            _regularPlans.RemoveAt(i);
            if (_activeRegularPlanNumber == planNumber)
            {
                _activeRegularPlanNumber = _regularPlans[0].PlanNumber;
            }
            return true;
        }
        return false;
    }

    internal bool SetActiveRegularPlan(int planNumber)
    {
        if (FindRegularPlan(planNumber) == null)
        {
            return false;
        }
        _activeRegularPlanNumber = planNumber;
        return true;
    }

    internal void Normalize()
    {
        _version = CurrentVersion;
        EnsureBombLists();
        NormalizeIds(_bombPistolResourceIds, MaximumBombSelectionPerColumn);
        NormalizeIds(_bombLightResourceIds, MaximumBombSelectionPerColumn);
        NormalizeIds(_bombMediumResourceIds, MaximumBombSelectionPerColumn);
        NormalizeIds(_bombHeavyResourceIds, MaximumBombSelectionPerColumn);
        _bombPistolResourceIds.RemoveAll(IsUnavailable);
        _bombLightResourceIds.RemoveAll(IsUnavailable);
        _bombMediumResourceIds.RemoveAll(IsUnavailable);
        _bombHeavyResourceIds.RemoveAll(IsUnavailable);
        if (_regularPlans == null)
        {
            _regularPlans = new List<RegularLoadoutPlan>();
        }

        bool[] usedNumbers = new bool[MaximumRegularPlanCount + 1];
        for (int i = _regularPlans.Count - 1; i >= 0; i--)
        {
            RegularLoadoutPlan plan = _regularPlans[i];
            if (plan == null || plan.PlanNumber < 1 ||
                plan.PlanNumber > MaximumRegularPlanCount ||
                usedNumbers[plan.PlanNumber] ||
                string.IsNullOrWhiteSpace(plan.SidearmResourceId) ||
                string.IsNullOrWhiteSpace(plan.PrimaryResourceId))
            {
                _regularPlans.RemoveAt(i);
                continue;
            }
            usedNumbers[plan.PlanNumber] = true;
            if (IsUnavailable(plan.SidearmResourceId) ||
                IsUnavailable(plan.PrimaryResourceId))
            {
                plan.Configure(
                    IsUnavailable(plan.SidearmResourceId)
                        ? DefaultSidearmResourceId : plan.SidearmResourceId,
                    IsUnavailable(plan.PrimaryResourceId)
                        ? DefaultPrimaryResourceId : plan.PrimaryResourceId);
            }
        }
        _regularPlans.Sort(ComparePlans);
        if (_regularPlans.Count == 0)
        {
            _regularPlans.Add(new RegularLoadoutPlan(
                1,
                DefaultSidearmResourceId,
                DefaultPrimaryResourceId));
        }
        if (FindRegularPlan(_activeRegularPlanNumber) == null)
        {
            _activeRegularPlanNumber = _regularPlans[0].PlanNumber;
        }
    }

    private void EnsureBombLists()
    {
        if (_bombPistolResourceIds == null)
        {
            _bombPistolResourceIds = new List<string>();
        }
        if (_bombLightResourceIds == null)
        {
            _bombLightResourceIds = new List<string>();
        }
        if (_bombMediumResourceIds == null)
        {
            _bombMediumResourceIds = new List<string>();
        }
        if (_bombHeavyResourceIds == null)
        {
            _bombHeavyResourceIds = new List<string>();
        }
    }

    private List<string> GetMutableBombSelection(BombShopColumn column)
    {
        switch (column)
        {
            case BombShopColumn.Pistol:
                return _bombPistolResourceIds;
            case BombShopColumn.Light:
                return _bombLightResourceIds;
            case BombShopColumn.Medium:
                return _bombMediumResourceIds;
            case BombShopColumn.Heavy:
                return _bombHeavyResourceIds;
            default:
                return null;
        }
    }

    private static void AddUniqueTail(
        List<string> destination,
        IEnumerable<string> source,
        int maximumCount)
    {
        if (source == null)
        {
            return;
        }
        foreach (string value in source)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }
            string normalized = value.Trim();
            int existingIndex = FindResourceId(destination, normalized);
            if (existingIndex >= 0)
            {
                destination.RemoveAt(existingIndex);
            }
            destination.Add(normalized);
            while (destination.Count > maximumCount)
            {
                destination.RemoveAt(0);
            }
        }
    }

    private static void NormalizeIds(List<string> ids, int maximumCount)
    {
        if (ids == null)
        {
            return;
        }
        List<string> source = new List<string>(ids);
        ids.Clear();
        AddUniqueTail(ids, source, maximumCount);
    }

    private static bool IsUnavailable(string resourceId)
    {
        return string.Equals(resourceId, UnavailableWeaponResourceId,
            StringComparison.OrdinalIgnoreCase);
    }

    private static int FindResourceId(List<string> resourceIds, string resourceId)
    {
        for (int i = 0; i < resourceIds.Count; i++)
        {
            if (string.Equals(
                    resourceIds[i],
                    resourceId,
                    StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    private static int ComparePlans(RegularLoadoutPlan left, RegularLoadoutPlan right)
    {
        return left.PlanNumber.CompareTo(right.PlanNumber);
    }
}
