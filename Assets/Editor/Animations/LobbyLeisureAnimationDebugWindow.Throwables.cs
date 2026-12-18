using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class LobbyLeisureAnimationDebugWindow
{
    [Serializable]
    private sealed class ThrowableGripSettings
    {
        public Vector3 firstPersonPosition;
        public Vector3 firstPersonRotation;
        public Vector3 thirdPersonPosition;
        public Vector3 thirdPersonRotation;
        public float scale = 0.35f;
    }

    private static readonly string[] ThrowableNames = { "手榴弹", "燃烧瓶", "闪光弹", "震撼弹", "冲击手雷", "电能弹" };
    private static readonly string[] ThrowablePrefabNames =
    {
        "FragmentationGrenade", "IncendiaryBottle", "FlashDevice", "StunDevice", "ImpactGrenade", "ElectricPulse"
    };

    [SerializeField] private int _throwableIndex;
    [SerializeField] private ThrowableGripSettings[] _gripSettings =
    {
        new ThrowableGripSettings { scale = 0.3f },
        new ThrowableGripSettings { scale = 0.5f },
        new ThrowableGripSettings(),
        new ThrowableGripSettings()
    };
    [SerializeField] private float _releaseTime = 0.55f;
    [SerializeField] private float _previewThrowSpeed = 18f;
    [SerializeField] private float _previewThrowPitch;
    [SerializeField] private float _flightObservationTime = 1f;
    [SerializeField] private bool _previewRelease = true;
    [SerializeField] private bool _editAttachment;
    [SerializeField] private bool _rotateAttachment;
    private Transform _palmAttachment;
    private Transform _attachmentHand;
    private Vector3 _palmLocalPosition;
    private GameObject _heldThrowable;
    private GameObject _thrownThrowable;
    private Rigidbody _projectileBody;
    private Scene _projectilePhysicsScene;
    private float _simulatedFlightTime;

    private void EnsureThrowableGripSettings()
    {
        if (_gripSettings == null)
        {
            _gripSettings = Array.Empty<ThrowableGripSettings>();
        }
        if (_gripSettings.Length < ThrowableNames.Length)
        {
            Array.Resize(ref _gripSettings, ThrowableNames.Length);
        }
        for (int index = 0; index < _gripSettings.Length; index++)
        {
            if (_gripSettings[index] == null)
            {
                _gripSettings[index] = new ThrowableGripSettings();
            }
        }
        _throwableIndex = Mathf.Clamp(_throwableIndex, 0, ThrowableNames.Length - 1);
    }
    private void DrawThrowableControls()
    {
        EditorGUILayout.Space(10f);
        EditorGUILayout.LabelField("手掌投掷物", EditorStyles.boldLabel);
        int selected = EditorGUILayout.Popup("投掷物", _throwableIndex, ThrowableNames);
        if (selected != _throwableIndex)
        {
            _throwableIndex = selected;
            SetupThrowablePreview();
            SampleClip();
        }
        if (!_palmAttachment)
        {
            return;
        }
        ThrowableGripSettings settings = _gripSettings[_throwableIndex];
        Vector3 position = _isGamePreview ? settings.firstPersonPosition : settings.thirdPersonPosition;
        Vector3 rotation = _isGamePreview ? settings.firstPersonRotation : settings.thirdPersonRotation;
        EditorGUI.BeginChangeCheck();
        position = EditorGUILayout.Vector3Field("手掌偏移（米）", position);
        rotation = EditorGUILayout.Vector3Field("附着点旋转（度）", rotation);
        settings.scale = Mathf.Max(0.01f, EditorGUILayout.FloatField("投掷物缩放", settings.scale));
        if (EditorGUI.EndChangeCheck())
        {
            SetGripPose(position, rotation);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Scene 移动附着点"))
            {
                BeginAttachmentEdit(false);
            }
            if (GUILayout.Button("Scene 旋转附着点"))
            {
                BeginAttachmentEdit(true);
            }
            if (GUILayout.Button("重置附着点"))
            {
                SetGripPose(Vector3.zero, Vector3.zero);
            }
        }
        if (GUILayout.Button("将当前配置应用到游戏"))
        {
            ExportThrowableConfiguration();
        }
        _editAttachment = EditorGUILayout.Toggle("显示 Scene 调节手柄", _editAttachment);
        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("脱手与实体飞行", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        _previewRelease = EditorGUILayout.Toggle("预览脱手投掷", _previewRelease);
        float frameRate = Mathf.Max(1f, _activeClip.frameRate);
        int releaseFrame = Mathf.FloorToInt(_releaseTime * frameRate + 0.0001f);
        int frame = EditorGUILayout.IntSlider("脱手帧（从 0 计）", releaseFrame,
            0, Mathf.FloorToInt(GetPreviewDuration() * frameRate));
        if (frame != releaseFrame)
        {
            _releaseTime = frame / frameRate;
        }
        _releaseTime = Mathf.Clamp(EditorGUILayout.FloatField("脱手时刻（秒）", _releaseTime),
            0f, GetPreviewDuration());
        if (GUILayout.Button("将当前时间设为脱手时刻"))
        {
            _releaseTime = Mathf.Min(_time, GetPreviewDuration());
            GUI.changed = true;
        }
        _previewThrowSpeed = Mathf.Max(0f, EditorGUILayout.FloatField("飞出速度（米/秒）", _previewThrowSpeed));
        _previewThrowPitch = EditorGUILayout.Slider("向上角度（0 为平抛）", _previewThrowPitch, -45f, 80f);
        _flightObservationTime = EditorGUILayout.Slider("脱手后观察（秒）", _flightObservationTime, 0f, 3f);
        if (EditorGUI.EndChangeCheck())
        {
            ResetProjectilePreview();
            SampleClip();
        }
        EditorGUILayout.LabelField("当前帧 / 帧率",
            Mathf.FloorToInt(Mathf.Min(_time, GetPreviewDuration()) * frameRate) + " / " + frameRate.ToString("0.##") + " fps");
        EditorGUILayout.LabelField("投掷物状态", _thrownThrowable ? "已脱手" : "附着左手掌");
        if (GUILayout.Button("从头播放投掷", GUILayout.Height(28f)))
        {
            ResetProjectilePreview();
            _time = 0f;
            _playing = true;
            _lastTime = EditorApplication.timeSinceStartup;
            SampleClip();
        }
    }

    private float GetTimelineDuration()
    {
        if (!_previewRelease)
        {
            return GetPreviewDuration();
        }
        return Mathf.Max(GetPreviewDuration(), _releaseTime + _flightObservationTime);
    }

    private void SetGripPose(Vector3 position, Vector3 rotation)
    {
        ThrowableGripSettings settings = _gripSettings[_throwableIndex];
        if (_isGamePreview)
        {
            settings.firstPersonPosition = position;
            settings.firstPersonRotation = rotation;
        }
        else
        {
            settings.thirdPersonPosition = position;
            settings.thirdPersonRotation = rotation;
        }
        ResetProjectilePreview();
        SampleClip();
    }

    private void SetupThrowablePreview()
    {
        CleanupThrowablePreview();
        Animator animator = _isGamePreview ? _armsAnimator : _bodyAnimator;
        if (!animator || !animator.isHuman)
        {
            return;
        }
        _attachmentHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        if (!_attachmentHand)
        {
            return;
        }
        Transform index = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
        Transform little = animator.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
        _palmLocalPosition = index && little
            ? _attachmentHand.InverseTransformPoint((_attachmentHand.position + index.position + little.position) / 3f)
            : new Vector3(-0.06f, 0f, 0f);
        GameObject attachment = new GameObject("左手掌_投掷物附着点");
        attachment.hideFlags = HideFlags.HideAndDontSave;
        _palmAttachment = attachment.transform;
        _palmAttachment.SetParent(_attachmentHand, false);
        string path = "Assets/Prefabs/Gameplay/Throwables/" + ThrowablePrefabNames[_throwableIndex] + ".prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (!prefab)
        {
            Debug.LogError("找不到投掷物预览 Prefab：" + path);
            return;
        }
        _heldThrowable = new GameObject("手持_" + ThrowableNames[_throwableIndex]);
        _heldThrowable.hideFlags = HideFlags.HideAndDontSave;
        _heldThrowable.transform.SetParent(_palmAttachment, false);
        GameObject model = Instantiate(prefab, _heldThrowable.transform, false);
        model.hideFlags = HideFlags.HideAndDontSave;
        MonoBehaviour[] scripts = model.GetComponentsInChildren<MonoBehaviour>(true);
        for (int scriptIndex = 0; scriptIndex < scripts.Length; scriptIndex++)
        {
            scripts[scriptIndex].enabled = false;
        }
        Rigidbody[] bodies = model.GetComponentsInChildren<Rigidbody>(true);
        for (int bodyIndex = 0; bodyIndex < bodies.Length; bodyIndex++)
        {
            bodies[bodyIndex].isKinematic = true;
            bodies[bodyIndex].detectCollisions = false;
        }
        Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
        for (int colliderIndex = 0; colliderIndex < colliders.Length; colliderIndex++)
        {
            colliders[colliderIndex].enabled = false;
        }
        Transform[] transforms = _heldThrowable.GetComponentsInChildren<Transform>(true);
        for (int transformIndex = 0; transformIndex < transforms.Length; transformIndex++)
        {
            transforms[transformIndex].gameObject.layer = PreviewLayer;
        }
        UpdatePalmAttachment();
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int rendererIndex = 1; rendererIndex < renderers.Length; rendererIndex++)
            {
                bounds.Encapsulate(renderers[rendererIndex].bounds);
            }
            model.transform.localPosition -= _heldThrowable.transform.InverseTransformPoint(bounds.center);
        }
    }

    private void UpdatePalmAttachment()
    {
        if (!_palmAttachment || !_attachmentHand)
        {
            return;
        }
        ThrowableGripSettings settings = _gripSettings[_throwableIndex];
        Vector3 position = _isGamePreview ? settings.firstPersonPosition : settings.thirdPersonPosition;
        Vector3 rotation = _isGamePreview ? settings.firstPersonRotation : settings.thirdPersonRotation;
        _palmAttachment.SetPositionAndRotation(
            _attachmentHand.TransformPoint(_palmLocalPosition) + _attachmentHand.rotation * position,
            _attachmentHand.rotation * Quaternion.Euler(rotation));
        Vector3 handScale = _attachmentHand.lossyScale;
        _palmAttachment.localScale = new Vector3(1f / handScale.x, 1f / handScale.y, 1f / handScale.z);
        if (_heldThrowable)
        {
            _heldThrowable.transform.localScale = Vector3.one * settings.scale;
        }
    }

    private void UpdateThrowablePreview()
    {
        if (!_heldThrowable || !_palmAttachment)
        {
            return;
        }
        UpdatePalmAttachment();
        if (!_previewRelease || _time < _releaseTime)
        {
            ResetProjectilePreview();
            _heldThrowable.SetActive(true);
            return;
        }
        if (!_projectileBody)
        {
            EvaluatePreviewPose(_releaseTime);
            UpdatePalmAttachment();
            LaunchPreviewProjectile();
            EvaluatePreviewPose(_time);
            UpdatePalmAttachment();
        }
        _heldThrowable.SetActive(false);
        float elapsed = _time - _releaseTime;
        if (elapsed < _simulatedFlightTime)
        {
            ResetProjectilePreview();
            UpdateThrowablePreview();
            return;
        }
        PhysicsScene physics = _projectilePhysicsScene.GetPhysicsScene();
        while (_simulatedFlightTime + 0.000001f < elapsed)
        {
            float step = Mathf.Min(1f / 120f, elapsed - _simulatedFlightTime);
            physics.Simulate(step);
            _simulatedFlightTime += step;
        }
        _thrownThrowable.transform.SetPositionAndRotation(_projectileBody.position, _projectileBody.rotation);
    }

    private void LaunchPreviewProjectile()
    {
        _heldThrowable.SetActive(true);
        _thrownThrowable = Instantiate(_heldThrowable, _previewRoot.transform, true);
        _thrownThrowable.name = "脱手实体_" + ThrowableNames[_throwableIndex];
        _thrownThrowable.hideFlags = HideFlags.HideAndDontSave;
        _thrownThrowable.transform.localScale = Vector3.one * _gripSettings[_throwableIndex].scale;
        _projectilePhysicsScene = EditorSceneManager.NewPreviewScene();
        GameObject body = new GameObject("投掷预览_独立物理实体");
        body.hideFlags = HideFlags.HideAndDontSave;
        SceneManager.MoveGameObjectToScene(body, _projectilePhysicsScene);
        body.transform.SetPositionAndRotation(_palmAttachment.position, _palmAttachment.rotation);
        _projectileBody = body.AddComponent<Rigidbody>();
        _projectileBody.mass = 0.35f;
        _projectileBody.linearDamping = 0f;
        _projectileBody.angularDamping = 0f;
        body.AddComponent<SphereCollider>().radius = 0.04f;
        Transform aim = _isGamePreview ? _gamePreviewCamera.transform : _previewRoot.transform;
        Vector3 direction = Quaternion.AngleAxis(-_previewThrowPitch, aim.right) * aim.forward;
        _projectileBody.linearVelocity = direction * _previewThrowSpeed;
        _simulatedFlightTime = 0f;
    }

    private void ResetProjectilePreview()
    {
        if (_thrownThrowable)
        {
            DestroyImmediate(_thrownThrowable);
        }
        _thrownThrowable = null;
        _projectileBody = null;
        if (_projectilePhysicsScene.IsValid())
        {
            EditorSceneManager.ClosePreviewScene(_projectilePhysicsScene);
        }
        _projectilePhysicsScene = default;
        _simulatedFlightTime = 0f;
    }

    private void CleanupThrowablePreview()
    {
        ResetProjectilePreview();
        if (_palmAttachment)
        {
            DestroyImmediate(_palmAttachment.gameObject);
        }
        _palmAttachment = null;
        _attachmentHand = null;
        _heldThrowable = null;
    }

    private void BeginAttachmentEdit(bool rotate)
    {
        _playing = false;
        _time = Mathf.Max(0f, _releaseTime - 1f / Mathf.Max(1f, _activeClip.frameRate));
        _editAttachment = true;
        _rotateAttachment = rotate;
        SampleClip();
        SceneView view = SceneView.lastActiveSceneView;
        if (view)
        {
            view.Show();
            view.LookAt(_palmAttachment.position, view.rotation, 0.35f);
        }
    }

    private void DrawAttachmentHandles(SceneView view)
    {
        if (!_editAttachment || !_palmAttachment || !_attachmentHand)
        {
            return;
        }
        Handles.color = Color.cyan;
        Handles.SphereHandleCap(0, _palmAttachment.position, Quaternion.identity,
            HandleUtility.GetHandleSize(_palmAttachment.position) * 0.04f, EventType.Repaint);
        Handles.Label(_palmAttachment.position, "左手掌投掷物附着点");
        EditorGUI.BeginChangeCheck();
        Vector3 position = _palmAttachment.position;
        Quaternion rotation = _palmAttachment.rotation;
        if (_rotateAttachment)
        {
            rotation = Handles.RotationHandle(rotation, position);
        }
        else
        {
            position = Handles.PositionHandle(position, rotation);
        }
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(this, "调整投掷物手掌附着点");
            Vector3 offset = Quaternion.Inverse(_attachmentHand.rotation) *
                (position - _attachmentHand.TransformPoint(_palmLocalPosition));
            Vector3 angles = (Quaternion.Inverse(_attachmentHand.rotation) * rotation).eulerAngles;
            SetGripPose(offset, angles);
        }
    }
}


