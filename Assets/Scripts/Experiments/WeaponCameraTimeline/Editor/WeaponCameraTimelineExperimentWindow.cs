using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.Timeline;

public sealed class WeaponCameraTimelineExperimentWindow : EditorWindow
{
    private const string TimelineFolder = "Assets/Timelines/WeaponCameraExperiment";
    private const string ScenePath = "Assets/Scenes/TestTimeline.unity";
    private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
    private const string PreviewRootName = "第一人称枪械镜头实验_切换预览时会重建";
    private const string SignalPath = TimelineFolder + "/弹药提交标记_仅作定位.asset";
    private const string ArmReloadSlot = "A_FP_AKX_Reload_Tac";
    private const string ArmEmptyReloadSlot = "A_FP_AKX_Reload_Empty";
    private static readonly WeaponActionType[] PreviewActions =
        { WeaponActionType.Reload, WeaponActionType.EmptyReload, WeaponActionType.Inspect };
    private static readonly string[] PreviewActionNames =
        { "普通换弹", "空仓换弹", "检视" };

    private readonly List<WeaponDefinitionSO> _weapons = new List<WeaponDefinitionSO>();
    private int _weaponIndex;
    private WeaponActionType _actionType = WeaponActionType.Reload;

    [MenuItem("GunDemo/临时实验/第一人称枪械镜头时间轴")]
    private static void OpenWindow()
    {
        GetWindow<WeaponCameraTimelineExperimentWindow>("枪械镜头时间轴");
    }

    [MenuItem("GunDemo/临时实验/生成枪械镜头时间轴并打开 AK 预览")]
    public static void BuildAndOpenDefault()
    {
        WeaponCameraTimelineExperimentWindow window =
            GetWindow<WeaponCameraTimelineExperimentWindow>("枪械镜头时间轴");
        window.RefreshWeapons();
        window.BuildAll();
        for (int i = 0; i < window._weapons.Count; i++)
        {
            if (window._weapons[i].Basic.WeaponId != "ak")
            {
                continue;
            }
            window._weaponIndex = i;
            break;
        }
        window._actionType = WeaponActionType.Reload;
        window.OpenSelected();
    }

    [MenuItem("GunDemo/临时实验/仅补建缺失的枪械镜头时间轴")]
    public static void BuildMissingOnly()
    {
        WeaponCameraTimelineExperimentWindow window =
            GetWindow<WeaponCameraTimelineExperimentWindow>("枪械镜头时间轴");
        window.RefreshWeapons();
        window.BuildAll();
    }

    private void OnEnable()
    {
        titleContent = new GUIContent("枪械镜头时间轴");
        minSize = new Vector2(390f, 330f);
        RefreshWeapons();
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("第一人称枪械镜头 · 临时实验", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "只在 TestTimeline 校准。切换预览会重建实验层级，但不会覆盖你已编辑的 Timeline 片段。",
            MessageType.None);
        if (_weapons.Count == 0)
        {
            EditorGUILayout.HelpBox("未找到可用枪械数据。", MessageType.Warning);
            if (GUILayout.Button("重新扫描枪械"))
            {
                RefreshWeapons();
            }
            return;
        }

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("选择预览", EditorStyles.boldLabel);
        string[] names = new string[_weapons.Count];
        for (int i = 0; i < _weapons.Count; i++)
        {
            names[i] = _weapons[i].Basic.WeaponName;
        }
        _weaponIndex = EditorGUILayout.Popup("枪械", Mathf.Clamp(_weaponIndex,
            0, _weapons.Count - 1), names);
        int actionIndex = Array.IndexOf(PreviewActions, _actionType);
        actionIndex = GUILayout.Toolbar(Mathf.Max(0, actionIndex), PreviewActionNames);
        _actionType = PreviewActions[actionIndex];
        EditorGUILayout.EndVertical();

        WeaponDefinitionSO selectedWeapon = _weapons[_weaponIndex];
        TimelineAsset selectedTimeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(
            GetTimelinePath(selectedWeapon, _actionType));
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("当前动作资源", EditorStyles.boldLabel);
        if (selectedTimeline)
        {
            int effectCount = 0;
            foreach (TrackAsset track in selectedTimeline.GetOutputTracks())
            {
                if (!(track is FirstPersonCameraEffectTrack))
                {
                    continue;
                }
                foreach (TimelineClip clip in track.GetClips())
                {
                    effectCount++;
                }
            }
            EditorGUILayout.LabelField(selectedTimeline.name);
            EditorGUILayout.LabelField($"镜头片段：{effectCount} 个", EditorStyles.miniBoldLabel);
        }
        else
        {
            EditorGUILayout.HelpBox("这个动作尚无可预览的动画 Timeline。", MessageType.Warning);
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("打开选中动作", GUILayout.Height(30f)))
        {
            OpenSelected();
        }
        using (new EditorGUI.DisabledScope(!selectedTimeline))
        {
            if (GUILayout.Button("定位资源", GUILayout.Height(30f)))
            {
                EditorGUIUtility.PingObject(selectedTimeline);
            }
        }
        EditorGUILayout.EndHorizontal();
        if (GUILayout.Button("补建缺失的动作资源"))
        {
            BuildAll();
        }
        EditorGUILayout.HelpBox(
            "在镜头效果轨右键添加「第一人称镜头效果片段」，选中片段后在检视面板里按类别调节。弹药标记只定位时间，不触发玩法逻辑。",
            MessageType.None);
    }

