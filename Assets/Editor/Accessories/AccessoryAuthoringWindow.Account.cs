using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class AccessoryAuthoringWindow
{
    private sealed class AccountAccessoryChoice
    {
        public string ResourceId;
        public AccessoryDefinitionSO Definition;
    }

    [SerializeField] private AccessoryTargets _accountTarget = AccessoryTargets.Character;
    [SerializeField] private int _accountCharacterIndex;
    [SerializeField] private int _accountWeaponIndex;
    private readonly List<AccountAccessoryChoice> _accountChoices = new List<AccountAccessoryChoice>();
    private Vector2 _accountScroll;
    private bool _accountCatalogLoaded;
    private bool _accountHostInitialized;
    private string _editingAccountId;
    private string _accountStatus;
    private bool _accountSaveFailed;

    private void DrawAccountEquipmentUI()
    {
        if (!_accountCatalogLoaded)
        {
            RefreshAccountChoices();
        }
        AccountDataService account = AccountDataService.Current;
        if (!string.Equals(_editingAccountId, account.AccountId, StringComparison.Ordinal))
        {
            _editingAccountId = account.AccountId;
            _accountHostInitialized = false;
            _accountStatus = null;
        }
        InitializeAccountHost(account);
        DrawAccountIdentity(account);
        DrawAccountTargetTabs();
        List<HostEntry> hosts = _accountTarget == AccessoryTargets.Character ? _characters : _weapons;
        if (hosts.Count == 0)
        {
            EditorGUILayout.HelpBox("没有可编辑的角色或枪械，请刷新列表并检查资源登记。", MessageType.Warning);
            GUILayout.FlexibleSpace();
            DrawAccountActions(account);
            return;
        }
        string[] names = new string[hosts.Count];
        for (int i = 0; i < hosts.Count; i++)
        {
            names[i] = hosts[i].Name;
        }
        int current = GetAccountHostIndex(hosts.Count);
        int selected = EditorGUILayout.Popup(_accountTarget == AccessoryTargets.Character ? "编辑角色" : "编辑枪械", current, names);
        if (selected != current)
        {
            SetAccountHostIndex(selected);
            _accountStatus = null;
            _accountScroll = Vector2.zero;
        }
        HostEntry host = hosts[GetAccountHostIndex(hosts.Count)];
        AccountAccessoryData equipment = account.Accessories;
        List<AccessoryEquipmentData> bindings = equipment.GetEffectiveBindings(_accountTarget, host.Id);
        EditorGUILayout.LabelField(HasAccountHost(equipment, host.Id)
            ? "已为“" + host.Name + "”单独保存；每个安装点可选一个挂件。"
            : "当前沿用通用装备；修改后会为“" + host.Name + "”单独保存。", _hintStyle);
        _accountScroll = EditorGUILayout.BeginScrollView(_accountScroll, GUILayout.ExpandHeight(true));
        using (new EditorGUI.DisabledScope(!account.CanSave))
        {
            int count = 0;
            foreach (AccessoryMountSlot slot in _settings.Slots)
            {
                if (slot == null || slot.Target != _accountTarget)
                {
                    continue;
                }
                DrawAccountSlot(account, host, slot, bindings);
                count++;
            }
            if (count == 0)
            {
                EditorGUILayout.HelpBox("这一类还没有安装点，请切换到“全局安装点”新增。", MessageType.Info);
            }
        }
        EditorGUILayout.EndScrollView();
        DrawAccountActions(account);
    }

    private void DrawAccountIdentity(AccountDataService account)
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        string nickname = string.IsNullOrWhiteSpace(account.Nickname) ? "未命名" : account.Nickname;
        EditorGUILayout.LabelField("当前账户：" + nickname, _sectionStyle);
        EditorGUILayout.LabelField(account.AccountId, EditorStyles.miniLabel);
        EditorGUILayout.LabelField("这里只修改账户装备。角色和枪械仍共用游戏的安装点位置。", _hintStyle);
        if (!account.CanSave)
        {
            EditorGUILayout.HelpBox("当前账户无法保存，请先解决账户读取或版本问题。", MessageType.Error);
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawAccountTargetTabs()
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(6f);
        int current = _accountTarget == AccessoryTargets.Character ? 0 : 1;
        int selected = GUILayout.Toolbar(current, new[] { "角色装备", "枪械装备" },
            GUILayout.Width(Mathf.Min(position.width - 16f, 320f)), GUILayout.Height(27f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        if (selected != current)
        {
            _accountTarget = selected == 0 ? AccessoryTargets.Character : AccessoryTargets.Weapon;
            _accountScroll = Vector2.zero;
            _accountStatus = null;
            GUIUtility.ExitGUI();
        }
    }

    private void DrawAccountSlot(AccountDataService account, HostEntry host, AccessoryMountSlot slot,
        IReadOnlyList<AccessoryEquipmentData> bindings)
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        EditorGUILayout.LabelField(slot.DisplayName + (slot.Kind == AccessoryKind.Suspended ? "  ·  穿绳" : "  ·  佩戴"), _sectionStyle);
        List<AccountAccessoryChoice> choices = new List<AccountAccessoryChoice>();
        List<string> names = new List<string> { "不装备" };
        foreach (AccountAccessoryChoice choice in _accountChoices)
        {
            if (choice.Definition && choice.Definition.Kind == slot.Kind && choice.Definition.Supports(slot.Target))
            {
                choices.Add(choice);
                names.Add(choice.Definition.DisplayName);
            }
        }
        string equipped = AccessoryAccountAuthoring.GetSlotDefinitionResourceId(_settings, slot, bindings);
        int selected = 0;
        for (int i = 0; i < choices.Count; i++)
        {
            if (string.Equals(choices[i].ResourceId, equipped, StringComparison.Ordinal))
            {
                selected = i + 1;
                break;
            }
        }
        bool unavailable = !string.IsNullOrEmpty(equipped) && selected == 0;
        if (unavailable)
        {
            names.Add("已装备的挂件不可用或不匹配");
            selected = names.Count - 1;
        }
        int next = EditorGUILayout.Popup("装备挂件", selected, names.ToArray());
        if (next != selected && next <= choices.Count)
        {
            string definitionId = next == 0 ? null : choices[next - 1].ResourceId;
            if (AccessoryAccountAuthoring.TrySetSlot(account, _settings, _accountTarget, host.Id, slot.Id,
                definitionId, out string error))
            {
                string accessoryName = next == 0 ? "不装备" : choices[next - 1].Definition.DisplayName;
                _accountStatus = "已保存：" + host.Name + " / " + slot.DisplayName + " → " + accessoryName;
                _accountSaveFailed = false;
                ShowNotification(new GUIContent("账户挂件已保存"));
            }
            else
            {
                _accountStatus = error;
                _accountSaveFailed = true;
            }
            GUIUtility.ExitGUI();
        }
        if (unavailable)
        {
            EditorGUILayout.HelpBox("这条旧装备的资源或类型已变化，请重新选择，或选择“不装备”移除。", MessageType.Warning);
        }
        else if (selected > 0 && selected <= choices.Count)
        {
            EditorGUILayout.LabelField(choices[selected - 1].Definition.Description, _hintStyle);
        }
        if (choices.Count == 0)
        {
            EditorGUILayout.LabelField("暂无类型和附着对象均匹配的正式挂件。", _hintStyle);
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawAccountActions(AccountDataService account)
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        if (!string.IsNullOrEmpty(_accountStatus))
        {
            EditorGUILayout.HelpBox(_accountStatus, _accountSaveFailed ? MessageType.Error : MessageType.Info);
        }
        EditorGUILayout.LabelField("选择后立即保存；游戏运行时，本机角色与枪械会自动刷新。", _hintStyle);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("刷新列表", GUILayout.Width(90f), GUILayout.Height(28f)))
        {
            RefreshCatalog();
            RefreshAccountChoices();
            GUIUtility.ExitGUI();
        }
        GUILayout.FlexibleSpace();
        using (new EditorGUI.DisabledScope(!account.CanSave))
        {
            if (GUILayout.Button("清空账户全部挂件", GUILayout.Width(160f), GUILayout.Height(28f)))
            {
                bool cleared = account.ClearAccessories();
                _accountStatus = cleared ? "已清空当前账户所有角色和枪械的挂件配置。" : "清空保存失败，账户配置未修改。";
                _accountSaveFailed = !cleared;
                if (cleared)
                {
                    ShowNotification(new GUIContent("账户挂件已清空"));
                }
                GUIUtility.ExitGUI();
            }
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void InitializeAccountHost(AccountDataService account)
    {
        if (_accountHostInitialized)
        {
            return;
        }
        for (int i = 0; i < _characters.Count; i++)
        {
            if (string.Equals(_characters[i].Id, account.LastModelId, StringComparison.Ordinal))
            {
                _accountCharacterIndex = i;
                break;
            }
        }
        _accountHostInitialized = true;
    }

    private int GetAccountHostIndex(int count)
    {
        return Mathf.Clamp(_accountTarget == AccessoryTargets.Character ? _accountCharacterIndex : _accountWeaponIndex,
            0, Mathf.Max(0, count - 1));
    }

    private void SetAccountHostIndex(int index)
    {
        if (_accountTarget == AccessoryTargets.Character)
        {
            _accountCharacterIndex = index;
        }
        else
        {
            _accountWeaponIndex = index;
        }
    }

    private bool HasAccountHost(AccountAccessoryData equipment, string hostId)
    {
        foreach (AccessoryHostEquipmentData host in equipment.Hosts)
        {
            if (host != null && host.Target == _accountTarget && string.Equals(host.HostId, hostId, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private void RefreshAccountChoices()
    {
        _accountChoices.Clear();
        string[] guids = AssetDatabase.FindAssets("t:AccessoryDefinitionSO", new[] { "Assets/SO/Accessories" });
        for (int i = 0; i < guids.Length; i++)
        {
            AccessoryDefinitionSO definition = AssetDatabase.LoadAssetAtPath<AccessoryDefinitionSO>(AssetDatabase.GUIDToAssetPath(guids[i]));
            string resourceId = FindResourceAddress(definition);
            if (definition && !string.IsNullOrWhiteSpace(resourceId))
            {
                _accountChoices.Add(new AccountAccessoryChoice { ResourceId = resourceId, Definition = definition });
            }
        }
        _accountChoices.Sort(CompareAccountChoices);
        _accountCatalogLoaded = true;
    }

    private static int CompareAccountChoices(AccountAccessoryChoice first, AccountAccessoryChoice second)
    {
        int compared = string.Compare(first.Definition.DisplayName, second.Definition.DisplayName, StringComparison.Ordinal);
        return compared != 0 ? compared : string.Compare(first.ResourceId, second.ResourceId, StringComparison.Ordinal);
    }
}
