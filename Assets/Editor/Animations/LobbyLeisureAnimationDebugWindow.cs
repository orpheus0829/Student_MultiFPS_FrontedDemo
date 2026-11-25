using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>
/// 原“休闲大厅动作调试”已退役。保留菜单位置，改为赛后个人/队伍 Pose 的真实层级搭建工具。
/// </summary>
public sealed class LobbyLeisureAnimationDebugWindow : EditorWindow
{
    private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
    private const string TeamTimelinePath =
        "Assets/Timelines/PostGame/VictoryTeamPresentation.playable";
    private const string PoseCatalogPath =
        "Assets/SO/PostGame/CharacterPostGamePoseCatalog.asset";
    private const string DebugRootName = "赛后Pose调试";

    private enum PoseMode { Personal, Team }

    private sealed class ModelEntry
    {
        public string Id;
        public string Name;
        public string BodyResourceId;
    }

    private sealed class CameraTrackParts
    {
        public Camera Camera;
        public TimelineCamRig Rig;
    }

    private readonly List<ModelEntry> _models = new List<ModelEntry>();
    private readonly int[] _teamModels = new int[5];
    private PoseMode _mode;
    private int _personalModel;
    private PlayableAsset _personalTimeline;
    private PlayableAsset _teamTimeline;
    private Vector2 _scroll;

    [MenuItem("工具/Gun Demo/休闲大厅动作调试")]
    [MenuItem("工具/Gun Demo/赛后 Pose 调试", priority = 220)]
    private static void Open()
    {
        GetWindow<LobbyLeisureAnimationDebugWindow>("赛后 Pose");
    }

    private void OnEnable()
    {
        RefreshCatalog();
    }

