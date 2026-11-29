using UnityEditor;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Timeline;

[CustomEditor(typeof(FirstPersonCameraEffectClip))]
public sealed class FirstPersonCameraEffectClipInspector : Editor
{
    private static readonly string[] CategoryNames =
        { "短冲击", "摆动/颤动", "瞟视", "自定义方向" };

    private SerializedProperty _effectType;
    private SerializedProperty _timing;
    private SerializedProperty _duration;
    private SerializedProperty _strength;
    private SerializedProperty _customPosition;
    private SerializedProperty _customRotation;
    private SerializedProperty _glanceEnter;
    private SerializedProperty _glanceHold;
    private SerializedProperty _glancePhase;
    private SerializedProperty _glanceEase;
    private SerializedProperty _customEase;
    private SerializedProperty _cycles;

    private void OnEnable()
    {
        _effectType = serializedObject.FindProperty("_effectType");
        _timing = serializedObject.FindProperty("_timing");
        _duration = serializedObject.FindProperty("_startEffectDuration");
        _strength = serializedObject.FindProperty("_strength");
        _customPosition = serializedObject.FindProperty("_customPosition");
        _customRotation = serializedObject.FindProperty("_customRotation");
        _glanceEnter = serializedObject.FindProperty("_glanceEnterPortion");
        _glanceHold = serializedObject.FindProperty("_glanceHoldPortion");
        _glancePhase = serializedObject.FindProperty("_glancePhase");
        _glanceEase = serializedObject.FindProperty("_glanceEase");
        _customEase = serializedObject.FindProperty("_customEase");
        _cycles = serializedObject.FindProperty("_cycles");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        FirstPersonCameraEffectType effect =
            (FirstPersonCameraEffectType)_effectType.enumValueIndex;
        int category = FirstPersonCameraEffectEditorCatalog.GetCategory(effect);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("第一人称镜头效果 · 临时实验", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "只在 TestTimeline 预览；不会直接改动正式枪械动作。", MessageType.None);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("效果类型", EditorStyles.boldLabel);
        int selectedCategory = GUILayout.Toolbar(category, CategoryNames);
        if (selectedCategory != category)
        {
            category = selectedCategory;
            _effectType.enumValueIndex = (int)
                FirstPersonCameraEffectEditorCatalog.GetTypes(category)[0];
        }
        FirstPersonCameraEffectType[] types =
            FirstPersonCameraEffectEditorCatalog.GetTypes(category);
        string[] names = new string[types.Length];
        int selected = 0;
        for (int i = 0; i < types.Length; i++)
        {
            names[i] = FirstPersonCameraEffectEditorCatalog.GetName(types[i]);
            if ((int)types[i] == _effectType.enumValueIndex)
            {
                selected = i;
            }
        }
        selected = EditorGUILayout.Popup("具体效果", selected, names);
        _effectType.enumValueIndex = (int)types[selected];
        effect = types[selected];
        EditorGUILayout.HelpBox(
            FirstPersonCameraEffectEditorCatalog.GetDescription(effect),
            MessageType.None);
        EditorGUILayout.EndVertical();

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("时间与幅度", EditorStyles.boldLabel);
        FirstPersonCameraEffectTiming previousTiming =
            (FirstPersonCameraEffectTiming)_timing.enumValueIndex;
        EditorGUILayout.PropertyField(_timing, new GUIContent("生效方式"));
        if (_timing.enumValueIndex == (int)FirstPersonCameraEffectTiming.AtClipStart)
        {
            EditorGUILayout.PropertyField(_duration, new GUIContent("效果持续时间（秒）"));
            EditorGUILayout.LabelField("Timeline 片段只决定触发起点。", EditorStyles.miniLabel);
        }
        else
        {
            EditorGUILayout.LabelField("效果会铺满 Timeline 片段的实际长度。", EditorStyles.miniLabel);
        }
        EditorGUILayout.PropertyField(_strength, new GUIContent("强度倍数"));
        EditorGUILayout.EndVertical();

        if (category == 3)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("自定义方向", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_customPosition,
                new GUIContent("位移 X / Y / Z（米）", "相机自身的右 / 上 / 前方向"));
            EditorGUILayout.PropertyField(_customRotation,
                new GUIContent("旋转 X / Y / Z（度）", "俯仰 / 水平转向 / 侧倾"));
            EditorGUILayout.EndVertical();
        }

