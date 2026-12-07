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

        [TestCase("character.anbi")]
        [TestCase("character.ellen")]
        [TestCase("character.zhuyuan")]
        [TestCase("character.belle")]
        public void CharacterHost_PreviewsCompleteHumanoidFromActualCatalog(string modelId)
        {
            CreateAuthoringScene();
            _host = CreateCatalogCharacterHost(modelId, "BattleBody", out Animator animator, out _);
            _host.transform.SetParent(_root.transform, false);

            Assert.That(animator, Is.Not.Null, modelId);
            Assert.That(animator.isHuman, Is.True, modelId);
            Assert.That(_host.GetComponentsInChildren<Animator>(true).Length, Is.EqualTo(1), modelId);
            Renderer[] renderers = _host.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(0), modelId);
            foreach (Renderer renderer in renderers)
            {
                Assert.That(renderer is MeshRenderer || renderer is SkinnedMeshRenderer, Is.True, modelId);
                if (renderer is SkinnedMeshRenderer skin)
                {
                    Assert.That(skin.sharedMesh, Is.Not.Null, modelId);
                    foreach (Transform bone in skin.bones)
                    {
                        Assert.That(bone && bone.IsChildOf(_host.transform), Is.True, modelId);
                    }
                }
            }
        }

        [TestCase("character.anbi")]
        [TestCase("character.ellen")]
        [TestCase("character.zhuyuan")]
        [TestCase("character.belle")]
        public void CharacterPresentationSwitch_PreservesUnsavedPointsAndHidesUnsupportedHead(string modelId)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object hand = AddSlot("Character", "Suspended", "Left hand test");
            object head = AddSlot("Character", "Wear", "Head test");
            Invoke(Read<object>(hand, "Point"), "SetBone", HumanBodyBones.LeftHand);
            Invoke(Read<object>(head, "Point"), "SetBone", HumanBodyBones.Head);
            _host = CreateCatalogCharacterHost(modelId, "BattleBody", out Animator bodyAnimator, out _);
            _host.transform.SetParent(_root.transform, false);
            InitializePreview("Character", modelId, bodyAnimator, null, "BattleBody", null, Read<string>(hand, "Id"));
            SetSelectedPose(new Vector3(0.032f, -0.021f, 0.014f), new Vector3(21f, -33f, 14f));
            object handDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            SceneView view = SceneView.lastActiveSceneView;
            Vector3 viewPivot = view ? view.pivot : Vector3.zero;
            Quaternion viewRotation = view ? view.rotation : Quaternion.identity;
            float viewSize = view ? view.size : 0f;

            GameObject arms = CreateCatalogCharacterHost(modelId, "FirstPersonArms", out Animator armsAnimator,
                out SkinnedMeshRenderer actualSkin);
            arms.transform.SetParent(_root.transform, false);
            Assert.That(Invoke(_preview, "SwitchCharacterHost", arms, armsAnimator, actualSkin,
                Parse("AccessoryCharacterPresentation", "FirstPersonArms")), Is.True);

            Assert.That(Read<bool>(_preview, "SupportsMount"), Is.True);
            Assert.That(actualSkin.sharedMesh, Is.SameAs(GetCatalogArmsMesh(modelId)));
            Assert.That(arms.GetComponentsInChildren<Animator>(true).Length, Is.EqualTo(2));
            Assert.That(armsAnimator.enabled, Is.False);
            Assert.That(arms.GetComponentsInChildren<MonoBehaviour>(true), Is.Empty);
            Transform heldGun = null;
            foreach (Transform child in armsAnimator.GetComponentsInChildren<Transform>(true))
            {
                if (child.name.StartsWith("持枪参照_", StringComparison.Ordinal))
                {
                    heldGun = child;
                    break;
                }
            }
            Assert.That(heldGun, Is.Not.Null, "手臂预览必须包含正式持枪动作对应的枪械参照。");
            Assert.That(heldGun.parent.parent.name, Is.EqualTo("ik_hand_gun"));
            AssertVector(heldGun.lossyScale, Vector3.one);
            Transform leftHand = null;
            Transform rightHand = null;
            foreach (Transform bone in actualSkin.bones)
            {
                if (bone && bone.name == "hand_l")
                {
                    leftHand = bone;
                }
                if (bone && bone.name == "hand_r")
                {
                    rightHand = bone;
                }
            }
            Assert.That(leftHand && rightHand, Is.True);
            Assert.That(Vector3.Distance(leftHand.position, rightHand.position), Is.LessThan(0.6f),
                "持枪时双手应收拢，不能仍是展开的参考绑姿。");
            foreach (Transform bone in actualSkin.bones)
            {
                Assert.That(bone && bone.IsChildOf(arms.transform), Is.True);
            }
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), handDraft);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(head, "Id")), Is.True);
            object headDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            Assert.That(Read<bool>(_preview, "SupportsMount"), Is.False);
            Assert.That(Read<Transform>(_preview, "Anchor").gameObject.activeSelf, Is.False);

            GameObject restored = CreateCatalogCharacterHost(modelId, "BattleBody", out Animator restoredAnimator,
                out _);
            restored.transform.SetParent(_root.transform, false);
            Assert.That(Invoke(_preview, "SwitchCharacterHost", restored, restoredAnimator, null,
                Parse("AccessoryCharacterPresentation", "BattleBody")), Is.True);

            Assert.That(Read<bool>(_preview, "SupportsMount"), Is.True);
            Assert.That(Read<Transform>(_preview, "Anchor").gameObject.activeSelf, Is.True);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), headDraft);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(hand, "Id")), Is.True);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), handDraft);
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(settingsBefore));
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.True);
            if (view)
            {
                AssertVector(view.pivot, viewPivot);
                Assert.That(Quaternion.Angle(view.rotation, viewRotation), Is.LessThan(0.02f));
                Assert.That(view.size, Is.EqualTo(viewSize));
            }
        }

        [TestCase("Suspended")]
        [TestCase("Wear")]
        public void MultipleMounts_KeepIndependentDraftsAndSaveOnlyTheirTarget(string kind)
        {
            CreateWeaponPreview(kind, out object first);
            object second = AddSlot("Weapon", kind, "Second point");
            object character = AddSlot("Character", kind, "Other target");
            Invoke(Read<object>(character, "Point"), "SetPose", new Vector3(0.11f, -0.07f, 0.03f),
                new Vector3(17f, 31f, -9f));
            object characterBefore = Invoke(Read<object>(character, "Point"), "Clone");
            Invoke(_preview, "AddMountNode", second);
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            string sourceBefore = EditorJsonUtility.ToJson(LoadSettings());
            SetSelectedPose(new Vector3(0.13f, -0.07f, 0.19f), new Vector3(27f, 31f, -17f));
            if (kind == "Suspended")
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
            AssertMount(Read<object>(character, "Point"), characterBefore);
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.False);
            Assert.That(EditorJsonUtility.ToJson(LoadSettings()), Is.EqualTo(sourceBefore));
        }

        [Test]
        public void ApplySavedMounts_DiscardsUncommittedChangesToEveryPoint()
        {
            CreateWeaponPreview("Suspended", out object first);
            object second = AddSlot("Weapon", "Wear", "Second point");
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
            CreateWeaponPreview("Wear", out object selected);
            object character = AddSlot("Character", "Wear", "Unavailable target");
            SetSelectedPose(new Vector3(0.07f, -0.03f, 0.11f), new Vector3(13f, 29f, -17f));
            object draft = Invoke(_preview, "GetCurrentMountSnapshot");

            Assert.That(Invoke(_preview, "SelectSlot", "missing.slot"), Is.False);
            Assert.That(Invoke(_preview, "SelectSlot", Read<string>(character, "Id")), Is.False);

            Assert.That(Read<string>(_preview, "SelectedSlotId"), Is.EqualTo(Read<string>(selected, "Id")));
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), draft);
            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.True);
        }

        [Test]
        public void Snapshot_IsIndependentOfEditablePointAndSavedData()
        {
            CreateWeaponPreview("Wear", out object slot);
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            SetSelectedPose(new Vector3(0.07f, -0.03f, 0.11f), new Vector3(13f, 29f, -17f));
            object expected = Invoke(_preview, "GetCurrentMountSnapshot");
            object snapshot = Invoke(_preview, "GetCurrentMountSnapshot");

            Invoke(snapshot, "SetPose", Vector3.one * 7f, Vector3.one * 123f);
            Invoke(snapshot, "SetBone", HumanBodyBones.Head);

            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), expected);
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(settingsBefore));
            Assert.That(Read<object>(slot, "Point"), Is.Not.SameAs(snapshot));
        }

        [TestCase("Suspended", true)]
        [TestCase("Wear", false)]
        public void MountKind_ControlsCordSocketWithoutLoadingAccessoryDefinition(string kind, bool hasCordSocket)
        {
            CreateWeaponPreview(kind, out _);

            Assert.That(Read<Transform>(_preview, "Anchor"), Is.Not.Null);
            Assert.That(Read<bool>(_preview, "SupportsMount"), Is.True);
            Assert.That((bool)Read<Transform>(_preview, "SocketPlacement"), Is.EqualTo(hasCordSocket));
            Assert.That((bool)Read<Transform>(_preview, "CordDirection"), Is.EqualTo(hasCordSocket));
            Assert.That(_root.GetComponentsInChildren(FindType("AccessoryVisualCtrl"), true), Is.Empty);
        }

        [Test]
        public void AddAndRemoveMounts_PreserveOtherPointsAndDoNotRecreateRemovedPoint()
        {
            CreateWeaponPreview("Wear", out object first);
            SetSelectedPose(new Vector3(0.08f, 0.04f, -0.02f), new Vector3(13f, -21f, 17f));
            object firstDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            object added = AddSlot("Weapon", "Suspended", "Additional suspended point");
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
            CreateWeaponPreview("Suspended", out object first);
            SetSelectedPose(new Vector3(0.018f, -0.027f, 0.041f), new Vector3(19f, -31f, 23f));
            object firstDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            object removed = AddSlot("Weapon", "Suspended", "Externally removed socket");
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
        public void Window_HostAndTargetChangesPreserveDraftsAndSaveStableIds()
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object weapon = AddSlot("Weapon", "Wear", "Weapon integration point");
            object character = AddSlot("Character", "Suspended", "Character integration point");
            Invoke(Read<object>(character, "Point"), "SetBone", HumanBodyBones.LeftHand);
            CreateIsolatedWindow();
            IList weapons = ReadField<IList>(_window, "_weapons");
            Assert.That(weapons.Count, Is.GreaterThanOrEqualTo(2));
            string firstWeapon = ReadHostId(weapons[0]);
            string secondWeapon = ReadHostId(weapons[1]);
            string[] ids = GetSlotIds();
            string sourceBefore = EditorJsonUtility.ToJson(LoadSettings());
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            BuildWindowPreview("Weapon", firstWeapon, Read<string>(weapon, "Id"));
            object weaponDefault = Invoke(_preview, "GetCurrentMountSnapshot");
            SetSelectedPose(new Vector3(0.027f, -0.019f, 0.038f), new Vector3(17f, -31f, 23f));
            object weaponDraft = Invoke(_preview, "GetCurrentMountSnapshot");

            BuildWindowPreview("Weapon", secondWeapon, Read<string>(weapon, "Id"));
            Assert.That(Read<string>(_preview, "HostId"), Is.EqualTo(secondWeapon));
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), weaponDefault);
            SetSelectedPose(new Vector3(-0.011f, 0.023f, -0.017f), new Vector3(-11f, 27f, 9f));
            object secondWeaponDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            BuildWindowPreview("Character", "character.anbi", Read<string>(character, "Id"));
            SetSelectedPose(new Vector3(-0.018f, 0.024f, 0.013f), new Vector3(-21f, 39f, 11f));
            object characterDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            BuildWindowPreview("Weapon", firstWeapon, Read<string>(weapon, "Id"));

            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), weaponDraft);
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(settingsBefore));
            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            AssertMount(ReadSavedHostPoint(weapon, firstWeapon), weaponDraft);
            AssertMount(ReadSavedHostPoint(weapon, secondWeapon), secondWeaponDraft);
            AssertMount(ReadSavedHostPoint(character, "character.anbi"), characterDraft);
            AssertMount(Read<object>(weapon, "Point"), weaponDefault);
            Assert.That(GetSlotIds(), Is.EqualTo(ids));
            Assert.That(EditorJsonUtility.ToJson(LoadSettings()), Is.EqualTo(sourceBefore));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Window_UnsavedStateUsesLatestVisiblePoseAndPreservesOtherTargetDrafts(bool hasWeaponDraft)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object character = AddSlot("Character", "Suspended", "Character status point");
            object weapon = AddSlot("Weapon", "Wear", "Weapon status point");
            Invoke(Read<object>(character, "Point"), "SetBone", HumanBodyBones.LeftHand);
            PersistSettings();
            string savedBefore = EditorJsonUtility.ToJson(_settings);
            CreateIsolatedWindow();
            string weaponId = ReadHostId(ReadField<IList>(_window, "_weapons")[0]);
            BuildWindowPreview("Character", "character.anbi", Read<string>(character, "Id"));
            Transform anchor = Read<Transform>(_preview, "Anchor");
            Vector3 savedPosition = anchor.position;
            Quaternion savedRotation = anchor.rotation;
            SetSelectedPose(new Vector3(0.031f, -0.017f, 0.023f), Vector3.zero);
            Assert.That(HasUnsavedWindowChanges(), Is.True);

            BuildWindowPreview("Weapon", weaponId, Read<string>(weapon, "Id"));
            if (hasWeaponDraft)
            {
                SetSelectedPose(new Vector3(-0.019f, 0.027f, 0.041f), Vector3.zero);
            }
            BuildWindowPreview("Character", "character.anbi", Read<string>(character, "Id"));
            Read<Transform>(_preview, "Anchor").SetPositionAndRotation(savedPosition, savedRotation);

            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.False);
            Assert.That(EditorUtility.IsDirty(_settings), Is.False);
            Assert.That(HasUnsavedWindowChanges(), Is.EqualTo(hasWeaponDraft));
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(savedBefore));
        }

        [TestCase("add")]
        [TestCase("rename")]
        [TestCase("remove")]
        public void Window_UnsavedStateIncludesGlobalListEditsAndClearsAfterSaving(string edit)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object character = AddSlot("Character", "Wear", "Global status point");
            Invoke(Read<object>(character, "Point"), "SetBone", HumanBodyBones.LeftHand);
            PersistSettings();
            CreateIsolatedWindow();
            BuildWindowPreview("Character", "character.anbi", Read<string>(character, "Id"));
            Assert.That(HasUnsavedWindowChanges(), Is.False);

            switch (edit)
            {
                case "add":
                    InvokePrivate(_window, "AddPoint", Parse("AccessoryKind", "Suspended"));
                    break;
                case "rename":
                    Invoke(character, "SetDisplayName", "Renamed global point");
                    EditorUtility.SetDirty(_settings);
                    break;
                case "remove":
                    InvokePrivate(_window, "RemovePoint", Read<string>(character, "Id"));
                    break;
            }

            Assert.That(Invoke(_preview, "HasUnsavedSharedMount"), Is.False);
            Assert.That(EditorUtility.IsDirty(_settings), Is.True);
            Assert.That(HasUnsavedWindowChanges(), Is.True);
            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            Assert.That(EditorUtility.IsDirty(_settings), Is.False);
            Assert.That(HasUnsavedWindowChanges(), Is.False);
        }

        [Test]
        public void Window_InvalidCurrentMountRejectsSavingEarlierValidDrafts()
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object slot = AddSlot("Weapon", "Suspended", "Invalid scale integration point");
            CreateIsolatedWindow();
            IList weapons = ReadField<IList>(_window, "_weapons");
            Assert.That(weapons.Count, Is.GreaterThan(0));
            string weaponId = ReadHostId(weapons[0]);
            string slotId = Read<string>(slot, "Id");
            BuildWindowPreview("Weapon", weaponId, slotId);
            SetSelectedPose(Vector3.one * 0.03f, new Vector3(13f, 17f, 29f));
            BuildWindowPreview("Weapon", weaponId, slotId);
            string before = EditorJsonUtility.ToJson(_settings);
            Read<Transform>(_preview, "SocketPlacement").localScale = new Vector3(0f, 1f, 1f);

            Assert.That(Invoke(_window, "SaveSharedMount"), Is.False);

            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(before));
        }

        [TestCase("Suspended")]
        [TestCase("Wear")]
        public void Window_CloseAndReopenPreservesAllTargetDraftsAndLatestScenePlacement(string weaponKind)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object character = AddSlot("Character", "Suspended", "Character persistent draft");
            object weapon = AddSlot("Weapon", weaponKind, "Weapon persistent draft");
            Invoke(Read<object>(character, "Point"), "SetBone", HumanBodyBones.LeftHand);
            _settingsAssetPath = "Assets/Tests/EditMode/AccessoryAuthoringTest_" + Guid.NewGuid().ToString("N") + ".asset";
            AssetDatabase.CreateAsset(_settings, _settingsAssetPath);
            AssetDatabase.SaveAssetIfDirty(_settings);
            string savedBefore = EditorJsonUtility.ToJson(_settings);
            string sourceBefore = EditorJsonUtility.ToJson(LoadSettings());
            CreateIsolatedWindow();
            string weaponId = ReadHostId(ReadField<IList>(_window, "_weapons")[0]);
            BuildWindowPreview("Character", "character.anbi", Read<string>(character, "Id"));
            SetSelectedPose(new Vector3(0.023f, -0.017f, 0.031f), new Vector3(17f, -29f, 13f));
            Read<Transform>(_preview, "SocketPlacement").localScale = new Vector3(1.4f, 0.8f, 1.2f);
            Read<Transform>(_preview, "CordDirection").localRotation = Quaternion.Euler(19f, -23f, 37f);
            Invoke(_preview, "SetAccessoryScale", 1.7f);
            object characterDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            BuildWindowPreview("Weapon", weaponId, Read<string>(weapon, "Id"));
            SetSelectedPose(new Vector3(-0.019f, 0.027f, 0.038f), new Vector3(-23f, 41f, 17f));
            Invoke(_preview, "SetAccessoryScale", 0.65f);
            if (weaponKind == "Suspended")
            {
                Read<Transform>(_preview, "SocketPlacement").localScale = new Vector3(0.7f, 1.3f, 1.1f);
                Read<Transform>(_preview, "CordDirection").localRotation = Quaternion.Euler(29f, 13f, -31f);
            }
            object weaponDraft = Invoke(_preview, "GetCurrentMountSnapshot");
            Transform anchor = Read<Transform>(_preview, "Anchor");
            object binding = Invoke(_preview, "CreateBinding");
            object frame = Invoke(binding, "GetFrame", weaponDraft);
            GameObject persistedRoot = _windowRoot;
            UnityEngine.Object.DestroyImmediate(_window);
            _window = null;
            _preview = null;
            Vector3 latestPosition = anchor.position + new Vector3(0.013f, -0.021f, 0.017f);
            Quaternion latestRotation = Quaternion.Euler(11f, -17f, 23f) * anchor.rotation;
            anchor.SetPositionAndRotation(latestPosition, latestRotation);
            Invoke(weaponDraft, "SetPose", Invoke(frame, "InverseTransformPoint", latestPosition),
                (Quaternion.Inverse(Read<Quaternion>(frame, "Rotation")) * latestRotation).eulerAngles);
            HideOtherPreviewRoots(persistedRoot);
            CreateIsolatedWindow();

            _preview = Read<ScriptableObject>(_window, "CurrentPreview");

            Assert.That(_preview, Is.Not.Null);
            Assert.That(Read<GameObject>(_preview, "Root"), Is.SameAs(persistedRoot));
            Assert.That(Read<object>(_preview, "Settings"), Is.SameAs(_settings));
            AssertVector(Read<Transform>(_preview, "Anchor").position, latestPosition);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), weaponDraft);
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(savedBefore));
            BuildWindowPreview("Character", "character.anbi", Read<string>(character, "Id"));
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), characterDraft);
            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            AssertMount(ReadSavedHostPoint(character), characterDraft);
            AssertMount(ReadSavedHostPoint(weapon, weaponId), weaponDraft);
            Assert.That(EditorJsonUtility.ToJson(LoadSettings()), Is.EqualTo(sourceBefore));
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

            BuildWindowPreview("Character", "character.anbi", null);

            Assert.That(Read<Transform>(_preview, "Anchor"), Is.Null);
            Assert.That(Read<string>(_preview, "SelectedSlotId"), Is.Null.Or.Empty);
            object slot = AddSlot("Character", "Wear", "First point after clearing");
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
            object slot = AddSlot("Weapon", "Suspended", "挂件大小预览测试");
            CreateIsolatedWindow();
            BuildWindowPreview("Weapon", "ak", Read<string>(slot, "Id"));
            object account = FindType("AccountDataService").GetProperty("Current").GetValue(null);
            string equipment = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            UnityEngine.Object definition = AssetDatabase.LoadMainAssetAtPath("Assets/SO/Accessories/C4_Pocket_Charm.asset");
            string definitionBefore = EditorJsonUtility.ToJson(definition);
            Assert.That(Invoke(_window, "PreviewAccessory", "character.accessory.bow.data"), Is.False,
                "佩戴类不能在穿绳点预览。");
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

        [TestCase("character.anbi")]
        [TestCase("character.ellen")]
        [TestCase("character.zhuyuan")]
        [TestCase("character.belle")]
        public void LobbyHostUsesItsActualLoadSourceAndNeverIncludesFirstPersonArms(string modelId)
        {
            CreateAuthoringScene();
            _host = CreateCatalogCharacterHost(modelId, "LobbyBody", out Animator animator, out SkinnedMeshRenderer skin);
            Assert.That(animator && animator.isHuman, Is.True);
            Assert.That(skin, Is.Null);
            Assert.That(_host.name, Does.EndWith("_大厅"));
            Assert.That(_host.GetComponentsInChildren<MonoBehaviour>(true), Is.Empty);
            Assert.That(_host.GetComponentsInChildren<Collider>(true), Is.Empty);
            int visible = 0;
            foreach (Renderer renderer in _host.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.enabled)
                {
                    Assert.That(renderer.transform.IsChildOf(animator.transform), Is.True);
                    visible++;
                }
            }
            Assert.That(visible, Is.GreaterThan(0));
        }

        [Test]
        public void SwitchingLobbyAndBattleKeepsCordDimensionsAndSavesIndependentCharacterPoses()
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            object slot = AddSlot("Character", "Suspended", "独立大厅点测试");
            Invoke(Read<object>(slot, "Point"), "SetBone", HumanBodyBones.LeftHand);
            string id = Read<string>(slot, "Id");
            HideOtherPreviewRoots(null);
            CreateIsolatedWindow();
            BuildWindowPreview("Character", "character.anbi", id);
            Invoke(_preview, "SetCordDimensions", 0.11f, 0.0022f);
            SetSelectedPose(new Vector3(0.02f, 0.01f, -0.03f), new Vector3(13f, 27f, -19f));
            object battle = Invoke(_preview, "GetCurrentMountSnapshot");
            _window.GetType().GetField("_characterPresentation", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, Parse("AccessoryCharacterPresentation", "LobbyBody"));
            BuildWindowPreview("Character", "character.anbi", id);
            Invoke(_preview, "SetCordDimensions", 0.05f, 0.0015f);
            SetSelectedPose(new Vector3(-0.04f, 0.03f, 0.01f), new Vector3(25f, -31f, 17f));
            object lobby = Invoke(_preview, "GetCurrentMountSnapshot");
            _window.GetType().GetField("_characterPresentation", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(_window, Parse("AccessoryCharacterPresentation", "BattleBody"));
            BuildWindowPreview("Character", "character.anbi", id);
            AssertMount(Invoke(_preview, "GetCurrentMountSnapshot"), battle);
            Assert.That(Read<float>(Read<object>(_preview, "MountPoint"), "CordLength"), Is.EqualTo(0.11f));
            Assert.That(Invoke(_window, "SaveSharedMount"), Is.True);
            AssertMount(ReadSavedHostPoint(slot), battle);
            object savedSlot = Invoke(_settings, "FindHostSlot", Parse("AccessoryTargets", "Character"), "character.anbi", id);
            object savedLobby = Invoke(savedSlot, "GetPoint", Parse("AccessoryCharacterPresentation", "LobbyBody"));
            AssertMount(savedLobby, lobby);
            Assert.That(Read<float>(savedLobby, "CordLength"), Is.EqualTo(0.05f));
            Assert.That(Read<float>(savedLobby, "CordWidth"), Is.EqualTo(0.0015f));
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
        }

        private void CreateWeaponPreview(string kind, out object slot)
        {
            CreateAuthoringScene();
            _settings = CloneSettings();
            slot = AddSlot("Weapon", kind, "Selected test point");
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
            InitializePreview("Weapon", "authoring.test.weapon", null, muzzle, "BattleBody", null,
                Read<string>(slot, "Id"));
        }

        private void InitializePreview(string target, string hostId, Animator animator, Transform muzzle,
            string presentation, SkinnedMeshRenderer skin, string selectedId)
        {
            _preview = ScriptableObject.CreateInstance(FindType("AccessoryAuthoringPreview"));
            Invoke(_preview, "Initialize", _root, _settings, Parse("AccessoryTargets", target), hostId, _host,
                animator, muzzle, Parse("AccessoryCharacterPresentation", presentation), skin, selectedId, null);
        }

        private object ReadSavedHostPoint(object slot, string hostId = null)
        {
            object saved = Invoke(_settings, "FindHostSlot", Read<object>(slot, "Target"),
                hostId ?? Read<string>(_preview, "HostId"), Read<string>(slot, "Id"));
            return Read<object>(saved, "Point");
        }

        private object AddSlot(string target, string kind, string name)
        {
            return Invoke(_settings, "AddSlot", Parse("AccessoryTargets", target), Parse("AccessoryKind", kind), name);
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

        private bool HasUnsavedWindowChanges()
        {
            return (bool)InvokePrivate(_window, "HasUnsavedChanges");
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

        private void BuildWindowPreview(string target, string hostId, string slotId)
        {
            Assert.That(Invoke(_window, "BuildPreview", _settings, Parse("AccessoryTargets", target), hostId, slotId),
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

        private static string ReadHostId(object host)
        {
            return (string)host.GetType().GetField("Id").GetValue(host);
        }

        private static GameObject CreateCatalogCharacterHost(string modelId, string presentation,
            out Animator animator, out SkinnedMeshRenderer skin)
        {
            SerializedProperty character = FindCatalogCharacter(modelId);
            Type window = FindType("AccessoryAuthoringWindow");
            object entry = Activator.CreateInstance(window.GetNestedType("HostEntry", BindingFlags.NonPublic), true);
            entry.GetType().GetField("Id").SetValue(entry, modelId);
            entry.GetType().GetField("Name").SetValue(entry, character.FindPropertyRelative("_displayName").stringValue);
            entry.GetType().GetField("ResourceId").SetValue(entry, character.FindPropertyRelative("_bodyResourceId").stringValue);
            entry.GetType().GetField("ArmsResourceId").SetValue(entry, character.FindPropertyRelative("_armsResourceId").stringValue);
            object[] arguments = { entry, null, Parse("AccessoryCharacterPresentation", presentation), null, null };
            GameObject host = (GameObject)window.GetMethod("CreateCharacterHost", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, arguments);
            animator = (Animator)arguments[3];
            skin = (SkinnedMeshRenderer)arguments[4];
            return host;
        }

        private static Mesh GetCatalogArmsMesh(string modelId)
        {
            string resourceId = FindCatalogCharacter(modelId).FindPropertyRelative("_armsResourceId").stringValue;
            if (string.IsNullOrEmpty(resourceId))
            {
                GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/Player.prefab");
                return ((SkinnedMeshRenderer)Invoke(player.GetComponent(FindType("PlayerCharacterModelCtrl")),
                    "GetCurrentArmsRenderer")).sharedMesh;
            }
            string path = (string)FindType("AccessoryAuthoringWindow")
                .GetMethod("FindResourcePath", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { resourceId });
            return AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMesh;
        }

        private static SerializedProperty FindCatalogCharacter(string modelId)
        {
            GameObject player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/Player.prefab");
            Component models = player.GetComponent(FindType("PlayerCharacterModelCtrl"));
            SerializedProperty entries = new SerializedObject(models).FindProperty("_models");
            for (int i = 0; i < entries.arraySize; i++)
            {
                SerializedProperty entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("_modelId").stringValue == modelId)
                {
                    return entry;
                }
            }
            throw new InvalidOperationException("Missing character: " + modelId);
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
            Assert.That(Read<HumanBodyBones>(actual, "Bone"), Is.EqualTo(Read<HumanBodyBones>(expected, "Bone")));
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

        private static object Parse(string type, string value)
        {
            return Enum.Parse(FindType(type), value);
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
