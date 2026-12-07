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
    private const string PlayerPrefabPath = "Assets/Prefabs/Characters/Player.prefab";
    private const string SettingsPath = "Assets/SO/Accessories/SharedMountSettings.asset";
    private const string PoseRootName = "赛后Pose调试";
    private const string MetadataPrefix = "AccessoryMountAuthoring|";
    private const string LegacyMetadataPrefix = "AccessoryAuthoring|";
    private const string SocketResourceId = "character.accessory.socket.prefab";
    private const string DraftCacheName = "AllMountDrafts";
    private const string DraftDirectionName = "CordDirection";
    private const string DraftCordName = "CordDimensions";

    private sealed class HostEntry
    {
        public string Id;
        public string Name;
        public string ResourceId;
        public string ArmsResourceId;
        public string MuzzlePath;
    }

    [Serializable]
    private sealed class MountDraft
    {
        public string Id;
        public AccessoryMountPoint Point;
        public AccessoryCharacterPresentation Presentation;
        public AccessoryTargets Target;
        public string HostId;
    }

    [SerializeField] private AccessoryMountSettingsSO _settings;
    [SerializeField] private AccessoryTargets _target = AccessoryTargets.Character;
    [SerializeField] private int _characterIndex;
    [SerializeField] private int _weaponIndex;
    [SerializeField] private string _selectedSlotId;
    [SerializeField] private AccessoryCharacterPresentation _characterPresentation;
    [SerializeField] private AccessoryAuthoringPreview _preview;
    [SerializeField] private List<MountDraft> _drafts = new List<MountDraft>();
    [SerializeField] private bool _accountMode;
    private readonly List<HostEntry> _characters = new List<HostEntry>();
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
        LoadCharacters();
        LoadWeapons();
        RefreshAccountChoices();
        Repaint();
    }

    public bool BuildPreview(AccessoryMountSettingsSO settings, AccessoryTargets target, string hostId, string slotId)
    {
        if (!settings || (target != AccessoryTargets.Character && target != AccessoryTargets.Weapon))
        {
            return false;
        }
        CaptureDrafts();
        if (_settings != settings)
        {
            _drafts.Clear();
        }
        _settings = settings;
        _target = target;
        _selectedSlotId = slotId;
        RefreshCatalog();
        List<HostEntry> hosts = GetHosts();
        for (int i = 0; i < hosts.Count; i++)
        {
            if (hosts[i].Id == hostId)
            {
                SetHostIndex(i);
                return BuildPreview();
            }
        }
        return false;
    }

    public bool BuildPreview()
    {
        if (!CanEditScene() || !_settings || GetHosts().Count == 0)
        {
            ShowNotification(new GUIContent("请在编辑模式打开 TestTimeline 场景。"));
            return false;
        }
        CaptureDrafts();
        HostEntry entry = GetHosts()[GetHostIndex()];
        if (_target == AccessoryTargets.Weapon)
        {
            _characterPresentation = AccessoryCharacterPresentation.BattleBody;
        }
        GameObject root = null;
        AccessoryAuthoringPreview next = null;
        try
        {
            root = new GameObject(PreviewRootName + "_搭建中");
            root.tag = "EditorOnly";
            Undo.RegisterCreatedObjectUndo(root, "搭建挂载点预览");
            Animator animator = null;
            SkinnedMeshRenderer skin = null;
            GameObject host;
            if (_target == AccessoryTargets.Character)
            {
                host = CreateCharacterHost(entry, root.transform, _characterPresentation, out animator, out skin);
            }
            else
            {
                GameObject source = LoadResource<GameObject>(entry.ResourceId);
                if (!source)
                {
                    throw new InvalidOperationException("预览武器模型未登记或不可加载。");
                }
                host = CreatePreviewModel(source, root.transform, "宿主_" + entry.Name, true);
            }
            Transform muzzle = _target == AccessoryTargets.Weapon ? FindMuzzle(host.transform, entry.MuzzlePath) : null;
            next = CreateInstance<AccessoryAuthoringPreview>();
            next.hideFlags = HideFlags.HideAndDontSave;
            next.Initialize(root, _settings, _target, entry.Id, host, animator, muzzle,
                _characterPresentation, skin, _selectedSlotId, LoadResource<GameObject>(SocketResourceId));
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
            HideOldPosePreview();
            SelectNode(next.Anchor ? next.Anchor : host.transform);
            EditorSceneManager.MarkSceneDirty(root.scene);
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
            if (root)
            {
                Undo.DestroyObjectImmediate(root);
            }
            Debug.LogException(exception);
            return false;
        }
    }

    public bool SwitchCharacterPresentation(AccessoryCharacterPresentation presentation)
    {
        if (presentation != AccessoryCharacterPresentation.BattleBody && presentation != AccessoryCharacterPresentation.FirstPersonArms)
        {
            return false;
        }
        RestorePreview();
        if (!_preview || _preview.Target != AccessoryTargets.Character || !CanEditScene())
        {
            _characterPresentation = presentation;
            return true;
        }
        if (_preview.Presentation == presentation)
        {
            _characterPresentation = presentation;
            return true;
        }
        HostEntry entry = null;
        for (int i = 0; i < _characters.Count; i++)
        {
            if (_characters[i].Id == _preview.HostId)
            {
                entry = _characters[i];
                break;
            }
        }
        if (entry == null)
        {
            return false;
        }
        GameObject replacement = null;
        try
        {
            replacement = CreateCharacterHost(entry, _preview.Root.transform, presentation,
                out Animator animator, out SkinnedMeshRenderer skin);
            GameObject previous = _preview.Host;
            replacement.transform.SetPositionAndRotation(previous.transform.position, previous.transform.rotation);
            if (!_preview.SwitchCharacterHost(replacement, animator, skin, presentation))
            {
                Undo.DestroyObjectImmediate(replacement);
                return false;
            }
            Undo.RecordObject(this, "切换角色预览表现");
            _characterPresentation = presentation;
            WriteMetadata();
            Undo.DestroyObjectImmediate(previous);
            SceneView.RepaintAll();
            Repaint();
            return true;
        }
        catch (Exception exception)
        {
            if (replacement && (!_preview || _preview.Host != replacement))
            {
                Undo.DestroyObjectImmediate(replacement);
            }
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
        for (int i = 0; i < _drafts.Count; i++)
        {
            if (_settings.FindHostSlot(_drafts[i].Target, _drafts[i].HostId, _drafts[i].Id) != null && (_drafts[i].Point == null || !_drafts[i].Point.IsValid))
            {
                ShowNotification(new GUIContent("挂载点存在无效坐标或缩放，请先修正。"));
                return false;
            }
        }
        Undo.RecordObject(_settings, "保存各角色与武器挂载点");
        for (int i = 0; i < _drafts.Count; i++)
        {
            MountDraft draft = _drafts[i];
            AccessoryMountSlot slot = _settings.FindHostSlot(draft.Target, draft.HostId, draft.Id);
            if (slot != null)
            {
                _settings.SaveHostPoint(draft.Target, draft.HostId, draft.Id, draft.Presentation, draft.Point);
            }
        }
        EditorUtility.SetDirty(_settings);
        AssetDatabase.SaveAssetIfDirty(_settings);
        ShowNotification(new GUIContent("已分别保存各角色与武器的挂载点。"));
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
        foreach (MountDraft existing in _drafts)
        {
            if (string.IsNullOrEmpty(existing.HostId))
            {
                AccessoryMountSlot original = _settings.FindSlot(existing.Id);
                existing.Target = original == null ? _preview.Target : original.Target;
                existing.HostId = existing.Target == _preview.Target ? _preview.HostId :
                    existing.Target == AccessoryTargets.Weapon ? AccessoryMountSettingsSO.DefaultWeaponHostId : AccessoryMountSettingsSO.DefaultCharacterHostId;
            }
        }
        Dictionary<string, AccessoryMountPoint> snapshots = _preview.GetMountSnapshots();
        foreach (KeyValuePair<string, AccessoryMountPoint> pair in snapshots)
        {
            MountDraft draft = null;
            for (int i = 0; i < _drafts.Count; i++)
            {
                MountDraft existing = _drafts[i];
                if (existing.Id == pair.Key && existing.Target == _preview.Target && existing.HostId == _preview.HostId &&
                    existing.Presentation == GetMountPresentation(_preview.Presentation))
                {
                    draft = _drafts[i];
                    break;
                }
            }
            if (draft == null)
            {
                draft = new MountDraft { Id = pair.Key, Presentation = GetMountPresentation(_preview.Presentation),
                    Target = _preview.Target, HostId = _preview.HostId };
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
        for (int i = 0; i < _drafts.Count; i++)
        {
            MountDraft draft = _drafts[i];
            if (_settings.FindHostSlot(draft.Target, draft.HostId, draft.Id) == null)
            {
                continue;
            }
            AccessoryMountPoint point = draft.Point;
            Transform node = CreateDraftNode(cache, draft.Id + "|" + (point == null ? "invalid" : ((int)point.Bone).ToString()) + "|" +
                (int)draft.Presentation + "|" + (int)draft.Target + "|" + draft.HostId);
            node.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
            if (point == null)
            {
                continue;
            }
            node.localPosition = point.Position;
            node.localRotation = Quaternion.Euler(point.EulerAngles);
            node.localScale = point.SocketScale;
            Transform direction = CreateDraftNode(node, DraftDirectionName);
            direction.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
            direction.localRotation = Quaternion.Euler(point.CordExitEulerAngles);
            Transform cord = CreateDraftNode(node, DraftCordName);
            cord.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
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
            AccessoryMountSlot original = data.Length > 0 ? _settings.FindSlot(data[0]) : null;
            AccessoryTargets target = data.Length > 3 ? (data[3] == "2" ? AccessoryTargets.Weapon : AccessoryTargets.Character) :
                original == null ? _target : original.Target;
            string hostId = data.Length > 4 ? data[4] : target == _target ? GetEditingHostId() :
                target == AccessoryTargets.Weapon ? AccessoryMountSettingsSO.DefaultWeaponHostId : AccessoryMountSettingsSO.DefaultCharacterHostId;
            if (data.Length < 2 || _settings.FindHostSlot(target, hostId, data[0]) == null)
            {
                continue;
            }
            AccessoryMountPoint point = null;
            if (int.TryParse(data[1], out int bone) && bone >= 0 && bone < (int)HumanBodyBones.LastBone)
            {
                point = new AccessoryMountPoint();
                point.SetBone((HumanBodyBones)bone);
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
            AccessoryCharacterPresentation presentation = data.Length > 2 && data[2] == "2"
                ? AccessoryCharacterPresentation.LobbyBody : AccessoryCharacterPresentation.BattleBody;
            _drafts.Add(new MountDraft { Id = data[0], Point = point, Presentation = presentation, Target = target, HostId = hostId });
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
        for (int i = 0; i < _drafts.Count; i++)
        {
            if (_drafts[i].Point != null && _drafts[i].Target == _target && _drafts[i].HostId == GetEditingHostId() &&
                _drafts[i].Presentation == GetMountPresentation(_characterPresentation))
            {
                result[_drafts[i].Id] = _drafts[i].Point.Clone();
            }
        }
        return result;
    }

    private static AccessoryCharacterPresentation GetMountPresentation(AccessoryCharacterPresentation presentation)
    {
        return presentation == AccessoryCharacterPresentation.LobbyBody
            ? AccessoryCharacterPresentation.LobbyBody : AccessoryCharacterPresentation.BattleBody;
    }

    private string GetEditingHostId()
    {
        List<HostEntry> hosts = GetHosts();
        return hosts.Count == 0 ? null : hosts[GetHostIndex()].Id;
    }

    private IReadOnlyList<AccessoryMountSlot> GetEditingSlots()
    {
        return _settings.GetHostSlots(_target, GetEditingHostId());
    }

    private AccessoryMountSlot FindEditingSlot(string id)
    {
        return _settings.FindHostSlot(_target, GetEditingHostId(), id);
    }

    private static bool CanEditScene()
    {
        return !EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().path == TestScenePath;
    }

    private bool CanEditPreview()
    {
        return CanEditScene() && _preview && _preview.Root && _preview.Root.scene == SceneManager.GetActiveScene()
            && _preview.Settings == _settings && _preview.Target == _target && _preview.HostId == GetEditingHostId() &&
            GetMountPresentation(_preview.Presentation) == GetMountPresentation(_characterPresentation);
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
            if (child.name.StartsWith(MetadataPrefix, StringComparison.Ordinal) || child.name.StartsWith(LegacyMetadataPrefix, StringComparison.Ordinal))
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
        bool legacy = metadata.name.StartsWith(LegacyMetadataPrefix, StringComparison.Ordinal);
        string[] data = metadata.name.Split('|');
        int targetIndex = legacy ? 3 : 2;
        int hostIndex = legacy ? 4 : 3;
        int presentationIndex = legacy ? 6 : 4;
        if (data.Length <= hostIndex || !int.TryParse(data[targetIndex], out int target) || (target != 1 && target != 2))
        {
            return;
        }
        AccessoryMountSettingsSO settings = AssetDatabase.LoadAssetAtPath<AccessoryMountSettingsSO>(AssetDatabase.GUIDToAssetPath(data[legacy ? 2 : 1]));
        if (!settings)
        {
            return;
        }
        int presentation = 0;
        if (data.Length > presentationIndex)
        {
            int.TryParse(data[presentationIndex], out presentation);
        }
        _settings = settings;
        _target = (AccessoryTargets)target;
        _characterPresentation = presentation == 2 ? AccessoryCharacterPresentation.LobbyBody :
            presentation == 1 ? AccessoryCharacterPresentation.FirstPersonArms : AccessoryCharacterPresentation.BattleBody;
        RefreshCatalog();
        List<HostEntry> hosts = GetHosts();
        HostEntry entry = null;
        for (int i = 0; i < hosts.Count; i++)
        {
            if (hosts[i].Id == data[hostIndex])
            {
                SetHostIndex(i);
                entry = hosts[i];
                break;
            }
        }
        ReadDraftCache(root);
        Animator animator = FindHumanoidAnimator(host.gameObject);
        SkinnedMeshRenderer skin = null;
        if (_target == AccessoryTargets.Character && _characterPresentation == AccessoryCharacterPresentation.FirstPersonArms)
        {
            skin = FindFirstPersonSkin(host.gameObject);
            animator = skin ? skin.GetComponentInParent<Animator>() : null;
        }
        Transform muzzle = _target == AccessoryTargets.Weapon ? FindMuzzle(host, entry == null ? null : entry.MuzzlePath) : null;
        Dictionary<string, AccessoryMountPoint> legacyDrafts = null;
        if (legacy && data.Length > 5 && int.TryParse(data[5], out int kind))
        {
            AccessoryMountSlot slot = FindFirstSlot((AccessoryKind)kind);
            if (slot != null)
            {
                _selectedSlotId = slot.Id;
                Transform anchor = root.transform.Find("04_金属底座_移动旋转缩放");
                if (!anchor)
                {
                    anchor = root.transform.Find("01_宿主共用挂点_移动旋转");
                }
                AccessoryMountBinding binding = _target == AccessoryTargets.Weapon
                    ? AccessoryMountBinding.CreateWeapon(host, muzzle)
                    : _characterPresentation == AccessoryCharacterPresentation.FirstPersonArms
                        ? AccessoryMountBinding.CreateFirstPerson(animator, skin) : AccessoryMountBinding.CreateCharacter(animator);
                if (anchor && binding.SupportsPoint(slot.Point))
                {
                    AccessoryMountPoint point = slot.Point.Clone();
                    AccessoryMountFrame frame = binding.GetFrame(point);
                    point.SetPose(frame.InverseTransformPoint(anchor.position), (Quaternion.Inverse(frame.Rotation) * anchor.rotation).eulerAngles);
                    Transform direction = anchor.Find(AccessoryAuthoringPreview.CordDirectionName);
                    if (direction)
                    {
                        point.SetSocketPose(anchor.localScale, direction.localEulerAngles);
                    }
                    legacyDrafts = new Dictionary<string, AccessoryMountPoint> { { slot.Id, point } };
                }
            }
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = root.transform.GetChild(i);
                if (child != host)
                {
                    Undo.DestroyObjectImmediate(child.gameObject);
                }
            }
        }
        else if (!legacy && data.Length > 5)
        {
            _selectedSlotId = data[5];
        }
        _preview = CreateInstance<AccessoryAuthoringPreview>();
        _preview.hideFlags = HideFlags.HideAndDontSave;
        _preview.Initialize(root, settings, _target, data[hostIndex], host.gameObject, animator, muzzle,
            _characterPresentation, skin, _selectedSlotId, LoadResource<GameObject>(SocketResourceId));
        if (legacyDrafts != null)
        {
            _preview.ApplyMountSnapshots(legacyDrafts);
        }
        CaptureDrafts();
        _selectedSlotId = _preview.SelectedSlotId;
        if (legacy)
        {
            WriteMetadata();
        }
    }

    private AccessoryMountSlot FindFirstSlot(AccessoryKind kind)
    {
        for (int i = 0; i < GetEditingSlots().Count; i++)
        {
            AccessoryMountSlot slot = GetEditingSlots()[i];
            if (slot != null && slot.Target == _target && slot.Kind == kind)
            {
                return slot;
            }
        }
        return null;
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
        Undo.RecordObject(metadata.gameObject, "记录挂载点预览状态");
        metadata.name = MetadataPrefix + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_settings)) + "|" +
            (int)_preview.Target + "|" + _preview.HostId + "|" + (int)_preview.Presentation + "|" + _preview.SelectedSlotId;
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
            if (slot.Kind == AccessoryKind.Wear)
            {
                Handles.DrawWireDisc(node.position, node.forward, size * 1.4f);
            }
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

    private void LoadCharacters()
    {
        _characters.Clear();
        GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        PlayerCharacterModelCtrl models = player ? player.GetComponent<PlayerCharacterModelCtrl>() : null;
        if (!models)
        {
            return;
        }
        SerializedProperty entries = new SerializedObject(models).FindProperty("_models");
        for (int i = 0; i < entries.arraySize; i++)
        {
            SerializedProperty entry = entries.GetArrayElementAtIndex(i);
            _characters.Add(new HostEntry
            {
                Id = entry.FindPropertyRelative("_modelId").stringValue,
                Name = entry.FindPropertyRelative("_displayName").stringValue,
                ResourceId = entry.FindPropertyRelative("_bodyResourceId").stringValue,
                ArmsResourceId = entry.FindPropertyRelative("_armsResourceId").stringValue
            });
        }
        _characterIndex = Mathf.Clamp(_characterIndex, 0, Mathf.Max(0, _characters.Count - 1));
    }

    private void LoadWeapons()
    {
        _weapons.Clear();
        string[] guids = AssetDatabase.FindAssets("t:WeaponDefinitionSO", new[] { "Assets/SO/Weapons" });
        for (int i = 0; i < guids.Length; i++)
        {
            WeaponDefinitionSO weapon = AssetDatabase.LoadAssetAtPath<WeaponDefinitionSO>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (!weapon || string.IsNullOrEmpty(weapon.Resources.WorldModelPrefabResourceId) ||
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

    private List<HostEntry> GetHosts()
    {
        return _target == AccessoryTargets.Character ? _characters : _weapons;
    }

    private int GetHostIndex()
    {
        int index = _target == AccessoryTargets.Character ? _characterIndex : _weaponIndex;
        return Mathf.Clamp(index, 0, Mathf.Max(0, GetHosts().Count - 1));
    }

    private void SetHostIndex(int index)
    {
        if (_target == AccessoryTargets.Character)
        {
            _characterIndex = index;
        }
        else
        {
            _weaponIndex = index;
        }
    }

    private static GameObject CreateCharacterHost(HostEntry entry, Transform parent,
        AccessoryCharacterPresentation presentation, out Animator animator, out SkinnedMeshRenderer skin)
    {
        skin = null;
        GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
        if (presentation != AccessoryCharacterPresentation.FirstPersonArms)
        {
            if (presentation == AccessoryCharacterPresentation.LobbyBody)
            {
                return CreateLobbyHost(entry, parent, out animator);
            }
            GameObject source = string.IsNullOrEmpty(entry.ResourceId) ? player : LoadResource<GameObject>(entry.ResourceId);
            if (!source)
            {
                throw new InvalidOperationException("角色目录中的全身资源未登记或不可加载：" + entry.Id);
            }
            GameObject body = CreatePreviewModel(source, parent, "宿主_" + entry.Name);
            try
            {
                if (string.IsNullOrEmpty(entry.ResourceId))
                {
                    KeepDefaultCharacter(body, player);
                }
                animator = FindHumanoidAnimator(body);
                if (!animator)
                {
                    throw new InvalidOperationException("角色全身预览缺少 Humanoid Animator：" + entry.Id);
                }
                return body;
            }
            catch
            {
                Undo.DestroyObjectImmediate(body);
                throw;
            }
        }

        PlayerCharacterModelCtrl models = player ? player.GetComponent<PlayerCharacterModelCtrl>() : null;
        Animator sourceAnimator = models ? models.FirstPersonAnimator : null;
        SkinnedMeshRenderer sourceSkin = models ? models.GetCurrentArmsRenderer() : null;
        SkinnedMeshRenderer sourceSleeve = models ? models.GetCurrentSleeveRenderer() : null;
        Transform sourceWeaponRoot = null;
        if (player)
        {
            foreach (PlayerAnimationView view in player.GetComponentsInChildren<PlayerAnimationView>(true))
            {
                if (view.CharacterAnimator == sourceAnimator)
                {
                    sourceWeaponRoot = view.WeaponRoot;
                    break;
                }
            }
        }
        if (!sourceAnimator || !sourceSkin || !sourceSleeve || !sourceWeaponRoot)
        {
            throw new InvalidOperationException("Player Prefab 的第一人称骨架、手臂或袖子引用不完整。");
        }
        GameObject host = CreatePreviewModel(player, parent, "宿主_" + entry.Name + "_第一人称手臂");
        try
        {
            animator = host.transform.Find(AnimationUtility.CalculateTransformPath(sourceAnimator.transform, player.transform))
                .GetComponent<Animator>();
            skin = host.transform.Find(AnimationUtility.CalculateTransformPath(sourceSkin.transform, player.transform))
                .GetComponent<SkinnedMeshRenderer>();
            SkinnedMeshRenderer sleeve = host.transform.Find(AnimationUtility.CalculateTransformPath(sourceSleeve.transform, player.transform))
                .GetComponent<SkinnedMeshRenderer>();
            Transform weaponRoot = host.transform.Find(AnimationUtility.CalculateTransformPath(sourceWeaponRoot, player.transform));
            if (!string.IsNullOrEmpty(entry.ArmsResourceId))
            {
                GameObject arms = LoadResource<GameObject>(entry.ArmsResourceId);
                SkinnedMeshRenderer armSource = arms ? arms.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
                Transform sleeveSource = arms ? arms.transform.Find("FirstPersonSleeve") : null;
                if (!armSource || !sleeveSource || !sleeveSource.TryGetComponent(out SkinnedMeshRenderer sleeveSkin))
                {
                    throw new InvalidOperationException("角色已适配手臂资源缺少手臂或袖子：" + entry.ArmsResourceId);
                }
                Dictionary<string, Transform> bones = new Dictionary<string, Transform>(StringComparer.Ordinal);
                Transform[] transforms = animator.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < transforms.Length; i++)
                {
                    bones[transforms[i].name] = transforms[i];
                }
                ApplyFirstPersonSkin(skin, armSource, bones, false);
                ApplyFirstPersonSkin(sleeve, sleeveSkin, bones, true);
            }
            HashSet<string> rendererPaths = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> hierarchyPaths = new HashSet<string>(StringComparer.Ordinal);
            KeepSourceHierarchy(animator.transform, host.transform, hierarchyPaths);
            KeepSourceHierarchy(weaponRoot, host.transform, hierarchyPaths);
            KeepPreviewSkin(skin, host.transform, rendererPaths, hierarchyPaths);
            KeepPreviewSkin(sleeve, host.transform, rendererPaths, hierarchyPaths);
            PrunePreviewParts(host, rendererPaths, hierarchyPaths);
            Animator[] previewAnimators = host.GetComponentsInChildren<Animator>(true);
            for (int i = previewAnimators.Length - 1; i >= 0; i--)
            {
                if (previewAnimators[i] != animator)
                {
                    Undo.DestroyObjectImmediate(previewAnimators[i]);
                }
            }
            for (Transform current = skin.transform; current; current = current.parent)
            {
                current.gameObject.SetActive(true);
                if (current == host.transform)
                {
                    break;
                }
            }
            for (Transform current = sleeve.transform; current && current != host.transform; current = current.parent)
            {
                current.gameObject.SetActive(true);
            }
            PrepareFirstPersonHold(animator, weaponRoot);
            return host;
        }
        catch
        {
            Undo.DestroyObjectImmediate(host);
            throw;
        }
    }

    private static GameObject CreateLobbyHost(HostEntry entry, Transform parent, out Animator animator)
    {
        GameObject lobby = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/LobbyPlayer.prefab");
        GameObject source = entry.Id == "character.anbi" ? lobby : LoadResource<GameObject>(entry.Id + ".prefab");
        if (!source)
        {
            throw new InvalidOperationException("大厅模型的实际加载资源不可用：" + entry.Id);
        }
        GameObject host = CreatePreviewModel(source, parent, "宿主_" + entry.Name + "_大厅");
        animator = FindHumanoidAnimator(host);
        if (!animator)
        {
            Undo.DestroyObjectImmediate(host);
            throw new InvalidOperationException("大厅模型缺少 Humanoid Animator：" + entry.Id);
        }
        foreach (Renderer renderer in host.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.transform.IsChildOf(animator.transform))
            {
                renderer.enabled = false;
            }
        }
        return host;
    }

    private static void ApplyFirstPersonSkin(SkinnedMeshRenderer target, SkinnedMeshRenderer source,
        Dictionary<string, Transform> bones, bool copyScale)
    {
        Transform[] sourceBones = source.bones;
        Transform[] mapped = new Transform[sourceBones.Length];
        for (int i = 0; i < sourceBones.Length; i++)
        {
            if (!sourceBones[i] || !bones.TryGetValue(sourceBones[i].name, out mapped[i]))
            {
                throw new InvalidOperationException("第一人称适配网格包含无法映射的骨骼。");
            }
        }
        if (!source.sharedMesh || !source.rootBone || !bones.TryGetValue(source.rootBone.name, out Transform rootBone))
        {
            throw new InvalidOperationException("第一人称适配网格缺少网格或根骨骼。");
        }
        target.sharedMesh = source.sharedMesh;
        target.sharedMaterials = source.sharedMaterials;
        target.bones = mapped;
        target.rootBone = rootBone;
        target.enabled = true;
        target.forceRenderingOff = false;
        if (copyScale)
        {
            target.transform.localScale = source.transform.localScale;
        }
    }

    private static void PrepareFirstPersonHold(Animator animator, Transform weaponRoot)
    {
        WeaponDefinitionSO weapon = LoadResource<WeaponDefinitionSO>(
            "weapon." + AccessoryMountSettingsSO.DefaultWeaponHostId + ".data");
        if (!weapon)
        {
            throw new InvalidOperationException("第一人称持枪预览缺少默认枪械数据。");
        }
        RuntimeAnimatorController controller = LoadResource<RuntimeAnimatorController>(
            weapon.Animation.CharacterAnimatorControllerResourceId);
        GameObject prefab = LoadResource<GameObject>(weapon.Resources.FirstPersonPrefabResourceId);
        Transform weaponBone = weaponRoot ? weaponRoot.parent : null;
        if (!controller || !prefab || !weaponBone)
        {
            throw new InvalidOperationException("第一人称持枪预览缺少正式动画、枪械模型或持枪骨骼。");
        }
        animator.runtimeAnimatorController = controller;
        WeaponView.InitializeIdlePose(animator);
        weaponBone.SetPositionAndRotation(weaponBone.position + animator.transform.TransformVector(weapon.Ik.WeaponPositionOffset),
            weaponBone.rotation * weapon.Ik.WeaponRotationOffset);
        GameObject gun = CreatePreviewModel(prefab, weaponRoot, "持枪参照_" + weapon.Basic.WeaponName, true);
        gun.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        gun.transform.localScale = Vector3.one;
        animator.enabled = false;
    }

    private static void KeepPreviewSkin(SkinnedMeshRenderer skin, Transform root,
        HashSet<string> rendererPaths, HashSet<string> hierarchyPaths)
    {
        rendererPaths.Add(AnimationUtility.CalculateTransformPath(skin.transform, root));
        KeepSourceHierarchy(skin.transform, root, hierarchyPaths);
        KeepSourceHierarchy(skin.rootBone, root, hierarchyPaths);
        Transform[] bones = skin.bones;
        for (int i = 0; i < bones.Length; i++)
        {
            KeepSourceHierarchy(bones[i], root, hierarchyPaths);
        }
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

    private static void KeepDefaultCharacter(GameObject model, GameObject sourcePlayer)
    {
        PlayerCharacterModelCtrl models = sourcePlayer.GetComponent<PlayerCharacterModelCtrl>();
        PlayerWeaponViewCtrl weapons = sourcePlayer.GetComponent<PlayerWeaponViewCtrl>();
        Animator bodyAnimator = models ? models.CurrentBodyAnimator : null;
        if (!bodyAnimator || !bodyAnimator.isHuman)
        {
            throw new InvalidOperationException("玩家 Prefab 没有可供预览的第三人称 Humanoid 身体。");
        }
        Transform firstPersonRoot = models.FirstPersonVisualRoot;
        Transform weaponRoot = weapons ? weapons.ThirdPersonWeaponRoot : null;
        Renderer arms = models.GetCurrentArmsRenderer();
        Renderer sleeves = models.GetCurrentSleeveRenderer();
        HashSet<string> bodyPaths = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> hierarchyPaths = new HashSet<string>(StringComparer.Ordinal);
        KeepSourceHierarchy(bodyAnimator.transform, sourcePlayer.transform, hierarchyPaths);
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            KeepSourceHierarchy(bodyAnimator.GetBoneTransform((HumanBodyBones)i), sourcePlayer.transform, hierarchyPaths);
        }
        Renderer[] bodyRenderers = bodyAnimator.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            Renderer renderer = bodyRenderers[i];
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
            {
                continue;
            }
            Transform current = renderer.transform;
            if (renderer == arms || renderer == sleeves ||
                (firstPersonRoot && current.IsChildOf(firstPersonRoot)) ||
                (weaponRoot && current.IsChildOf(weaponRoot)))
            {
                continue;
            }
            bodyPaths.Add(AnimationUtility.CalculateTransformPath(current, sourcePlayer.transform));
            KeepSourceHierarchy(current, sourcePlayer.transform, hierarchyPaths);
            if (renderer is SkinnedMeshRenderer skin)
            {
                KeepSourceHierarchy(skin.rootBone, sourcePlayer.transform, hierarchyPaths);
                Transform[] bones = skin.bones;
                for (int bone = 0; bone < bones.Length; bone++)
                {
                    KeepSourceHierarchy(bones[bone], sourcePlayer.transform, hierarchyPaths);
                }
            }
        }
        if (bodyPaths.Count == 0)
        {
            throw new InvalidOperationException("玩家 Prefab 的第三人称身体没有可保留的网格。");
        }
        PrunePreviewParts(model, bodyPaths, hierarchyPaths);
    }

    private static void PrunePreviewParts(GameObject model, HashSet<string> rendererPaths, HashSet<string> hierarchyPaths)
    {
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        for (int i = renderers.Length - 1; i >= 0; i--)
        {
            Renderer renderer = renderers[i];
            string path = AnimationUtility.CalculateTransformPath(renderer.transform, model.transform);
            if ((!rendererPaths.Contains(path)) || (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer)))
            {
                Undo.DestroyObjectImmediate(renderer);
            }
        }
        ParticleSystem[] particles = model.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = particles.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(particles[i]);
        }
        Light[] lights = model.GetComponentsInChildren<Light>(true);
        for (int i = lights.Length - 1; i >= 0; i--)
        {
            Undo.DestroyObjectImmediate(lights[i]);
        }
        Transform[] transforms = model.GetComponentsInChildren<Transform>(true);
        for (int i = transforms.Length - 1; i >= 0; i--)
        {
            Transform current = transforms[i];
            if (!current || current == model.transform)
            {
                continue;
            }
            string path = AnimationUtility.CalculateTransformPath(current, model.transform);
            if (!hierarchyPaths.Contains(path))
            {
                Undo.DestroyObjectImmediate(current.gameObject);
            }
        }
    }

    private static void KeepSourceHierarchy(Transform current, Transform root, HashSet<string> paths)
    {
        if (!current || (current != root && !current.IsChildOf(root)))
        {
            return;
        }
        while (current)
        {
            paths.Add(AnimationUtility.CalculateTransformPath(current, root));
            if (current == root)
            {
                return;
            }
            current = current.parent;
        }
    }

    private static Animator FindHumanoidAnimator(GameObject model)
    {
        Animator[] animators = model.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            if (animators[i].isHuman)
            {
                return animators[i];
            }
        }
        return null;
    }

    private static SkinnedMeshRenderer FindFirstPersonSkin(GameObject model)
    {
        SkinnedMeshRenderer[] skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skins.Length; i++)
        {
            if (skins[i].name != "FirstPersonSleeve" && skins[i].sharedMesh && skins[i].GetComponentInParent<Animator>())
            {
                return skins[i];
            }
        }
        return null;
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
            if (roots[i].name == name)
            {
                return roots[i];
            }
        }
        return null;
    }

    private static void HideOldPosePreview()
    {
        GameObject oldPose = FindSceneRoot(PoseRootName);
        if (!oldPose || !oldPose.activeSelf)
        {
            return;
        }
        Undo.RecordObject(oldPose, "隐藏旧 Pose 调试层级");
        oldPose.SetActive(false);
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