        if (category == 2 || effect == FirstPersonCameraEffectType.CustomGlance)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("瞟视节奏", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.PropertyField(_glancePhase, new GUIContent("片段阶段"));
            if (EditorGUI.EndChangeCheck() &&
                _glancePhase.enumValueIndex != (int)FirstPersonCameraGlancePhase.RoundTrip &&
                previousTiming == FirstPersonCameraEffectTiming.AtClipStart)
            {
                _timing.enumValueIndex = (int)FirstPersonCameraEffectTiming.FillClip;
            }
            bool roundTrip = _glancePhase.enumValueIndex ==
                (int)FirstPersonCameraGlancePhase.RoundTrip;
            bool hold = _glancePhase.enumValueIndex ==
                (int)FirstPersonCameraGlancePhase.Hold;
            if (roundTrip)
            {
                EditorGUILayout.PropertyField(_glanceEnter, new GUIContent("进入时间比例"));
                EditorGUILayout.PropertyField(_glanceHold, new GUIContent("停留时间比例"));
            }
            if (!hold)
            {
                EditorGUILayout.PropertyField(_glanceEase,
                    new GUIContent(roundTrip ? "进出速度" : "本段速度"));
                DrawEaseCurve();
            }
            if (!roundTrip)
            {
                EditorGUILayout.HelpBox(
                    "后续移出从前段当前位置过渡到本段目标偏移；归位回到原点。" +
                    "重叠片段按 Timeline 混合曲线过渡，空档保持位置。",
                    MessageType.None);
            }
            EditorGUILayout.EndVertical();
        }
        else if (category == 1)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("摆动节奏", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(_cycles, new GUIContent("周期次数"));
            EditorGUILayout.EndVertical();
        }

        bool changed = serializedObject.ApplyModifiedProperties();
        if (changed)
        {
            TimelineEditor.Refresh(RefreshReason.ContentsModified);
            SceneView.RepaintAll();
        }
        DrawPreview();
    }

    private void DrawEaseCurve()
    {
        FirstPersonCameraEffectEase ease =
            (FirstPersonCameraEffectEase)_glanceEase.enumValueIndex;
        AnimationCurve displayedCurve = ease == FirstPersonCameraEffectEase.Custom
            ? _customEase.animationCurveValue
            : CreatePresetCurve(ease);

        EditorGUILayout.LabelField("进度曲线（横轴为时间，纵轴为移动进度）",
            EditorStyles.miniLabel);
        EditorGUI.BeginChangeCheck();
        AnimationCurve editedCurve = EditorGUILayout.CurveField(displayedCurve,
            new Color(0.35f, 0.75f, 1f), new Rect(0f, 0f, 1f, 1f),
            GUILayout.Height(62f));
        if (EditorGUI.EndChangeCheck())
        {
            _customEase.animationCurveValue = editedCurve;
            _glanceEase.enumValueIndex = (int)FirstPersonCameraEffectEase.Custom;
        }
        EditorGUILayout.LabelField("直接编辑曲线会自动切换为“自定义曲线”。",
            EditorStyles.miniLabel);
    }

    private static AnimationCurve CreatePresetCurve(FirstPersonCameraEffectEase ease)
    {
        switch (ease)
        {
            case FirstPersonCameraEffectEase.EaseIn:
                return new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f),
                    new Keyframe(1f, 1f, 2f, 2f));
            case FirstPersonCameraEffectEase.EaseOut:
                return new AnimationCurve(new Keyframe(0f, 0f, 2f, 2f),
                    new Keyframe(1f, 1f, 0f, 0f));
            case FirstPersonCameraEffectEase.EaseInOut:
                return AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
            default:
                return AnimationCurve.Linear(0f, 0f, 1f, 1f);
        }
    }

    private void DrawPreview()
    {
        FirstPersonCameraEffectClip effect = (FirstPersonCameraEffectClip)target;
        TimelineClip selected = TimelineEditor.selectedClip;
        double clipDuration = selected != null && selected.asset == target
            ? selected.duration : 1d;
        float duration = _timing.enumValueIndex == (int)FirstPersonCameraEffectTiming.FillClip
            ? (float)clipDuration : _duration.floatValue;
        if (duration <= 0f)
        {
            return;
        }

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("效果波形预览", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("蓝线：位移   黄线：旋转", EditorStyles.miniLabel);
        Rect rect = GUILayoutUtility.GetRect(20f, 76f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, new Color(0.10f, 0.12f, 0.15f, 1f));
        Vector3[] movement = new Vector3[49];
        Vector3[] rotation = new Vector3[49];
        float maxPosition = 0.0001f;
        float maxRotation = 0.0001f;
        for (int i = 0; i < movement.Length; i++)
        {
            float time = duration * i / (movement.Length - 1);
            effect.Evaluate(time, clipDuration, out Vector3 position, out Vector3 angles);
            movement[i] = position;
            rotation[i] = angles;
            maxPosition = Mathf.Max(maxPosition, position.magnitude);
            maxRotation = Mathf.Max(maxRotation, angles.magnitude);
        }
        Vector3[] positionPoints = new Vector3[movement.Length];
        Vector3[] rotationPoints = new Vector3[rotation.Length];
        for (int i = 0; i < movement.Length; i++)
        {
            float x = rect.x + 5f + (rect.width - 10f) * i / (movement.Length - 1);
            positionPoints[i] = new Vector3(x,
                rect.yMax - 5f - movement[i].magnitude / maxPosition * (rect.height - 10f));
            rotationPoints[i] = new Vector3(x,
                rect.yMax - 5f - rotation[i].magnitude / maxRotation * (rect.height - 10f));
        }
        Handles.BeginGUI();
        Handles.color = new Color(0.35f, 0.75f, 1f);
        Handles.DrawAAPolyLine(2f, positionPoints);
        Handles.color = new Color(1f, 0.78f, 0.30f);
        Handles.DrawAAPolyLine(2f, rotationPoints);
        Handles.color = Color.white;
        Handles.EndGUI();
        EditorGUILayout.LabelField("预览按各自峰值归一化；实际幅度由效果和强度决定。",
            EditorStyles.miniLabel);
        EditorGUILayout.EndVertical();
    }
}

