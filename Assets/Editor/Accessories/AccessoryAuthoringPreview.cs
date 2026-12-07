using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class AccessoryAuthoringPreview : ScriptableObject
{
    public const string MountNodePrefix = "挂载点|";
    public const string CordDirectionName = "出绳方向_旋转";
    private const string SocketModelName = "金属半球模型";
    private const string DraftNodePrefix = "挂点草稿|";
    private const string DraftDirectionName = "出绳方向草稿";
    private const string DraftCordName = "绳子尺寸草稿";
    private const float SocketDiameter = 0.006f;

    [SerializeField] private GameObject _root;
    [SerializeField] private AccessoryMountSettingsSO _settings;
    [SerializeField] private AccessoryTargets _target;
    [SerializeField] private string _hostId;
    [SerializeField] private GameObject _host;
    [SerializeField] private Animator _animator;
    [SerializeField] private Transform _muzzle;
    [SerializeField] private AccessoryCharacterPresentation _presentation;
    [SerializeField] private SkinnedMeshRenderer _firstPersonSkin;
    [SerializeField] private string _selectedSlotId;
    [SerializeField] private GameObject _socketPrefab;
    [SerializeField] private List<MountNode> _nodes = new List<MountNode>();
    [NonSerialized] private AccessoryMountBinding _binding;
    [NonSerialized] private AccessoryDefinitionSO _sampleDefinition;
    [NonSerialized] private GameObject _sampleRoot;
    [NonSerialized] private AccessoryVisualCtrl _sampleVisual;
    [NonSerialized] private Transform _sampleAnchor;
    [NonSerialized] private string _sampleSlotId;

    public GameObject AccessoryPreviewRoot { get { return _sampleRoot; } }

    public GameObject Root { get { return _root; } }
    public AccessoryMountSettingsSO Settings { get { return _settings; } }
    public AccessoryTargets Target { get { return _target; } }
    public string HostId { get { return _hostId; } }
    public GameObject Host { get { return _host; } }
    public AccessoryCharacterPresentation Presentation { get { return _presentation; } }
    public string SelectedSlotId { get { return _selectedSlotId; } }
    public Transform Anchor
    {
        get
        {
            MountNode node = FindNode(_selectedSlotId);
            return node != null ? node.Anchor : null;
        }
    }
    public Transform SocketPlacement
    {
        get
        {
            AccessoryMountSlot slot = FindSelectedSlot();
            return slot != null && slot.Kind == AccessoryKind.Suspended ? Anchor : null;
        }
    }
    public Transform CordDirection
    {
        get
        {
            MountNode node = FindNode(_selectedSlotId);
            return node != null ? node.CordDirection : null;
        }
    }
    public AccessoryMountPoint MountPoint
    {
        get
        {
            MountNode node = FindNode(_selectedSlotId);
            return node != null ? node.Point : null;
        }
    }
    public bool SupportsMount
    {
        get
        {
            AccessoryMountBinding binding = CreateBinding();
            return binding != null && binding.SupportsPoint(MountPoint);
        }
    }

    private void OnEnable()
    {
        EditorApplication.update += UpdateAuthoring;
    }

    private void OnDisable()
    {
        EditorApplication.update -= UpdateAuthoring;
        ClearAccessoryPreview();
    }

    public bool ShowAccessoryPreview(AccessoryDefinitionSO definition, GameObject prefab, Material cordMaterial)
    {
        if (!definition)
        {
            ClearAccessoryPreview();
            return true;
        }
        AccessoryMountSlot slot = FindSelectedSlot();
        if (!CanEditInActiveScene() || slot == null || !prefab || definition.Kind != slot.Kind ||
            !definition.Supports(_target) || (definition.Kind == AccessoryKind.Suspended && !cordMaterial))
        {
            return false;
        }
        if (_sampleRoot && _sampleDefinition == definition && _sampleSlotId == slot.Id)
        {
            RefreshAccessoryPreview();
            return true;
        }
        ClearAccessoryPreview();
        _sampleDefinition = definition;
        _sampleSlotId = slot.Id;
        _sampleRoot = new GameObject("试看挂件_" + definition.DisplayName);
        _sampleRoot.tag = "EditorOnly";
        _sampleRoot.hideFlags = HideFlags.HideAndDontSave;
        _sampleRoot.transform.SetParent(_root.transform, false);
        _sampleAnchor = new GameObject("试看锚点").transform;
        _sampleAnchor.SetParent(_sampleRoot.transform, false);
        Transform wrapper = new GameObject("试看模型位姿").transform;
        wrapper.SetParent(_sampleRoot.transform, false);
        Instantiate(prefab, wrapper, false);
        TubePathRenderer cord = null;
        if (definition.Kind == AccessoryKind.Suspended)
        {
            GameObject line = new GameObject("试看绳子");
            line.transform.SetParent(_sampleRoot.transform, false);
            cord = line.AddComponent<TubePathRenderer>();
            cord.SharedMaterial = cordMaterial;
        }
        _sampleVisual = _sampleRoot.AddComponent<AccessoryVisualCtrl>();
        _sampleVisual.Initialize(definition, wrapper, _sampleAnchor, cord);
        if (definition.Kind == AccessoryKind.Suspended && _socketPrefab)
        {
            Transform socket = new GameObject("试看底座").transform;
            socket.SetParent(_sampleRoot.transform, false);
            Instantiate(_socketPrefab, socket, false);
            _sampleVisual.BindSocket(socket);
        }
        RefreshAccessoryPreview();
        SceneView.RepaintAll();
        return true;
    }

    public void ClearAccessoryPreview()
    {
        if (_sampleRoot)
        {
            DestroyImmediate(_sampleRoot);
        }
        _sampleRoot = null;
        _sampleVisual = null;
        _sampleAnchor = null;
        _sampleDefinition = null;
        _sampleSlotId = null;
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (_nodes[i].SocketModel)
            {
                _nodes[i].SocketModel.gameObject.SetActive(true);
            }
        }
    }

    private void RefreshAccessoryPreview()
    {
        if (!_sampleRoot || !_sampleVisual)
        {
            return;
        }
        if (_sampleSlotId != _selectedSlotId || FindSelectedSlot() == null || !_root || Application.isPlaying)
        {
            ClearAccessoryPreview();
            return;
        }
        MountNode node = FindNode(_selectedSlotId);
        AccessoryMountPoint point = CaptureNode(node);
        if (point == null)
        {
            _sampleRoot.SetActive(false);
            return;
        }
        _sampleRoot.SetActive(true);
        _sampleVisual.BindMount(CreateBinding(), point);
        _sampleVisual.TickSimulation(0f);
        if (node.SocketModel)
        {
            node.SocketModel.gameObject.SetActive(false);
        }
    }

    public void Initialize(GameObject root, AccessoryMountSettingsSO settings, AccessoryTargets target,
        string hostId, GameObject host, Animator animator, Transform muzzle,
        AccessoryCharacterPresentation presentation, SkinnedMeshRenderer skin, string selectedSlotId,
        GameObject socketPrefab)
    {
        if (_root != root)
        {
            _nodes = new List<MountNode>();
        }
        _root = root;
        _settings = settings;
        _target = target;
        _hostId = hostId;
        _host = host;
        _animator = animator;
        _muzzle = muzzle;
        _presentation = presentation;
        _firstPersonSkin = skin;
        _selectedSlotId = selectedSlotId;
        _socketPrefab = socketPrefab;
        _binding = null;
        if (_nodes == null)
        {
            _nodes = new List<MountNode>();
        }
        if (!CanEditInActiveScene())
        {
            return;
        }
        ReconcileNodes();
        if (!SelectSlot(selectedSlotId))
        {
            _selectedSlotId = _nodes.Count > 0 ? _nodes[0].SlotId : null;
        }
        CaptureDrafts();
        RefreshMountVisibility();
    }

    public bool SelectSlot(string slotId)
    {
        AccessoryMountSlot slot = _settings ? _settings.FindHostSlot(_target, _hostId, slotId) : null;
        if (slot == null || slot.Target != _target)
        {
            return false;
        }
        if (CanEditInActiveScene() && FindNode(slotId) == null)
        {
            AddMountNode(slot);
        }
        MountNode node = FindNode(slotId);
        if (node == null || !node.Anchor)
        {
            return false;
        }
        CaptureDrafts();
        _selectedSlotId = slotId;
        SceneView.RepaintAll();
        return true;
    }

    public AccessoryMountPoint GetCurrentMountSnapshot()
    {
        return CaptureNode(FindNode(_selectedSlotId));
    }

    public Dictionary<string, AccessoryMountPoint> GetMountSnapshots()
    {
        Dictionary<string, AccessoryMountPoint> snapshots = new Dictionary<string, AccessoryMountPoint>(
            StringComparer.Ordinal);
        for (int i = 0; i < _nodes.Count; i++)
        {
            MountNode node = _nodes[i];
            AccessoryMountPoint snapshot = CaptureNode(node);
            if (snapshot == null)
            {
                snapshots[node.SlotId] = null;
                continue;
            }
            snapshots[node.SlotId] = snapshot;
            if (CanEditInActiveScene())
            {
                node.Point = snapshot.Clone();
                WriteDraft(node);
            }
        }
        return snapshots;
    }

    public void ApplyMountSnapshots(IDictionary<string, AccessoryMountPoint> snapshots)
    {
        if (!CanEditInActiveScene() || snapshots == null)
        {
            return;
        }
        Undo.RecordObjects(GetEditableObjects(), "恢复共用挂点草稿");
        for (int i = 0; i < _nodes.Count; i++)
        {
            MountNode node = _nodes[i];
            if (!snapshots.TryGetValue(node.SlotId, out AccessoryMountPoint point) ||
                point == null || !point.IsValid)
            {
                continue;
            }
            node.Point = point.Clone();
            ApplyNodePose(node);
            WriteDraft(node);
        }
        SceneView.RepaintAll();
    }

    public void SetMountBone(HumanBodyBones bone)
    {
        if (!CanEditInActiveScene() || _target != AccessoryTargets.Character ||
            bone < 0 || bone >= HumanBodyBones.LastBone)
        {
            return;
        }
        MountNode node = FindNode(_selectedSlotId);
        AccessoryMountPoint snapshot = CaptureNode(node);
        if (snapshot == null || snapshot.Bone == bone)
        {
            return;
        }
        Undo.RecordObjects(GetEditableObjects(), "调整安装点人体部位");
        node.Point = snapshot;
        node.Point.SetBone(bone);
        ApplyNodePose(node);
        WriteDraft(node);
        RenameNode(node);
        SceneView.RepaintAll();
    }

    public void SetAccessoryScale(float scale)
    {
        if (!CanEditInActiveScene())
        {
            return;
        }
        MountNode node = FindNode(_selectedSlotId);
        AccessoryMountPoint snapshot = CaptureNode(node);
        if (snapshot == null)
        {
            return;
        }
        snapshot.SetAccessoryScale(scale);
        Undo.RecordObjects(GetEditableObjects(), "调整挂点的挂件大小倍数");
        node.Point = snapshot;
        WriteDraft(node);
        RefreshAccessoryPreview();
        SceneView.RepaintAll();
    }

    public void SetCordDimensions(float length, float width)
    {
        if (!CanEditInActiveScene())
        {
            return;
        }
        MountNode node = FindNode(_selectedSlotId);
        AccessoryMountPoint snapshot = CaptureNode(node);
        if (snapshot == null)
        {
            return;
        }
        snapshot.SetCordDimensions(length, width);
        Undo.RecordObjects(GetEditableObjects(), "调整挂点绳长和直径");
        node.Point = snapshot;
        WriteDraft(node);
        SceneView.RepaintAll();
    }

    public bool SaveSharedMount()
    {
        if (!CanEditInActiveScene() || CreateBinding() == null)
        {
            return false;
        }
        Dictionary<string, AccessoryMountPoint> snapshots = new Dictionary<string, AccessoryMountPoint>(
            StringComparer.Ordinal);
        IReadOnlyList<AccessoryMountSlot> slots = _settings.GetHostSlots(_target, _hostId);
        for (int i = 0; i < slots.Count; i++)
        {
            AccessoryMountSlot slot = slots[i];
            if (slot == null || slot.Target != _target)
            {
                continue;
            }
            AccessoryMountPoint snapshot = CaptureNode(FindNode(slot.Id));
            if (snapshot == null || !snapshot.IsValid)
            {
                Debug.LogError("共用安装点数据无效，位置和旋转必须有效，底座缩放必须在 0.01 至 1000 之间。", _settings);
                return false;
            }
            snapshots[slot.Id] = snapshot;
        }
        Undo.RecordObject(_settings, "保存共用安装点");
        Undo.RecordObjects(GetEditableObjects(), "保存安装点草稿");
        foreach (KeyValuePair<string, AccessoryMountPoint> entry in snapshots)
        {
            AccessoryMountSlot slot = _settings.FindHostSlot(_target, _hostId, entry.Key);
            _settings.SaveHostPoint(_target, _hostId, entry.Key, _presentation, entry.Value);
            MountNode node = FindNode(entry.Key);
            node.Point = entry.Value.Clone();
            WriteDraft(node);
        }
        EditorUtility.SetDirty(_settings);
        if (EditorUtility.IsPersistent(_settings))
        {
            AssetDatabase.SaveAssetIfDirty(_settings);
        }
        SceneView.RepaintAll();
        return true;
    }

    public bool HasUnsavedSharedMount()
    {
        if (!_settings)
        {
            return false;
        }
        IReadOnlyList<AccessoryMountSlot> slots = _settings.GetHostSlots(_target, _hostId);
        for (int i = 0; i < slots.Count; i++)
        {
            AccessoryMountSlot slot = slots[i];
            if (slot != null && slot.Target == _target &&
                !ArePointsEqual(CaptureNode(FindNode(slot.Id)), slot.GetPoint(_presentation)))
            {
                return true;
            }
        }
        return false;
    }

    public void ApplySavedSharedMount()
    {
        if (!CanEditInActiveScene())
        {
            return;
        }
        Undo.RecordObjects(GetEditableObjects(), "读取已保存共用安装点");
        for (int i = 0; i < _nodes.Count; i++)
        {
            MountNode node = _nodes[i];
            AccessoryMountSlot slot = _settings.FindHostSlot(_target, _hostId, node.SlotId);
            if (slot == null || slot.Target != _target)
            {
                continue;
            }
            node.Point = slot.GetPoint(_presentation).Clone();
            ApplyNodePose(node);
            WriteDraft(node);
            RenameNode(node);
        }
        SceneView.RepaintAll();
    }

    public void RefreshMountVisibility()
    {
        if (!CanEditInActiveScene())
        {
            return;
        }
        AccessoryMountBinding binding = CreateBinding();
        for (int i = 0; i < _nodes.Count; i++)
        {
            MountNode node = _nodes[i];
            if (!node.Anchor)
            {
                continue;
            }
            bool visible = binding != null && binding.SupportsPoint(node.Point);
            if (node.Anchor.gameObject.activeSelf != visible)
            {
                if (visible)
                {
                    ApplyNodePose(node);
                }
                else
                {
                    node.Anchor.gameObject.SetActive(false);
                }
            }
            RefreshSocketModel(node);
        }
    }

    public bool SwitchCharacterHost(GameObject host, Animator animator, SkinnedMeshRenderer skin,
        AccessoryCharacterPresentation presentation)
    {
        if (!CanEditInActiveScene() || _target != AccessoryTargets.Character || !host || !animator)
        {
            return false;
        }
        AccessoryMountBinding binding = CreateHostBinding(host, animator, null, presentation, skin);
        if (binding == null || !CaptureDrafts())
        {
            return false;
        }
        Undo.RecordObjects(GetEditableObjects(), "切换完整模型与第一人称手臂");
        _host = host;
        _animator = animator;
        _firstPersonSkin = skin;
        _presentation = presentation;
        _binding = binding;
        for (int i = 0; i < _nodes.Count; i++)
        {
            ApplyNodePose(_nodes[i]);
            WriteDraft(_nodes[i]);
        }
        SceneView.RepaintAll();
        return true;
    }

    public void AddMountNode(AccessoryMountSlot slot)
    {
        if (!CanEditInActiveScene() || slot == null || slot.Target != _target ||
            _settings.FindHostSlot(_target, _hostId, slot.Id) == null)
        {
            return;
        }
        MountNode node = FindNode(slot.Id);
        if (node != null && node.Anchor)
        {
            RenameNode(node);
            return;
        }
        if (node != null)
        {
            _nodes.Remove(node);
        }
        string prefix = MountNodePrefix + slot.Id + "|";
        Transform anchor = FindChildWithPrefix(_root.transform, prefix);
        bool created = !anchor;
        if (created)
        {
            anchor = CreateNode(_root.transform, prefix + slot.DisplayName);
        }
        node = new MountNode
        {
            SlotId = slot.Id,
            Point = slot.GetPoint(_presentation).Clone(),
            Anchor = anchor
        };
        node.DraftData = FindChildWithPrefix(anchor, DraftNodePrefix);
        if (node.DraftData)
        {
            node.DraftDirection = node.DraftData.Find(DraftDirectionName);
            ReadDraft(node);
        }
        else
        {
            ReadBoneFromName(node, anchor.name);
        }
        _nodes.Add(node);
        EnsureSocketNodes(node, slot.Kind);
        EnsureDraftNodes(node);
        if (created)
        {
            ApplyNodePose(node);
        }
        else
        {
            AccessoryMountPoint snapshot = CaptureNode(node);
            if (snapshot != null)
            {
                node.Point = snapshot;
            }
        }
        WriteDraft(node);
        RenameNode(node);
        RefreshMountVisibility();
    }

    public void RemoveMountNode(string slotId)
    {
        if (!CanEditInActiveScene())
        {
            return;
        }
        MountNode node = FindNode(slotId);
        if (node == null)
        {
            return;
        }
        Undo.RecordObject(this, "移除共用安装点预览");
        if (node.Anchor)
        {
            Undo.DestroyObjectImmediate(node.Anchor.gameObject);
        }
        _nodes.Remove(node);
        if (string.Equals(_selectedSlotId, slotId, StringComparison.Ordinal))
        {
            _selectedSlotId = _nodes.Count > 0 ? _nodes[0].SlotId : null;
        }
        SceneView.RepaintAll();
    }

    public void AlignSocketToSurface()
    {
        if (!CanEditInActiveScene() || !Anchor || !SupportsMount)
        {
            return;
        }
        Undo.RecordObject(Anchor, "安装点贴合宿主表面");
        Anchor.rotation = AccessorySurfaceGeometry.GetMountRotation(
            _host, Anchor.position, Anchor.rotation);
        CaptureDrafts();
        SceneView.RepaintAll();
    }

    public void ResetAfterUndo()
    {
        _binding = null;
        if (!CanEditInActiveScene())
        {
            return;
        }
        ReconcileNodes();
        CaptureDrafts();
        RefreshMountVisibility();
        SceneView.RepaintAll();
    }

    public AccessoryMountBinding CreateBinding()
    {
        if (_binding == null)
        {
            _binding = CreateHostBinding(_host, _animator, _muzzle, _presentation, _firstPersonSkin);
        }
        return _binding;
    }

    private AccessoryMountBinding CreateHostBinding(GameObject host, Animator animator, Transform muzzle,
        AccessoryCharacterPresentation presentation, SkinnedMeshRenderer skin)
    {
        if (!host)
        {
            return null;
        }
        if (_target == AccessoryTargets.Weapon)
        {
            return AccessoryMountBinding.CreateWeapon(host.transform, muzzle);
        }
        if (_target != AccessoryTargets.Character || !animator)
        {
            return null;
        }
        if (presentation == AccessoryCharacterPresentation.FirstPersonArms)
        {
            return skin && skin.sharedMesh ? AccessoryMountBinding.CreateFirstPerson(animator, skin) : null;
        }
        return animator.isHuman ? AccessoryMountBinding.CreateCharacter(animator) : null;
    }

    private bool CanEditInActiveScene()
    {
        Scene scene = SceneManager.GetActiveScene();
        return _root && _settings && !EditorApplication.isPlayingOrWillChangePlaymode &&
            scene.path == AccessoryAuthoringWindow.TestScenePath && _root.scene == scene;
    }

    private void ReconcileNodes()
    {
        for (int i = _nodes.Count - 1; i >= 0; i--)
        {
            AccessoryMountSlot slot = _settings.FindHostSlot(_target, _hostId, _nodes[i].SlotId);
            if (slot == null || slot.Target != _target || !_nodes[i].Anchor)
            {
                RemoveMountNode(_nodes[i].SlotId);
            }
        }
        for (int i = _root.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = _root.transform.GetChild(i);
            if (!child.name.StartsWith(MountNodePrefix, StringComparison.Ordinal))
            {
                continue;
            }
            string[] data = child.name.Split('|');
            AccessoryMountSlot slot = data.Length > 1 ? _settings.FindHostSlot(_target, _hostId, data[1]) : null;
            if (slot == null || slot.Target != _target)
            {
                Undo.DestroyObjectImmediate(child.gameObject);
            }
        }
        IReadOnlyList<AccessoryMountSlot> slots = _settings.GetHostSlots(_target, _hostId);
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null && slots[i].Target == _target)
            {
                AddMountNode(slots[i]);
            }
        }
    }

    private MountNode FindNode(string slotId)
    {
        if (string.IsNullOrEmpty(slotId) || _nodes == null)
        {
            return null;
        }
        for (int i = 0; i < _nodes.Count; i++)
        {
            if (string.Equals(_nodes[i].SlotId, slotId, StringComparison.Ordinal))
            {
                return _nodes[i];
            }
        }
        return null;
    }

    private AccessoryMountSlot FindSelectedSlot()
    {
        return _settings ? _settings.FindHostSlot(_target, _hostId, _selectedSlotId) : null;
    }

    private AccessoryMountPoint CaptureNode(MountNode node)
    {
        if (node == null || node.Point == null || !node.Anchor)
        {
            return null;
        }
        AccessoryMountPoint snapshot = node.Point.Clone();
        AccessoryMountBinding binding = CreateBinding();
        if (binding == null || !binding.SupportsPoint(snapshot))
        {
            return snapshot;
        }
        if (!IsFinite(node.Anchor.position) || !IsFinite(node.Anchor.eulerAngles))
        {
            return null;
        }
        AccessoryMountFrame frame = binding.GetFrame(snapshot);
        snapshot.SetPose(frame.InverseTransformPoint(node.Anchor.position),
            (Quaternion.Inverse(frame.Rotation) * node.Anchor.rotation).eulerAngles);
        AccessoryMountSlot slot = _settings ? _settings.FindHostSlot(_target, _hostId, node.SlotId) : null;
        if (slot != null && slot.Kind == AccessoryKind.Suspended)
        {
            Vector3 scale = node.Anchor.localScale;
            if (!node.CordDirection || !IsValidScale(scale) || !IsFinite(node.CordDirection.localEulerAngles))
            {
                return null;
            }
            snapshot.SetSocketPose(scale, node.CordDirection.localEulerAngles);
        }
        return snapshot.IsValid ? snapshot : null;
    }

    private bool CaptureDrafts()
    {
        bool valid = true;
        for (int i = 0; i < _nodes.Count; i++)
        {
            MountNode node = _nodes[i];
            AccessoryMountPoint snapshot = CaptureNode(node);
            if (snapshot == null)
            {
                valid = false;
                continue;
            }
            node.Point = snapshot;
            if (CanEditInActiveScene())
            {
                WriteDraft(node);
            }
        }
        return valid;
    }

    private void ApplyNodePose(MountNode node)
    {
        if (node == null || !node.Anchor || node.Point == null)
        {
            return;
        }
        AccessoryMountBinding binding = CreateBinding();
        bool visible = binding != null && binding.SupportsPoint(node.Point);
        node.Anchor.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }
        Pose pose = binding.GetPose(node.Point);
        node.Anchor.SetPositionAndRotation(pose.position, pose.rotation);
        AccessoryMountSlot slot = _settings.FindHostSlot(_target, _hostId, node.SlotId);
        node.Anchor.localScale = slot != null && slot.Kind == AccessoryKind.Suspended
            ? node.Point.SocketScale : Vector3.one;
        if (node.CordDirection)
        {
            node.CordDirection.localRotation = Quaternion.Euler(node.Point.CordExitEulerAngles);
        }
        RefreshSocketModel(node);
    }

    private void EnsureSocketNodes(MountNode node, AccessoryKind kind)
    {
        if (kind != AccessoryKind.Suspended)
        {
            return;
        }
        node.CordDirection = node.Anchor.Find(CordDirectionName);
        if (!node.CordDirection)
        {
            node.CordDirection = CreateNode(node.Anchor, CordDirectionName);
            node.CordDirection.localRotation = Quaternion.Euler(node.Point.CordExitEulerAngles);
        }
        node.SocketModel = node.Anchor.Find(SocketModelName);
        if (!node.SocketModel && _socketPrefab)
        {
            GameObject model = PrefabUtility.IsPartOfPrefabAsset(_socketPrefab)
                ? (GameObject)PrefabUtility.InstantiatePrefab(_socketPrefab, node.Anchor)
                : Instantiate(_socketPrefab, node.Anchor, false);
            Undo.RegisterCreatedObjectUndo(model, "创建穿绳安装底座");
            model.name = SocketModelName;
            model.hideFlags = HideFlags.NotEditable;
            node.SocketModel = model.transform;
        }
        RefreshSocketModel(node);
    }

    private void RefreshSocketModel(MountNode node)
    {
        if (node.CordDirection)
        {
            node.CordDirection.localPosition = Vector3.zero;
            node.CordDirection.localScale = Vector3.one;
        }
        if (!node.SocketModel || !node.Anchor || !IsValidScale(node.Anchor.localScale))
        {
            return;
        }
        Vector3 size = node.Anchor.localScale * SocketDiameter;
        Vector3 parentScale = node.Anchor.lossyScale;
        Vector3 localScale = new Vector3(size.x / Mathf.Max(Mathf.Abs(parentScale.x), 0.000001f),
            size.y / Mathf.Max(Mathf.Abs(parentScale.y), 0.000001f),
            size.z / Mathf.Max(Mathf.Abs(parentScale.z), 0.000001f));
        if (node.SocketModel.localPosition != Vector3.zero)
        {
            node.SocketModel.localPosition = Vector3.zero;
        }
        if (node.SocketModel.localRotation != Quaternion.identity)
        {
            node.SocketModel.localRotation = Quaternion.identity;
        }
        if (node.SocketModel.localScale != localScale)
        {
            node.SocketModel.localScale = localScale;
        }
    }

    private void EnsureDraftNodes(MountNode node)
    {
        if (!node.DraftData)
        {
            node.DraftData = CreateNode(node.Anchor, DraftNodePrefix + (int)node.Point.Bone);
        }
        node.DraftData.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
        if (!node.DraftDirection)
        {
            node.DraftDirection = CreateNode(node.DraftData, DraftDirectionName);
        }
        node.DraftDirection.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
        if (!node.DraftCord)
        {
            node.DraftCord = node.DraftData.Find(DraftCordName);
            if (!node.DraftCord)
            {
                node.DraftCord = CreateNode(node.DraftData, DraftCordName);
            }
        }
        node.DraftCord.gameObject.hideFlags = HideFlags.HideInHierarchy | HideFlags.NotEditable;
    }

    private void ReadDraft(MountNode node)
    {
        AccessoryMountPoint point = node.Point.Clone();
        string name = node.DraftData.name;
        if (int.TryParse(name.Substring(DraftNodePrefix.Length), out int bone) &&
            bone >= 0 && bone < (int)HumanBodyBones.LastBone)
        {
            point.SetBone((HumanBodyBones)bone);
        }
        Vector3 scale = node.DraftData.localScale;
        Vector3 direction = node.DraftDirection ? node.DraftDirection.localEulerAngles : point.CordExitEulerAngles;
        if (!IsValidScale(scale) || !IsFinite(node.DraftData.localPosition) ||
            !IsFinite(node.DraftData.localEulerAngles) || !IsFinite(direction))
        {
            return;
        }
        point.SetPose(node.DraftData.localPosition, node.DraftData.localEulerAngles);
        point.SetSocketPose(scale, direction);
        Transform cord = node.DraftData.Find(DraftCordName);
        if (cord)
        {
            point.SetCordDimensions(cord.localPosition.x, cord.localPosition.y);
            point.SetAccessoryScale(cord.localPosition.z > 0f ? cord.localPosition.z : 1f);
        }
        node.Point = point;
    }

    private void WriteDraft(MountNode node)
    {
        if (!node.DraftData || !node.DraftDirection || node.Point == null)
        {
            return;
        }
        string name = DraftNodePrefix + (int)node.Point.Bone;
        if (node.DraftData.name != name)
        {
            node.DraftData.name = name;
        }
        if ((node.DraftData.localPosition - node.Point.Position).sqrMagnitude > 0.00000000000001f)
        {
            node.DraftData.localPosition = node.Point.Position;
        }
        Quaternion rotation = Quaternion.Euler(node.Point.EulerAngles);
        if (Quaternion.Angle(node.DraftData.localRotation, rotation) > 0.0001f)
        {
            node.DraftData.localRotation = rotation;
        }
        if ((node.DraftData.localScale - node.Point.SocketScale).sqrMagnitude > 0.00000000000001f)
        {
            node.DraftData.localScale = node.Point.SocketScale;
        }
        Quaternion direction = Quaternion.Euler(node.Point.CordExitEulerAngles);
        if (Quaternion.Angle(node.DraftDirection.localRotation, direction) > 0.0001f)
        {
            node.DraftDirection.localRotation = direction;
        }
        if (node.DraftCord)
        {
            node.DraftCord.localPosition = new Vector3(node.Point.CordLength, node.Point.CordWidth, node.Point.AccessoryScale);
        }
    }

    private void RenameNode(MountNode node)
    {
        AccessoryMountSlot slot = _settings.FindHostSlot(_target, _hostId, node.SlotId);
        if (slot == null || !node.Anchor)
        {
            return;
        }
        string name = MountNodePrefix + slot.Id + "|" + slot.DisplayName + "|骨骼:" + (int)node.Point.Bone;
        if (node.Anchor.name != name)
        {
            node.Anchor.name = name;
        }
    }

    private static void ReadBoneFromName(MountNode node, string name)
    {
        int separator = name.LastIndexOf("|骨骼:", StringComparison.Ordinal);
        if (separator >= 0 && int.TryParse(name.Substring(separator + 4), out int bone) &&
            bone >= 0 && bone < (int)HumanBodyBones.LastBone)
        {
            node.Point.SetBone((HumanBodyBones)bone);
        }
    }

    private UnityEngine.Object[] GetEditableObjects()
    {
        List<UnityEngine.Object> objects = new List<UnityEngine.Object> { this };
        for (int i = 0; i < _nodes.Count; i++)
        {
            MountNode node = _nodes[i];
            if (node.Anchor)
            {
                objects.Add(node.Anchor);
                objects.Add(node.Anchor.gameObject);
            }
            if (node.CordDirection)
            {
                objects.Add(node.CordDirection);
            }
            if (node.DraftData)
            {
                objects.Add(node.DraftData);
                objects.Add(node.DraftData.gameObject);
            }
            if (node.DraftDirection)
            {
                objects.Add(node.DraftDirection);
            }
            if (node.DraftCord)
            {
                objects.Add(node.DraftCord);
            }
        }
        return objects.ToArray();
    }

    private static Transform CreateNode(Transform parent, string name)
    {
        GameObject node = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(node, "创建共用安装点节点");
        node.transform.SetParent(parent, false);
        return node.transform;
    }

    private static Transform FindChildWithPrefix(Transform parent, string prefix)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return child;
            }
        }
        return null;
    }

    private static bool ArePointsEqual(AccessoryMountPoint first, AccessoryMountPoint second)
    {
        return first != null && second != null && first.Bone == second.Bone &&
            (first.Position - second.Position).sqrMagnitude < 0.0000000001f &&
            Quaternion.Angle(Quaternion.Euler(first.EulerAngles), Quaternion.Euler(second.EulerAngles)) < 0.001f &&
            (first.SocketScale - second.SocketScale).sqrMagnitude < 0.0000000001f &&
            Quaternion.Angle(Quaternion.Euler(first.CordExitEulerAngles),
                Quaternion.Euler(second.CordExitEulerAngles)) < 0.001f &&
            Mathf.Abs(first.CordLength - second.CordLength) < 0.000001f &&
            Mathf.Abs(first.CordWidth - second.CordWidth) < 0.000001f &&
            Mathf.Abs(first.AccessoryScale - second.AccessoryScale) < 0.000001f;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }

    private static bool IsValidScale(Vector3 value)
    {
        return IsFinite(value) && value.x >= 0.01f && value.y >= 0.01f && value.z >= 0.01f &&
            value.x <= 1000f && value.y <= 1000f && value.z <= 1000f;
    }

    private void UpdateAuthoring()
    {
        if (!CanEditInActiveScene())
        {
            return;
        }
        RefreshMountVisibility();
        CaptureDrafts();
        RefreshAccessoryPreview();
    }

    [Serializable]
    private sealed class MountNode
    {
        public string SlotId;
        public AccessoryMountPoint Point;
        public Transform Anchor;
        public Transform CordDirection;
        public Transform SocketModel;
        public Transform DraftData;
        public Transform DraftDirection;
        public Transform DraftCord;
    }
}
