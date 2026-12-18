using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public sealed partial class LobbyLeisureAnimationDebugWindow : EditorWindow
{
    private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
    private const string ModelPrefabPath = "Assets/Prefabs/Characters/Models/Anbi.prefab";
    private const int PreviewLayer = 30;
    private const float ClosePreviewDuration = 0.8938854f;
    private const string ClipAssetPath = "Assets/Resource/Animations/ThirdPerson/Rifle/Clips/RifleAnimsetPro.fbx";
    private static readonly string[] ClipNames = { "Rifle_Grenade_Throw_Single", "Rifle_Grenade_Throw_Close", "Rifle_Grenade_Throw_Far" };
    private static readonly string[] BoneNames =
    {
        "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head",
        "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
        "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r",
        "thigh_l", "calf_l", "foot_l", "ball_l",
        "thigh_r", "calf_r", "foot_r", "ball_r"
    };

    private static readonly string[] HumanBoneNames =
    {
        "Hips", "Spine", "Chest", "UpperChest", "Neck", "Head",
        "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand",
        "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand",
        "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "LeftToes",
        "RightUpperLeg", "RightLowerLeg", "RightFoot", "RightToes"
    };

    private readonly List<Camera> _restoredCameras = new List<Camera>();
    private readonly AnimationClip[] _clips = new AnimationClip[3];
    private GameObject _previewRoot;
    private Animator _armsAnimator;
    private Animator _bodyAnimator;
    private Camera _gamePreviewCamera;
    private GameObject _previewCameraObject;
    private AnimationClip _activeClip;
    private PlayableGraph _previewGraph;
    private AnimationClipPlayable _clipPlayable;
    private Avatar _previewAvatar;
    private float _time;
    private bool _playing;
    private bool _isGamePreview;
    private double _lastTime;
    [SerializeField] private Vector3 _armsPositionOffset;
    [SerializeField] private Vector3 _armsRotationOffset;
    private Vector3 _armsBasePosition;
    private Quaternion _armsBaseRotation;
    private bool _armsPoseReady;
    private Vector2 _scrollPosition;
    [SerializeField] private bool _showLeftArm = true;
    [SerializeField] private bool _showRightArm = true;
    private readonly Dictionary<SkinnedMeshRenderer, Mesh> _originalArmsMeshes =
        new Dictionary<SkinnedMeshRenderer, Mesh>();
    private readonly List<Mesh> _filteredArmsMeshes = new List<Mesh>();

    [MenuItem("工具/Gun Demo/投掷动作预览", priority = 221)]
    [MenuItem("工具/Gun Demo/休闲大厅动作调试")]
    [MenuItem("工具/Gun Demo/赛后 Pose 调试", priority = 220)]
    private static void Open()
    {
        GetWindow<LobbyLeisureAnimationDebugWindow>("投掷动作预览");
    }

    private void OnEnable()
    {
        LoadClips();
        EditorApplication.update += UpdatePreview;
        SceneView.duringSceneGui += DrawAttachmentHandles;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private void OnDisable()
    {
        EditorApplication.update -= UpdatePreview;
        SceneView.duringSceneGui -= DrawAttachmentHandles;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        StopPreview();
    }

    private void OnGUI()
    {
        _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
        DrawPreviewGUI();
        EditorGUILayout.EndScrollView();
    }

    private void DrawPreviewGUI()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorGUILayout.HelpBox("请退出运行模式后使用动作预览。", MessageType.Info);
            return;
        }
        EditorGUILayout.HelpBox("Close 投掷动作，可预览安比全身或第一人称手臂。", MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            DrawClipButton(1, "Close");
        }
        if (!_activeClip)
        {
            return;
        }
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("当前动作", _activeClip.name);
        EditorGUILayout.LabelField("预览时长", GetPreviewDuration().ToString("F7") + " 秒");
        float time = EditorGUILayout.Slider("时间", _time, 0f, GetTimelineDuration());
        if (!Mathf.Approximately(time, _time))
        {
            _playing = false;
            _time = time;
            SampleClip();
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(_playing ? "暂停" : "播放"))
            {
                _playing = !_playing;
                _lastTime = EditorApplication.timeSinceStartup;
            }
            if (GUILayout.Button("停止"))
            {
                StopPreview();
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Scene 全身预览", GUILayout.Height(34f)))
            {
                StartScenePreview(_activeClip);
            }
            if (GUILayout.Button("Game 第一人称预览", GUILayout.Height(34f)))
            {
                StartGamePreview(_activeClip);
            }
        }
        if (_isGamePreview)
        {
            DrawArmsPoseControls();
        }
        DrawThrowableControls();
    }

    private void DrawArmsPoseControls()
    {
        EditorGUI.BeginChangeCheck();
        using (new EditorGUILayout.HorizontalScope())
        {
            _showLeftArm = EditorGUILayout.ToggleLeft("显示左手", _showLeftArm);
            _showRightArm = EditorGUILayout.ToggleLeft("显示右手", _showRightArm);
        }
        if (EditorGUI.EndChangeCheck())
        {
            RefreshArmsVisibility();
            SampleClip();
        }
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("手臂位置（米）", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        _armsPositionOffset.x = EditorGUILayout.Slider("左右（右为正）", _armsPositionOffset.x, -2f, 2f);
        _armsPositionOffset.y = EditorGUILayout.Slider("上下（上为正）", _armsPositionOffset.y, -2f, 2f);
        _armsPositionOffset.z = EditorGUILayout.Slider("前后（前为正）", _armsPositionOffset.z, -2f, 2f);
        if (GUILayout.Button("重置位置"))
        {
            _armsPositionOffset = Vector3.zero;
            GUI.changed = true;
        }
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("手臂旋转（度）", EditorStyles.boldLabel);
        _armsRotationOffset.x = EditorGUILayout.Slider("俯仰 X", _armsRotationOffset.x, -180f, 180f);
        _armsRotationOffset.y = EditorGUILayout.Slider("转向 Y", _armsRotationOffset.y, -180f, 180f);
        _armsRotationOffset.z = EditorGUILayout.Slider("倾斜 Z", _armsRotationOffset.z, -180f, 180f);
        if (GUILayout.Button("重置旋转"))
        {
            _armsRotationOffset = Vector3.zero;
            GUI.changed = true;
        }
        if (EditorGUI.EndChangeCheck())
        {
            ResetProjectilePreview();
            SampleClip();
        }
    }

    private void RefreshArmsVisibility()
    {
        foreach (KeyValuePair<SkinnedMeshRenderer, Mesh> pair in _originalArmsMeshes)
        {
            pair.Key.sharedMesh = pair.Value;
            pair.Key.enabled = _showLeftArm || _showRightArm;
        }
        for (int index = 0; index < _filteredArmsMeshes.Count; index++)
        {
            DestroyImmediate(_filteredArmsMeshes[index]);
        }
        _filteredArmsMeshes.Clear();
        if (_showLeftArm == _showRightArm)
        {
            return;
        }
        Transform leftShoulder = _armsAnimator.GetBoneTransform(HumanBodyBones.LeftShoulder);
        Transform rightShoulder = _armsAnimator.GetBoneTransform(HumanBodyBones.RightShoulder);
        foreach (KeyValuePair<SkinnedMeshRenderer, Mesh> pair in _originalArmsMeshes)
        {
            Mesh original = pair.Value;
            Transform[] bones = pair.Key.bones;
            float[] boneSides = new float[bones.Length];
            for (int index = 0; index < bones.Length; index++)
            {
                Transform bone = bones[index];
                if (bone && (bone == leftShoulder || bone.IsChildOf(leftShoulder)))
                {
                    boneSides[index] = -1f;
                }
                else if (bone && (bone == rightShoulder || bone.IsChildOf(rightShoulder)))
                {
                    boneSides[index] = 1f;
                }
            }
            BoneWeight[] weights = original.boneWeights;
            bool[] hidden = new bool[original.vertexCount];
            for (int index = 0; index < weights.Length; index++)
            {
                BoneWeight weight = weights[index];
                float side = boneSides[weight.boneIndex0] * weight.weight0 +
                    boneSides[weight.boneIndex1] * weight.weight1 +
                    boneSides[weight.boneIndex2] * weight.weight2 +
                    boneSides[weight.boneIndex3] * weight.weight3;
                hidden[index] = side < 0f ? !_showLeftArm : !_showRightArm;
            }
            Mesh filtered = Instantiate(original);
            filtered.name = original.name + "_投掷预览";
            filtered.hideFlags = HideFlags.HideAndDontSave;
            for (int subMesh = 0; subMesh < original.subMeshCount; subMesh++)
            {
                int[] triangles = original.GetTriangles(subMesh);
                List<int> visible = new List<int>(triangles.Length);
                for (int index = 0; index < triangles.Length; index += 3)
                {
                    if (hidden[triangles[index]] || hidden[triangles[index + 1]] ||
                        hidden[triangles[index + 2]])
                    {
                        continue;
                    }
                    visible.Add(triangles[index]);
                    visible.Add(triangles[index + 1]);
                    visible.Add(triangles[index + 2]);
                }
                filtered.SetTriangles(visible, subMesh, false);
            }
            pair.Key.sharedMesh = filtered;
            _filteredArmsMeshes.Add(filtered);
        }
    }

    private void ApplyArmsPose()
    {
        Quaternion cameraRotation = _gamePreviewCamera.transform.rotation;
        _armsAnimator.transform.SetPositionAndRotation(
            _armsBasePosition + cameraRotation * _armsPositionOffset,
            cameraRotation * Quaternion.Euler(_armsRotationOffset) *
            Quaternion.Inverse(cameraRotation) * _armsBaseRotation);
    }

    private void DrawClipButton(int index, string label)
    {
        using (new EditorGUI.DisabledScope(!_clips[index]))
        {
            if (GUILayout.Button(label, GUILayout.Height(32f)))
            {
                if (_isGamePreview)
                {
                    StartGamePreview(_clips[index]);
                }
                else
                {
                    StartScenePreview(_clips[index]);
                }
            }
        }
    }

    private void LoadClips()
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(ClipAssetPath);
        for (int index = 0; index < ClipNames.Length; index++)
        {
            _clips[index] = null;
            for (int assetIndex = 0; assetIndex < assets.Length; assetIndex++)
            {
                AnimationClip clip = assets[assetIndex] as AnimationClip;
                if (clip && clip.name == ClipNames[index])
                {
                    _clips[index] = clip;
                    break;
                }
            }
        }
    }

    private bool CreatePreview(string prefabPath, string previewName)
    {
        StopPreview();
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (!prefab)
        {
            Debug.LogError("找不到预览 Prefab：" + prefabPath);
            return false;
        }
        _previewRoot = Instantiate(prefab);
        _previewRoot.name = previewName;
        _previewRoot.hideFlags = HideFlags.HideAndDontSave;
        _previewRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Behaviour[] behaviours = _previewRoot.GetComponentsInChildren<Behaviour>(true);
        for (int index = 0; index < behaviours.Length; index++)
        {
            if (behaviours[index] && !(behaviours[index] is Animator))
            {
                behaviours[index].enabled = false;
            }
        }
        return true;
    }

    private void StartScenePreview(AnimationClip clip)
    {
        if (!clip || !CreatePreview(ModelPrefabPath, "投掷动作预览_安比"))
        {
            return;
        }
        _bodyAnimator = _previewRoot.GetComponentInChildren<Animator>(true);
        if (!_bodyAnimator || !_bodyAnimator.avatar || !_bodyAnimator.avatar.isHuman)
        {
            Debug.LogError("安比模型缺少人形 Animator。", _previewRoot);
            StopPreview();
            return;
        }
        SetActiveClip(clip, false);
        SetupThrowablePreview();
        Selection.activeGameObject = _previewRoot;
        SceneView.lastActiveSceneView?.FrameSelected();
    }

    private void StartGamePreview(AnimationClip clip)
    {
        if (!clip || !CreatePreview(PlayerPrefabPath, "第一人称投掷动作预览_安比"))
        {
            return;
        }
        PlayerCharacterModelCtrl models = _previewRoot.GetComponent<PlayerCharacterModelCtrl>();
        _armsAnimator = models ? models.FirstPersonAnimator : null;
        _bodyAnimator = models ? models.CurrentBodyAnimator : null;
        if (!_armsAnimator || !_bodyAnimator)
        {
            Debug.LogError("玩家 Prefab 缺少第一人称手臂或角色 Animator。", _previewRoot);
            StopPreview();
            return;
        }
        Animator[] animators = _previewRoot.GetComponentsInChildren<Animator>(true);
        for (int index = 0; index < animators.Length; index++)
        {
            animators[index].enabled = animators[index] == _armsAnimator;
        }
        if (!BuildArmsRetarget())
        {
            StopPreview();
            return;
        }
        SkinnedMeshRenderer armsRenderer = models.GetCurrentArmsRenderer();
        SkinnedMeshRenderer sleeveRenderer = models.GetCurrentSleeveRenderer();
        if (!armsRenderer || !sleeveRenderer)
        {
            Debug.LogError("玩家 Prefab 缺少第一人称手臂或袖口网格。", _previewRoot);
            StopPreview();
            return;
        }
        Renderer[] previewRenderers = _previewRoot.GetComponentsInChildren<Renderer>(true);
        for (int index = 0; index < previewRenderers.Length; index++)
        {
            Renderer renderer = previewRenderers[index];
            if (renderer && renderer != armsRenderer && renderer != sleeveRenderer)
            {
                renderer.enabled = false;
            }
        }
        _originalArmsMeshes.Add(armsRenderer, armsRenderer.sharedMesh);
        _originalArmsMeshes.Add(sleeveRenderer, sleeveRenderer.sharedMesh);
        Transform[] previewTransforms = _previewRoot.GetComponentsInChildren<Transform>(true);
        for (int index = 0; index < previewTransforms.Length; index++)
        {
            previewTransforms[index].gameObject.layer = PreviewLayer;
        }
        _previewCameraObject = new GameObject("第一人称手臂预览相机");
        _previewCameraObject.hideFlags = HideFlags.HideAndDontSave;
        _gamePreviewCamera = _previewCameraObject.AddComponent<Camera>();
        _gamePreviewCamera.clearFlags = CameraClearFlags.Skybox;
        _gamePreviewCamera.enabled = true;
        _gamePreviewCamera.fieldOfView = 70f;
        _gamePreviewCamera.nearClipPlane = 0.01f;
        _gamePreviewCamera.farClipPlane = 100f;
        _gamePreviewCamera.depth = 100f;
        _gamePreviewCamera.cullingMask = 1 << PreviewLayer;
        Camera playerCamera = _previewRoot.GetComponentInChildren<Camera>(true);
        _gamePreviewCamera.transform.SetPositionAndRotation(
            playerCamera.transform.position,
            playerCamera.transform.rotation);
        Camera[] sceneCameras = FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int index = 0; index < sceneCameras.Length; index++)
        {
            Camera camera = sceneCameras[index];
            if (camera && camera != _gamePreviewCamera && camera.enabled)
            {
                _restoredCameras.Add(camera);
                camera.enabled = false;
            }
        }
        SetActiveClip(clip, true);
        Transform head = _armsAnimator.GetBoneTransform(HumanBodyBones.Head);
        _armsAnimator.transform.position += _gamePreviewCamera.transform.position - head.position +
            _gamePreviewCamera.transform.forward * 0.7f +
            _gamePreviewCamera.transform.up * 0.28f -
            _gamePreviewCamera.transform.right * 0.15f;
        _armsBasePosition = _armsAnimator.transform.position;
        _armsBaseRotation = _armsAnimator.transform.rotation;
        _armsPoseReady = true;
        RefreshArmsVisibility();
        SetupThrowablePreview();
        SampleClip();
        System.Type gameViewType = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        GetWindow(gameViewType).Show();
    }

    private bool BuildArmsRetarget()
    {
        Transform[] transforms = _armsAnimator.GetComponentsInChildren<Transform>(true);
        Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
        SkeletonBone[] skeleton = new SkeletonBone[transforms.Length];
        for (int index = 0; index < transforms.Length; index++)
        {
            Transform bone = transforms[index];
            bones[bone.name] = bone;
            skeleton[index] = new SkeletonBone
            {
                name = bone.name,
                position = bone.localPosition,
                rotation = bone.localRotation,
                scale = bone.localScale
            };
        }
        HumanBone[] human = new HumanBone[BoneNames.Length];
        for (int index = 0; index < BoneNames.Length; index++)
        {
            if (!bones.ContainsKey(BoneNames[index]))
            {
                Debug.LogError("手臂模型缺少预览骨骼：" + BoneNames[index], _previewRoot);
                return false;
            }
            human[index] = new HumanBone
            {
                humanName = HumanBoneNames[index],
                boneName = BoneNames[index],
                limit = new HumanLimit { useDefaultValues = true }
            };
        }
        HumanDescription description = new HumanDescription
        {
            human = human,
            skeleton = skeleton,
            upperArmTwist = 0.5f,
            lowerArmTwist = 0.5f,
            upperLegTwist = 0.5f,
            lowerLegTwist = 0.5f
        };
        _armsAnimator.runtimeAnimatorController = null;
        _previewAvatar = AvatarBuilder.BuildHumanAvatar(_armsAnimator.gameObject, description);
        _previewAvatar.hideFlags = HideFlags.HideAndDontSave;
        if (!_previewAvatar.isValid || !_previewAvatar.isHuman)
        {
            Debug.LogError("无法建立手臂动作预览 Avatar。", _previewRoot);
            return false;
        }
        _armsAnimator.avatar = _previewAvatar;
        return true;
    }

    private void SetActiveClip(AnimationClip clip, bool gamePreview)
    {
        _activeClip = clip;
        _isGamePreview = gamePreview;
        _time = 0f;
        _playing = true;
        _lastTime = EditorApplication.timeSinceStartup;
        Animator animator = gamePreview ? _armsAnimator : _bodyAnimator;
        animator.enabled = true;
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Rebind();
        _previewGraph = PlayableGraph.Create("投掷动作预览");
        _previewGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        _clipPlayable = AnimationClipPlayable.Create(_previewGraph, clip);
        _clipPlayable.SetApplyFootIK(false);
        _clipPlayable.SetApplyPlayableIK(false);
        _clipPlayable.SetSpeed(0d);
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(_previewGraph, "角色动作", animator);
        output.SetSourcePlayable(_clipPlayable);
        _previewGraph.Play();
        SampleClip();
    }

    private void StopPreview()
    {
        _playing = false;
        CleanupThrowablePreview();
        if (_previewGraph.IsValid())
        {
            _previewGraph.Destroy();
        }
        for (int index = 0; index < _restoredCameras.Count; index++)
        {
            if (_restoredCameras[index])
            {
                _restoredCameras[index].enabled = true;
            }
        }
        _restoredCameras.Clear();
        _originalArmsMeshes.Clear();
        for (int index = 0; index < _filteredArmsMeshes.Count; index++)
        {
            DestroyImmediate(_filteredArmsMeshes[index]);
        }
        _filteredArmsMeshes.Clear();
        if (_previewRoot)
        {
            DestroyImmediate(_previewRoot);
        }
        _previewRoot = null;
        if (_previewCameraObject)
        {
            DestroyImmediate(_previewCameraObject);
        }
        _previewCameraObject = null;
        _armsAnimator = null;
        _bodyAnimator = null;
        _gamePreviewCamera = null;
        _activeClip = null;
        if (_previewAvatar)
        {
            DestroyImmediate(_previewAvatar);
        }
        _previewAvatar = null;
        _isGamePreview = false;
        _armsPoseReady = false;
        _time = 0f;
        EditorApplication.QueuePlayerLoopUpdate();
        Repaint();
        SceneView.RepaintAll();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            StopPreview();
        }
    }

    private void UpdatePreview()
    {
        if (!_playing || !_activeClip || !_previewRoot)
        {
            return;
        }
        double now = EditorApplication.timeSinceStartup;
        _time = (_time + (float)(now - _lastTime)) % GetTimelineDuration();
        _lastTime = now;
        SampleClip();
    }

    private float GetPreviewDuration()
    {
        if (!_activeClip)
        {
            return 0.01f;
        }
        if (_activeClip.name == ClipNames[1])
        {
            return Mathf.Min(_activeClip.length, ClosePreviewDuration);
        }
        return Mathf.Max(0.01f, _activeClip.length);
    }

    private void EvaluatePreviewPose(float time)
    {
        _clipPlayable.SetTime(Mathf.Min(time, GetPreviewDuration()));
        _previewGraph.Evaluate(0f);
        if (_isGamePreview && _armsPoseReady)
        {
            ApplyArmsPose();
        }
    }

    private void SampleClip()
    {
        if (!_activeClip || !_previewRoot || !_previewGraph.IsValid())
        {
            return;
        }
        _time = Mathf.Clamp(_time, 0f, GetTimelineDuration());
        EvaluatePreviewPose(_time);
        UpdateThrowablePreview();
        EditorApplication.QueuePlayerLoopUpdate();
        Repaint();
        SceneView.RepaintAll();
    }
}
