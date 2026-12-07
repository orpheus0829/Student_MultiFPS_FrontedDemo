using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class AccessoryAuthoringWindow : EditorWindow
{
    public const string PreviewRootName = "挂件配置预览";
    public const string TestScenePath = "Assets/A_Scenes/TestTimeline.unity";
    private const string SettingsPath = "Assets/SO/Accessories/SharedMountSettings.asset";
    private const string MetadataPrefix = "WeaponAccessoryAuthoring|";
    private const string PreviousMetadataPrefix = "AccessoryMountAuthoring|";
    private const string SocketResourceId = "character.accessory.socket.prefab";
    private const string DraftCacheName = "AllMountDrafts";
    private const string DraftDirectionName = "CordDirection";
    private const string DraftCordName = "CordDimensions";

    private sealed class HostEntry
    {
        public string Id;
        public string Name;
        public string ResourceId;
        public string MuzzlePath;
    }

    [Serializable]
    private sealed class MountDraft
    {
        public string Id;
        public string HostId;
        public AccessoryMountPoint Point;
    }

    [SerializeField] private AccessoryMountSettingsSO _settings;
    [SerializeField] private int _weaponIndex;
    [SerializeField] private string _selectedSlotId;
    [SerializeField] private AccessoryAuthoringPreview _preview;
    [SerializeField] private List<MountDraft> _drafts = new List<MountDraft>();
    [SerializeField] private bool _accountMode;
    private readonly List<HostEntry> _weapons = new List<HostEntry>();
    private bool _restoreAfterUndoPending;

    public AccessoryAuthoringPreview CurrentPreview
    {
        get
        {
            RestorePreview();
            return _preview;
        }
    }

    [MenuItem("工具/Gun Demo/挂件配置", priority = 219)]
    public static void Open()
    {
        GetWindow<AccessoryAuthoringWindow>("挂件配置");
    }

    private void OnEnable()
    {
        titleContent = new GUIContent("挂件配置");
        minSize = new Vector2(420f, 440f);
        RefreshCatalog();
        RestorePreview();
        Undo.undoRedoPerformed += HandleUndo;
        Selection.selectionChanged += HandleSelectionChanged;
        SceneView.duringSceneGui += DrawMountHandles;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= HandleUndo;
        Selection.selectionChanged -= HandleSelectionChanged;
        SceneView.duringSceneGui -= DrawMountHandles;
        EditorApplication.delayCall -= RestoreAfterUndo;
        _restoreAfterUndoPending = false;
        if (_preview)
        {
            CaptureDrafts();
            DestroyImmediate(_preview);
            _preview = null;
        }
    }

    private void OnGUI()
    {
        if (Undo.isProcessing)
        {
            QueuePreviewRestore();
            return;
        }
        RestorePreview();
        DrawAuthoringUI();
    }

    private void OnInspectorUpdate()
    {
        Repaint();
    }

    public void RefreshCatalog()
    {
        if (!_settings)
        {
            _settings = AssetDatabase.LoadAssetAtPath<AccessoryMountSettingsSO>(SettingsPath);
        }
        LoadWeapons();
        RefreshAccountChoices();
        Repaint();
    }

    public bool BuildPreview(AccessoryMountSettingsSO settings, string hostId, string slotId)
    {
        if (!settings)
        {
            return false;
        }
        CaptureDrafts();
        if (_settings != settings)
        {
            _drafts.Clear();
        }
        _settings = settings;
        _selectedSlotId = slotId;
        RefreshCatalog();
        for (int i = 0; i < _weapons.Count; i++)
        {
            if (_weapons[i].Id == hostId)
            {
                _weaponIndex = i;
                return BuildPreview();
            }
        }
        return false;
    }

    public bool BuildPreview()
    {
        if (!CanEditScene() || !_settings || _weapons.Count == 0)
        {
            ShowNotification(new GUIContent("请在编辑模式打开 TestTimeline 场景。"));
            return false;
        }
        CaptureDrafts();
        HostEntry entry = _weapons[GetHostIndex()];
        GameObject source = LoadResource<GameObject>(entry.ResourceId);
        if (!source)
        {
            return false;
        }
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("搭建武器挂点预览");
        GameObject root = new GameObject(PreviewRootName + "_搭建中");
        root.tag = "EditorOnly";
        Undo.RegisterCreatedObjectUndo(root, "搭建武器挂点预览");
        AccessoryAuthoringPreview next = null;
        try
        {
            GameObject host = CreatePreviewModel(source, root.transform, "宿主_" + entry.Name, true);
            next = CreateInstance<AccessoryAuthoringPreview>();
            next.hideFlags = HideFlags.HideAndDontSave;
            next.Initialize(root, _settings, entry.Id, host, FindMuzzle(host.transform, entry.MuzzlePath),
                _selectedSlotId, LoadResource<GameObject>(SocketResourceId));
            next.ApplyMountSnapshots(GetDraftDictionary());
            if (_preview)
            {
                if (_preview.Root)
                {
                    Undo.DestroyObjectImmediate(_preview.Root);
                }
                DestroyImmediate(_preview);
            }
            root.name = PreviewRootName;
            _preview = next;
            _selectedSlotId = next.SelectedSlotId;
            WriteMetadata();
            RemoveOtherPreviewRoots(root);
            SelectNode(next.Anchor ? next.Anchor : host.transform);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
            Repaint();
            return true;
        }
        catch (Exception exception)
        {
            if (next)
            {
                DestroyImmediate(next);
            }
            Undo.DestroyObjectImmediate(root);
            Debug.LogException(exception);
            return false;
        }
    }

    public bool SaveSharedMount()
    {
        if (!CanEditPreview())
        {
            return false;
        }
        CaptureDrafts();
        foreach (MountDraft draft in _drafts)
        {
            if (_settings.FindHostSlot(draft.HostId, draft.Id) != null &&
                (draft.Point == null || !draft.Point.IsValid))
            {
                ShowNotification(new GUIContent("挂点坐标或尺寸无效，请先修正。"));
                return false;
            }
        }
        Undo.RecordObject(_settings, "保存武器安装点");
        foreach (MountDraft draft in _drafts)
        {
            if (_settings.FindHostSlot(draft.HostId, draft.Id) != null)
            {
                _settings.SaveHostPoint(draft.HostId, draft.Id, draft.Point);
            }
        }
        EditorUtility.SetDirty(_settings);
        AssetDatabase.SaveAssetIfDirty(_settings);
        ShowNotification(new GUIContent("已保存各枪械的安装点。"));
        return true;
    }

    public void RemovePreview()
    {
        RestorePreview();
        if (!_preview || !CanEditScene())
        {
            return;
        }
        CaptureDrafts();
        GameObject root = _preview.Root;
        DestroyImmediate(_preview);
        _preview = null;
        if (root)
        {
            Undo.DestroyObjectImmediate(root);
        }
    }

    private void CaptureDrafts()
    {
        if (!_preview || !_preview.Root || _preview.Settings != _settings)
        {
            return;
        }
        foreach (KeyValuePair<string, AccessoryMountPoint> pair in _preview.GetMountSnapshots())
        {
            MountDraft draft = null;
            foreach (MountDraft existing in _drafts)
            {
                if (existing.Id == pair.Key && existing.HostId == _preview.HostId)
                {
                    draft = existing;
                    break;
                }
            }
            if (draft == null)
            {
                draft = new MountDraft { Id = pair.Key, HostId = _preview.HostId };
                _drafts.Add(draft);
            }
            draft.Point = pair.Value == null ? null : pair.Value.Clone();
        }
        WriteDraftCache();
    }

    private void WriteDraftCache()
    {
        if (!_preview || !_preview.Root)
        {
            return;
        }
        Transform cache = _preview.Root.transform.Find(DraftCacheName);
        if (!cache)
        {
            cache = CreateDraftNode(_preview.Root.transform, DraftCacheName);
            cache.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
        }
        for (int i = cache.childCount - 1; i >= 0; i--)
        {
            DestroyImmediate(cache.GetChild(i).gameObject);
        }
        foreach (MountDraft draft in _drafts)
        {
            if (_settings.FindHostSlot(draft.HostId, draft.Id) == null)
            {
                continue;
            }
            AccessoryMountPoint point = draft.Point;
            Transform node = CreateDraftNode(cache, draft.Id + "|" + draft.HostId + "|" + (point == null ? "invalid" : "valid"));
            node.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
            if (point == null)
            {
                continue;
            }
            node.localPosition = point.Position;
            node.localRotation = Quaternion.Euler(point.EulerAngles);
            node.localScale = point.SocketScale;
            Transform direction = CreateDraftNode(node, DraftDirectionName);
            direction.localRotation = Quaternion.Euler(point.CordExitEulerAngles);
            Transform cord = CreateDraftNode(node, DraftCordName);
            cord.localPosition = new Vector3(point.CordLength, point.CordWidth, point.AccessoryScale);
        }
    }

    private void ReadDraftCache(GameObject root)
    {
        Transform cache = root.transform.Find(DraftCacheName);
        if (!cache)
        {
            return;
        }
        _drafts.Clear();
        for (int i = 0; i < cache.childCount; i++)
        {
            Transform node = cache.GetChild(i);
            string[] data = node.name.Split('|');
            if (data.Length != 3 || _settings.FindHostSlot(data[1], data[0]) == null)
            {
                continue;
            }
            AccessoryMountPoint point = null;
            if (data[2] == "valid")
            {
                point = new AccessoryMountPoint();
                point.SetPose(node.localPosition, node.localEulerAngles);
                Transform direction = node.Find(DraftDirectionName);
                point.SetSocketPose(node.localScale, direction ? direction.localEulerAngles : Vector3.zero);
                Transform cord = node.Find(DraftCordName);
                if (cord)
                {
                    point.SetCordDimensions(cord.localPosition.x, cord.localPosition.y);
                    point.SetAccessoryScale(cord.localPosition.z > 0f ? cord.localPosition.z : 1f);
                }
            }
            _drafts.Add(new MountDraft { Id = data[0], HostId = data[1], Point = point });
        }
    }

    private static Transform CreateDraftNode(Transform parent, string name)
    {
        GameObject node = new GameObject(name);
        node.transform.SetParent(parent, false);
        return node.transform;
    }

    private Dictionary<string, AccessoryMountPoint> GetDraftDictionary()
    {
        Dictionary<string, AccessoryMountPoint> result = new Dictionary<string, AccessoryMountPoint>(StringComparer.Ordinal);
        foreach (MountDraft draft in _drafts)
        {
            if (draft.Point != null && draft.HostId == GetEditingHostId())
            {
                result[draft.Id] = draft.Point.Clone();
            }
        }
        return result;
    }

    private int GetHostIndex()
    {
        return Mathf.Clamp(_weaponIndex, 0, Mathf.Max(0, _weapons.Count - 1));
    }

    private string GetEditingHostId()
    {
        return _weapons.Count == 0 ? null : _weapons[GetHostIndex()].Id;
    }

    private IReadOnlyList<AccessoryMountSlot> GetEditingSlots()
    {
        return _settings.GetHostSlots(GetEditingHostId());
    }

    private AccessoryMountSlot FindEditingSlot(string id)
    {
        return _settings.FindHostSlot(GetEditingHostId(), id);
    }

    private static bool CanEditScene()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().path == TestScenePath;
    }

    private bool CanEditPreview()
    {
        return CanEditScene() && _preview && _preview.Root && _preview.Root.scene == SceneManager.GetActiveScene() &&
            _preview.Settings == _settings && _preview.HostId == GetEditingHostId();
    }

    private void RestorePreview()
    {
        if (Undo.isProcessing)
        {
            QueuePreviewRestore();
            return;
        }
        if (_preview && _preview.Root && _preview.Root.scene == SceneManager.GetActiveScene())
        {
            return;
        }
        if (_preview)
        {
            DestroyImmediate(_preview);
            _preview = null;
        }
        if (!CanEditScene())
        {
            return;
        }
        GameObject root = FindSceneRoot(PreviewRootName);
        if (!root)
        {
            return;
        }
        Transform metadata = null;
        Transform host = null;
        for (int i = 0; i < root.transform.childCount; i++)
        {
            Transform child = root.transform.GetChild(i);
            if (child.name.StartsWith(MetadataPrefix, StringComparison.Ordinal))
            {
                metadata = child;
            }
            if (child.name.StartsWith("宿主_", StringComparison.Ordinal))
            {
                host = child;
            }
        }
        if (!metadata || !host)
        {
            return;
        }
        string[] data = metadata.name.Split('|');
        if (data.Length != 4)
        {
            return;
        }
        AccessoryMountSettingsSO settings = AssetDatabase.LoadAssetAtPath<AccessoryMountSettingsSO>(AssetDatabase.GUIDToAssetPath(data[1]));
        if (!settings)
        {
            return;
        }
        _settings = settings;
        RefreshCatalog();
        HostEntry entry = null;
        for (int i = 0; i < _weapons.Count; i++)
        {
            if (_weapons[i].Id == data[2])
            {
                _weaponIndex = i;
                entry = _weapons[i];
                break;
            }
        }
        if (entry == null)
        {
            return;
        }
        _selectedSlotId = data[3];
        ReadDraftCache(root);
        _preview = CreateInstance<AccessoryAuthoringPreview>();
        _preview.hideFlags = HideFlags.HideAndDontSave;
        _preview.Initialize(root, settings, entry.Id, host.gameObject, FindMuzzle(host, entry.MuzzlePath),
            _selectedSlotId, LoadResource<GameObject>(SocketResourceId));
        CaptureDrafts();
        _selectedSlotId = _preview.SelectedSlotId;
    }

    private void WriteMetadata()
    {
        if (!_preview || !_preview.Root)
        {
            return;
        }
        Transform metadata = null;
        for (int i = 0; i < _preview.Root.transform.childCount; i++)
        {
            Transform child = _preview.Root.transform.GetChild(i);
            if (child.name.StartsWith(MetadataPrefix, StringComparison.Ordinal))
            {
                metadata = child;
                break;
            }
        }
        if (!metadata)
        {
            metadata = CreateChild(_preview.Root.transform, MetadataPrefix);
            metadata.gameObject.hideFlags = HideFlags.HideInHierarchy;
        }
        Undo.RecordObject(metadata.gameObject, "记录武器挂点预览状态");
        metadata.name = MetadataPrefix + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_settings)) + "|" +
            _preview.HostId + "|" + _preview.SelectedSlotId;
        WriteDraftCache();
    }

    private void HandleUndo()
    {
        if (_preview && _preview.Root && _preview.Root.scene == SceneManager.GetActiveScene())
        {
            _preview.ResetAfterUndo();
        }
        QueuePreviewRestore();
        Repaint();
        SceneView.RepaintAll();
    }

    private void QueuePreviewRestore()
    {
        if (!_restoreAfterUndoPending)
        {
            _restoreAfterUndoPending = true;
            EditorApplication.delayCall += RestoreAfterUndo;
        }
    }

    private void RestoreAfterUndo()
    {
        _restoreAfterUndoPending = false;
        if (!this)
        {
            return;
        }
        RestorePreview();
        if (_preview)
        {
            _preview.ResetAfterUndo();
        }
        Repaint();
        SceneView.RepaintAll();
    }

    private void HandleSelectionChanged()
    {
        if (!_preview || !_preview.Root || Selection.objects.Length != 1)
        {
            return;
        }
        Transform selected = Selection.activeTransform;
        for (Transform current = selected; current && current != _preview.Root.transform; current = current.parent)
        {
            if (!current.name.StartsWith("挂载点|", StringComparison.Ordinal))
            {
                continue;
            }
            string[] data = current.name.Split('|');
            if (data.Length > 1 && _preview.SelectSlot(data[1]))
            {
                _selectedSlotId = data[1];
                WriteMetadata();
                if (selected != current && selected != _preview.CordDirection)
                {
                    Selection.activeTransform = current;
                }
                Repaint();
            }
            return;
        }
    }

    private void DrawMountHandles(SceneView view)
    {
        if (!CanEditPreview())
        {
            return;
        }
        _preview.RefreshMountVisibility();
        Color previous = Handles.color;
        Transform root = _preview.Root.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform node = root.GetChild(i);
            if (!node.gameObject.activeInHierarchy || !node.name.StartsWith("挂载点|", StringComparison.Ordinal))
            {
                continue;
            }
            string[] data = node.name.Split('|');
            AccessoryMountSlot slot = data.Length > 1 ? FindEditingSlot(data[1]) : null;
            if (slot == null)
            {
                continue;
            }
            bool selected = slot.Id == _preview.SelectedSlotId;
            Handles.color = selected ? new Color(1f, 0.8f, 0.15f) : new Color(0.2f, 0.9f, 0.8f);
            float size = HandleUtility.GetHandleSize(node.position) * 0.045f;
            if (Handles.Button(node.position, node.rotation, size, size, Handles.SphereHandleCap))
            {
                _preview.SelectSlot(slot.Id);
                _selectedSlotId = slot.Id;
                WriteMetadata();
                SelectNode(node);
            }
            Handles.Label(node.position + view.camera.transform.up * size * 2f, slot.DisplayName);
        }
        if (_preview.CordDirection && _preview.SupportsMount)
        {
            Transform direction = _preview.CordDirection;
            float size = HandleUtility.GetHandleSize(direction.position) * 0.12f;
            Handles.color = new Color(1f, 0.75f, 0.15f);
            if (Handles.Button(direction.position, direction.rotation, size, size, Handles.ArrowHandleCap))
            {
                SelectNode(direction);
                Tools.current = Tool.Rotate;
            }
        }
        Handles.color = previous;
    }

    private void FramePreview(bool pointOnly)
    {
        if (!_preview || !_preview.Host || !SceneView.lastActiveSceneView)
        {
            return;
        }
        if (pointOnly && _preview.Anchor && _preview.SupportsMount)
        {
            SceneView.lastActiveSceneView.Frame(new Bounds(_preview.Anchor.position, Vector3.one * 0.12f), false);
            return;
        }
        Renderer[] renderers = _preview.Host.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds(_preview.Host.transform.position, Vector3.one * 0.05f);
        for (int i = 0; i < renderers.Length; i++)
        {
            bounds.Encapsulate(renderers[i].bounds);
        }
        bounds.Expand(0.15f);
        SceneView.lastActiveSceneView.Frame(bounds, false);
    }

    private void LoadWeapons()
    {
        _weapons.Clear();
        string[] guids = AssetDatabase.FindAssets("t:WeaponDefinitionSO", new[] { "Assets/SO/Weapons" });
        for (int i = 0; i < guids.Length; i++)
        {
            WeaponDefinitionSO weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinitionSO>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (!weapon || weapon.Basic.Category == WeaponCategory.Melee ||
                string.IsNullOrEmpty(weapon.Resources.WorldModelPrefabResourceId) ||
                string.IsNullOrEmpty(FindResourcePath(weapon.Resources.WorldModelPrefabResourceId)))
            {
                continue;
            }
            _weapons.Add(new HostEntry
            {
                Id = weapon.Basic.WeaponId,
                Name = weapon.Basic.WeaponName,
                ResourceId = weapon.Resources.WorldModelPrefabResourceId,
                MuzzlePath = weapon.Ik.MuzzlePointPath
            });
        }
        _weapons.Sort(CompareHosts);
        _weaponIndex = Mathf.Clamp(_weaponIndex, 0, Mathf.Max(0, _weapons.Count - 1));
    }

    private static GameObject CreatePreviewModel(GameObject source, Transform parent, string name, bool prepareWeaponIdle = false)
    {
        Vector3 authoredPosition = source.transform.localPosition;
        Quaternion authoredRotation = source.transform.localRotation;
        Vector3 authoredScale = source.transform.localScale;
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
        if (!model)
        {
            model = Instantiate(source, parent, false);
        }
        Undo.RegisterCreatedObjectUndo(model, "创建挂件预览模型");
        model.transform.localPosition = authoredPosition;
        model.transform.localRotation = authoredRotation;
        model.transform.localScale = authoredScale;
        model.name = name;
        if (PrefabUtility.IsPartOfPrefabInstance(model))
        {
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        }
        Animator weaponAnimator = null;
        if (prepareWeaponIdle)
        {
            WeaponView weaponView;
            weaponAnimator = model.TryGetComponent(out weaponView)
                ? weaponView.WeaponAnimator
                : model.GetComponentInChildren<Animator>(true);
        }
        StripGameplay(model);
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            renderers[i].enabled = true;
            renderers[i].forceRenderingOff = false;
        }
        if (prepareWeaponIdle)
        {
            WeaponView.InitializeIdlePose(weaponAnimator);
        }
        Animator[] animators = model.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            animators[i].applyRootMotion = false;
            animators[i].enabled = false;
        }
        return model;
    }

    private static void StripGameplay(GameObject model)
    {
        MonoBehaviour[] behaviours = model.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = behaviours.Length - 1; i >= 0; i--)
        {
            if (behaviours[i])
            {
                Undo.DestroyObjectImmediate(behaviours[i]);
            }
        }
        Joint[] joints = model.GetComponentsInChildren<Joint>(true);
        for (int i = joints.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(joints[i]);
        }
        Rigidbody[] bodies = model.GetComponentsInChildren<Rigidbody>(true);
        for (int i = bodies.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(bodies[i]);
        }
        Collider[] colliders = model.GetComponentsInChildren<Collider>(true);
        for (int i = colliders.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(colliders[i]);
        }
        Camera[] cameras = model.GetComponentsInChildren<Camera>(true);
        for (int i = cameras.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(cameras[i]);
        }
        AudioListener[] listeners = model.GetComponentsInChildren<AudioListener>(true);
        for (int i = listeners.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(listeners[i]);
        }
        AudioSource[] sources = model.GetComponentsInChildren<AudioSource>(true);
        for (int i = sources.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(sources[i]);
        }
    }

    private static Transform FindMuzzle(Transform root, string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            return root.Find(path);
        }
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            string name = transforms[i].name;
            if (string.Equals(name, "Muzzle", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "MuzzlePoint", StringComparison.OrdinalIgnoreCase))
            {
                return transforms[i];
            }
        }
        return null;
    }

    private static Transform CreateChild(Transform parent, string name)
    {
        GameObject child = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(child, "创建挂件配置节点");
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    private static void SelectNode(Transform node)
    {
        Selection.activeTransform = node;
        EditorGUIUtility.PingObject(node);
    }

    private static GameObject FindSceneRoot(string name)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || !scene.isLoaded)
        {
            return null;
        }
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i].name == name && roots[i].CompareTag("EditorOnly") &&
                HasPreviewMetadata(roots[i], MetadataPrefix))
            {
                return roots[i];
            }
        }
        return null;
    }

    private static void RemoveOtherPreviewRoots(GameObject current)
    {
        foreach (GameObject root in current.scene.GetRootGameObjects())
        {
            if (root != current && root.name == PreviewRootName && root.CompareTag("EditorOnly") &&
                (HasPreviewMetadata(root, MetadataPrefix) || HasPreviewMetadata(root, PreviousMetadataPrefix)))
            {
                Undo.DestroyObjectImmediate(root);
            }
        }
    }

    private static bool HasPreviewMetadata(GameObject root, string prefix)
    {
        for (int i = 0; i < root.transform.childCount; i++)
        {
            if (root.transform.GetChild(i).name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static T LoadResource<T>(string id) where T : UnityEngine.Object
    {
        string path = FindResourcePath(id);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
    }

    private static string FindResourcePath(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return string.Empty;
        }
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (!settings)
        {
            return string.Empty;
        }
        for (int i = 0; i < settings.groups.Count; i++)
        {
            AddressableAssetGroup group = settings.groups[i];
            if (!group)
            {
                continue;
            }
            foreach (AddressableAssetEntry entry in group.entries)
            {
                if (entry != null && string.Equals(entry.address, id, StringComparison.Ordinal))
                {
                    return AssetDatabase.GUIDToAssetPath(entry.guid);
                }
            }
        }
        return string.Empty;
    }

    private static string FindResourceAddress(UnityEngine.Object asset)
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (!settings || !asset)
        {
            return string.Empty;
        }
        string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
        AddressableAssetEntry entry = string.IsNullOrEmpty(guid) ? null : settings.FindAssetEntry(guid);
        return entry == null ? string.Empty : entry.address;
    }

    private static int CompareHosts(HostEntry left, HostEntry right)
    {
        return string.Compare(left.Id, right.Id, StringComparison.Ordinal);
    }

}