[CustomTimelineEditor(typeof(FirstPersonCameraEffectClip))]
public sealed class FirstPersonCameraEffectTimelineClipEditor : ClipEditor
{
    public override void OnCreate(TimelineClip clip, TrackAsset track, TimelineClip clonedFrom)
    {
        if (clonedFrom == null)
        {
            RenameClip(clip);
        }
    }

    public override void OnClipChanged(TimelineClip clip)
    {
        if (clip.displayName == nameof(FirstPersonCameraEffectClip) ||
            clip.displayName.StartsWith("镜头·", System.StringComparison.Ordinal))
        {
            RenameClip(clip);
        }
    }

    public override ClipDrawOptions GetClipOptions(TimelineClip clip)
    {
        ClipDrawOptions options = base.GetClipOptions(clip);
        FirstPersonCameraEffectClip effect = clip.asset as FirstPersonCameraEffectClip;
        if (!effect)
        {
            return options;
        }
        int category = FirstPersonCameraEffectEditorCatalog.GetCategory(effect.EffectType);
        options.highlightColor = category == 0 ? new Color(1f, 0.55f, 0.33f) :
            category == 1 ? new Color(0.58f, 0.76f, 1f) :
            category == 2 ? new Color(0.48f, 0.86f, 0.66f) :
            new Color(0.89f, 0.65f, 1f);
        options.tooltip = FirstPersonCameraEffectEditorCatalog.GetName(effect.EffectType) +
            FirstPersonCameraEffectEditorCatalog.GetPhaseSuffix(effect) +
            "\n" + FirstPersonCameraEffectEditorCatalog.GetDescription(effect.EffectType);
        return options;
    }

    private static void RenameClip(TimelineClip clip)
    {
        FirstPersonCameraEffectClip effect = clip.asset as FirstPersonCameraEffectClip;
        if (effect)
        {
            clip.displayName = "镜头·" +
                FirstPersonCameraEffectEditorCatalog.GetName(effect.EffectType) +
                FirstPersonCameraEffectEditorCatalog.GetPhaseSuffix(effect);
        }
    }
}

internal static class FirstPersonCameraEffectEditorCatalog
{
    public static string GetPhaseSuffix(FirstPersonCameraEffectClip effect)
    {
        int category = GetCategory(effect.EffectType);
        if (category != 2 && effect.EffectType != FirstPersonCameraEffectType.CustomGlance)
        {
            return string.Empty;
        }
        switch (effect.GlancePhase)
        {
            case FirstPersonCameraGlancePhase.MoveOut: return "·移出";
            case FirstPersonCameraGlancePhase.Hold: return "·停留";
            case FirstPersonCameraGlancePhase.Return: return "·归位";
            default: return string.Empty;
        }
    }

    private static readonly FirstPersonCameraEffectType[][] Types =
    {
        new[] { FirstPersonCameraEffectType.PunchUp,
            FirstPersonCameraEffectType.PunchDown,
            FirstPersonCameraEffectType.PunchLeft,
            FirstPersonCameraEffectType.PunchRight,
            FirstPersonCameraEffectType.PunchForward,
            FirstPersonCameraEffectType.PunchBack,
            FirstPersonCameraEffectType.RollLeft,
            FirstPersonCameraEffectType.RollRight,
            FirstPersonCameraEffectType.DiagonalLeft,
            FirstPersonCameraEffectType.DiagonalRight,
            FirstPersonCameraEffectType.DoublePunch },
        new[] { FirstPersonCameraEffectType.HorizontalSway,
            FirstPersonCameraEffectType.VerticalSway,
            FirstPersonCameraEffectType.LightTremor,
            FirstPersonCameraEffectType.HeavyTremor,
            FirstPersonCameraEffectType.AlternatingSway,
            FirstPersonCameraEffectType.BreathingSway },
        new[] { FirstPersonCameraEffectType.GlanceLeft,
            FirstPersonCameraEffectType.GlanceRight,
            FirstPersonCameraEffectType.GlanceUp,
            FirstPersonCameraEffectType.GlanceDown,
            FirstPersonCameraEffectType.GlanceUpperLeft,
            FirstPersonCameraEffectType.GlanceUpperRight,
            FirstPersonCameraEffectType.GlanceLowerLeft,
            FirstPersonCameraEffectType.GlanceLowerRight,
            FirstPersonCameraEffectType.GlanceForward,
            FirstPersonCameraEffectType.GlanceBackward },
        new[] { FirstPersonCameraEffectType.CustomGlance,
            FirstPersonCameraEffectType.CustomPunch }
    };

