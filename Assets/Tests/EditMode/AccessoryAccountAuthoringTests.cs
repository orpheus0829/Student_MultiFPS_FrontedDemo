using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class AccessoryAccountAuthoringTests
    {
        private const string MedallionId = "character.accessory.medallion.data";
        private const string HeadphoneId = "character.accessory.headphone.data";
        private const string C4Id = "character.accessory.c4_pocket.data";
        private string _directory;
        private string _storageDirectory;
        private Type _serviceType;
        private FieldInfo _storageField;
        private object _previousStorage;
        private ScriptableObject _settings;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoAccessoryAccountAuthoringTests", Guid.NewGuid().ToString("N"));
            _storageDirectory = Path.Combine(_directory, "storage");
            _serviceType = FindType("AccountDataService");
            _storageField = _serviceType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            _previousStorage = _storageField.GetValue(null);
            object storage = Activator.CreateInstance(FindType("LocalAccountDataStorage"), _storageDirectory);
            _storageField.SetValue(null, storage);
            _settings = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/SO/Accessories/SharedMountSettings.asset"));
            ((IList)_settings.GetType().GetField("_hosts", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_settings)).Clear();
        }

        [TearDown]
        public void TearDown()
        {
            if (_storageField != null)
            {
                _storageField.SetValue(null, _previousStorage);
            }
            if (_settings)
            {
                UnityEngine.Object.DestroyImmediate(_settings);
            }
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Test]
        public void SettingAndReplacingSlot_PreservesOtherSlotsHostsAndGlobalAssets()
        {
            object account = CreateService("authoring.replace");
            object selected = AddSlot("Account selected mount");
            object other = AddSlot("Account other mount");
            string selectedId = Read<string>(selected, "Id");
            Assert.That(Invoke(account, "SetAccessoryBindings", CreateBindings(
                CreateBinding("other", Read<string>(other, "Id"), HeadphoneId))), Is.True);
            string sourceBefore = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            ScriptableObject definition = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/SO/Accessories/Medallion_Charm.asset");
            string definitionBefore = EditorJsonUtility.ToJson(definition);

            Assert.That(TrySetSlot(account, "ak", selectedId, MedallionId, out string error), Is.True, error);
            IList equipped = GetEffectiveBindings(account, "ak");
            Assert.That(equipped.Count, Is.EqualTo(2));
            Assert.That(GetSlotResource(selected, equipped), Is.EqualTo(MedallionId));
            Assert.That(GetSlotResource(other, equipped), Is.EqualTo(HeadphoneId));
            string bindingId = (string)Field(equipped[1], "BindingId");

            Assert.That(TrySetSlot(account, "ak", selectedId, C4Id, out error), Is.True, error);

            IList reloaded = GetEffectiveBindings(CreateService("authoring.replace"), "ak");
            Assert.That(reloaded.Count, Is.EqualTo(2));
            Assert.That(GetSlotResource(selected, reloaded), Is.EqualTo(C4Id));
            Assert.That(GetSlotResource(other, reloaded), Is.EqualTo(HeadphoneId));
            Assert.That(Field(reloaded[1], "BindingId"), Is.EqualTo(bindingId));
            Assert.That(GetEffectiveBindings(account, "pdw90").Count, Is.EqualTo(1));
            Assert.That(GetEffectiveBindings(account, "m1911").Count, Is.EqualTo(1));
            object sharedOnly = Activator.CreateInstance(FindType("AccountAccessoryData"));
            SetField(sharedOnly, "Bindings", Field(Read<object>(account, "Accessories"), "Bindings"));
            Assert.That(JsonUtility.ToJson(sharedOnly), Is.EqualTo(sourceBefore));
            Assert.That(EditorJsonUtility.ToJson(_settings), Is.EqualTo(settingsBefore));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(definitionBefore));
        }

        [Test]
        public void SameAccessoryOnRifleAndPistol_PersistsIndependentlyAndClearsOnlySelectedWeapon()
        {
            object account = CreateService("authoring.two-weapons");
            object slot = FindDefaultSlot();
            string slotId = Read<string>(slot, "Id");
            Assert.That(TrySetSlot(account, "ak", slotId, C4Id, out string error), Is.True, error);
            Assert.That(TrySetSlot(account, "m1911", slotId, C4Id, out error), Is.True, error);

            object reloaded = CreateService("authoring.two-weapons");
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(reloaded, "ak")), Is.EqualTo(C4Id));
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(reloaded, "m1911")), Is.EqualTo(C4Id));
            Assert.That(TrySetSlot(reloaded, "m1911", slotId, null, out error), Is.True, error);

            reloaded = CreateService("authoring.two-weapons");
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(reloaded, "ak")), Is.EqualTo(C4Id));
            Assert.That(GetEffectiveBindings(reloaded, "m1911"), Is.Empty);
        }

        [Test]
        public void HostSpecificSlot_OnlyAcceptsEquipmentForItsOwnWeapon()
        {
            object account = CreateService("authoring.host-slot");
            object slot = Invoke(_settings, "AddHostSlot", "m1911", "手枪独有点");
            string id = Read<string>(slot, "Id");
            Assert.That(TrySetSlot(account, "m1911", id, C4Id, out string error), Is.True, error);
            Assert.That(TrySetSlot(account, "ak", id, C4Id, out error), Is.False);
            Assert.That(GetEffectiveBindings(account, "ak"), Is.Empty);
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(CreateService("authoring.host-slot"), "m1911")), Is.EqualTo(C4Id));
        }

        [Test]
        public void ReenablingWindow_RebuildsAccountChoicesAfterTransientCacheIsLost()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene isolation = SceneManager.GetSceneByPath("Assets/A_Scenes/example.unity");
            bool opened = !isolation.IsValid() || !isolation.isLoaded;
            if (opened)
            {
                isolation = EditorSceneManager.OpenScene("Assets/A_Scenes/example.unity", OpenSceneMode.Additive);
            }
            SceneManager.SetActiveScene(isolation);
            ScriptableObject window = null;
            try
            {
                Type type = FindType("AccessoryAuthoringWindow");
                window = ScriptableObject.CreateInstance(type);
                window.hideFlags = HideFlags.HideAndDontSave;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                IList choices = (IList)type.GetField("_accountChoices", flags).GetValue(window);
                Assert.That(choices.Count, Is.GreaterThan(0));
                type.GetMethod("OnDisable", flags).Invoke(window, null);
                choices.Clear();
                type.GetMethod("OnEnable", flags).Invoke(window, null);
                Assert.That(choices.Count, Is.GreaterThan(0));
                bool foundC4 = false;
                foreach (object choice in choices)
                {
                    if ((string)Field(choice, "ResourceId") == C4Id)
                    {
                        foundC4 = true;
                        object definition = Field(choice, "Definition");
                        Assert.That(Read<string>(definition, "PrefabResourceId"), Is.Not.Empty);
                    }
                }
                Assert.That(foundC4, Is.True);
            }
            finally
            {
                if (window)
                {
                    UnityEngine.Object.DestroyImmediate(window);
                }
                if (previous.IsValid() && previous.isLoaded)
                {
                    SceneManager.SetActiveScene(previous);
                }
                if (opened)
                {
                    EditorSceneManager.CloseScene(isolation, true);
                }
            }
        }

        [Test]
        public void ClearingLegacyDefaultSlot_PersistsAnEmptyHostOverrideWithoutSharedFallback()
        {
            object account = CreateService("authoring.clear");
            object selected = FindDefaultSlot();
            Assert.That(Invoke(account, "SetAccessoryBindings", CreateBindings(
                CreateBinding("legacy", null, MedallionId))), Is.True);
            Assert.That(GetSlotResource(selected, GetEffectiveBindings(account, "ak")), Is.EqualTo(MedallionId));

            Assert.That(TrySetSlot(account, "ak", Read<string>(selected, "Id"), null,
                out string error), Is.True, error);

            object reloaded = CreateService("authoring.clear");
            Assert.That(GetEffectiveBindings(reloaded, "ak"), Is.Empty);
            Assert.That(GetEffectiveBindings(reloaded, "pdw90").Count, Is.EqualTo(1));
            Assert.That(((IList)Field(Read<object>(reloaded, "Accessories"), "Bindings")).Count, Is.EqualTo(1));
            IList hosts = (IList)Field(Read<object>(reloaded, "Accessories"), "Hosts");
            Assert.That(hosts.Count, Is.EqualTo(1));
            Assert.That(Field(hosts[0], "HostId"), Is.EqualTo("ak"));
            Assert.That((IList)Field(hosts[0], "Bindings"), Is.Empty);
        }

        [TestCase("character.accessory.missing.data")]
        [TestCase(HeadphoneId)]
        public void SlotLookup_PreservesInvalidExplicitChoicesAndMapsLegacyOnlyToTheDefault(string explicitId)
        {
            object selected = AddSlot("Additional point");
            object defaultSlot = FindDefaultSlot();
            IList bindings = CreateBindings(CreateBinding("legacy", null, MedallionId),
                CreateBinding("explicit", Read<string>(selected, "Id"), explicitId));

            Assert.That(GetSlotResource(defaultSlot, bindings), Is.EqualTo(MedallionId));
            Assert.That(GetSlotResource(selected, bindings), Is.EqualTo(explicitId));
            bindings.RemoveAt(1);
            Assert.That(GetSlotResource(selected, bindings), Is.Null);
        }

        [TestCase("missing-slot")]
        [TestCase("missing-host")]
        [TestCase("missing-resource")]
        [TestCase("wrong-resource-type")]
        [TestCase("whitespace-resource")]
        public void InvalidSelection_DoesNotChangeAccountRevisionOrSavedDocument(string invalid)
        {
            object account = CreateService("authoring.invalid");
            object selected = AddSlot("Validated point");
            string slotId = Read<string>(selected, "Id");
            Assert.That(TrySetSlot(account, "ak", slotId, MedallionId, out _), Is.True);
            string before = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            int revision = Read<int>(account, "AccessoryRevision");
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string savedBefore = File.ReadAllText(file);
            string hostId = "ak";
            string resourceId = C4Id;
            switch (invalid)
            {
                case "missing-slot": slotId = "unknown"; break;
                case "missing-host": hostId = " "; break;
                case "missing-resource": resourceId = "character.accessory.missing.data"; break;
                case "wrong-resource-type": resourceId = "character.accessory.medallion.prefab"; break;
                case "whitespace-resource": resourceId = " "; break;
            }

            Assert.That(TrySetSlot(account, hostId, slotId, resourceId, out string error), Is.False);

            Assert.That(error, Is.Not.Null.And.Not.Empty);
            Assert.That(JsonUtility.ToJson(Read<object>(account, "Accessories")), Is.EqualTo(before));
            Assert.That(Read<int>(account, "AccessoryRevision"), Is.EqualTo(revision));
            Assert.That(File.ReadAllText(file), Is.EqualTo(savedBefore));
        }

        [Test]
        public void FailedSave_ReportsFailureWithoutChangingEquippedSlot()
        {
            object account = CreateService("authoring.write-failure");
            object selected = AddSlot("Account weapon point");
            string slotId = Read<string>(selected, "Id");
            Assert.That(TrySetSlot(account, "ak", slotId, MedallionId, out _), Is.True);
            string before = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            int revision = Read<int>(account, "AccessoryRevision");
            Directory.Move(_storageDirectory, Path.Combine(_directory, "preserved"));
            File.WriteAllText(_storageDirectory, "阻止写入");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));

            Assert.That(TrySetSlot(account, "ak", slotId, C4Id, out string error), Is.False);

            Assert.That(error, Is.Not.Null.And.Not.Empty);
            Assert.That(JsonUtility.ToJson(Read<object>(account, "Accessories")), Is.EqualTo(before));
            Assert.That(Read<int>(account, "AccessoryRevision"), Is.EqualTo(revision));
        }

        private object CreateService(string accountId)
        {
            return Activator.CreateInstance(_serviceType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { accountId }, null);
        }

        private object AddSlot(string name)
        {
            return Invoke(_settings, "AddSlot", name);
        }

        private object FindDefaultSlot()
        {
            foreach (object slot in Read<IEnumerable>(_settings, "Slots"))
            {
                return slot;
            }
            throw new InvalidOperationException("未找到默认穿绳点。");
        }

        private bool TrySetSlot(object account, string hostId, string mountId,
            string resourceId, out string error)
        {
            object[] arguments = { account, _settings, hostId, mountId, resourceId, null };
            bool success = (bool)FindType("AccessoryAccountAuthoring").GetMethod("TrySetSlot").Invoke(null, arguments);
            error = (string)arguments[5];
            return success;
        }

        private string GetSlotResource(object slot, IList bindings)
        {
            return (string)FindType("AccessoryAccountAuthoring").GetMethod("GetSlotDefinitionResourceId")
                .Invoke(null, new object[] { _settings, slot, bindings });
        }

        private static object CreateBinding(string bindingId, string mountId, string resourceId)
        {
            object binding = Activator.CreateInstance(FindType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", bindingId);
            SetField(binding, "DefinitionResourceId", resourceId);
            SetField(binding, "MountId", mountId);
            return binding;
        }

        private static IList CreateBindings(params object[] bindings)
        {
            IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(FindType("AccessoryEquipmentData")));
            foreach (object binding in bindings)
            {
                list.Add(binding);
            }
            return list;
        }

        private static IList GetEffectiveBindings(object service, string hostId)
        {
            return (IList)Invoke(Read<object>(service, "Accessories"), "GetEffectiveBindings", hostId);
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static object Field(object target, string field)
        {
            return target.GetType().GetField(field).GetValue(target);
        }

        private static void SetField(object target, string field, object value)
        {
            target.GetType().GetField(field).SetValue(target, value);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method).Invoke(target, arguments);
        }

        private static Type FindType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name, false);
                if (type != null)
                {
                    return type;
                }
            }
            throw new InvalidOperationException("Missing type: " + name);
        }
    }
}