    private void RefreshWeapons()
    {
        _weapons.Clear();
        string[] guids = AssetDatabase.FindAssets("t:WeaponDefinitionSO",
            new[] { "Assets/SO/Weapons/Data" });
        for (int i = 0; i < guids.Length; i++)
        {
            WeaponDefinitionSO weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinitionSO>(
                AssetDatabase.GUIDToAssetPath(guids[i]));
            if (weapon && !string.IsNullOrEmpty(
                weapon.Resources.FirstPersonPrefabResourceId))
            {
                _weapons.Add(weapon);
            }
        }
        _weapons.Sort((a, b) => string.Compare(a.Basic.WeaponId,
            b.Basic.WeaponId, StringComparison.Ordinal));
        _weaponIndex = Mathf.Clamp(_weaponIndex, 0, Mathf.Max(0, _weapons.Count - 1));
    }

    private void BuildAll()
    {
        EnsureFolder("Assets/Timelines");
        EnsureFolder(TimelineFolder);
        SignalAsset signal = AssetDatabase.LoadAssetAtPath<SignalAsset>(SignalPath);
        if (!signal)
        {
            signal = CreateInstance<SignalAsset>();
            signal.name = "弹药提交标记_仅作定位";
            AssetDatabase.CreateAsset(signal, SignalPath);
        }

        int created = 0;
        for (int i = 0; i < _weapons.Count; i++)
        {
            WeaponDefinitionSO weapon = _weapons[i];
            WeaponActionSetSO actions = LoadAddressable<WeaponActionSetSO>(
                weapon.ActionSetResourceId);
            AnimatorOverrideController controller = LoadAddressable<AnimatorOverrideController>(
                weapon.Animation.CharacterAnimatorControllerResourceId);
            GameObject weaponPrefab = LoadAddressable<GameObject>(
                weapon.Resources.FirstPersonPrefabResourceId);
            if (!actions || !controller || !weaponPrefab)
            {
                Debug.LogWarning($"[镜头实验] {weapon.name} 缺少动作、手臂控制器或第一人称枪械 Prefab，已跳过。", weapon);
                continue;
            }

            if (weapon.Ammo.ReloadStyle == WeaponReloadStyle.PerRound)
            {
                if (BuildPerRoundTimeline(weapon, actions, controller,
                    weaponPrefab, signal))
                {
                    created++;
                }
            }
            else if (BuildSingleTimeline(weapon, actions.Reload, controller,
                weaponPrefab, signal))
            {
                created++;
            }
            if (BuildSingleTimeline(weapon, actions.EmptyReload, controller,
                weaponPrefab, signal))
            {
                created++;
            }
            if (weapon.Animation.CanInspect && BuildSingleTimeline(weapon,
                actions.Inspect, controller, weaponPrefab, signal))
            {
                created++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"[镜头实验] 新建 {created} 个动作 Timeline；已有资产保持原样。目录：{TimelineFolder}");
    }

    private static bool BuildSingleTimeline(WeaponDefinitionSO weapon,
        WeaponActionDefinition action, AnimatorOverrideController controller,
        GameObject weaponPrefab, SignalAsset signal)
    {
        if (action == null ||
            (!action.Enabled && action.ActionType != WeaponActionType.EmptyReload))
        {
            return false;
        }
        string path = GetTimelinePath(weapon, action.ActionType);
        if (AssetDatabase.LoadAssetAtPath<TimelineAsset>(path))
        {
            return false;
        }

        AnimationClip armClip = FindArmClip(controller, action.ActionType,
            weapon.Basic.WeaponId);
        if (!armClip)
        {
            Debug.LogWarning($"[镜头实验] {weapon.name} 的 {action.ActionType} 没有专属第一人称手臂动画，未用 AK 动画冒充。", weapon);
            return false;
        }
        AnimationClip weaponClip = FindWeaponClip(weaponPrefab, action.ActionType);
        TimelineAsset timeline = CreateInstance<TimelineAsset>();
        timeline.name = weapon.Basic.WeaponName + "_" + action.ActionType +
            (action.Enabled ? string.Empty : "_当前玩法未启用");
        AssetDatabase.CreateAsset(timeline, path);
        AnimationTrack arms = timeline.CreateTrack<AnimationTrack>(null,
            "01_第一人称手臂动画");
        AnimationTrack gun = timeline.CreateTrack<AnimationTrack>(null,
            "02_第一人称枪械动画");
        AddAnimationClip(arms, armClip, 0d);
        if (weaponClip)
        {
            AddAnimationClip(gun, weaponClip, 0d);
        }
        timeline.CreateTrack<FirstPersonCameraEffectTrack>(null,
            "03_镜头效果_在此添加片段");
        SignalTrack signalTrack = timeline.CreateTrack<SignalTrack>(null,
            "04_弹药提交Signal_拖动标记");
        AddMarker(signalTrack, signal, action, armClip.length, 0d);
        EditorUtility.SetDirty(timeline);
        return true;
    }

    private static bool BuildPerRoundTimeline(WeaponDefinitionSO weapon,
        WeaponActionSetSO actions, AnimatorOverrideController controller,
        GameObject weaponPrefab, SignalAsset signal)
    {
        string path = GetTimelinePath(weapon, WeaponActionType.Reload);
        if (AssetDatabase.LoadAssetAtPath<TimelineAsset>(path))
        {
            return false;
        }
        AnimationClip start = FindArmClip(controller,
            WeaponActionType.PerRoundStart, weapon.Basic.WeaponId);
        AnimationClip insert = FindArmClip(controller,
            WeaponActionType.PerRoundInsert, weapon.Basic.WeaponId);
        AnimationClip end = FindArmClip(controller,
            WeaponActionType.PerRoundEnd, weapon.Basic.WeaponId);
        if (!start || !insert || !end)
        {
            Debug.LogWarning($"[镜头实验] {weapon.name} 的逐发装填缺少 Start/Loop/End 动画，已跳过。", weapon);
            return false;
        }

        TimelineAsset timeline = CreateInstance<TimelineAsset>();
        timeline.name = weapon.Basic.WeaponName + "_逐发装填示例";
        AssetDatabase.CreateAsset(timeline, path);
        AnimationTrack arms = timeline.CreateTrack<AnimationTrack>(null,
            "01_第一人称手臂动画");
        AnimationTrack gun = timeline.CreateTrack<AnimationTrack>(null,
            "02_第一人称枪械动画");
        AddAnimationClip(arms, start, 0d);
        AddAnimationClip(arms, insert, start.length);
        AddAnimationClip(arms, end, start.length + insert.length);
        AnimationClip gunStart = FindWeaponClip(weaponPrefab,
            WeaponActionType.PerRoundStart);
        AnimationClip gunInsert = FindWeaponClip(weaponPrefab,
            WeaponActionType.PerRoundInsert);
        AnimationClip gunEnd = FindWeaponClip(weaponPrefab,
            WeaponActionType.PerRoundEnd);
        if (gunStart) AddAnimationClip(gun, gunStart, 0d);
        if (gunInsert) AddAnimationClip(gun, gunInsert, start.length);
        if (gunEnd) AddAnimationClip(gun, gunEnd, start.length + insert.length);
        timeline.CreateTrack<FirstPersonCameraEffectTrack>(null,
            "03_镜头效果_在此添加片段");
        SignalTrack signalTrack = timeline.CreateTrack<SignalTrack>(null,
            "04_每发入仓Signal_拖动标记");
        AddMarker(signalTrack, signal, actions.PerRoundInsert,
            insert.length, start.length);
        EditorUtility.SetDirty(timeline);
        return true;
    }

    private static void AddAnimationClip(AnimationTrack track,
        AnimationClip clip, double start)
    {
        TimelineClip timelineClip = track.CreateClip(clip);
        timelineClip.start = start;
        timelineClip.duration = clip.length;
        timelineClip.displayName = clip.name;
    }

    private static void AddMarker(SignalTrack track, SignalAsset signal,
        WeaponActionDefinition action, double clipDuration, double start)
    {
        if (action == null)
        {
            return;
        }
        IReadOnlyList<WeaponActionMarkerData> markers = action.Markers;
        for (int i = 0; i < markers.Count; i++)
        {
            if (markers[i].MarkerType != WeaponActionMarkerType.AmmoCommit &&
                markers[i].MarkerType != WeaponActionMarkerType.InsertRound)
            {
                continue;
            }
            SignalEmitter emitter = track.CreateMarker<SignalEmitter>(
                start + clipDuration * markers[i].Progress);
            emitter.asset = signal;
            emitter.emitOnce = false;
        }
    }

    private void OpenSelected()
    {
        WeaponDefinitionSO weapon = _weapons[_weaponIndex];
        if (_actionType != WeaponActionType.Reload &&
            _actionType != WeaponActionType.EmptyReload &&
            _actionType != WeaponActionType.Inspect)
        {
            EditorUtility.DisplayDialog("请选择动作", "预览动作仅支持换弹、空仓换弹和检视。", "确定");
            return;
        }
        string timelinePath = GetTimelinePath(weapon, _actionType);
        TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(
            timelinePath);
        if (!timeline)
        {
            EditorUtility.DisplayDialog("缺少 Timeline", "先建立全部动作 Timeline；未配置动画的动作不会生成。", "确定");
            return;
        }
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.isDirty || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("当前场景未保存", "请先自行保存或放弃当前场景改动；工具不会替你保存。", "确定");
            return;
        }
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            return;
        }
        // 切换 Scene 时编辑器可能重载资产；此处必须重新获取 Timeline 引用。
        timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(timelinePath);
        if (!timeline)
        {
            Debug.LogError($"[镜头实验] 打开场景后无法重新加载 {timelinePath}。", weapon);
            return;
        }
        BuildPreviewRig(scene, weapon, timeline);
    }

    private static void BuildPreviewRig(Scene scene, WeaponDefinitionSO weapon,
        TimelineAsset timeline)
    {
        GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        GameObject weaponPrefab = LoadAddressable<GameObject>(
            weapon.Resources.FirstPersonPrefabResourceId);
        RuntimeAnimatorController controller = LoadAddressable<RuntimeAnimatorController>(
            weapon.Animation.CharacterAnimatorControllerResourceId);
        PlayerAnimationView sourceView = playerPrefab
            ? playerPrefab.GetComponentInChildren<PlayerAnimationView>(true)
            : null;
        if (!sourceView || !weaponPrefab || !controller)
        {
            Debug.LogError($"[镜头实验] {weapon.name} 无法建立预览：手臂、枪械或控制器缺失。", weapon);
            return;
        }
        GameObject previous = null;
        GameObject mainCamera = null;
        foreach (GameObject gameObject in scene.GetRootGameObjects())
        {
            if (gameObject.name == PreviewRootName)
            {
                previous = gameObject;
            }
            if (gameObject.name == "Main Camera")
            {
                mainCamera = gameObject;
            }
        }
        if (previous)
        {
            Undo.DestroyObjectImmediate(previous);
        }
        GameObject root = new GameObject(PreviewRootName);
        Undo.RegisterCreatedObjectUndo(root, "建立枪械镜头预览");
        if (mainCamera)
        {
            root.transform.SetPositionAndRotation(mainCamera.transform.position,
                mainCamera.transform.rotation);
        }

        Transform motion = new GameObject("镜头叠加节点_绑定镜头效果轨").transform;
        motion.SetParent(root.transform, false);
        motion.gameObject.AddComponent<FirstPersonCameraEffectOrigin>()
            .CaptureCurrentPose();
        GameObject cameraObject = new GameObject("第一人称预览相机");
        cameraObject.transform.SetParent(motion, false);
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.fieldOfView = 60f;
        camera.nearClipPlane = 0.01f;
        camera.depth = mainCamera && mainCamera.TryGetComponent(out Camera oldCamera)
            ? oldCamera.depth + 10f : 10f;

        GameObject armsObject = Instantiate(sourceView.gameObject,
            root.transform, false);
        armsObject.name = "第一人称手臂_" + weapon.Basic.WeaponName;
        PlayerAnimationView view = armsObject.GetComponent<PlayerAnimationView>();
        Transform weaponRoot = view ? view.WeaponRoot : null;
        if (!weaponRoot)
        {
            Undo.DestroyObjectImmediate(root);
            Debug.LogError("[镜头实验] Player 第一人称武器挂点缺失。");
            return;
        }
        for (int i = weaponRoot.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(weaponRoot.GetChild(i).gameObject);
        }
        // 正式第一人称由 Kinemation Job 在动画后应用这份旋转；
        // 临时 Timeline 不运行该 Job，需在不受手臂动画驱动的挂点上补齐。
        weaponRoot.localRotation = weapon.Ik.WeaponRotationOffset;
        MonoBehaviour[] behaviours = armsObject.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = behaviours.Length - 1; i >= 0; i--)
        {
            if (behaviours[i]) DestroyImmediate(behaviours[i]);
        }
        GameObject weaponObject = Instantiate(weaponPrefab, weaponRoot, false);
        weaponObject.name = weapon.Basic.WeaponName + "_第一人称枪械";
        MonoBehaviour[] weaponBehaviours = weaponObject.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = weaponBehaviours.Length - 1; i >= 0; i--)
        {
            if (weaponBehaviours[i]) DestroyImmediate(weaponBehaviours[i]);
        }

        Animator armsAnimator = armsObject.GetComponentInChildren<Animator>(true);
        Animator weaponAnimator = weaponObject.GetComponentInChildren<Animator>(true);
        if (!armsAnimator || !weaponAnimator)
        {
            Undo.DestroyObjectImmediate(root);
            Debug.LogError($"[镜头实验] {weapon.name} 缺少手臂或枪械 Animator。", weapon);
            return;
        }
        armsAnimator.runtimeAnimatorController = controller;
        armsAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        weaponAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        foreach (Renderer renderer in armsObject.GetComponentsInChildren<Renderer>(true))
        {
            renderer.forceRenderingOff = false;
        }
        foreach (Renderer renderer in weaponObject.GetComponentsInChildren<Renderer>(true))
        {
            renderer.forceRenderingOff = false;
        }

        PlayableDirector director = root.AddComponent<PlayableDirector>();
        motion.GetComponent<FirstPersonCameraEffectOrigin>().BindDirector(director);
        director.playableAsset = timeline;
        director.playOnAwake = false;
        director.timeUpdateMode = DirectorUpdateMode.GameTime;
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is FirstPersonCameraEffectTrack)
            {
                director.SetGenericBinding(track, motion);
            }
            else if (track is AnimationTrack)
            {
                director.SetGenericBinding(track,
                    track.name.StartsWith("01_", StringComparison.Ordinal)
                        ? armsAnimator : weaponAnimator);
            }
        }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root;
        EditorGUIUtility.PingObject(timeline);
        Debug.Log($"[镜头实验] 已在 TestTimeline 建立 {weapon.Basic.WeaponName} / {timeline.name} 预览。镜头轨为空，Signal 可拖动；Timeline 资产可直接调整。", root);
    }

    private static AnimationClip FindArmClip(AnimatorOverrideController controller,
        WeaponActionType actionType, string weaponId)
    {
        string slot = GetArmSlot(actionType);
        if (string.IsNullOrEmpty(slot))
        {
            return null;
        }
        List<KeyValuePair<AnimationClip, AnimationClip>> overrides =
            new List<KeyValuePair<AnimationClip, AnimationClip>>();
        controller.GetOverrides(overrides);
        for (int i = 0; i < overrides.Count; i++)
        {
            if (!overrides[i].Key || overrides[i].Key.name != slot)
            {
                continue;
            }
            if (overrides[i].Value)
            {
                return overrides[i].Value;
            }
            return weaponId == "ak" &&
                (actionType == WeaponActionType.Reload ||
                 actionType == WeaponActionType.EmptyReload)
                ? overrides[i].Key : null;
        }
        return null;
    }

    private static AnimationClip FindWeaponClip(GameObject weaponPrefab,
        WeaponActionType actionType)
    {
        Animator animator = weaponPrefab.GetComponentInChildren<Animator>(true);
        AnimatorOverrideController controller = animator
            ? animator.runtimeAnimatorController as AnimatorOverrideController
            : null;
        if (!controller)
        {
            return null;
        }
        string slot = WeaponActionStateContract.GetStateName(actionType);
        List<KeyValuePair<AnimationClip, AnimationClip>> overrides =
            new List<KeyValuePair<AnimationClip, AnimationClip>>();
        controller.GetOverrides(overrides);
        for (int i = 0; i < overrides.Count; i++)
        {
            if (overrides[i].Key && overrides[i].Key.name == slot)
            {
                return overrides[i].Value;
            }
        }
        return null;
    }

    private static string GetArmSlot(WeaponActionType actionType)
    {
        switch (actionType)
        {
            case WeaponActionType.Reload: return ArmReloadSlot;
            case WeaponActionType.EmptyReload: return ArmEmptyReloadSlot;
            case WeaponActionType.PerRoundStart: return "Reload_Start";
            case WeaponActionType.PerRoundInsert: return "Reload_Loop";
            case WeaponActionType.PerRoundEnd: return "Reload_End";
            case WeaponActionType.Inspect: return "Inspect";
            default: return string.Empty;
        }
    }

    private static string GetTimelinePath(WeaponDefinitionSO weapon,
        WeaponActionType actionType)
    {
        return TimelineFolder + "/" +
            weapon.Basic.WeaponId.Replace('-', '_') + "_" +
            actionType + ".playable";
    }

    private static T LoadAddressable<T>(string address) where T : UnityEngine.Object
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (!settings || string.IsNullOrEmpty(address))
        {
            return null;
        }
        for (int i = 0; i < settings.groups.Count; i++)
        {
            AddressableAssetGroup group = settings.groups[i];
            if (!group) continue;
            foreach (AddressableAssetEntry entry in group.entries)
            {
                if (entry != null && entry.address == address)
                {
                    return AssetDatabase.LoadAssetAtPath<T>(
                        AssetDatabase.GUIDToAssetPath(entry.guid));
                }
            }
        }
        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
        {
            return;
        }
        int slash = path.LastIndexOf('/');
        string parent = path.Substring(0, slash);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
    }
}
