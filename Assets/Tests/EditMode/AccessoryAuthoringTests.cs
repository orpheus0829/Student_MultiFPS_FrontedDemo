using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class AccessoryAuthoringTests
    {
        private GameObject _host;
        private ScriptableObject _preview;
        private ScriptableObject _settings;
        private GameObject _root;
        private Mesh _testMesh;
        private Scene _originalScene;
        private Scene _authoringScene;
        private bool _openedAuthoringScene;
        private EditorWindow _window;
        private GameObject _windowRoot;
        private string _settingsAssetPath;
        private readonly Dictionary<GameObject, string> _renamedRoots = new Dictionary<GameObject, string>();
        private UnityEngine.Object[] _originalSelection;

        [SetUp]
        public void SetUp()
        {
            _originalSelection = Selection.objects;
        }

        [TearDown]
        public void TearDown()
        {
            if (_window)
            {
                UnityEngine.Object.DestroyImmediate(_window);
            }
            if (_preview)
            {
                UnityEngine.Object.DestroyImmediate(_preview);
            }
            if (!string.IsNullOrEmpty(_settingsAssetPath))
            {
                AssetDatabase.DeleteAsset(_settingsAssetPath);
                _settingsAssetPath = null;
                _settings = null;
            }
            else if (_settings)
            {
                UnityEngine.Object.DestroyImmediate(_settings);
            }
            if (_host)
            {
                UnityEngine.Object.DestroyImmediate(_host);
            }
            if (_root)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
            if (_windowRoot)
            {
                UnityEngine.Object.DestroyImmediate(_windowRoot);
            }
            if (_testMesh)
            {
                UnityEngine.Object.DestroyImmediate(_testMesh);
            }
            foreach (KeyValuePair<GameObject, string> pair in _renamedRoots)
            {
                if (pair.Key)
                {
                    pair.Key.name = pair.Value;
                }
            }
            _renamedRoots.Clear();
            Selection.objects = _originalSelection;
            if (_originalScene.IsValid() && _originalScene.isLoaded)
            {
                SceneManager.SetActiveScene(_originalScene);
            }
            if (_openedAuthoringScene && _authoringScene.IsValid() && _authoringScene.isLoaded)
            {
                EditorSceneManager.CloseScene(_authoringScene, true);
            }
        }

        [Test]
        public void MultipleMountsKeepIndependentDraftsAndSaveOnlyTheirWeapon()
        {
            CreateWeaponPreview(out object first);
            object second = AddSlot("Second point");
            Invoke(_preview, "AddMountNode", second);
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            string sourceBefore = EditorJsonUtility.ToJson(LoadSettings());
            SetSelectedPose(new Vector3(0.13f, -0.07f, 0.19f), new Vector3(27f, 31f, -17f));
            {
                Read<Transform>(_preview, "SocketPlacement").localScale = new Vector3(1.8f, 0.7f, 1.3f);
                Read<Transform>(_preview, "CordDirection").localRotation = Quaternion.Euler(21f, -32f, 17f);
            }
            object firstDraft = Invoke(_preview, "GetCurrentMountSnapshot");

            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(second, "Id")), Is.True);
            SetSelectedPose(new Vector3(-0.09f, 0.04f, -0.15f), new Vector3(-23f, 57f, 11f));
            object secondDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(first, "Id")), Is.True);

            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), firstDraft);
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(settingsBefore));
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.True);
            Assert.That(Invoke(_preview, "SaveSharedMount"), Is.True);
            AssertMount(ReadSavedHostPoint(first), firstDraft);
            AssertMount(ReadSavedHostPoint(second), secondDraft);
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.False);
            Assert.That(EditorJsonUtility.ToJson(LoadSettings()), Is.EqualTo(sourceBefore));
        }

        [Test]
        public void ApplySavedMounts_DiscardsUncommittedChangesToEveryPoint()
        {
            CreateWeaponPreview(out object first);
            object second = AddSlot("Second point");
            Invoke(_preview, "AddMountNode", second);
            object firstSaved = Invoke(Read<object>(first, "Point"), "Clone");
            object secondSaved = Invoke(Read<object>(second, "Point"), "Clone");
            SetSelectedPose(Vector3.one * 0.17f, new Vector3(21f, 39f, -17f));
            Read<Transform>(_preview, "SocketPlacement").localScale = new Vector3(1.4f, 0.8f, 1.2f);
            Read<Transform>(_preview, "CordDirection").localRotation = Quaternion.Euler(33f, 21f, -19f);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(second, "Id")), Is.True);
            SetSelectedPose(Vector3.one * -0.09f, new Vector3(-19f, 47f, 23f));

            Invoke(_preview, "ApplySavedSharedMount");

            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), secondSaved);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(first, "Id")), Is.True);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), firstSaved);
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.False);
        }

        [Test]
        public void InvalidSlotSelection_PreservesSelectionAndUncommittedPose()
        {
            CreateWeaponPreview(out object selected);
            SetSelectedPose(new Vector3(0.07f, -0.03f, 0.11f), new Vector3(13f, 29f, -17f));
            object draft = Invoke(_preview, "GetCurrentMountSnapshot");

            Assert.That(Invoke(_preview, "SelectSlot", "missing.slot"), Is.False);

            Assert.That(Read<string>(_preview, "SelectedSlotId"), Is.EqualTo(Read<string>(selected, "Id")));
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), draft);
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.True);
        }

        [Test]
        public void Snapshot_IsIndependentOfEditablePointAndSavedData()
        {
            CreateWeaponPreview(out object slot);
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            SetSelectedPose(new Vector3(0.07f, -0.03f, 0.11f), new Vector3(13f, 29f, -17f));
            object expected = Invoke(_preview, "GetCurrentMountSnapshot");
            object snapshot = Invoke(_preview, "GetCurrentMountSnapshot");

            Invoke(snapshot, "SetPose", Vector3.one * 7f, Vector3.one * 123f);

            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), expected);
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(settingsBefore));
            Assert.That(Read<object>(slot, "Point"), Is.Not.SameAs(snapshot));
        }

        [Test]
        public void EveryMountProvidesCordSocketWithoutLoadingAccessoryDefinition()
        {
            CreateWeaponPreview(out _);

            Assert.That(Read<Transform>(_preview, "Anchor"), Is.Not.Null);
            Assert.That(Read<bool>(_preview, "SupportsMount"), Is.True);
            Assert.That((bool)Read<Transform>(_preview, "SocketPlacement"), Is.True);
            Assert.That((bool)Read<Transform>(_preview, "CordDirection"), Is.True);
            Assert.That(_root.GetComponentsInChildren(FindType("AccessoryVisualCtrl"), true), Is.Empty);
        }

        [Test]
        public void AddAndRemoveMounts_PreserveOtherPointsAndDoNotRecreateRemovedPoint()
        {
            CreateWeaponPreview(out object first);
            SetSelectedPose(new Vector3(0.08f, 0.04f, -0.02f), new Vector3(13f, -21f, 17f));
            object firstDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            object added = AddSlot("Additional suspended point");
            string addedId = Read<string>(added, "Id");

            Invoke(_preview, "AddMountNode", added);
            Assert.That(Invoke(_preview, "SelectSlot", addedId), Is.True);
            SetSelectedPose(new Vector3(-0.02f, 0.03f, 0.06f), new Vector3(-31f, 11f, 23f));
            Assert.That(Invoke(_settings, "RemoveSlot", addedId), Is.True);
            Invoke(_preview, "RemoveMountNode", addedId);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(first, "Id")), Is.True);

            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), firstDraft);
            Assert.That(Invoke(_preview, "SaveSharedMount"), Is.True);
            Assert.That(Invoke(_settings, "FindSlot", addedId), Is.Null);
            Assert.That(Invoke(_preview, "SelectSlot", addedId), Is.False);
        }

        [Test]
        public void Reconcile_ExternallyRemovedMountDoesNotLeaveItsSocketGeometry()
        {
            CreateWeaponPreview(out object first);
            SetSelectedPose(new Vector3(0.018f, -0.027f, 0.041f), new Vector3(19f, -31f, 23f));
            object firstDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            object removed = AddSlot("Externally removed socket");
            string removedId = Read<string>(removed, "Id");
            Invoke(_preview, "AddMountNode", removed);
            Assert.That(Invoke(_preview, "SelectSlot", removedId), Is.True);
            Transform removedAnchor = Read<Transform>(_preview, "Anchor");
            Assert.That(removedAnchor, Is.Not.Null);

            Assert.That(Invoke(_settings, "RemoveSlot", removedId), Is.True);
            Invoke(_preview, "ResetAfterUndo");

            Assert.That((bool)removedAnchor, Is.False);
            Assert.That(Invoke(_preview, "SelectSlot", removedId), Is.False);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(first, "Id")), Is.True);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), firstDraft);
            Assert.That(Invoke(_settings, "FindSlot", removedId), Is.Null);
        }

        [Test]
        public void Window_EmptyMountListCanBuildPreviewAndAddItsFirstPoint()
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            string[] ids = GetSlotIds();
            foreach (string id in ids)
            {
                Assert.That(Invoke(_settings, "RemoveSlot", id), Is.True);
            }
            CreateIsolatedWindow();

            BuildWindowPreview("ak", null);

            Assert.That(Read<Transform>(_preview, "Anchor"), Is.Null);
            Assert.That(Read<string>(_preview, "SelectedSlotId"), Is.Null.Or.Empty);
            object slot = AddSlot("First point after clearing");
            Invoke(_preview, "AddMountNode", slot);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(slot, "Id")), Is.True);
            SetSelectedPose(new Vector3(0.017f, 0.023f, -0.011f), new Vector3(19f, -23f, 31f));
            object expected = Invoke(_preview, "GetCurrentMountSnapshot");

            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            AssertMount(ReadSavedHostPoint(slot), expected);
            Assert.That(GetSlotIds(), Is.EqualTo(new[] { Read<string>(slot, "Id") }));
        }

        [Test]
        public void MountPreviewFiltersAccessoriesAndChangesSizeWithoutChangingAccountOrSourceAssets()
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object slot = AddSlot("挂件大小预览测试");
            CreateIsolatedWindow();
            BuildWindowPreview("ak", Read<string>(slot, "Id"));
            object account = FindType("AccountDataService").GetProperty("Current").GetValue(null);
            string equipment = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            UnityEngine.Object definition = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Accessories/C4_Pocket_Charm.asset");
            string definitionBefore = EditorJsonUtility.ToJson(definition);
            Assert.That(Invoke(_window, "PreviewAccessory", "character.accessory.headphone.data"), Is.True);
            Assert.That(Invoke(_window, "PreviewAccessory", "character.accessory.c4_pocket.data"), Is.True);
            GameObject sample = Read<GameObject>(_preview, "AccessoryPreviewRoot");
            Assert.That(sample.hideFlags & HideFlags.DontSaveInEditor, Is.Not.Zero);
            Transform model = sample.transform.Find("试看模型位姿");
            Vector3 originalScale = model.localScale;
            Vector3 anchor = Read<Transform>(_preview, "Anchor").position;
            Invoke(_preview, "SetAccessoryScale", 2f);
            AssertVector(model.localScale, originalScale * 2f);
            AssertVector(Read<Transform>(_preview, "Anchor").position, anchor);
            Assert.That(Read<float>(Invoke(_preview, "GetCurrentMountSnapshot"), "AccessoryScale"), Is.EqualTo(2f));
            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            Assert.That(Read<float>(ReadSavedHostPoint(slot, "ak"), "AccessoryScale"), Is.EqualTo(2f));
            Assert.That(JsonUtility.ToJson(Read<object>(account, "Accessories")), Is.EqualTo(equipment));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(definitionBefore));
            Assert.That(Invoke(_window, "PreviewAccessory", "character.accessory.guitar.data"), Is.True);
            Assert.That(!sample, Is.True, "切换试看须移除旧模型。");
            GameObject replacement = Read<GameObject>(_preview, "AccessoryPreviewRoot");
            Assert.That(Invoke(_window, "PreviewAccessory", new object[] { null }), Is.True);
            Assert.That(!replacement, Is.True);
        }

        [Test]
        public void SwitchingWeaponsAndReopeningWindowPreservesIndependentUnsavedDrafts()
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object slot = AddSlot("跨枪械草稿测试");
            string id = Read<string>(slot, "Id");
            PersistSettings();
            CreateIsolatedWindow();
            BuildWindowPreview("ak", id);
            SetSelectedPose(new Vector3(0.02f, -0.03f, 0.01f), new Vector3(17f, -23f, 9f));
            Invoke(_preview, "SetAccessoryScale", 1.6f);
            object ak = Invoke(_preview, "GetCurrentMountSnapshot");
            BuildWindowPreview("m1911", id);
            SetSelectedPose(new Vector3(-0.01f, 0.04f, -0.02f), new Vector3(-11f, 37f, 21f));
            Invoke(_preview, "SetAccessoryScale", 0.8f);
            object pistol = Invoke(_preview, "GetCurrentMountSnapshot");
            UnityEngine.Object.DestroyImmediate(_window);
            _window = null;
            _preview = null;
            CreateIsolatedWindow();
            _preview = Read<ScriptableObject>(_window, "CurrentPreview");
            _windowRoot = Read<GameObject>(_preview, "Root");
            Assert.That(Read<string>(_preview, "HostId"), Is.EqualTo("m1911"));
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), pistol);
            BuildWindowPreview("ak", id);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), ak);
            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            AssertMount(ReadSavedHostPoint(slot, "ak"), ak);
            AssertMount(ReadSavedHostPoint(slot, "m1911"), pistol);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RebuildingReplacesConfirmedLegacyPreviewAndRestoresNewPreviewWithoutDeletingSameNamedUserObject(bool userEditorOnly)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object slot = AddSlot("旧预览迁移回归");
            string id = Read<string>(slot, "Id");
            PersistSettings();
            string rootName = (string)FindType("AccessoryAuthoringWindow").GetField("PreviewRootName").GetRawConstantValue();
            GameObject legacy = new GameObject(rootName);
            legacy.tag = "EditorOnly";
            SceneManager.MoveGameObjectToScene(legacy, _authoringScene);
            Transform metadata = new GameObject("AccessoryMountAuthoring|legacy-preview-test").transform;
            metadata.SetParent(legacy.transform, false);
            GameObject userObject = new GameObject(rootName);
            userObject.tag = userEditorOnly ? "EditorOnly" : "Untagged";
            SceneManager.MoveGameObjectToScene(userObject, _authoringScene);
            userObject.transform.position = new Vector3(7f, 8f, 9f);
            Transform userChild = new GameObject("用户创建的节点").transform;
            userChild.SetParent(userObject.transform, false);
            try
            {
                CreateIsolatedWindow();
                BuildWindowPreview("ak", id);
                Assert.That(!legacy, Is.True, "确认归属工具的旧预览必须被替换。");
                Assert.That((bool)userObject, Is.True, "不能仅根据名称或EditorOnly标签删除用户物体。");
                AssertVector(userObject.transform.position, new Vector3(7f, 8f, 9f));
                Assert.That((bool)userChild, Is.True);
                GameObject current = Read<GameObject>(_preview, "Root");
                Assert.That(current, Is.Not.SameAs(userObject));
                SetSelectedPose(new Vector3(0.01f, -0.02f, 0.03f), new Vector3(17f, 23f, -11f));
                object draft = Invoke(_preview, "GetCurrentMountSnapshot");
                UnityEngine.Object.DestroyImmediate(_window);
                _window = null;
                _preview = null;
                CreateIsolatedWindow();
                _preview = Read<ScriptableObject>(_window, "CurrentPreview");
                Assert.That(_preview, Is.Not.Null, "同名用户物体不能阻挡新版预览恢复。");
                Assert.That(Read<GameObject>(_preview, "Root"), Is.SameAs(current));
                Assert.That(Read<string>(_preview, "HostId"), Is.EqualTo("ak"));
                Assert.That(Read<string>(_preview, "SelectedSlotId"), Is.EqualTo(id));
                AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), draft);
                Assert.That((bool)userObject, Is.True);
                _windowRoot = current;
            }
            finally
            {
                if (legacy)
                {
                    UnityEngine.Object.DestroyImmediate(legacy);
                }
                if (userObject)
                {
                    UnityEngine.Object.DestroyImmediate(userObject);
                }
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SurfaceDirection_FollowsRealTransformedTriangleIncludingSkinnedMesh(bool skinned)
        {
            _host = new GameObject("AccessorySurfaceGeometryTest");
            _host.transform.SetPositionAndRotation(new Vector3(3f, -2f, 4f), Quaternion.Euler(21f, 43f, -16f));
            _host.transform.localScale = skinned ? Vector3.one : new Vector3(1.8f, 0.6f, 1.3f);
            GameObject part = new GameObject("Triangle");
            part.transform.SetParent(_host.transform, false);
            _testMesh = new Mesh();
            _testMesh.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(0f, 1f, 0f) };
            _testMesh.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward };
            _testMesh.triangles = new[] { 0, 1, 2 };
            Matrix4x4 toWorld;
            if (skinned)
            {
                Transform bone = new GameObject("Bone").transform;
                bone.SetParent(_host.transform, false);
                _testMesh.bindposes = new[] { bone.worldToLocalMatrix * part.transform.localToWorldMatrix };
                BoneWeight weight = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
                _testMesh.boneWeights = new[] { weight, weight, weight };
                SkinnedMeshRenderer renderer = part.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = _testMesh;
                renderer.bones = new[] { bone };
                renderer.rootBone = bone;
                renderer.updateWhenOffscreen = true;
                bone.localRotation = Quaternion.Euler(19f, -27f, 13f);
                toWorld = bone.localToWorldMatrix * _testMesh.bindposes[0];
            }
            else
            {
                part.transform.localRotation = Quaternion.Euler(17f, -31f, 9f);
                part.AddComponent<MeshFilter>().sharedMesh = _testMesh;
                part.AddComponent<MeshRenderer>();
                toWorld = part.transform.localToWorldMatrix;
                _testMesh.UploadMeshData(true);
            }
            Vector3 normal = toWorld.inverse.transpose.MultiplyVector(Vector3.forward).normalized;
            Vector3 position = toWorld.MultiplyPoint3x4(new Vector3(0f, -1f / 3f, 0f)) + normal * 0.07f;
            Quaternion fallback = Quaternion.Euler(23f, -17f, 31f);

            Quaternion rotation = (Quaternion)FindType("AccessorySurfaceGeometry").GetMethod("GetMountRotation")
                .Invoke(null, new object[] { _host, position, fallback });

            Assert.That(Vector3.Angle(rotation * Vector3.forward, normal), Is.LessThan(0.03f));
            Vector3 expectedUp = Vector3.ProjectOnPlane(fallback * Vector3.up, normal).normalized;
            Assert.That(Vector3.Angle(rotation * Vector3.up, expectedUp), Is.LessThan(0.03f));
        }

        private void CreateAuthoringScene()
        {
            _originalScene = SceneManager.GetActiveScene();
            string path = (string)FindType("AccessoryAuthoringWindow").GetField("TestScenePath").GetRawConstantValue();
            _authoringScene = SceneManager.GetSceneByPath(path);
            _openedAuthoringScene = !_authoringScene.IsValid() || !_authoringScene.isLoaded;
            if (_openedAuthoringScene)
            {
                _authoringScene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            }
            if (SceneManager.GetActiveScene() != _authoringScene)
            {
                SceneManager.SetActiveScene(_authoringScene);
            }
            _root = new GameObject("AccessoryMountAuthoringIsolatedTest");
            SceneManager.MoveGameObjectToScene(_root, _authoringScene);
            HideOtherPreviewRoots(_root);
        }

        private void CreateWeaponPreview(out object slot)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            slot = AddSlot("Selected test point");
            _host = new GameObject("AuthoringWeaponHost");
            _host.transform.SetParent(_root.transform, false);
            _host.transform.SetPositionAndRotation(new Vector3(2.7f, 1.8f, -4.3f), Quaternion.Euler(13f, 41f, -9f));
            _host.transform.localScale = new Vector3(1.3f, 0.8f, 1.1f);
            GameObject geometry = GameObject.CreatePrimitive(PrimitiveType.Cube);
            geometry.transform.SetParent(_host.transform, false);
            geometry.transform.localScale = new Vector3(0.09f, 0.13f, 0.7f);
            UnityEngine.Object.DestroyImmediate(geometry.GetComponent<Collider>());
            Transform muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(_host.transform, false);
            muzzle.localPosition = Vector3.forward * 0.4f;
            InitializePreview("authoring.test.weapon", muzzle, Read<string>(slot, "Id"));
        }

        private void InitializePreview(string hostId, Transform muzzle, string selectedId)
        {
            _preview = ScriptableObject.CreateInstance(FindType("AccessoryAuthoringPreview"));
            Invoke(_preview, "Initialize", _root, _settings, hostId, _host, muzzle, selectedId, null);
        }

        private object ReadSavedHostPoint(object slot, string hostId = null)
        {
            object saved = Invoke(_settings, "FindHostSlot", hostId ?? Read<string>(_preview, "HostId"), Read<string>(slot, "Id"));
            return Read<object>(saved, "Point");
        }

        private object AddSlot(string name)
        {
            return Invoke(_settings, "AddSlot", name);
        }

        private void SetSelectedPose(Vector3 offset, Vector3 angles)
        {
            Transform anchor = Read<Transform>(_preview, "Anchor");
            anchor.position += offset;
            anchor.rotation = Quaternion.Euler(angles) * anchor.rotation;
            Invoke(_preview, "RefreshMountVisibility");
        }

        private void PersistSettings()
        {
            _settingsAssetPath = "Assets/Tests/EditMode/AccessoryAuthoringTest_" + Guid.NewGuid().ToString("N") + ".asset";
            AssetDatabase.CreateAsset(_settings, _settingsAssetPath);
            AssetDatabase.SaveAssetIfDirty(_settings);
            Assert.That(EditorUtility.IsDirty(_settings), Is.False);
        }

        private void CreateIsolatedWindow()
        {
            Scene previous = SceneManager.GetActiveScene();
            const string isolationPath = "Assets/A_Scenes/example.unity";
            Scene isolation = SceneManager.GetSceneByPath(isolationPath);
            bool opened = !isolation.IsValid() || !isolation.isLoaded;
            if (opened)
            {
                isolation = EditorSceneManager.OpenScene(isolationPath, OpenSceneMode.Additive);
            }
            try
            {
                if (SceneManager.GetActiveScene() != isolation)
                {
                    SceneManager.SetActiveScene(isolation);
                }
                _window = (EditorWindow)ScriptableObject.CreateInstance(FindType("AccessoryAuthoringWindow"));
                _window.hideFlags = HideFlags.HideAndDontSave;
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                if (opened && isolation.IsValid() && isolation.isLoaded)
                {
                    EditorSceneManager.CloseScene(isolation, true);
                }
            }
        }

        private void BuildWindowPreview(string hostId, string slotId)
        {
            Assert.That(Invoke(_window, "BuildPreview", _settings, hostId, slotId),
                Is.True);
            _preview = Read<ScriptableObject>(_window, "CurrentPreview");
            _windowRoot = Read<GameObject>(_preview, "Root");
        }

        private void HideOtherPreviewRoots(GameObject preserved)
        {
            string rootName = (string)FindType("AccessoryAuthoringWindow").GetField("PreviewRootName").GetRawConstantValue();
            foreach (GameObject root in _authoringScene.GetRootGameObjects())
            {
                if (root != preserved && root.name == rootName && !_renamedRoots.ContainsKey(root))
                {
                    _renamedRoots.Add(root, root.name);
                    root.name = root.name + "_IsolatedDuringAccessoryTest";
                }
            }
        }

        private string[] GetSlotIds()
        {
            IEnumerable slots = Read<IEnumerable>(_settings, "Slots");
            System.Collections.Generic.List<string> ids = new System.Collections.Generic.List<string>();
            foreach (object slot in slots)
            {
                ids.Add(Read<string>(slot, "Id"));
            }
            return ids.ToArray();
        }

        private static ScriptableObject CloneSettings()
        {
            ScriptableObject settings = UnityEngine.Object.Instantiate(LoadSettings());
            ((IList)settings.GetType().GetField("_hosts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(settings)).Clear();
            return settings;
        }

        private static ScriptableObject LoadSettings()
        {
            ScriptableObject settings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/SO/Accessories/SharedMountSettings.asset");
            Assert.That(settings, Is.Not.Null);
            return settings;
        }

        private static void AssertMount(object actual, object expected)
        {
            Assert.That(actual, Is.Not.Null);
            AssertVector(Read<Vector3>(actual, "Position"), Read<Vector3>(expected, "Position"));
            Assert.That(Quaternion.Angle(Quaternion.Euler(Read<Vector3>(actual, "EulerAngles")),
                Quaternion.Euler(Read<Vector3>(expected, "EulerAngles"))), Is.LessThan(0.02f));
            AssertVector(Read<Vector3>(actual, "SocketScale"), Read<Vector3>(expected, "SocketScale"));
            Assert.That(Read<float>(actual, "AccessoryScale"), Is.EqualTo(Read<float>(expected, "AccessoryScale")));
            Assert.That(Quaternion.Angle(Quaternion.Euler(Read<Vector3>(actual, "CordExitEulerAngles")),
                Quaternion.Euler(Read<Vector3>(expected, "CordExitEulerAngles"))), Is.LessThan(0.02f));
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.00002f),
                "Expected " + expected + " but was " + actual);
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static T ReadField<T>(object target, string field)
        {
            return (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            foreach (MethodInfo candidate in target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance))
            {
                if (candidate.Name != method)
                {
                    continue;
                }
                ParameterInfo[] parameters = candidate.GetParameters();
                if (parameters.Length != arguments.Length)
                {
                    continue;
                }
                bool compatible = true;
                for (int i = 0; i < parameters.Length; i++)
                {
                    compatible &= arguments[i] == null || parameters[i].ParameterType.IsInstanceOfType(arguments[i]);
                }
                if (compatible)
                {
                    return candidate.Invoke(target, arguments);
                }
            }
            throw new MissingMethodException(target.GetType().FullName, method);
        }

        private static object InvokePrivate(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(target, arguments);
        }

        private static Type FindType(string name)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                Type type = assemblies[i].GetType(name, false);
                if (type != null)
                {
                    return type;
                }
            }
            throw new InvalidOperationException("Missing type: " + name);
        }
    }
}
