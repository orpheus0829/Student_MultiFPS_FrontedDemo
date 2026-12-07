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

    [SerializeField] private int _accountWeaponIndex;
    private readonly List<AccountAccessoryChoice> _accountChoices = new List<AccountAccessoryChoice>();
    private Vector2 _accountScroll;
    private string _accountError;

    private void DrawAccountEquipmentUI()
    {
        AccountDataService account = AccountDataService.Current;
        EditorGUILayout.BeginVertical(_cardStyle);
        EditorGUILayout.LabelField(string.IsNullOrWhiteSpace(account.Nickname) ? "未命名账户" : account.Nickname, _sectionStyle);
        if (!account.CanSave)
        {
            EditorGUILayout.HelpBox("账户无法保存。", MessageType.Error);
        }
        if (_weapons.Count > 0)
        {
            string[] names = new string[_weapons.Count];
            for (int i = 0; i < _weapons.Count; i++)
            {
                names[i] = _weapons[i].Name;
            }
            _accountWeaponIndex = Mathf.Clamp(_accountWeaponIndex, 0, _weapons.Count - 1);
            int next = EditorGUILayout.Popup("枪械", _accountWeaponIndex, names);
            if (next != _accountWeaponIndex)
            {
                _accountWeaponIndex = next;
                _accountError = null;
                _accountScroll = Vector2.zero;
            }
        }
        EditorGUILayout.EndVertical();
        _accountScroll = EditorGUILayout.BeginScrollView(_accountScroll, GUILayout.ExpandHeight(true));
        if (_weapons.Count > 0)
        {
            HostEntry host = _weapons[_accountWeaponIndex];
            List<AccessoryEquipmentData> bindings = account.Accessories.GetEffectiveBindings(host.Id);
            using (new EditorGUI.DisabledScope(!account.CanSave))
            {
                foreach (AccessoryMountSlot slot in _settings.GetHostSlots(host.Id))
                {
                    if (slot != null)
                    {
                        DrawAccountSlot(account, host, slot, bindings);
                    }
                }
            }
        }
        EditorGUILayout.EndScrollView();
        DrawAccountActions(account);
    }

    private void DrawAccountSlot(AccountDataService account, HostEntry host, AccessoryMountSlot slot,
        IReadOnlyList<AccessoryEquipmentData> bindings)
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        EditorGUILayout.LabelField(slot.DisplayName, _sectionStyle);
        List<AccountAccessoryChoice> choices = new List<AccountAccessoryChoice>();
        List<string> names = new List<string> { "不装备" };
        foreach (AccountAccessoryChoice choice in _accountChoices)
        {
            if (choice.Definition)
            {
                choices.Add(choice);
                names.Add(choice.Definition.DisplayName);
            }
        }
        string equipped = AccessoryAccountAuthoring.GetHostSlotDefinitionResourceId(_settings, host.Id, slot, bindings);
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
            names.Add("资源不可用");
            selected = names.Count - 1;
        }
        int next = EditorGUILayout.Popup("挂件", selected, names.ToArray());
        if (next != selected && next <= choices.Count)
        {
            string resourceId = next == 0 ? null : choices[next - 1].ResourceId;
            bool saved = AccessoryAccountAuthoring.TrySetSlot(account, _settings, host.Id, slot.Id, resourceId, out string error);
            _accountError = saved ? null : error;
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawAccountActions(AccountDataService account)
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        if (!string.IsNullOrEmpty(_accountError))
        {
            EditorGUILayout.HelpBox(_accountError, MessageType.Error);
        }
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("刷新", GUILayout.Height(28f)))
        {
            RefreshCatalog();
            GUIUtility.ExitGUI();
        }
        using (new EditorGUI.DisabledScope(!account.CanSave))
        {
            if (GUILayout.Button("清空账户全部挂件", GUILayout.Height(28f)))
            {
                _accountError = account.ClearAccessories() ? null : "账户挂件清空失败。";
                GUIUtility.ExitGUI();
            }
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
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
    }

    private static int CompareAccountChoices(AccountAccessoryChoice first, AccountAccessoryChoice second)
    {
        int compared = string.Compare(first.Definition.DisplayName, second.Definition.DisplayName, StringComparison.Ordinal);
        return compared != 0 ? compared : string.Compare(first.ResourceId, second.ResourceId, StringComparison.Ordinal);
    }
}
