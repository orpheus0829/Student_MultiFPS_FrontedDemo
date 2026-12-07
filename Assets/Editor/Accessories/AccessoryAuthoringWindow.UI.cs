using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed partial class AccessoryAuthoringWindow
{
    private static readonly HumanBodyBones[] BodyParts =
    {
        HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest,
        HumanBodyBones.Neck, HumanBodyBones.Head,
        HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
        HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, HumanBodyBones.LeftToes,
        HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, HumanBodyBones.RightToes,
        HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal,
        HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
        HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
        HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
        HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
        HumanBodyBones.RightThumbProximal, HumanBodyBones.RightThumbIntermediate, HumanBodyBones.RightThumbDistal,
        HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal,
        HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal,
        HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal,
        HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal,
        HumanBodyBones.LeftEye, HumanBodyBones.RightEye, HumanBodyBones.Jaw
    };
    private static readonly string[] BodyPartNames =
    {
        "躯干/腰胯", "躯干/腰部", "躯干/胸部", "躯干/上胸",
        "头颈/脖子", "头颈/头部",
        "左臂/肩膀", "左臂/上臂", "左臂/前臂", "左臂/手腕与手掌",
        "右臂/肩膀", "右臂/上臂", "右臂/前臂", "右臂/手腕与手掌",
        "左腿/大腿", "左腿/小腿", "左腿/脚部", "左腿/脚趾",
        "右腿/大腿", "右腿/小腿", "右腿/脚部", "右腿/脚趾",
        "左手指/拇指/根节", "左手指/拇指/中节", "左手指/拇指/末节",
        "左手指/食指/根节", "左手指/食指/中节", "左手指/食指/末节",
        "左手指/中指/根节", "左手指/中指/中节", "左手指/中指/末节",
        "左手指/无名指/根节", "左手指/无名指/中节", "左手指/无名指/末节",
        "左手指/小指/根节", "左手指/小指/中节", "左手指/小指/末节",
        "右手指/拇指/根节", "右手指/拇指/中节", "右手指/拇指/末节",
        "右手指/食指/根节", "右手指/食指/中节", "右手指/食指/末节",
        "右手指/中指/根节", "右手指/中指/中节", "右手指/中指/末节",
        "右手指/无名指/根节", "右手指/无名指/中节", "右手指/无名指/末节",
        "右手指/小指/根节", "右手指/小指/中节", "右手指/小指/末节",
        "面部/左眼", "面部/右眼", "面部/下颌"
    };
    private static GUIStyle _titleStyle;
    private static GUIStyle _sectionStyle;
    private static GUIStyle _hintStyle;
    private static GUIStyle _cardStyle;
    private static GUIStyle _pointNameStyle;
    private Vector2 _pointScroll;
    private Vector2 _detailScroll;
    private string _pointSearch = string.Empty;
    private bool _showExactValues;
    private bool _showMaintenance;
    [SerializeField] private string _previewAccessoryId;

    private void DrawAuthoringUI()
    {
        EnsureUiStyles();
        float previousLabelWidth = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = 86f;
        DrawWindowHeader();
        if (!_settings)
        {
            EditorGUILayout.HelpBox("缺少游戏全局挂载点配置，请检查 SharedMountSettings 数据盒。", MessageType.Error);
            EditorGUIUtility.labelWidth = previousLabelWidth;
            return;
        }
        if (_accountMode)
        {
            DrawAccountEquipmentUI();
            EditorGUIUtility.labelWidth = previousLabelWidth;
            return;
        }
        if (!CanEditScene())
        {
            EditorGUILayout.HelpBox("请停止运行，并在 TestTimeline 场景中调整安装位置。", MessageType.Info);
            if (GUILayout.Button("打开 TestTimeline", GUILayout.Width(150f), GUILayout.Height(28f)))
            {
                if (UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(TestScenePath);
                }
                GUIUtility.ExitGUI();
            }
        }
        DrawTargetTabs();
        EditorGUILayout.LabelField(_target == AccessoryTargets.Weapon ? "每把枪独立保存安装点；未配置时使用 AK 默认模板。" :
            _characterPresentation == AccessoryCharacterPresentation.LobbyBody
            ? "每个角色独立保存大厅位姿；未配置时使用安比默认模板。"
            : "每个角色独立保存；全身与手臂共用位姿，未配置时使用安比默认模板。", _hintStyle);
        DrawPreviewToolbar();
        if (_target == AccessoryTargets.Character && _characterPresentation == AccessoryCharacterPresentation.FirstPersonArms)
        {
            EditorGUILayout.LabelField("手臂使用 AK 正式持枪待机姿势，枪械仅作位置参照。", _hintStyle);
        }
        string editingHostId = GetEditingHostId();
        EditorGUILayout.LabelField(_settings.HasHostSettings(_target, editingHostId)
            ? "当前模型已单独配置；调整、增删安装点只影响当前模型。"
            : "当前沿用默认模板；保存或增删后为当前模型独立配置。", _hintStyle);
        bool wide = position.width >= 720f;
        if (wide)
        {
            EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
            DrawPointPanel(Mathf.Clamp(position.width * 0.26f, 200f, 270f), 0f);
            DrawDetailPanel();
            EditorGUILayout.EndHorizontal();
        }
        else
        {
            DrawPointPanel(0f, Mathf.Clamp(position.height * 0.28f, 130f, 205f));
            DrawDetailPanel();
        }
        DrawSaveControls();
        EditorGUIUtility.labelWidth = previousLabelWidth;
    }

    private static void EnsureUiStyles()
    {
        if (_titleStyle != null)
        {
            return;
        }
        _titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 17, margin = new RectOffset(8, 8, 8, 2) };
        _sectionStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
        _hintStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel) { padding = new RectOffset(0, 0, 3, 3) };
        _cardStyle = new GUIStyle(EditorStyles.helpBox) { padding = new RectOffset(10, 10, 10, 10), margin = new RectOffset(5, 5, 4, 4) };
        _pointNameStyle = new GUIStyle(EditorStyles.label) { fontStyle = FontStyle.Bold, clipping = TextClipping.Clip, padding = new RectOffset(7, 4, 0, 0) };
    }

    private void DrawWindowHeader()
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(_accountMode ? "账户挂件试装" : "挂件安装位置", _titleStyle);
        GUILayout.FlexibleSpace();
        GUILayout.Label(_accountMode ? "当前账户" : "游戏配置", EditorStyles.miniButton, GUILayout.Width(90f), GUILayout.Height(22f));
        GUILayout.Space(8f);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(6f);
        int current = _accountMode ? 1 : 0;
        int selected = GUILayout.Toolbar(current, new[] { "模型安装点", "账户试装" },
            GUILayout.Width(270f), GUILayout.Height(26f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        if (selected != current)
        {
            CaptureDrafts();
            _accountMode = selected == 1;
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.LabelField(_accountMode
            ? "1  选择角色或枪械    →    2  为各安装点选挂件    →    自动保存到账户"
            : "1  选择挂载点    →    2  在 Scene 中摆放    →    3  保存到游戏", _hintStyle);
    }

    private void DrawTargetTabs()
    {
        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(6f);
        int current = _target == AccessoryTargets.Weapon ? 2 :
            _characterPresentation == AccessoryCharacterPresentation.LobbyBody ? 1 : 0;
        int selected = GUILayout.Toolbar(current,
            new[] { "战斗角色", "大厅模型", "枪械模型" },
            GUILayout.Width(Mathf.Min(position.width - 16f, 400f)), GUILayout.Height(28f));
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
        if (selected != current)
        {
            CaptureDrafts();
            _target = selected == 2 ? AccessoryTargets.Weapon : AccessoryTargets.Character;
            _characterPresentation = selected == 1 ? AccessoryCharacterPresentation.LobbyBody : AccessoryCharacterPresentation.BattleBody;
            _selectedSlotId = null;
            _pointSearch = string.Empty;
            if (CanEditScene() && _preview)
            {
                BuildPreview();
            }
            GUIUtility.ExitGUI();
        }
    }

    private void DrawPreviewToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUILayout.Label(new GUIContent("预览模型", "仅用于观察适配，切换模型不会创建另一套挂载点。"), GUILayout.Width(56f));
        List<HostEntry> hosts = GetHosts();
        string[] names = new string[hosts.Count];
        for (int i = 0; i < hosts.Count; i++)
        {
            names[i] = hosts[i].Name;
        }
        using (new EditorGUI.DisabledScope(!CanEditScene()))
        {
            int index = EditorGUILayout.Popup(GetHostIndex(), names, GUILayout.Width(Mathf.Clamp(position.width * 0.2f, 85f, 170f)));
            if (index != GetHostIndex())
            {
                SetHostIndex(index);
                if (_preview)
                {
                    BuildPreview();
                }
                GUIUtility.ExitGUI();
            }
            if (_target == AccessoryTargets.Character && _characterPresentation != AccessoryCharacterPresentation.LobbyBody)
            {
                int current = _characterPresentation == AccessoryCharacterPresentation.FirstPersonArms ? 1 : 0;
                int selected = GUILayout.Toolbar(current, new[] { "全身", "手臂" }, EditorStyles.toolbarButton, GUILayout.Width(105f));
                if (selected != current)
                {
                    SwitchCharacterPresentation(selected == 0 ? AccessoryCharacterPresentation.BattleBody : AccessoryCharacterPresentation.FirstPersonArms);
                    GUIUtility.ExitGUI();
                }
            }
            GUILayout.FlexibleSpace();
            if (!_preview && GUILayout.Button("显示预览", EditorStyles.toolbarButton, GUILayout.Width(72f)))
            {
                BuildPreview();
                GUIUtility.ExitGUI();
            }
            if (_preview && GUILayout.Button("看全模型", EditorStyles.toolbarButton, GUILayout.Width(72f)))
            {
                FramePreview(false);
            }
        }
        EditorGUILayout.EndHorizontal();
    }

    private void DrawPointPanel(float width, float height)
    {
        if (width > 0f)
        {
            EditorGUILayout.BeginVertical(_cardStyle, GUILayout.Width(width), GUILayout.ExpandHeight(true));
        }
        else
        {
            EditorGUILayout.BeginVertical(_cardStyle, GUILayout.Height(height));
        }
        EditorGUILayout.LabelField("选择安装位置", _sectionStyle);
        _pointSearch = EditorGUILayout.TextField(_pointSearch, EditorStyles.toolbarSearchField);
        _pointScroll = EditorGUILayout.BeginScrollView(_pointScroll, GUILayout.ExpandHeight(true));
        int visible = 0;
        visible += DrawPointGroup(AccessoryKind.Suspended, "穿绳安装点");
        visible += DrawPointGroup(AccessoryKind.Wear, "直接佩戴点");
        if (visible == 0)
        {
            EditorGUILayout.LabelField(string.IsNullOrEmpty(_pointSearch) ? "还没有安装位置，请先新增。" : "没有符合的挂载点。", _hintStyle);
        }
        EditorGUILayout.EndScrollView();
        using (new EditorGUI.DisabledScope(!CanEditScene()))
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ 穿绳点", GUILayout.Width(88f), GUILayout.Height(26f)))
            {
                AddPoint(AccessoryKind.Suspended);
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button("+ 佩戴点", GUILayout.Width(88f), GUILayout.Height(26f)))
            {
                AddPoint(AccessoryKind.Wear);
                GUIUtility.ExitGUI();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndVertical();
    }

    private int DrawPointGroup(AccessoryKind kind, string title)
    {
        int count = 0;
        IReadOnlyList<AccessoryMountSlot> slots = GetEditingSlots();
        for (int i = 0; i < slots.Count; i++)
        {
            AccessoryMountSlot slot = slots[i];
            if (slot == null || slot.Target != _target || slot.Kind != kind ||
                (!string.IsNullOrWhiteSpace(_pointSearch) && slot.DisplayName.IndexOf(_pointSearch.Trim(), StringComparison.OrdinalIgnoreCase) < 0))
            {
                continue;
            }
            bool showGroupHeading = position.width >= 720f;
            if (count++ == 0 && showGroupHeading)
            {
                EditorGUILayout.LabelField(title, EditorStyles.miniBoldLabel);
            }
            Rect row = EditorGUILayout.GetControlRect(false, 30f);
            bool selected = slot.Id == _selectedSlotId;
            Color fill = selected ? new Color(0.21f, 0.43f, 0.61f, 0.9f) : new Color(0.5f, 0.5f, 0.5f, 0.08f);
            EditorGUI.DrawRect(row, fill);
            string rowLabel = showGroupHeading ? slot.DisplayName :
                (kind == AccessoryKind.Suspended ? "穿绳 · " : "佩戴 · ") + slot.DisplayName;
            if (GUI.Button(row, new GUIContent(rowLabel, "选中后可调整此安装点。"), _pointNameStyle))
            {
                SelectPoint(slot.Id);
                GUIUtility.ExitGUI();
            }
        }
        return count;
    }

    private void DrawDetailPanel()
    {
        EditorGUILayout.BeginVertical(_cardStyle, GUILayout.ExpandHeight(true));
        _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll, GUILayout.ExpandHeight(true));
        AccessoryMountSlot slot = FindEditingSlot(_selectedSlotId);
        if (slot == null || slot.Target != _target)
        {
            EditorGUILayout.LabelField("从列表中选择一个安装位置", _sectionStyle);
            EditorGUILayout.LabelField("穿绳点用于悬挂挂件，佩戴点用于直接贴在表面的饰品。", _hintStyle);
        }
        else
        {
            DrawPointDetails(slot);
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawPointDetails(AccessoryMountSlot slot)
    {
        EditorGUILayout.LabelField(slot.DisplayName, _sectionStyle);
        EditorGUILayout.LabelField(slot.Kind == AccessoryKind.Suspended
            ? "穿绳：底座固定在这里，黄色箭头表示绳子伸出的方向。"
            : "佩戴：挂件直接安装在这里，不使用绳子。", _hintStyle);
        using (new EditorGUI.DisabledScope(!CanEditScene()))
        {
            string name = EditorGUILayout.DelayedTextField("位置名称", slot.DisplayName);
            if (!string.IsNullOrWhiteSpace(name) && name != slot.DisplayName)
            {
                Undo.RecordObject(_settings, "重命名全局挂载点");
                _settings.GetEditableHostSlot(_target, GetEditingHostId(), slot.Id).SetDisplayName(name);
                EditorUtility.SetDirty(_settings);
                if (_preview)
                {
                    _preview.ResetAfterUndo();
                }
            }
        }
        if (!CanEditPreview() || _preview.SelectedSlotId != slot.Id)
        {
            EditorGUILayout.LabelField("显示预览后即可拖动和调整安装位置。", _hintStyle);
            using (new EditorGUI.DisabledScope(!CanEditScene()))
            {
                if (GUILayout.Button("显示此位置的预览", GUILayout.Width(145f), GUILayout.Height(28f)))
                {
                    SelectPoint(slot.Id);
                    GUIUtility.ExitGUI();
                }
            }
            return;
        }
        _preview.RefreshMountVisibility();
        if (_target == AccessoryTargets.Character)
        {
            DrawBodyPartSelector();
        }
        EditorGUILayout.Space(8f);
        if (!_preview.SupportsMount)
        {
            EditorGUILayout.HelpBox("这个身体部位不在第一人称手臂里。位置仍会保留，切换“全身”即可继续调整。", MessageType.Info);
        }
        using (new EditorGUI.DisabledScope(!_preview.SupportsMount))
        {
            DrawAccessoryPreviewControls(slot);
            EditorGUILayout.LabelField("在 Scene 中调整", _sectionStyle);
            EditorGUILayout.BeginHorizontal();
            DrawSceneToolButton("移动位置", Tool.Move);
            DrawSceneToolButton("旋转朝向", Tool.Rotate);
            if (slot.Kind == AccessoryKind.Suspended)
            {
                DrawSceneToolButton("底座大小", Tool.Scale);
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("定位到此点", GUILayout.Width(100f), GUILayout.Height(25f)))
            {
                SelectNode(_preview.Anchor);
                FramePreview(true);
            }
            if (GUILayout.Button("贴合表面朝向", GUILayout.Width(115f), GUILayout.Height(25f)))
            {
                _preview.AlignSocketToSurface();
            }
            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();
            if (_preview.CordDirection)
            {
                DrawCordDimensions();
                EditorGUILayout.Space(8f);
                EditorGUILayout.LabelField("绳子从哪里伸出", _sectionStyle);
                EditorGUILayout.LabelField("先摆好底座，再转动黄色箭头，让绳子朝外伸出。", _hintStyle);
                if (GUILayout.Button("调整出绳方向", GUILayout.Width(135f), GUILayout.Height(27f)))
                {
                    SelectNode(_preview.CordDirection);
                    Tools.current = Tool.Rotate;
                }
            }
            EditorGUILayout.Space(8f);
            _showExactValues = EditorGUILayout.Foldout(_showExactValues, "精确数值与位置编号", true);
            if (_showExactValues)
            {
                DrawExactValues(slot);
            }
        }
        EditorGUILayout.Space(8f);
        _showMaintenance = EditorGUILayout.Foldout(_showMaintenance, "管理此位置与预览", true);
        if (_showMaintenance)
        {
            DrawMaintenance(slot);
        }
    }

    private void DrawBodyPartSelector()
    {
        HumanBodyBones current = _preview.MountPoint.Bone;
        int selected = Array.IndexOf(BodyParts, current);
        int next = EditorGUILayout.Popup("跟随部位", Mathf.Max(0, selected), BodyPartNames);
        if (next != selected)
        {
            _preview.SetMountBone(BodyParts[next]);
        }
    }

    private void DrawAccessoryPreviewControls(AccessoryMountSlot slot)
    {
        EditorGUILayout.LabelField("挂件大小与试看", _sectionStyle);
        EditorGUI.BeginChangeCheck();
        float scale = EditorGUILayout.FloatField("挂件大小倍数", _preview.MountPoint.AccessoryScale);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(scale))
        {
            _preview.SetAccessoryScale(Mathf.Clamp(scale, 0.01f, 100f));
        }
        List<AccountAccessoryChoice> choices = new List<AccountAccessoryChoice>();
        List<string> names = new List<string> { "不显示挂件" };
        int selected = 0;
        foreach (AccountAccessoryChoice choice in _accountChoices)
        {
            if (choice.Definition && choice.Definition.Kind == slot.Kind && choice.Definition.Supports(slot.Target))
            {
                choices.Add(choice);
                names.Add(choice.Definition.DisplayName);
                if (choice.ResourceId == _previewAccessoryId)
                {
                    selected = choices.Count;
                }
            }
        }
        int next = EditorGUILayout.Popup("试看挂件", selected, names.ToArray());
        string id = next == 0 ? null : choices[next - 1].ResourceId;
        if (id != _previewAccessoryId || (next != 0 && !_preview.AccessoryPreviewRoot))
        {
            PreviewAccessory(id);
        }
        EditorGUILayout.LabelField("倍数保存于此安装点，1为原大小；只缩放挂件本体。试看不改变账户装备。", _hintStyle);
        EditorGUILayout.Space(8f);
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
        Material material = definition.Kind == AccessoryKind.Suspended
            ? LoadResource<Material>(definition.CordMaterialResourceId) : null;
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
        EditorGUILayout.LabelField("绳子尺寸", _sectionStyle);
        AccessoryMountPoint point = _preview.MountPoint;
        EditorGUI.BeginChangeCheck();
        float length = EditorGUILayout.FloatField("绳长（厘米）", (point.CordLength > 0f ? point.CordLength : 0.07f) * 100f);
        float width = EditorGUILayout.FloatField("粗细（毫米）", (point.CordWidth > 0f ? point.CordWidth : 0.0012f) * 1000f);
        if (EditorGUI.EndChangeCheck() && float.IsFinite(length) && float.IsFinite(width))
        {
            _preview.SetCordDimensions(Mathf.Clamp(length * 0.01f, 0.005f, 10f),
                Mathf.Clamp(width * 0.001f, 0.0001f, 0.1f));
        }
        EditorGUILayout.LabelField("保存后，此安装点的所有挂件共用这组尺寸。粗细为直径。", _hintStyle);
        if (point.CordLength == 0f && point.CordWidth == 0f)
        {
            EditorGUILayout.LabelField("当前沿用各挂件原尺寸；首次调整后采用此处数值。", _hintStyle);
        }
    }

    private void DrawSceneToolButton(string label, Tool tool)
    {
        bool active = Selection.activeTransform == _preview.Anchor && Tools.current == tool;
        if (GUILayout.Toggle(active, label, EditorStyles.miniButton, GUILayout.Width(87f), GUILayout.Height(28f)) && !active)
        {
            SelectNode(_preview.Anchor);
            Tools.current = tool;
        }
    }

    private void DrawExactValues(AccessoryMountSlot slot)
    {
        Transform anchor = _preview.Anchor;
        EditorGUI.BeginChangeCheck();
        Vector3 position = EditorGUILayout.Vector3Field("位置", anchor.localPosition);
        Vector3 rotation = EditorGUILayout.Vector3Field("朝向", anchor.localEulerAngles);
        Vector3 scale = anchor.localScale;
        if (slot.Kind == AccessoryKind.Suspended)
        {
            scale = EditorGUILayout.Vector3Field("底座大小", scale);
        }
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(anchor, "精确调整安装位置");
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
        EditorGUILayout.SelectableLabel(slot.Id, EditorStyles.miniLabel, GUILayout.Height(18f));
    }

    private void DrawMaintenance(AccessoryMountSlot slot)
    {
        EditorGUILayout.LabelField("删除后，装备使用的这个位置会失效。可用 Ctrl+Z 撤销。", _hintStyle);
        if (GUILayout.Button("删除此安装位置", GUILayout.Width(135f)))
        {
            RemovePoint(slot.Id);
            GUIUtility.ExitGUI();
        }
        EditorGUILayout.Space(6f);
        if (GUILayout.Button("放弃所有位置调整", GUILayout.Width(150f)))
        {
            _drafts.Clear();
            _preview.ApplySavedSharedMount();
            CaptureDrafts();
        }
        EditorGUILayout.LabelField("只还原位置、角度与尺寸；已改的名称和列表保留。", _hintStyle);
        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("重建预览", GUILayout.Width(90f)))
        {
            BuildPreview();
            GUIUtility.ExitGUI();
        }
        if (GUILayout.Button("移除预览", GUILayout.Width(90f)))
        {
            RemovePreview();
            GUIUtility.ExitGUI();
        }
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawSaveControls()
    {
        EditorGUILayout.BeginVertical(_cardStyle);
        bool changed = HasUnsavedChanges();
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(changed ? "有未保存的修改" : "已保存到游戏配置", EditorStyles.boldLabel);
        GUILayout.FlexibleSpace();
        using (new EditorGUI.DisabledScope(!CanEditPreview()))
        {
            if (GUILayout.Button("保存到游戏全局配置", GUILayout.Width(170f), GUILayout.Height(30f)))
            {
                SaveSharedMount();
            }
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField("各角色、各枪械分别保存安装点；账户只记录装备选择与所用位置。", _hintStyle);
        EditorGUILayout.EndVertical();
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
        for (int i = 0; i < _drafts.Count; i++)
        {
            MountDraft draft = _drafts[i];
            AccessoryMountSlot slot = _settings.FindHostSlot(draft.Target, draft.HostId, draft.Id);
            if (_preview && _preview.Settings == _settings && slot != null && draft.Target == _preview.Target && draft.HostId == _preview.HostId)
            {
                if (_drafts[i].Presentation == GetMountPresentation(_preview.Presentation))
                {
                    continue;
                }
            }
            if (slot != null && !ArePointsEqual(_drafts[i].Point, slot.GetPoint(_drafts[i].Presentation)))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ArePointsEqual(AccessoryMountPoint first, AccessoryMountPoint second)
    {
        return first != null && second != null && first.Bone == second.Bone &&
            Vector3.Distance(first.Position, second.Position) < 0.00001f &&
            Quaternion.Angle(Quaternion.Euler(first.EulerAngles), Quaternion.Euler(second.EulerAngles)) < 0.01f &&
            Vector3.Distance(first.SocketScale, second.SocketScale) < 0.00001f &&
            Quaternion.Angle(Quaternion.Euler(first.CordExitEulerAngles), Quaternion.Euler(second.CordExitEulerAngles)) < 0.01f &&
            Mathf.Abs(first.CordLength - second.CordLength) < 0.000001f &&
            Mathf.Abs(first.CordWidth - second.CordWidth) < 0.000001f;
    }

    private int CountSlots(AccessoryTargets target)
    {
        int count = 0;
        foreach (AccessoryMountSlot slot in GetEditingSlots())
        {
            if (slot != null && slot.Target == target)
            {
                count++;
            }
        }
        return count;
    }

    private void SelectPoint(string id)
    {
        _selectedSlotId = id;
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
            WriteMetadata();
            SelectNode(_preview.Anchor);
        }
    }

    private void AddPoint(AccessoryKind kind)
    {
        if (!CanEditScene() || (!CanEditPreview() && !BuildPreview()))
        {
            return;
        }
        CaptureDrafts();
        Undo.RecordObject(_settings, "新增游戏全局安装点");
        string prefix = kind == AccessoryKind.Suspended ? "穿绳位置 " : "佩戴位置 ";
        int suffix = 1;
        bool exists = true;
        while (exists)
        {
            exists = false;
            foreach (AccessoryMountSlot current in GetEditingSlots())
            {
                if (current != null && current.Target == _target && current.DisplayName == prefix + suffix)
                {
                    exists = true;
                    suffix++;
                    break;
                }
            }
        }
        AccessoryMountSlot slot = _settings.AddHostSlot(_target, GetEditingHostId(), kind, prefix + suffix);
        EditorUtility.SetDirty(_settings);
        _preview.AddMountNode(slot);
        SelectPoint(slot.Id);
        _pointSearch = string.Empty;
    }

    private void RemovePoint(string id)
    {
        CaptureDrafts();
        Undo.RecordObject(_settings, "删除游戏全局安装点");
        _settings.RemoveHostSlot(_target, GetEditingHostId(), id);
        EditorUtility.SetDirty(_settings);
        _preview.RemoveMountNode(id);
        for (int i = _drafts.Count - 1; i >= 0; i--)
        {
            if (_drafts[i].Id == id && _drafts[i].Target == _target && _drafts[i].HostId == GetEditingHostId())
            {
                _drafts.RemoveAt(i);
            }
        }
        _selectedSlotId = _preview.SelectedSlotId;
        WriteMetadata();
    }
}
