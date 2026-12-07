#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class AccountAccessoryPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        private const string MedallionId = "character.accessory.medallion.data";
        private const string BowId = "character.accessory.bow.data";
        private readonly List<string> _accountIds = new List<string>();
        private readonly List<Task> _pending = new List<Task>();
        private Scene _scene;
        private GameObject _root;
        private GameObject _actor;
        private Component _model;
        private Component _controller;
        private Component _weapons;
        private object _manager;
        private object _account;
        private object _previousStorage;
        private object _inputManager;
        private object _previousInputCatalog;
        private string _previousAccountId;
        private string _directory;
        private FieldInfo _storageField;
        private Task _previousInitialization;
        private TaskCompletionSource<bool> _initializationGate;
        private ScriptableObject _testMountSettings;
        private string _testMountResourceId;
        private object _testMountKey;
        private object _testMountRecord;
        private object _previousMountRecord;

        [SetUp]
        public void SetUp()
        {
            Type service = RuntimeType("AccountDataService");
            _previousAccountId = (string)service.GetProperty("ActiveAccountId").GetValue(null);
            _storageField = service.GetField("_storage", StaticPrivate);
            _previousStorage = _storageField.GetValue(null);
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoAccountAccessoryPlayMode", Guid.NewGuid().ToString("N"));
            _storageField.SetValue(null, Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _directory));
            _account = CreateAccount();
            SetActiveAccount(Property<string>(_account, "AccountId"));
            _scene = SceneManager.CreateScene("AccountAccessory_" + Guid.NewGuid().ToString("N"));
            _root = new GameObject("账户挂件表现测试");
            _root.SetActive(false);
            SceneManager.MoveGameObjectToScene(_root, _scene);
            _manager = RuntimeType("ResourceMgr").GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
            CreateTestMountSettings();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ReleaseInitializationGate();
            if (_root)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
            float deadline = Time.realtimeSinceStartup + 30f;
            while (_pending.Exists(task => !task.IsCompleted) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            _pending.Clear();
            if (_scene.IsValid() && _scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_scene);
            }
            if (_storageField != null)
            {
                _storageField.SetValue(null, _previousStorage);
            }
            if (!string.IsNullOrEmpty(_previousAccountId))
            {
                SetActiveAccount(_previousAccountId);
            }
            if (_inputManager != null)
            {
                if (_previousInputCatalog != null)
                {
                    Call(_inputManager, "Configure", _previousInputCatalog);
                }
                else
                {
                    _inputManager.GetType().GetMethod("DisposeRuntime", Private).Invoke(_inputManager, null);
                    SetField(_inputManager, "_catalog", null);
                }
                _inputManager = null;
                _previousInputCatalog = null;
            }
            IDictionary accounts = (IDictionary)RuntimeType("AccountDataService").GetField("Accounts", StaticPrivate).GetValue(null);
            foreach (string accountId in _accountIds)
            {
                accounts.Remove(accountId);
            }
            _accountIds.Clear();
            if (!string.IsNullOrEmpty(_directory) && Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
            if (_testMountRecord != null)
            {
                int remainingReferences = (int)Field(_testMountRecord, "ReferenceCount");
                ((IDictionary)Field(_manager, "_resources")).Remove(_testMountKey);
                if (_previousMountRecord != null)
                {
                    ((IDictionary)Field(_manager, "_resources")).Add(_testMountKey, _previousMountRecord);
                    _previousMountRecord = null;
                }
                UnityEngine.Object.DestroyImmediate(_testMountSettings);
                _testMountSettings = null;
                _testMountRecord = null;
                _testMountKey = null;
                _testMountResourceId = null;
                Assert.That(remainingReferences, Is.EqualTo(1), "挂件清理后只能保留测试固定的配置引用。");
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator AccountBindingsFollowTwoCharactersAndTwoWeaponsAndRefreshWithoutRestart()
        {
            int baseline = AccessoryReferenceCount();
            SetBindings(_account,
                CreateBinding("body", MedallionId, "Character"),
                CreateBinding("weapon", BowId, "Weapon"));
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.EqualTo(Property<string>(_account, "AccountId")),
                "玩家首次启用必须自动加载当前账户装备。");
            AssertEquipment(MedallionId, BowId);
            AssertBindingsMatchCurrentModels();
            Animator firstBody = Property<Animator>(_model, "CurrentBodyAnimator");
            GameObject firstGun = Property<GameObject>(_weapons, "FirstPersonWeapon");
            GameObject thirdGun = Property<GameObject>(_weapons, "ThirdPersonWeapon");

            Task<bool> switchModel = (Task<bool>)Call(_model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(switchModel, "切换第二个角色");
            Assert.That(switchModel.Result, Is.True);
            yield return WaitForSettled();
            Assert.That(Property<Animator>(_model, "CurrentBodyAnimator"), Is.Not.SameAs(firstBody));
            AssertEquipment(MedallionId, BowId);
            AssertBindingsMatchCurrentModels();

            yield return LoadWeapon("weapon.pdw90.data");
            yield return WaitForSettled();
            Assert.That(Property<GameObject>(_weapons, "FirstPersonWeapon"), Is.Not.SameAs(firstGun));
            Assert.That(Property<GameObject>(_weapons, "ThirdPersonWeapon"), Is.Not.SameAs(thirdGun));
            AssertEquipment(MedallionId, BowId);
            AssertBindingsMatchCurrentModels();

            int revision = Property<int>(_account, "AccessoryRevision");
            SetBindings(_account,
                CreateBinding("body", BowId, "Character"),
                CreateBinding("weapon", MedallionId, "Weapon"));
            Assert.That(Property<int>(_account, "AccessoryRevision"), Is.EqualTo(revision + 1));
            yield return WaitForSettled();
            AssertEquipment(BowId, MedallionId);
            AssertBindingsMatchCurrentModels();

            object body = FindEquipment("body");
            object weapon = FindEquipment("weapon");
            Component bodyDisplay = (Component)Field(body, "Primary");
            Component armsDisplay = (Component)Field(body, "Secondary");
            Component firstGunDisplay = (Component)Field(weapon, "Primary");
            Component thirdGunDisplay = (Component)Field(weapon, "Secondary");
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(_model, "GetCurrentArmsRenderer");
            Renderer gunRenderer = (Renderer)Field(Field(firstGunDisplay, "_binding"), "_visibilitySource");
            Assert.That(skin.forceRenderingOff, Is.False);
            Assert.That(gunRenderer.forceRenderingOff, Is.False);
            AssertVisible(bodyDisplay, true);
            AssertVisible(armsDisplay, true);
            AssertVisible(firstGunDisplay, true);
            AssertVisible(thirdGunDisplay, true);
            skin.forceRenderingOff = true;
            gunRenderer.forceRenderingOff = true;
            yield return null;
            yield return null;
            AssertVisible(bodyDisplay, true);
            AssertVisible(armsDisplay, false);
            AssertVisible(firstGunDisplay, false);
            AssertVisible(thirdGunDisplay, true);
            skin.forceRenderingOff = false;
            gunRenderer.forceRenderingOff = false;
            yield return null;
            yield return null;
            AssertVisible(armsDisplay, true);
            AssertVisible(firstGunDisplay, true);

            SetBindings(_account);
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
        }

        [UnityTest]
        public IEnumerator CameraHidesOnlyTheThirdPersonBodyAndWeaponAcrossViewAndModelChanges()
        {
            SetBindings(_account,
                CreateBinding("body", MedallionId, "Character"),
                CreateBinding("weapon", MedallionId, "Weapon"));
            CreateActor("LocalPlayer", true, true);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            Component camera = _actor.GetComponentInChildren(RuntimeType("FirstPersonCameraCtrl"), true);
            Assert.That(camera, Is.Not.Null);
            ((Behaviour)camera).enabled = true;
            yield return WaitForSettled();
            AssertCameraVisibility(false);

            Call(camera, "SetThirdPerson", true);
            yield return WaitForSettled();
            AssertCameraVisibility(true);
            Call(camera, "SetThirdPerson", false);
            yield return WaitForSettled();
            AssertCameraVisibility(false);

            yield return LoadWeapon("weapon.pdw90.data");
            yield return WaitForSettled();
            AssertCameraVisibility(false);
            Task<bool> switchModel = (Task<bool>)Call(_model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(switchModel, "第一人称切换角色");
            Assert.That(switchModel.Result, Is.True);
            yield return WaitForSettled();
            AssertCameraVisibility(false);
            Call(camera, "SetThirdPerson", true);
            yield return WaitForSettled();
            AssertCameraVisibility(true);
        }

        [UnityTest]
        public IEnumerator PickupsPublishWeaponViewsWithTheCurrentAccountsAccessoriesAlreadyAttached()
        {
            SetHostBindings(_account, "Weapon", "ak", CreateBinding("weapon", BowId, "Weapon"));
            SetHostBindings(_account, "Weapon", "m1911", CreateBinding("weapon", MedallionId, "Weapon"));
            CreateActor("LocalPlayer", true, true);
            yield return null;
            Component interaction = _actor.GetComponent(RuntimeType("PlayerWeaponWorldInteractionCtrl"));
            string[] weapons = { "ak", "m1911", "ak" };
            string[] definitions = { BowId, MedallionId, BowId };
            for (int i = 0; i < weapons.Length; i++)
            {
                Task<bool> pickup = (Task<bool>)Call(interaction, "TryAcquireWeaponAsync", "weapon." + weapons[i] + ".data", -1, -1);
                yield return WaitForTask(pickup, "拾取" + weapons[i]);
                Assert.That(pickup.Result, Is.True);
                Task prepared = Property<Task>(_weapons, "ViewPreparationTask");
                while (!prepared.IsCompleted)
                {
                    GameObject first = Property<GameObject>(_weapons, "FirstPersonWeapon");
                    GameObject third = Property<GameObject>(_weapons, "ThirdPersonWeapon");
                    if ((first && first.activeInHierarchy) || (third && third.activeInHierarchy))
                    {
                        AssertPublishedWeaponAccessories(definitions[i]);
                    }
                    yield return null;
                }
                yield return WaitForTask(prepared, "出枪前装配");
                AssertPublishedWeaponAccessories(definitions[i]);
                Assert.That(Property<GameObject>(_weapons, "FirstPersonWeapon").activeInHierarchy, Is.True);
                Assert.That(Property<GameObject>(_weapons, "ThirdPersonWeapon").activeInHierarchy, Is.True);
            }
            SetAuthority(_actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl")), "AI");
            yield return WaitForSettled();
            AssertNoAccessories();
        }

        [UnityTest]
        public IEnumerator ChangingCharacterAndWeaponUsesTheirOwnMountsForBothViews()
        {
            object characterSlot = AddTestSlot("Character", "Wear", "角色独立位姿", Vector3.zero);
            object weaponSlot = AddTestSlot("Weapon", "Wear", "枪械独立位姿", Vector3.zero);
            object[] slots = { characterSlot, weaponSlot };
            string[] characters = { "character.anbi", "character.belle" };
            string[] weapons = { "ak", "m1911" };
            object presentation = Enum.Parse(RuntimeType("AccessoryCharacterPresentation"), "BattleBody");
            for (int index = 0; index < 2; index++)
            {
                for (int targetIndex = 0; targetIndex < 2; targetIndex++)
                {
                    object slot = slots[targetIndex];
                    object point = Call(Property<object>(slot, "Point"), "Clone");
                    Call(point, "SetPose", new Vector3(index == 0 ? 0.03f : -0.04f, 0.02f, targetIndex * 0.01f), Vector3.up * (index * 17f));
                    Assert.That(Call(_testMountSettings, "SaveHostPoint", Property<object>(slot, "Target"),
                        targetIndex == 0 ? characters[index] : weapons[index], Property<string>(slot, "Id"), presentation, point), Is.True);
                }
            }
            object body = CreateBinding("body", BowId, "Character");
            object weapon = CreateBinding("weapon", BowId, "Weapon");
            SetField(body, "MountId", Property<string>(characterSlot, "Id"));
            SetField(weapon, "MountId", Property<string>(weaponSlot, "Id"));
            SetBindings(_account, body, weapon);
            string savedAccount = JsonUtility.ToJson(Property<object>(_account, "Accessories"));
            CreateActor("LocalPlayer", true, true);
            for (int pass = 0; pass < 3; pass++)
            {
                int index = pass % 2;
                Task<bool> model = (Task<bool>)Call(_model, "SwitchModelAsync", characters[index]);
                yield return WaitForTask(model, "切换独立挂点角色");
                Assert.That(model.Result, Is.True);
                yield return LoadWeapon("weapon." + weapons[index] + ".data");
                yield return WaitForSettled();
                for (int targetIndex = 0; targetIndex < 2; targetIndex++)
                {
                    object slot = slots[targetIndex];
                    string hostId = targetIndex == 0 ? characters[index] : weapons[index];
                    object savedSlot = Call(_testMountSettings, "FindHostSlot", Property<object>(slot, "Target"), hostId, Property<string>(slot, "Id"));
                    object equipment = FindEquipment(targetIndex == 0 ? "body" : "weapon");
                    foreach (string view in new[] { "Primary", "Secondary" })
                    {
                        Component display = (Component)Field(equipment, view);
                        Assert.That(display, Is.Not.Null);
                        Assert.That(Field(display, "_hostId"), Is.EqualTo(hostId));
                        AssertSharedMount(display, savedSlot);
                    }
                }
                Assert.That(JsonUtility.ToJson(Property<object>(_account, "Accessories")), Is.EqualTo(savedAccount));
            }
        }

        [UnityTest]
        public IEnumerator HostEquipmentFollowsCharacterAndWeaponChangesAndExplicitEmptyOverridesStayEmpty()
        {
            SetHostBindings(_account, "Character", "character.anbi", CreateBinding("body", MedallionId, "Character"));
            SetHostBindings(_account, "Character", "character.belle", CreateBinding("body", BowId, "Character"));
            SetHostBindings(_account, "Weapon", "ak", CreateBinding("weapon", BowId, "Weapon"));
            SetHostBindings(_account, "Weapon", "pdw90", CreateBinding("weapon", MedallionId, "Weapon"));
            CreateActor("LocalPlayer", true, true);
            Task<bool> anbi = (Task<bool>)Call(_model, "SwitchModelAsync", "character.anbi");
            yield return WaitForTask(anbi, "安比宿主装扮");
            Assert.That(anbi.Result, Is.True);
            yield return LoadWeapon("weapon.ak.data");
            yield return WaitForSettled();
            AssertEquipment(MedallionId, BowId);
            AssertBindingsMatchCurrentModels();

            Task<bool> belle = (Task<bool>)Call(_model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(belle, "切换另一个角色宿主");
            Assert.That(belle.Result, Is.True);
            yield return WaitForSettled();
            AssertEquipment(BowId, BowId);
            AssertBindingsMatchCurrentModels();
            yield return LoadWeapon("weapon.pdw90.data");
            yield return WaitForSettled();
            AssertEquipment(BowId, MedallionId);
            AssertBindingsMatchCurrentModels();

            SetBindings(_account, CreateBinding("legacy-body", MedallionId, "Character"),
                CreateBinding("legacy-weapon", BowId, "Weapon"));
            SetHostBindings(_account, "Character", "character.belle");
            yield return WaitForSettled();
            AssertEquipment(null, MedallionId);
            SetHostBindings(_account, "Weapon", "pdw90");
            yield return WaitForSettled();
            Assert.That(((IList)Field(_controller, "_visuals")).Count, Is.Zero);
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.Zero);
            Assert.That(((IList)Field(Call(_controller, "CaptureEquipment"), "Hosts")).Count, Is.EqualTo(4));

            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            SetAuthority(authority, "AI");
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(((IList)Field(Call(_controller, "CaptureEquipment"), "Hosts")).Count, Is.Zero);
            SetAuthority(authority, "LocalPlayer");
            yield return WaitForSettled();
            Assert.That(((IList)Field(_controller, "_visuals")).Count, Is.Zero);
            Assert.That(((IList)Field(Call(_controller, "CaptureEquipment"), "Hosts")).Count, Is.EqualTo(4));
            Task<bool> returnToAnbi = (Task<bool>)Call(_model, "SwitchModelAsync", "character.anbi");
            yield return WaitForTask(returnToAnbi, "附身后按实际角色恢复专属装扮");
            Assert.That(returnToAnbi.Result, Is.True);
            yield return WaitForSettled();
            AssertEquipment(MedallionId, null);
            Assert.That(Call(_account, "ClearAccessories"), Is.True);
            yield return WaitForSettled();
            AssertNoAccessories();
        }

        [UnityTest]
        public IEnumerator ControlAuthorityAndActiveAccountSelectOnlyTheCurrentLocalEquipment()
        {
            SetBindings(_account, CreateBinding("body", MedallionId, "Character"));
            object secondAccount = CreateAccount();
            SetHostBindings(secondAccount, "Character", "character.anbi", CreateBinding("body", BowId, "Character"));
            CreateActor("AI", false);
            Call(_controller, "BindAccount", new object[] { null });
            yield return WaitForSettled();
            AssertNoAccessories();
            int baseline = AccessoryReferenceCount();
            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            SetAuthority(authority, "LocalPlayer");
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.EqualTo(Property<string>(_account, "AccountId")));
            AssertEquipment(MedallionId, null);
            AssertBindingsMatchCurrentModels();

            SetActiveAccount(Property<string>(secondAccount, "AccountId"));
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.EqualTo(Property<string>(secondAccount, "AccountId")));
            AssertEquipment(BowId, null);
            AssertBindingsMatchCurrentModels();
            SetAuthority(authority, "AI");
            yield return WaitForSettled();
            Assert.That(Property<string>(_controller, "AccountId"), Is.Empty);
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
            Assert.That(((IList)Field(Property<object>(_account, "Accessories"), "Bindings")).Count, Is.EqualTo(1));
            Assert.That(((IList)Field(Property<object>(secondAccount, "Accessories"), "Bindings")).Count, Is.Zero);
            Assert.That(((IList)Field(Property<object>(secondAccount, "Accessories"), "Hosts")).Count, Is.EqualTo(1));

            CreateActor("LocalPlayer", false, true, true);
            yield return WaitForSettled();
            Component lobbyAuthority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            Assert.That(lobbyAuthority, Is.Not.Null);
            Assert.That(Property<bool>(lobbyAuthority, "IsLocallyControlled"), Is.True);
            Assert.That(((Behaviour)_actor.GetComponent(RuntimeType("LobbyPlayerInputCtrl"))).enabled, Is.True);
            Assert.That(Property<string>(_controller, "AccountId"), Is.EqualTo(Property<string>(secondAccount, "AccountId")),
                "具有本地控制权的真实大厅玩家必须在首次启用时自动加载当前账户。");
            AssertEquipment(BowId, null, false);
            object lobbyBody = FindEquipment("body");
            Assert.That(Field(Field(Field(lobbyBody, "Primary"), "_binding"), "_animator"),
                Is.SameAs(Property<Animator>(_model, "CurrentBodyAnimator")));
            Assert.That(Field(lobbyBody, "Secondary"), Is.Null);
            Assert.That(Call(secondAccount, "ClearAccessories"), Is.True);
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
        }

        [UnityTest]
        public IEnumerator RemovedOrClearedAccountEquipmentCannotReappearAfterPendingLoadsFinish()
        {
            CreateActor("LocalPlayer", false);
            Call(_controller, "UseLocalAccount");
            yield return WaitForTask((Task)Call(_manager, "InitializeAsync"), "资源管理器初始化");
            yield return WaitForSettled();
            int baseline = AccessoryReferenceCount();

            HoldInitialization();
            SetBindings(_account, CreateBinding("body", MedallionId, "Character"));
            yield return null;
            yield return null;
            Task removed = Property<Task>(_controller, "PreparationTask");
            _pending.Add(removed);
            Assert.That(removed.IsCompleted, Is.False, "必须实际阻塞挂件资源加载后再移除。");
            SetBindings(_account);
            yield return null;
            yield return null;
            ReleaseInitializationGate();
            yield return WaitForTask(removed, "已移除装备的旧加载收尾");
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));

            HoldInitialization();
            SetBindings(_account, CreateBinding("body", BowId, "Character"));
            yield return null;
            yield return null;
            Task cleared = Property<Task>(_controller, "PreparationTask");
            _pending.Add(cleared);
            Assert.That(cleared.IsCompleted, Is.False);
            Call(_controller, "Clear");
            ReleaseInitializationGate();
            yield return WaitForTask(cleared, "主动清空后的旧加载收尾");
            yield return WaitForSettled();
            AssertNoAccessories();
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
        }

        [UnityTest]
        public IEnumerator ExplicitMountIdsLoadIndependentSharedPointsForBodyAndFirstPersonArms()
        {
            CreateActor("LocalPlayer", false);
            yield return WaitForSettled();
            CreateTestMountSettings();
            object leftSlot = AddTestSlot("Character", "Wear", "左手点", new Vector3(0.08f, 0.02f, -0.03f));
            object rightSlot = AddTestSlot("Character", "Wear", "另一个手部点", new Vector3(-0.07f, 0.04f, 0.05f));
            object left = CreateBinding("left", BowId, "Character");
            object right = CreateBinding("right", BowId, "Character");
            SetField(left, "MountId", Property<string>(leftSlot, "Id"));
            SetField(right, "MountId", Property<string>(rightSlot, "Id"));
            SetBindings(_account, left, right);
            IList equipment = (IList)Field(Property<object>(_account, "Accessories"), "Bindings");
            Animator body = Property<Animator>(_model, "CurrentBodyAnimator");
            Animator arms = Property<Animator>(_model, "FirstPersonAnimator");
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(_model, "GetCurrentArmsRenderer");
            Assert.That(arms, Is.Not.Null);
            Assert.That(skin, Is.Not.Null);
            object[] slots = { leftSlot, rightSlot };
            Component rightBodyDisplay = null;
            for (int index = 0; index < equipment.Count; index++)
            {
                Component bodyDisplay = CreateTestDisplay("身体点" + index);
                Task<bool> bodyTask = (Task<bool>)Call(bodyDisplay, "ShowEquipmentOnCharacterAsync", equipment[index], body, null);
                yield return WaitForTask(bodyTask, "按 MountId 加载身体挂件");
                Assert.That(bodyTask.Result, Is.True);
                AssertSharedMount(bodyDisplay, slots[index]);
                Component armsDisplay = CreateTestDisplay("手臂点" + index);
                Task<bool> armsTask = (Task<bool>)Call(armsDisplay, "ShowEquipmentOnFirstPersonAsync", equipment[index], arms, skin);
                yield return WaitForTask(armsTask, "按 MountId 加载手臂挂件");
                Assert.That(armsTask.Result, Is.True);
                AssertSharedMount(armsDisplay, slots[index]);
                AssertVisible(bodyDisplay, true);
                AssertVisible(armsDisplay, true);
                if (index == 1)
                {
                    rightBodyDisplay = bodyDisplay;
                }
            }
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.EqualTo(4));
            Call(Property<object>(rightSlot, "Point"), "SetPose", new Vector3(0.11f, -0.06f, 0.02f), Vector3.up * 23f);
            Task<bool> refresh = (Task<bool>)Call(rightBodyDisplay, "ShowEquipmentOnCharacterAsync", equipment[1], body, null);
            yield return WaitForTask(refresh, "重新装备时读取当前共用点");
            Assert.That(refresh.Result, Is.True);
            AssertSharedMount(rightBodyDisplay, rightSlot);
        }

        [UnityTest]
        public IEnumerator TwoAccountsShareCharacterAndWeaponMountsAndBothReadLaterGlobalEdits()
        {
            CreateActor("LocalPlayer", false);
            yield return WaitForSettled();
            object characterSlot = AddTestSlot("Character", "Wear", "统一角色点", new Vector3(0.06f, -0.03f, 0.02f));
            object weaponSlot = AddTestSlot("Weapon", "Wear", "统一武器点", new Vector3(-0.12f, 0.08f, 0.03f));
            object secondAccount = CreateAccount();
            object[] accounts = { _account, secondAccount };
            object[] slots = { characterSlot, weaponSlot };
            string[] saved = new string[accounts.Length];
            int[] revisions = new int[accounts.Length];
            IList[] selections = new IList[accounts.Length];
            Component[,] displays = new Component[accounts.Length, slots.Length];
            for (int accountIndex = 0; accountIndex < accounts.Length; accountIndex++)
            {
                object character = CreateBinding("body-" + accountIndex, BowId, "Character");
                object weapon = CreateBinding("weapon-" + accountIndex, BowId, "Weapon");
                SetField(character, "MountId", Property<string>(characterSlot, "Id"));
                SetField(weapon, "MountId", Property<string>(weaponSlot, "Id"));
                SetBindings(accounts[accountIndex], character, weapon);
                object snapshot = Property<object>(accounts[accountIndex], "Accessories");
                saved[accountIndex] = JsonUtility.ToJson(snapshot);
                revisions[accountIndex] = Property<int>(accounts[accountIndex], "AccessoryRevision");
                selections[accountIndex] = (IList)Field(snapshot, "Bindings");
                for (int targetIndex = 0; targetIndex < slots.Length; targetIndex++)
                {
                    displays[accountIndex, targetIndex] = CreateTestDisplay("全局挂点_" + accountIndex + "_" + targetIndex);
                }
            }
            Animator body = Property<Animator>(_model, "CurrentBodyAnimator");
            GameObject weaponHost = GameObject.CreatePrimitive(PrimitiveType.Cube);
            weaponHost.transform.SetParent(_actor.transform, false);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int accountIndex = 0; accountIndex < accounts.Length; accountIndex++)
                {
                    for (int targetIndex = 0; targetIndex < slots.Length; targetIndex++)
                    {
                        Component display = displays[accountIndex, targetIndex];
                        object equipment = selections[accountIndex][targetIndex];
                        Task<bool> task = targetIndex == 0
                            ? (Task<bool>)Call(display, "ShowEquipmentOnCharacterAsync", equipment, body, null)
                            : (Task<bool>)Call(display, "ShowEquipmentOnWeaponAsync", equipment,
                                weaponHost.transform, weaponHost.transform, null);
                        yield return WaitForTask(task, "不同账户共用角色与武器全局挂点");
                        Assert.That(task.Result, Is.True);
                        AssertSharedMount(display, slots[targetIndex]);
                    }
                    Assert.That(JsonUtility.ToJson(Property<object>(accounts[accountIndex], "Accessories")),
                        Is.EqualTo(saved[accountIndex]));
                    Assert.That(Property<int>(accounts[accountIndex], "AccessoryRevision"), Is.EqualTo(revisions[accountIndex]));
                }
                foreach (object slot in slots)
                {
                    object point = Property<object>(slot, "Point");
                    Call(point, "SetPose", new Vector3(-0.04f, 0.09f, 0.07f), new Vector3(11f, 36f, -18f));
                    Call(point, "SetSocketPose", new Vector3(1.5f, 0.9f, 1.2f), new Vector3(12f, -21f, 17f));
                }
            }
        }

        [UnityTest]
        public IEnumerator RemovedOrMismatchedMountIdsCannotFallBackToOtherSharedPoints()
        {
            CreateActor("LocalPlayer", false);
            yield return WaitForSettled();
            CreateTestMountSettings();
            object removed = AddTestSlot("Character", "Wear", "将删除的点", Vector3.one * 0.05f);
            AddTestSlot("Character", "Wear", "仍然有效的备用点", Vector3.one * -0.04f);
            object wrongTarget = AddTestSlot("Weapon", "Wear", "武器点", Vector3.one * 0.03f);
            object wrongKind = AddTestSlot("Character", "Suspended", "穿绳点", Vector3.one * 0.02f);
            object equipment = CreateBinding("explicit", BowId, "Character");
            SetField(equipment, "MountId", Property<string>(removed, "Id"));
            Animator body = Property<Animator>(_model, "CurrentBodyAnimator");
            Component display = CreateTestDisplay("失效点显示");
            Task<bool> initial = (Task<bool>)Call(display, "ShowEquipmentOnCharacterAsync", equipment, body, null);
            yield return WaitForTask(initial, "删除前加载指定点");
            Assert.That(initial.Result, Is.True);
            AssertSharedMount(display, removed);
            Assert.That((bool)Call(_testMountSettings, "RemoveSlot", Property<string>(removed, "Id")), Is.True);
            string[] rejectedIds =
            {
                Property<string>(removed, "Id"),
                Property<string>(wrongTarget, "Id"),
                Property<string>(wrongKind, "Id")
            };
            foreach (string id in rejectedIds)
            {
                SetField(equipment, "MountId", id);
                LogAssert.Expect(LogType.Error, "挂件显示失败：挂件安装点不存在、类型不匹配或绳子材质缺失。");
                Task<bool> rejected = (Task<bool>)Call(display, "ShowEquipmentOnCharacterAsync", equipment, body, null);
                yield return WaitForTask(rejected, "拒绝失效 MountId");
                Assert.That(rejected.Result, Is.False);
                Assert.That(Field(display, "_visualRoot"), Is.Null);
                Assert.That(Field(display, "_resources"), Is.Null);
                yield return null;
                Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.Zero);
            }
        }

        private void CreateTestMountSettings()
        {
            if (_testMountSettings)
            {
                return;
            }
            ScriptableObject source = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/SO/Accessories/SharedMountSettings.asset");
            Assert.That(source, Is.Not.Null);
            _testMountSettings = UnityEngine.Object.Instantiate(source);
            ((IList)Field(_testMountSettings, "_hosts")).Clear();
            foreach (string kind in new[] { "Suspended", "Wear" })
            {
                object point = Call(_testMountSettings, "GetPoint", Enum.Parse(RuntimeType("AccessoryTargets"), "Character"),
                    Enum.Parse(RuntimeType("AccessoryKind"), kind));
                Call(point, "SetBone", HumanBodyBones.LeftHand);
            }
            _testMountResourceId = (string)RuntimeType("AccessoryMountSettingsSO").GetField("DefaultResourceId").GetRawConstantValue();
            Type keyType = _manager.GetType().GetNestedType("ResourceKey", BindingFlags.NonPublic);
            Type recordType = _manager.GetType().GetNestedType("ResourceRecord", BindingFlags.NonPublic);
            _testMountKey = Activator.CreateInstance(keyType, new object[] { _testMountResourceId, RuntimeType("AccessoryMountSettingsSO") });
            _testMountRecord = Activator.CreateInstance(recordType, true);
            SetField(_testMountRecord, "Task", Task.FromResult<UnityEngine.Object>(_testMountSettings));
            SetField(_testMountRecord, "ReferenceCount", 1);
            IDictionary records = (IDictionary)Field(_manager, "_resources");
            _previousMountRecord = records.Contains(_testMountKey) ? records[_testMountKey] : null;
            records[_testMountKey] = _testMountRecord;
        }

        private object AddTestSlot(string target, string kind, string name, Vector3 position)
        {
            object slot = Call(_testMountSettings, "AddSlot", Enum.Parse(RuntimeType("AccessoryTargets"), target),
                Enum.Parse(RuntimeType("AccessoryKind"), kind), name);
            object point = Property<object>(slot, "Point");
            Call(point, "SetBone", HumanBodyBones.LeftHand);
            Call(point, "SetPose", position, Vector3.up * 17f);
            return slot;
        }

        private Component CreateTestDisplay(string name)
        {
            GameObject root = new GameObject(name);
            root.transform.SetParent(_actor.transform, false);
            Component display = root.AddComponent(RuntimeType("AccessoryDisplayCtrl"));
            return display;
        }

        private static void AssertSharedMount(Component display, object slot)
        {
            GameObject root = (GameObject)Field(display, "_visualRoot");
            Assert.That(root, Is.Not.Null);
            Component visual = root.GetComponent(RuntimeType("AccessoryVisualCtrl"));
            object mount = Field(visual, "_mount");
            object expected = Property<object>(slot, "Point");
            Assert.That(mount, Is.Not.SameAs(expected));
            Assert.That(Property<HumanBodyBones>(mount, "Bone"), Is.EqualTo(Property<HumanBodyBones>(expected, "Bone")));
            Assert.That(Property<Vector3>(mount, "Position"), Is.EqualTo(Property<Vector3>(expected, "Position")));
            Assert.That(Property<Vector3>(mount, "EulerAngles"), Is.EqualTo(Property<Vector3>(expected, "EulerAngles")));
            Assert.That(Property<Vector3>(mount, "SocketScale"), Is.EqualTo(Property<Vector3>(expected, "SocketScale")));
            Assert.That(Property<Vector3>(mount, "CordExitEulerAngles"), Is.EqualTo(Property<Vector3>(expected, "CordExitEulerAngles")));
            Call(visual, "ResetPose");
            Transform anchor = (Transform)Field(visual, "_anchor");
            Pose pose = (Pose)Call(Field(display, "_binding"), "GetPose", expected);
            Assert.That(Vector3.Distance(anchor.position, pose.position), Is.LessThan(0.0001f));
            Assert.That(Quaternion.Angle(anchor.rotation, pose.rotation), Is.LessThan(0.01f));
        }

        private void CreateActor(string authorityName, bool enableWeapons, bool automatic = false, bool lobby = false)
        {
            _root.SetActive(false);
            string prefabName = lobby ? "LobbyPlayer" : "Player";
            string modelTypeName = lobby ? "LobbyCharacterModelCtrl" : "PlayerCharacterModelCtrl";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/" + prefabName + ".prefab");
            Assert.That(prefab, Is.Not.Null);
            _actor = UnityEngine.Object.Instantiate(prefab, _root.transform);
            _actor.transform.position = new Vector3(3200f, 300f, 3200f);
            Component authority = _actor.GetComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            Assert.That(authority, Is.Not.Null);
            SetField(authority, "_initialAuthority", Enum.Parse(RuntimeType("PlayerControlAuthority"), authorityName));
            foreach (Behaviour behaviour in _actor.GetComponentsInChildren<Behaviour>(true))
            {
                if (!(behaviour is Animator) && behaviour.GetType().Name != modelTypeName)
                {
                    behaviour.enabled = false;
                }
            }
            if (lobby)
            {
                _inputManager = RuntimeType("InputMgr").GetProperty("instance",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
                _previousInputCatalog = Field(_inputManager, "_catalog");
                Component input = _actor.GetComponent(RuntimeType("LobbyPlayerInputCtrl"));
                Call(input, "SetGameplayInputBlocked", this, true);
                ((Behaviour)input).enabled = true;
            }
            _root.SetActive(true);
            foreach (Renderer renderer in _actor.GetComponentsInChildren<Renderer>(true))
            {
                renderer.forceRenderingOff = false;
            }
            _model = _actor.GetComponent(RuntimeType(modelTypeName));
            if (!lobby)
            {
                Assert.That(Property<bool>(_model, "IsBodyReady"), Is.True);
                SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(_model, "GetCurrentArmsRenderer");
                skin.enabled = true;
                skin.gameObject.SetActive(true);
            }
            _weapons = _actor.GetComponent(RuntimeType("PlayerWeaponViewCtrl"));
            if (enableWeapons)
            {
                ((Behaviour)_weapons).enabled = true;
            }
            _controller = _actor.GetComponent(RuntimeType("CharacterAccessoryCtrl"));
            if (!_controller)
            {
                _controller = _actor.AddComponent(RuntimeType("CharacterAccessoryCtrl"));
            }
            if (!automatic)
            {
                Call(_controller, "Clear");
            }
            ((Behaviour)_controller).enabled = true;
        }

        private IEnumerator LoadWeapon(string resourceId)
        {
            Component actions = _actor.GetComponent(RuntimeType("WeaponActionCtrl"));
            Task<bool> task = (Task<bool>)Call(actions, "LoadWeaponAsync", resourceId);
            yield return WaitForTask(task, resourceId);
            Assert.That(task.Result, Is.True);
            yield return WaitForTask(Property<Task>(_weapons, "ViewPreparationTask"), "双视角枪械表现");
            Assert.That(Property<GameObject>(_weapons, "FirstPersonWeapon"), Is.Not.Null);
            Assert.That(Property<GameObject>(_weapons, "ThirdPersonWeapon"), Is.Not.Null);
        }

        private IEnumerator WaitForSettled()
        {
            yield return null;
            yield return null;
            yield return WaitForTask(Property<Task>(_controller, "PreparationTask"), "账户挂件表现");
            yield return null;
            yield return null;
            yield return WaitForTask(Property<Task>(_controller, "PreparationTask"), "账户挂件最终绑定");
        }

        private void AssertEquipment(string characterId, string weaponId, bool firstPerson = true)
        {
            IList visuals = (IList)Field(_controller, "_visuals");
            Assert.That(visuals.Count, Is.EqualTo((characterId == null ? 0 : 1) + (weaponId == null ? 0 : 1)));
            int expectedCount = (characterId == null ? 0 : firstPerson ? 2 : 1) + (weaponId == null ? 0 : 2);
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.EqualTo(expectedCount));
            HashSet<GameObject> roots = new HashSet<GameObject>();
            foreach (object visual in visuals)
            {
                object equipment = Field(visual, "Equipment");
                string expected = Field(equipment, "Target").ToString() == "Character" ? characterId : weaponId;
                Assert.That(expected, Is.Not.Null);
                Assert.That(Field(equipment, "DefinitionResourceId"), Is.EqualTo(expected));
                foreach (string field in firstPerson ? new[] { "Primary", "Secondary" } : new[] { "Primary" })
                {
                    Component display = (Component)Field(visual, field);
                    Assert.That(display, Is.Not.Null);
                    GameObject root = (GameObject)Field(display, "_visualRoot");
                    Assert.That(root, Is.Not.Null);
                    Assert.That(roots.Add(root), Is.True, "每个视角和装备槽必须拥有独立表现。");
                    Component accessory = root.GetComponent(RuntimeType("AccessoryVisualCtrl"));
                    object definition = Field(accessory, "_definition");
                    string prefabId = Property<string>(definition, "PrefabResourceId");
                    AssertOwnedInstance(prefabId, root.transform);
                    if (Property<object>(definition, "Kind").ToString() == "Suspended")
                    {
                        AssertOwnedInstance(Property<string>(definition, "SocketPrefabResourceId"), root.transform);
                    }
                }
            }
        }

        private void AssertBindingsMatchCurrentModels()
        {
            object body = FindEquipment("body");
            Assert.That(Field(Field(Field(body, "Primary"), "_binding"), "_animator"),
                Is.SameAs(Property<Animator>(_model, "CurrentBodyAnimator")));
            Assert.That(Field(Field(Field(body, "Secondary"), "_binding"), "_firstPersonSkin"),
                Is.SameAs(Call(_model, "GetCurrentArmsRenderer")));
            IList visuals = (IList)Field(_controller, "_visuals");
            if (visuals.Count > 1)
            {
                object weapon = FindEquipment("weapon");
                Assert.That(Field(Field(Field(weapon, "Primary"), "_binding"), "_root"),
                    Is.SameAs(Property<GameObject>(_weapons, "FirstPersonWeapon").transform));
                Assert.That(Field(Field(Field(weapon, "Secondary"), "_binding"), "_root"),
                    Is.SameAs(Property<GameObject>(_weapons, "ThirdPersonWeapon").transform));
            }
        }

        private object FindEquipment(string bindingId)
        {
            foreach (object visual in (IList)Field(_controller, "_visuals"))
            {
                if ((string)Field(Field(visual, "Equipment"), "BindingId") == bindingId)
                {
                    return visual;
                }
            }
            Assert.Fail("缺少装备槽：" + bindingId);
            return null;
        }

        private void AssertOwnedInstance(string resourceId, Transform root)
        {
            foreach (DictionaryEntry entry in (IDictionary)Field(_manager, "_instances"))
            {
                if ((string)entry.Value == resourceId && entry.Key is GameObject instance && instance && instance.transform.IsChildOf(root))
                {
                    return;
                }
            }
            Assert.Fail("挂件必须通过 ResourceMgr 加载并登记实例所有权：" + resourceId);
        }

        private void AssertNoAccessories()
        {
            Assert.That(((IList)Field(_controller, "_visuals")).Count, Is.Zero);
            Assert.That(((IList)Field(Call(_controller, "CaptureEquipment"), "Bindings")).Count, Is.Zero);
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.Zero);
            foreach (DictionaryEntry entry in (IDictionary)Field(_manager, "_instances"))
            {
                if (((string)entry.Value).StartsWith("character.accessory.", StringComparison.Ordinal) &&
                    entry.Key is GameObject instance && instance)
                {
                    Assert.That(instance.transform.IsChildOf(_actor.transform), Is.False, "清空后不能遗留模型或底座实例。");
                }
            }
        }

        private void AssertCameraVisibility(bool thirdPerson)
        {
            Renderer[] bodyRenderers = (Renderer[])Call(_model, "GetCurrentBodyRenderers");
            Assert.That(bodyRenderers.Length, Is.GreaterThan(0));
            foreach (Renderer renderer in bodyRenderers)
            {
                Assert.That(renderer.forceRenderingOff, Is.EqualTo(!thirdPerson), renderer.name);
            }
            foreach (Renderer renderer in Property<GameObject>(_weapons, "FirstPersonWeapon").GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(renderer.forceRenderingOff, Is.EqualTo(thirdPerson), renderer.name);
            }
            foreach (Renderer renderer in Property<GameObject>(_weapons, "ThirdPersonWeapon").GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(renderer.forceRenderingOff, Is.EqualTo(!thirdPerson), renderer.name);
            }
            AssertVisible((Component)Field(FindEquipment("body"), "Primary"), thirdPerson);
            AssertVisible((Component)Field(FindEquipment("body"), "Secondary"), !thirdPerson);
            AssertVisible((Component)Field(FindEquipment("weapon"), "Primary"), !thirdPerson);
            AssertVisible((Component)Field(FindEquipment("weapon"), "Secondary"), thirdPerson);
        }

        private static void AssertVisible(Component display, bool expected)
        {
            GameObject root = (GameObject)Field(display, "_visualRoot");
            Component visual = root.GetComponent(RuntimeType("AccessoryVisualCtrl"));
            Transform model = (Transform)Field(visual, "_model");
            Assert.That(model.gameObject.activeInHierarchy, Is.EqualTo(expected));
            if (expected)
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
                {
                    Assert.That(renderer.forceRenderingOff, Is.False, "挂件不能被身体显隐逻辑强制隐藏：" + renderer.name);
                }
            }
            Transform socket = (Transform)Field(visual, "_socket");
            if (socket)
            {
                Assert.That(socket.gameObject.activeInHierarchy, Is.EqualTo(expected));
            }
            if (Property<object>(Field(visual, "_definition"), "Kind").ToString() == "Suspended")
            {
                Component cord = (Component)Field(visual, "_cord");
                Assert.That(Property<MeshRenderer>(cord, "MeshRenderer").enabled, Is.EqualTo(expected));
            }
        }

        private void AssertPublishedWeaponAccessories(string definitionId)
        {
            object visual = FindEquipment("weapon");
            Assert.That(visual, Is.Not.Null);
            Assert.That(Field(Field(visual, "Equipment"), "DefinitionResourceId"), Is.EqualTo(definitionId));
            foreach (string field in new[] { "Primary", "Secondary" })
            {
                Component display = (Component)Field(visual, field);
                Assert.That(display, Is.Not.Null);
                Assert.That((GameObject)Field(display, "_visualRoot"), Is.Not.Null, "枪显示时不能还在等待加载挂件。");
                GameObject weapon = Property<GameObject>(_weapons, field == "Primary" ? "FirstPersonWeapon" : "ThirdPersonWeapon");
                Assert.That(Property<Transform>(Field(display, "_binding"), "Root"), Is.SameAs(weapon.transform));
                if (weapon.activeInHierarchy)
                {
                    object binding = Field(display, "_binding");
                    object point = Activator.CreateInstance(RuntimeType("AccessoryMountPoint"));
                    object current = RuntimeType("AccessoryMountBinding").GetMethod("CreateWeapon").Invoke(null,
                        new object[] { weapon.transform, field == "Primary" ? Property<Transform>(_weapons, "MuzzlePoint") :
                            Property<Transform>(_weapons, "ThirdPersonMuzzlePoint") });
                    object preparedFrame = Call(binding, "GetFrame", point);
                    object visibleFrame = Call(current, "GetFrame", point);
                    Assert.That(Vector3.Distance(Property<Vector3>(preparedFrame, "Position"),
                        Property<Vector3>(visibleFrame, "Position")), Is.LessThan(0.001f), "隐藏装配时的挂点原点必须与出枪后相同。");
                    Assert.That(Quaternion.Angle(Property<Quaternion>(preparedFrame, "Rotation"),
                        Property<Quaternion>(visibleFrame, "Rotation")), Is.LessThan(0.1f), "出枪不能让已装配挂点发生坐标轴错位。");
                }
            }
        }

        private object CreateAccount()
        {
            string accountId = "accessory.playmode." + Guid.NewGuid().ToString("N");
            _accountIds.Add(accountId);
            return RuntimeType("AccountDataService").GetMethod("ForAccount").Invoke(null, new object[] { accountId });
        }

        private static void SetActiveAccount(string accountId)
        {
            RuntimeType("AccountDataService").GetMethod("SetActiveAccountId").Invoke(null, new object[] { accountId });
        }

        private static object CreateBinding(string id, string definitionId, string target)
        {
            object binding = Activator.CreateInstance(RuntimeType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", id);
            SetField(binding, "DefinitionResourceId", definitionId);
            SetField(binding, "Target", Enum.Parse(RuntimeType("AccessoryTargets"), target));
            return binding;
        }

        private static void SetBindings(object account, params object[] entries)
        {
            IList bindings = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType("AccessoryEquipmentData")));
            foreach (object entry in entries)
            {
                bindings.Add(entry);
            }
            Assert.That((bool)Call(account, "SetAccessoryBindings", bindings), Is.True);
        }

        private static void SetHostBindings(object account, string target, string hostId, params object[] entries)
        {
            IList bindings = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType("AccessoryEquipmentData")));
            foreach (object entry in entries)
            {
                bindings.Add(entry);
            }
            Assert.That((bool)Call(account, "SetAccessoryHostBindings", Enum.Parse(RuntimeType("AccessoryTargets"), target), hostId, bindings), Is.True);
        }

        private static void SetAuthority(Component authority, string name)
        {
            Call(authority, "SetAuthority", Enum.Parse(RuntimeType("PlayerControlAuthority"), name));
        }

        private int AccessoryReferenceCount()
        {
            int total = 0;
            foreach (DictionaryEntry record in (IDictionary)Field(_manager, "_resources"))
            {
                if (Property<string>(record.Key, "ResourceId").StartsWith("character.accessory.", StringComparison.Ordinal))
                {
                    total += (int)Field(record.Value, "ReferenceCount");
                }
            }
            return total;
        }

        private void HoldInitialization()
        {
            FieldInfo field = _manager.GetType().GetField("_initializationTask", Private);
            _previousInitialization = (Task)field.GetValue(_manager);
            _initializationGate = new TaskCompletionSource<bool>();
            field.SetValue(_manager, _initializationGate.Task);
        }

        private void ReleaseInitializationGate()
        {
            if (_initializationGate == null)
            {
                return;
            }
            _manager.GetType().GetField("_initializationTask", Private).SetValue(_manager, _previousInitialization);
            TaskCompletionSource<bool> gate = _initializationGate;
            _initializationGate = null;
            gate.TrySetResult(true);
        }

        private IEnumerator WaitForTask(Task task, string context)
        {
            _pending.Add(task);
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(task.IsCompletedSuccessfully, Is.True, context + "：" + task.Exception);
        }

        private static object Field(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, Private | BindingFlags.Public);
            Assert.That(field, Is.Not.Null, owner.GetType().Name + "." + name);
            return field.GetValue(owner);
        }

        private static void SetField(object owner, string name, object value)
        {
            owner.GetType().GetField(name, Private | BindingFlags.Public).SetValue(owner, value);
        }

        private static T Property<T>(object owner, string name)
        {
            return (T)owner.GetType().GetProperty(name).GetValue(owner);
        }

        private static object Call(object owner, string name, params object[] arguments)
        {
            return owner.GetType().GetMethod(name).Invoke(owner, arguments);
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
#endif