    private void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "在当前实验场景中搭建可直接编辑的赛后 Pose 层级。角色、站位、相机、" +
            "PlayableDirector、Camera Track、TimelineCamRig 和角色动画轨绑定都会保留在 Hierarchy 中；" +
            "预览人偶仅保留模型、渲染器与 Animator，不携带玩法组件。",
            MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Toggle(_mode == PoseMode.Personal, "个人 Pose", "Button"))
                _mode = PoseMode.Personal;
            if (GUILayout.Toggle(_mode == PoseMode.Team, "队伍 Pose", "Button"))
                _mode = PoseMode.Team;
        }

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        if (_models.Count == 0)
        {
            EditorGUILayout.HelpBox("玩家 Prefab 中没有可用角色目录。", MessageType.Error);
        }
        else if (_mode == PoseMode.Personal) DrawPersonalMode();
        else DrawTeamMode();
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(8f);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("刷新角色与 Timeline", GUILayout.Height(30f))) RefreshCatalog();
            if (GUILayout.Button("删除当前调试层级", GUILayout.Height(30f))) DeleteDebugRoot();
        }
    }

    private void DrawPersonalMode()
    {
        EditorGUI.BeginChangeCheck();
        _personalModel = EditorGUILayout.Popup(
            "角色",
            Mathf.Clamp(_personalModel, 0, _models.Count - 1),
            GetModelNames());
        if (EditorGUI.EndChangeCheck())
            _personalTimeline = FindPersonalTimeline(_models[_personalModel].Id);
        _personalTimeline = (PlayableAsset)EditorGUILayout.ObjectField(
            "个人 Pose Timeline", _personalTimeline, typeof(PlayableAsset), false);
        EditorGUILayout.Space(6f);
        using (new EditorGUI.DisabledScope(!_personalTimeline))
        {
            if (GUILayout.Button("一键搭建个人 Pose 调试场景", GUILayout.Height(42f)))
                BuildPersonalPose();
        }
    }

    private void DrawTeamMode()
    {
        _teamTimeline = (PlayableAsset)EditorGUILayout.ObjectField(
            "队伍 Pose Timeline", _teamTimeline, typeof(PlayableAsset), false);
        EditorGUILayout.LabelField("五人角色", EditorStyles.boldLabel);
        string[] names = GetModelNames();
        for (int i = 0; i < _teamModels.Length; i++)
        {
            _teamModels[i] = EditorGUILayout.Popup(
                "站位 " + (i + 1),
                Mathf.Clamp(_teamModels[i], 0, _models.Count - 1),
                names);
        }
        EditorGUILayout.Space(6f);
        using (new EditorGUI.DisabledScope(!_teamTimeline))
        {
            if (GUILayout.Button("一键搭建队伍 Pose 调试场景", GUILayout.Height(42f)))
                BuildTeamPose();
        }
    }

    public void RefreshCatalog()
    {
        _models.Clear();
        GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        PlayerCharacterModelCtrl modelCtrl = player
            ? player.GetComponent<PlayerCharacterModelCtrl>()
            : null;
        if (modelCtrl)
        {
            SerializedObject serialized = new SerializedObject(modelCtrl);
            SerializedProperty entries = serialized.FindProperty("_models");
            for (int i = 0; i < entries.arraySize; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                _models.Add(new ModelEntry
                {
                    Id = entry.FindPropertyRelative("_modelId").stringValue,
                    Name = entry.FindPropertyRelative("_displayName").stringValue,
                    BodyResourceId = entry.FindPropertyRelative("_bodyResourceId").stringValue
                });
            }
        }
        _personalModel = Mathf.Clamp(_personalModel, 0, Mathf.Max(0, _models.Count - 1));
        for (int i = 0; i < _teamModels.Length; i++)
            _teamModels[i] = _models.Count > 0 ? i % _models.Count : 0;
        _teamTimeline = AssetDatabase.LoadAssetAtPath<PlayableAsset>(TeamTimelinePath);
        _personalTimeline = _models.Count > 0
            ? FindPersonalTimeline(_models[_personalModel].Id)
            : null;
        Repaint();
    }

    public void BuildPersonalPose()
    {
        DeleteDebugRoot();
        GameObject root = CreateRoot("个人Pose");
        Transform stage = CreateChild(root.transform, "个人Pose舞台");
        Transform actorAnchor = CreateChild(stage, "最佳角色固定站位");
        Transform actorRoot = CreateChild(stage, "最佳角色实例");
        CameraTrackParts cameraRig = CreateCameraTrackRig(
            stage,
            "个人Pose镜头",
            actorAnchor,
            new Vector3(-0.7f, 1.72f, -4.7f));
        Camera camera = cameraRig.Camera;
        Transform placementRoot = CreateChild(actorRoot, "个人Pose站位根");
        placementRoot.SetPositionAndRotation(actorAnchor.position, actorAnchor.rotation);
        FaceCamera(placementRoot, camera.transform);
        Transform animationRoot = CreateChild(placementRoot, "角色动画容器");
        GameObject actor = CreateActor(_models[_personalModel], animationRoot, "个人Pose角色");
        if (actor)
        {
            actor.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }
        PlayableDirector director = CreateTimelineDirector(
            root.transform,
            "个人Pose_Timeline控制器",
            _personalTimeline);
        BindCameraTrack(director, cameraRig.Rig);
        BindFirstTrackContaining(director, "角色", actor);
        FinishBuild(root, director);
    }

    public void BuildTeamPose()
    {
        DeleteDebugRoot();
        GameObject root = CreateRoot("队伍Pose");
        Transform stage = CreateChild(root.transform, "队伍Pose舞台");
        Transform cameraTarget = CreateChild(stage, "队伍中心运镜锚点");
        CameraTrackParts cameraRig = CreateCameraTrackRig(
            stage,
            "队伍Pose镜头",
            cameraTarget,
            new Vector3(0f, 1.65f, -6.4f));
        Camera camera = cameraRig.Camera;
        Transform arc = CreateChild(stage, "五人90度弧形站位");
        Transform actors = CreateChild(stage, "胜利角色实例");
        float[] x = { -2.5f, -1.25f, 0f, 1.25f, 2.5f };
        float[] z = { 0.75f, 0.2f, 0f, 0.2f, 0.75f };
        GameObject[] actorObjects = new GameObject[5];
        for (int i = 0; i < actorObjects.Length; i++)
        {
            Transform slot = CreateChild(arc, "站位_" + (i + 1));
            slot.localPosition = new Vector3(x[i], 0f, z[i]);
            Transform placementRoot = CreateChild(actors, "胜利角色_" + (i + 1) + "_站位根");
            placementRoot.SetPositionAndRotation(slot.position, slot.rotation);
            FaceCamera(placementRoot, camera.transform);
            Transform animationRoot = CreateChild(placementRoot, "角色动画容器");
            actorObjects[i] = CreateActor(
                _models[_teamModels[i]], animationRoot, "胜利角色_" + (i + 1));
            if (actorObjects[i])
            {
                actorObjects[i].transform.SetLocalPositionAndRotation(
                    Vector3.zero,
                    Quaternion.identity);
            }
        }
        PlayableDirector director = CreateTimelineDirector(
            root.transform,
            "队伍Pose_Timeline控制器",
            _teamTimeline);
        BindCameraTrack(director, cameraRig.Rig);
        for (int i = 0; i < actorObjects.Length; i++)
            BindNamedTrack(director, "胜利角色" + (i + 1) + "动作轨道", actorObjects[i]);
        FinishBuild(root, director);
    }

    private static GameObject CreateRoot(string modeName)
    {
        GameObject root = new GameObject(DebugRootName);
        Undo.RegisterCreatedObjectUndo(root, "搭建" + modeName + "调试层级");
        GameObject marker = new GameObject(modeName + "_可在Timeline窗口直接编辑");
        Undo.RegisterCreatedObjectUndo(marker, "创建 Pose 标记");
        marker.transform.SetParent(root.transform, false);
        return root;
    }

    private static Transform CreateChild(Transform parent, string name)
    {
        GameObject child = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(child, "创建 " + name);
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    private static Camera CreateCamera(Transform parent, string name)
    {
        GameObject cameraObject = new GameObject(name, typeof(Camera));
        Undo.RegisterCreatedObjectUndo(cameraObject, "创建 Pose 相机");
        cameraObject.transform.SetParent(parent, false);
        Camera camera = cameraObject.GetComponent<Camera>();
        camera.fieldOfView = 46f;
        camera.nearClipPlane = 0.03f;
        return camera;
    }

    private static CameraTrackParts CreateCameraTrackRig(
        Transform parent,
        string cameraName,
        Transform target,
        Vector3 localPosition)
    {
        Camera camera = CreateCamera(parent, cameraName);
        camera.transform.localPosition = localPosition;
        TimelineCamRig rig = Undo.AddComponent<TimelineCamRig>(camera.gameObject);
        rig.target = target;
        rig.autoFollow = true;
        rig.distance = new Vector2(localPosition.x, localPosition.z).magnitude;
        rig.height = localPosition.y;
        rig.lookHeight = 1.2f;
        rig.SyncParamsFromCamera();
        Vector3 lookTarget = target.position + Vector3.up * rig.lookHeight;
        camera.transform.rotation = Quaternion.LookRotation(
            lookTarget - camera.transform.position,
            Vector3.up);
        return new CameraTrackParts
        {
            Camera = camera,
            Rig = rig
        };
    }

    private static PlayableDirector CreateTimelineDirector(
        Transform parent,
        string name,
        PlayableAsset timeline)
    {
        Transform controller = CreateChild(parent, name);
        PlayableDirector director = Undo.AddComponent<PlayableDirector>(controller.gameObject);
        director.playableAsset = timeline;
        director.playOnAwake = false;
        director.timeUpdateMode = DirectorUpdateMode.GameTime;
        director.extrapolationMode = DirectorWrapMode.Hold;
        return director;
    }

    private static void FaceCamera(Transform actor, Transform camera)
    {
        Vector3 direction = camera.position - actor.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.0001f)
            actor.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
    }

    private GameObject CreateActor(ModelEntry entry, Transform parent, string name)
    {
        GameObject source = ResolveModelPrefab(entry);
        if (!source)
        {
            Debug.LogError("无法解析角色模型：" + entry.Name + " / " + entry.BodyResourceId);
            return null;
        }
        GameObject actor = source.transform.parent
            ? Instantiate(source)
            : (GameObject)PrefabUtility.InstantiatePrefab(source);
        if (!actor) actor = Instantiate(source);
        Undo.RegisterCreatedObjectUndo(actor, "创建 Pose 角色");
        actor.name = name + "_" + entry.Name;
        actor.transform.SetParent(parent, false);
        actor.transform.localPosition = Vector3.zero;
        actor.transform.localRotation = Quaternion.identity;
        actor.transform.localScale = Vector3.one;
        if (PrefabUtility.IsPartOfPrefabInstance(actor))
        {
            PrefabUtility.UnpackPrefabInstance(
                actor,
                PrefabUnpackMode.Completely,
                InteractionMode.AutomatedAction);
        }
        if (string.IsNullOrWhiteSpace(entry.BodyResourceId))
            KeepDefaultThirdPersonBodyOnly(actor);
        StripPreviewGameplay(actor);
        Animator animator = actor.GetComponentInChildren<Animator>(true);
        if (animator)
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!animator.runtimeAnimatorController)
                animator.runtimeAnimatorController = GetDefaultBodyController();
        }
        return actor;
    }

    private static GameObject ResolveModelPrefab(ModelEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.BodyResourceId))
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        }
        string path = FindAddressablePath(entry.BodyResourceId);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static RuntimeAnimatorController GetDefaultBodyController()
    {
        GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        PlayerCharacterModelCtrl models = player
            ? player.GetComponent<PlayerCharacterModelCtrl>()
            : null;
        return models && models.CurrentBodyAnimator
            ? models.CurrentBodyAnimator.runtimeAnimatorController
            : null;
    }

    private static string FindAddressablePath(string address)
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (!settings) return string.Empty;
        for (int i = 0; i < settings.groups.Count; i++)
        {
            AddressableAssetGroup group = settings.groups[i];
            if (!group) continue;
            foreach (AddressableAssetEntry entry in group.entries)
                if (entry != null && string.Equals(entry.address, address, StringComparison.Ordinal))
                    return AssetDatabase.GUIDToAssetPath(entry.guid);
        }
        return string.Empty;
    }

    private static void StripPreviewGameplay(GameObject actor)
    {
        MonoBehaviour[] behaviours = actor.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = behaviours.Length - 1; i >= 0; i--)
            if (behaviours[i]) Undo.DestroyObjectImmediate(behaviours[i]);
        Collider[] colliders = actor.GetComponentsInChildren<Collider>(true);
        for (int i = colliders.Length - 1; i >= 0; i--)
            if (colliders[i]) Undo.DestroyObjectImmediate(colliders[i]);
        Joint[] joints = actor.GetComponentsInChildren<Joint>(true);
        for (int i = joints.Length - 1; i >= 0; i--)
            if (joints[i]) Undo.DestroyObjectImmediate(joints[i]);
        Rigidbody[] bodies = actor.GetComponentsInChildren<Rigidbody>(true);
        for (int i = bodies.Length - 1; i >= 0; i--)
            if (bodies[i]) Undo.DestroyObjectImmediate(bodies[i]);
        CharacterController[] controllers =
            actor.GetComponentsInChildren<CharacterController>(true);
        for (int i = controllers.Length - 1; i >= 0; i--)
            if (controllers[i]) Undo.DestroyObjectImmediate(controllers[i]);
        Camera[] cameras = actor.GetComponentsInChildren<Camera>(true);
        for (int i = cameras.Length - 1; i >= 0; i--)
            if (cameras[i]) Undo.DestroyObjectImmediate(cameras[i]);
        AudioListener[] listeners = actor.GetComponentsInChildren<AudioListener>(true);
        for (int i = listeners.Length - 1; i >= 0; i--)
            if (listeners[i]) Undo.DestroyObjectImmediate(listeners[i]);
        AudioSource[] audioSources = actor.GetComponentsInChildren<AudioSource>(true);
        for (int i = audioSources.Length - 1; i >= 0; i--)
            if (audioSources[i]) Undo.DestroyObjectImmediate(audioSources[i]);
    }

    private static void KeepDefaultThirdPersonBodyOnly(GameObject actor)
    {
        for (int i = actor.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = actor.transform.GetChild(i);
            if (child.name == "233.!Root" || child.name == "U_Char")
            {
                continue;
            }
            Undo.DestroyObjectImmediate(child.gameObject);
        }
        Renderer[] renderers = actor.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = true;
            renderers[i].forceRenderingOff = false;
        }
    }

    private static void BindNamedTrack(
        PlayableDirector director,
        string trackName,
        GameObject actor)
    {
        if (!director || !director.playableAsset || !actor) return;
        Animator animator = actor.GetComponentInChildren<Animator>(true);
        foreach (PlayableBinding output in director.playableAsset.outputs)
            if (output.sourceObject is AnimationTrack track && track.name == trackName)
                director.SetGenericBinding(track, animator ? animator : actor);
    }

    private static void BindFirstTrackContaining(
        PlayableDirector director,
        string keyword,
        UnityEngine.Object target)
    {
        if (!director || !director.playableAsset || !target) return;
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is AnimationTrack track &&
                track.name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                director.SetGenericBinding(track, target);
                return;
            }
        }
    }

    private static void BindCameraTrack(
        PlayableDirector director,
        TimelineCamRig rig)
    {
        if (!director || !rig || !(director.playableAsset is TimelineAsset timeline))
        {
            return;
        }

        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (track is CameraTimelineTrack cameraTrack)
            {
                director.SetGenericBinding(cameraTrack, rig);
                EditorUtility.SetDirty(director);
                return;
            }
        }

        Debug.LogWarning(
            "当前 Timeline 没有 CameraTimelineTrack；调试层级已创建，但生成器不会修改或新增 Timeline 内容。",
            director);
    }

    private void FinishBuild(GameObject root, PlayableDirector director)
    {
        Selection.activeGameObject = director.gameObject;
        EditorGUIUtility.PingObject(director.playableAsset);
        EditorSceneManager.MarkSceneDirty(root.scene);
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log("已在当前场景创建可编辑的赛后 Pose 调试层级：" + root.name);
    }

    private static void DeleteDebugRoot()
    {
        GameObject existing = GameObject.Find(DebugRootName);
        if (existing) Undo.DestroyObjectImmediate(existing);
    }

    private PlayableAsset FindPersonalTimeline(string modelId)
    {
        CharacterPostGamePoseCatalogSO catalog =
            AssetDatabase.LoadAssetAtPath<CharacterPostGamePoseCatalogSO>(PoseCatalogPath);
        return catalog ? catalog.Find(modelId) : null;
    }

    private string[] GetModelNames()
    {
        string[] names = new string[_models.Count];
        for (int i = 0; i < names.Length; i++)
            names[i] = _models[i].Name + "  (" + _models[i].Id + ")";
        return names;
    }
}