    public static FirstPersonCameraEffectType[] GetTypes(int category)
    {
        return Types[Mathf.Clamp(category, 0, Types.Length - 1)];
    }

    public static int GetCategory(FirstPersonCameraEffectType effect)
    {
        for (int category = 0; category < Types.Length; category++)
        {
            foreach (FirstPersonCameraEffectType item in Types[category])
            {
                if (item == effect)
                {
                    return category;
                }
            }
        }
        return 0;
    }

    public static string GetName(FirstPersonCameraEffectType effect)
    {
        switch (effect)
        {
            case FirstPersonCameraEffectType.PunchUp: return "向上短冲击";
            case FirstPersonCameraEffectType.PunchDown: return "向下短冲击";
            case FirstPersonCameraEffectType.PunchLeft: return "向左短冲击";
            case FirstPersonCameraEffectType.PunchRight: return "向右短冲击";
            case FirstPersonCameraEffectType.PunchForward: return "向前短冲击";
            case FirstPersonCameraEffectType.PunchBack: return "向后短冲击";
            case FirstPersonCameraEffectType.RollLeft: return "左倾短冲击";
            case FirstPersonCameraEffectType.RollRight: return "右倾短冲击";
            case FirstPersonCameraEffectType.DiagonalLeft: return "左下斜冲击";
            case FirstPersonCameraEffectType.DiagonalRight: return "右下斜冲击";
            case FirstPersonCameraEffectType.DoublePunch: return "双拍冲击";
            case FirstPersonCameraEffectType.HorizontalSway: return "水平摆动";
            case FirstPersonCameraEffectType.VerticalSway: return "垂直摆动";
            case FirstPersonCameraEffectType.LightTremor: return "轻微颤动";
            case FirstPersonCameraEffectType.HeavyTremor: return "沉重颤动";
            case FirstPersonCameraEffectType.AlternatingSway: return "左右交替晃动";
            case FirstPersonCameraEffectType.BreathingSway: return "轻微呼吸起伏";
            case FirstPersonCameraEffectType.GlanceLeft: return "向左瞟视";
            case FirstPersonCameraEffectType.GlanceRight: return "向右瞟视";
            case FirstPersonCameraEffectType.GlanceUp: return "向上瞟视";
            case FirstPersonCameraEffectType.GlanceDown: return "向下瞟视";
            case FirstPersonCameraEffectType.GlanceUpperLeft: return "左上瞟视";
            case FirstPersonCameraEffectType.GlanceUpperRight: return "右上瞟视";
            case FirstPersonCameraEffectType.GlanceLowerLeft: return "左下瞟视";
            case FirstPersonCameraEffectType.GlanceLowerRight: return "右下瞟视";
            case FirstPersonCameraEffectType.GlanceForward: return "向前探视";
            case FirstPersonCameraEffectType.GlanceBackward: return "向后缩视";
            case FirstPersonCameraEffectType.CustomGlance: return "自定义瞟视";
            case FirstPersonCameraEffectType.CustomPunch: return "自定义冲击";
            default: return "未知效果";
        }
    }

    public static string GetDescription(FirstPersonCameraEffectType effect)
    {
        int category = GetCategory(effect);
        if (category == 0)
        {
            return "短促顶出、轻微反冲并回正；适合换弹卡点和拉栓瞬间。";
        }
        if (category == 1)
        {
            return "按周期连续变化；适合手部操作期间的轻晃，不适合单次撞击。";
        }
        if (category == 2)
        {
            return "朝指定方向瞟视；可选完整往返，或拆成独立的移出、停留、归位片段。";
        }
        return effect == FirstPersonCameraEffectType.CustomGlance
            ? "自行填写相机位移和俯仰/水平/侧倾角度，可拆分移出与归位。"
            : "自行填写相机位移和俯仰/水平/侧倾角度，使用短冲击节奏。";
    }
}
