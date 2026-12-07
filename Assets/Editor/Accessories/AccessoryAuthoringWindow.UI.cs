using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class AccessoryAuthoringWindow
{
    private static GUIStyle _titleStyle;
    private static GUIStyle _sectionStyle;
    private static GUIStyle _cardStyle;
    private Vector2 _pointScroll;
    private Vector2 _detailScroll;
    private bool _showExactValues;
    [SerializeField] private string _previewAccessoryId;

    private void DrawAuthoringUI()
    {
        EnsureUiStyles();
        float previousLabelWidth = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 112f;
        try
        {
            GUILayout.Label("武器挂件配置", _titleStyle);
            _accountMode = GUILayout.Toolbar(_accountMode ? 1 : 0,
                new[] { "枪械安装点", "账户装备" }, GUILayout.Height(28f)) == 1;
            if (!_settings)
            {
                EditorGUILayout.HelpBox("缺少 SharedMountSettings 配置。", MessageType.Error);
                return;
            }
            if (_accountMode)
            {
                DrawAccountEquipmentUI();
                return;
            }
            DrawPreviewToolbar();
            if (_weapons.Count == 0)
            {
                EditorGUILayout.HelpBox("未找到已登记的枪械模型。", MessageType.Error);
                return;
            }
            using (new EditorGUI.DisabledScope(!CanEditScene()))
            {
                if (position.width >= 720f)
                {
                    EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
                    DrawPointList(Mathf.Clamp(position.width * 0.28f, 180f, 260f));
                    DrawPointDetails();
                    EditorGUILayout.EndHorizontal();
                }
                else
                {
                    DrawPointList(0f);
                    DrawPointDetails();
                }
            }
            DrawSaveControls();
        }
        finally
        {
            EditorGUIUtility.labelWidth = previousLabelWidth;
        }
    }

    private static void EnsureUiStyles()
    {
        if (_titleStyle != null)
        {
            return;
        }
        _titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 17, margin = new RectOffset(8, 8, 10, 6) };
        _sectionStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
        _cardStyle = new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(10, 10, 10, 10) };
    }

    private void DrawPreviewToolbar()
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        if (_weapons.Count > 0)
        {
            string[] names = new string[_weapons.Count];
            for (int i = 0; i < _weapons.Count; i++)
            {
                names[i] = _weapons[i].Name;
            }
            int index = EditorGUILayout.Popup("枪械", GetHostIndex(), names);
            if (index != GetHostIndex())
            {
                CaptureDrafts();
                _weaponIndex = index;
                _selectedSlotId = null;
                _previewAccessoryId = null;
                if (CanEditScene())
                {
                    BuildPreview();
                }
            }
        }
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(!CanEditScene()))
        {
            if (GUILayout.Button(CanEditPreview() ? "重建预览" : "生成预览", GUILayout.Height(27f)))
            {
                BuildPreview();
            }
            using (new EditorGUI.DisabledScope(!CanEditPreview()))
            {
                if (GUILayout.Button("聚焦枪械", GUILayout.Height(27f)))
                {
                    FramePreview(false);
                }
                if (GUILayout.Button("移除预览", GUILayout.Height(27f)))
                {
                    RemovePreview();
                }
            }
        }
        if (GUILayout.Button("刷新", GUILayout.Height(27f)))
        {
            RefreshCatalog();
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.EndVertical();
    }

    private void DrawPointList(float width)
    {
        if (width > 0f)
        {
            EditorGUILayout.BeginVertical(_cardStyle, GUILayout.Width(width));
        }
        else
        {
            EditorGUILayout.BeginVertical(_cardStyle, GUILayout.MaxHeight(170f));
        }
        EditorGUILayout.LabelField("穿绳安装点", _sectionStyle);
        _pointScroll = EditorGUILayout.BeginScrollView(_pointScroll);
        foreach (AccessoryMountSlot slot in GetEditingSlots())
        {
            if (slot == null)
            {
                continue;
            }
            bool selected = _selectedSlotId == slot.Id;
            if (GUILayout.Toggle(selected, slot.DisplayName, EditorStyles.miniButton, GUILayout.Height(27f)) && !selected)
            {
                SelectPoint(slot.Id);
            }
        }
        EditorGUILayout.EndScrollView();
        if (GUILayout.Button("＋ 新增安装点", GUILayout.Height(27f)))
        {
            AddPoint();
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawPointDetails()
    {
        EditorGUILayout.BeginVertical(_cardStyle, GUILayout.ExpandHeight(true));
        _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
        AccessoryMountSlot slot = FindEditingSlot(_selectedSlotId);
        if (CanEditPreview() && slot != null && _preview.Anchor)
        {
            DrawSelectedPoint(slot);
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawSelectedPoint(AccessoryMountSlot slot)
    {
        string name = EditorGUILayout.DelayedTextField("名称", slot.DisplayName);
        if (!string.IsNullOrWhiteSpace(name) && name != slot.DisplayName)
        {
            Undo.RecordObject(_settings, "修改安装点名称");
            _settings.GetEditableHostSlot(GetEditingHostId(), slot.Id).SetDisplayName(name);
            EditorUtility.SetDirty(_settings);
        }
        EditorGUILayout.BeginHorizontal();
        DrawSceneToolButton("移动底座", Tool.Move, _preview.Anchor);
        DrawSceneToolButton("旋转底座", Tool.Rotate, _preview.Anchor);
        DrawSceneToolButton("缩放底座", Tool.Scale, _preview.Anchor);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("贴合枪身", GUILayout.Height(26f)))
        {
            _preview.AlignSocketToSurface();
        }
        if (GUILayout.Button("聚焦安装点", GUILayout.Height(26f)))
        {
            FramePreview(true);
        }
        EditorGUILayout.EndHorizontal();
        if (_preview.CordDirection)
        {
            DrawSceneToolButton("旋转出绳方向", Tool.Rotate, _preview.CordDirection);
        }
        DrawCordDimensions();
        DrawAccessoryPreviewControls();
        _showExactValues = EditorGUILayout.Foldout(_showExactValues, "精确变换", true);
        if (_showExactValues)
        {
            DrawExactValues(slot);
        }
        EditorGUILayout.Space(10f);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("还原位置", GUILayout.Height(26f)))
        {
            _preview.ApplySavedSharedMount();
            CaptureDrafts();
        }
        if (GUILayout.Button("删除安装点", GUILayout.Height(26f)))
        {
            RemovePoint(slot.Id);
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawSceneToolButton(string label, Tool tool, Transform node)
    {
        bool active = Selection.activeTransform == node && Tools.current == tool;
        if (GUILayout.Toggle(active, label, EditorStyles.miniButton, GUILayout.Height(28f)) && !active)
        {
            SelectNode(node);
            Tools.current = tool;
        }
    }

    private void DrawAccessoryPreviewControls()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("挂件", _sectionStyle);
        EditorGUI.BeginChangeCheck();
        float scale = EditorGUILayout.FloatField("大小倍数", _preview.MountPoint.AccessoryScale);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(scale))
        {
            _preview.SetAccessoryScale(Mathf.Clamp(scale, 0.01f, 100f));
        }
        List<AccountAccessoryChoice> choices = new List<AccountAccessoryChoice>();
        List<string> names = new List<string> { "无" };
        int selected = 0;
        foreach (AccountAccessoryChoice choice in _accountChoices)
        {
            if (!choice.Definition)
            {
                continue;
            }
            choices.Add(choice);
            names.Add(choice.Definition.DisplayName);
            if (choice.ResourceId == _previewAccessoryId)
            {
                selected = choices.Count;
            }
        }
        int next = EditorGUILayout.Popup("预览挂件", selected, names.ToArray());
        string id = next == 0 ? null : choices[next - 1].ResourceId;
        if (id != _previewAccessoryId || (next != 0 && !_preview.AccessoryPreviewRoot))
        {
            PreviewAccessory(id);
        }
    }

    public bool PreviewAccessory(string resourceId)
    {
        if (!CanEditPreview())
        {
            return false;
        }
        if (string.IsNullOrEmpty(resourceId))
        {
            _previewAccessoryId = null;
            _preview.ClearAccessoryPreview();
            return true;
        }
        AccessoryDefinitionSO definition = LoadResource<AccessoryDefinitionSO>(resourceId);
        if (!definition)
        {
            return false;
        }
        GameObject prefab = LoadResource<GameObject>(definition.PrefabResourceId);
        Material material = LoadResource<Material>(definition.CordMaterialResourceId);
        if (!_preview.ShowAccessoryPreview(definition, prefab, material))
        {
            return false;
        }
        _previewAccessoryId = resourceId;
        return true;
    }

    private void DrawCordDimensions()
    {
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("绳子", _sectionStyle);
        AccessoryMountPoint point = _preview.MountPoint;
        EditorGUI.BeginChangeCheck();
        float length = EditorGUILayout.FloatField("长度（厘米）", (point.CordLength > 0f ? point.CordLength : 0.07f) * 100f);
        float width = EditorGUILayout.FloatField("直径（毫米）", (point.CordWidth > 0f ? point.CordWidth : 0.0012f) * 1000f);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(length) && float.IsFinite(width))
        {
            _preview.SetCordDimensions(Mathf.Clamp(length * 0.01f, 0.005f, 10f),
                Mathf.Clamp(width * 0.001f, 0.0001f, 0.1f));
        }
    }

    private void DrawExactValues(AccessoryMountSlot slot)
    {
        Transform anchor = _preview.Anchor;
        EditorGUI.BeginChangeCheck();
        Vector3 position = EditorGUILayout.Vector3Field("位置", anchor.localPosition);
        Vector3 rotation = EditorGUILayout.Vector3Field("底座朝向", anchor.localEulerAngles);
        Vector3 scale = EditorGUILayout.Vector3Field("底座大小", anchor.localScale);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(anchor, "精确调整安装点");
            anchor.localPosition = position;
            anchor.localRotation = Quaternion.Euler(rotation);
            anchor.localScale = scale;
            SceneView.RepaintAll();
        }
        if (_preview.CordDirection)
        {
            EditorGUI.BeginChangeCheck();
            Vector3 direction = EditorGUILayout.Vector3Field("出绳朝向", _preview.CordDirection.localEulerAngles);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_preview.CordDirection, "精确调整出绳方向");
                _preview.CordDirection.localRotation = Quaternion.Euler(direction);
                SceneView.RepaintAll();
            }
        }
    }

    private void DrawSaveControls()
    {
        EditorGUILayout.BeginHorizontal(_cardStyle);
        EditorGUILayout.LabelField(HasUnsavedChanges() ? "未保存" : "已保存", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(!CanEditPreview()))
        {
            if (GUILayout.Button("保存全部安装点", GUILayout.Height(30f), GUILayout.Width(150f)))
            {
                SaveSharedMount();
            }
        }
        EditorGUILayout.EndHorizontal();
    }

    private bool HasUnsavedChanges()
    {
        if (!_settings)
        {
            return false;
        }
        if (EditorUtility.IsDirty(_settings) || (_preview && _preview.HasUnsavedSharedMount()))
        {
            return true;
        }
        foreach (MountDraft draft in _drafts)
        {
            AccessoryMountSlot slot = _settings.FindHostSlot(draft.HostId, draft.Id);
            if (slot != null && !ArePointsEqual(draft.Point, slot.Point))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ArePointsEqual(AccessoryMountPoint first, AccessoryMountPoint second)
    {
        return first != null && second != null &&
            Vector3.Distance(first.Position, second.Position) < 0.00001f &&
            Quaternion.Angle(Quaternion.Euler(first.EulerAngles), Quaternion.Euler(second.EulerAngles)) < 0.01f &&
            Vector3.Distance(first.SocketScale, second.SocketScale) < 0.00001f &&
            Quaternion.Angle(Quaternion.Euler(first.CordExitEulerAngles), Quaternion.Euler(second.CordExitEulerAngles)) < 0.01f &&
            Mathf.Abs(first.CordLength - second.CordLength) < 0.000001f &&
            Mathf.Abs(first.CordWidth - second.CordWidth) < 0.000001f &&
            Mathf.Abs(first.AccessoryScale - second.AccessoryScale) < 0.000001f;
    }

    private void SelectPoint(string id)
    {
        _selectedSlotId = id;
        _previewAccessoryId = null;
        if (!CanEditScene())
        {
            return;
        }
        if (!CanEditPreview())
        {
            BuildPreview();
        }
        else if (_preview.SelectSlot(id))
        {
            _preview.ClearAccessoryPreview();
            WriteMetadata();
            SelectNode(_preview.Anchor);
        }
    }

    private void AddPoint()
    {
        if (!CanEditScene() || (!CanEditPreview() && !BuildPreview()))
        {
            return;
        }
        CaptureDrafts();
        Undo.RecordObject(_settings, "新增武器安装点");
        AccessoryMountSlot slot = _settings.AddHostSlot(GetEditingHostId(), "穿绳位置 " + (GetEditingSlots().Count + 1));
        EditorUtility.SetDirty(_settings);
        _preview.AddMountNode(slot);
        SelectPoint(slot.Id);
    }

    private void RemovePoint(string id)
    {
        CaptureDrafts();
        Undo.RecordObject(_settings, "删除武器安装点");
        _settings.RemoveHostSlot(GetEditingHostId(), id);
        EditorUtility.SetDirty(_settings);
        _preview.RemoveMountNode(id);
        for (int i = _drafts.Count - 1; i >= 0; i--)
        {
            if (_drafts[i].Id == id && _drafts[i].HostId == GetEditingHostId())
            {
                _drafts.RemoveAt(i);
            }
        }
        _selectedSlotId = _preview.SelectedSlotId;
        _previewAccessoryId = null;
        WriteMetadata();
    }
}
