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
        private const string BowId = "character.accessory.bow.data";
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
            object selected = AddSlot("Character", "Suspended", "Account selected mount");
            object other = AddSlot("Character", "Wear", "Account other mount");
            string selectedId = Read<string>(selected, "Id");
            Assert.That(Invoke(account, "SetAccessoryBindings", CreateBindings(
                CreateBinding("other", "Character", Read<string>(other, "Id"), BowId),
                CreateBinding("weapon", "Weapon", null, MedallionId))), Is.True);
            string sourceBefore = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            string settingsBefore = EditorJsonUtility.ToJson(_settings);
            ScriptableObject definition = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/SO/Accessories/Medallion_Charm.asset");
            string definitionBefore = EditorJsonUtility.ToJson(definition);

            Assert.That(TrySetSlot(account, "Character", "character.anbi", selectedId, MedallionId, out string error), Is.True, error);
            IList equipped = GetEffectiveBindings(account, "Character", "character.anbi");
            Assert.That(equipped.Count, Is.EqualTo(2));
            Assert.That(GetSlotResource(selected, equipped), Is.EqualTo(MedallionId));
            Assert.That(GetSlotResource(other, equipped), Is.EqualTo(BowId));
            string bindingId = (string)Field(equipped[1], "BindingId");

            Assert.That(TrySetSlot(account, "Character", "character.anbi", selectedId, C4Id, out error), Is.True, error);

            IList reloaded = GetEffectiveBindings(CreateService("authoring.replace"), "Character", "character.anbi");
            Assert.That(reloaded.Count, Is.EqualTo(2));
            Assert.That(GetSlotResource(selected, reloaded), Is.EqualTo(C4Id));
            Assert.That(GetSlotResource(other, reloaded), Is.EqualTo(BowId));
            Assert.That(Field(reloaded[1], "BindingId"), Is.EqualTo(bindingId));
            Assert.That(GetEffectiveBindings(account, "Character", "character.ellen").Count, Is.EqualTo(1));
            Assert.That(GetEffectiveBindings(account, "Weapon", "ak").Count, Is.EqualTo(1));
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
            object slot = FindDefaultSlot("Weapon", "Suspended");
            string slotId = Read<string>(slot, "Id");
            Assert.That(TrySetSlot(account, "Weapon", "ak", slotId, C4Id, out string error), Is.True, error);
            Assert.That(TrySetSlot(account, "Weapon", "m1911", slotId, C4Id, out error), Is.True, error);

            object reloaded = CreateService("authoring.two-weapons");
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(reloaded, "Weapon", "ak")), Is.EqualTo(C4Id));
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(reloaded, "Weapon", "m1911")), Is.EqualTo(C4Id));
            Assert.That(TrySetSlot(reloaded, "Weapon", "m1911", slotId, null, out error), Is.True, error);

            reloaded = CreateService("authoring.two-weapons");
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(reloaded, "Weapon", "ak")), Is.EqualTo(C4Id));
            Assert.That(GetEffectiveBindings(reloaded, "Weapon", "m1911"), Is.Empty);
        }

        [Test]
        public void HostSpecificSlot_OnlyAcceptsEquipmentForItsOwnWeapon()
        {
            object account = CreateService("authoring.host-slot");
            object target = Parse("AccessoryTargets", "Weapon");
            object slot = Invoke(_settings, "AddHostSlot", target, "m1911", Parse("AccessoryKind", "Suspended"), "手枪独有点");
            string id = Read<string>(slot, "Id");
            Assert.That(TrySetSlot(account, "Weapon", "m1911", id, C4Id, out string error), Is.True, error);
            Assert.That(TrySetSlot(account, "Weapon", "ak", id, C4Id, out error), Is.False);
            Assert.That(GetEffectiveBindings(account, "Weapon", "ak"), Is.Empty);
            Assert.That(GetSlotResource(slot, GetEffectiveBindings(CreateService("authoring.host-slot"), "Weapon", "m1911")), Is.EqualTo(C4Id));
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
                        Assert.That(Invoke(definition, "Supports", Parse("AccessoryTargets", "Weapon")), Is.True);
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
            object selected = FindDefaultSlot("Character", "Suspended");
            Assert.That(Invoke(account, "SetAccessoryBindings", CreateBindings(
                CreateBinding("legacy", "Character", null, MedallionId))), Is.True);
            Assert.That(GetSlotResource(selected, GetEffectiveBindings(account, "Character", "character.anbi")), Is.EqualTo(MedallionId));

            Assert.That(TrySetSlot(account, "Character", "character.anbi", Read<string>(selected, "Id"), null,
                out string error), Is.True, error);

            object reloaded = CreateService("authoring.clear");
            Assert.That(GetEffectiveBindings(reloaded, "Character", "character.anbi"), Is.Empty);
            Assert.That(GetEffectiveBindings(reloaded, "Character", "character.ellen").Count, Is.EqualTo(1));
            Assert.That(((IList)Field(Read<object>(reloaded, "Accessories"), "Bindings")).Count, Is.EqualTo(1));
            IList hosts = (IList)Field(Read<object>(reloaded, "Accessories"), "Hosts");
            Assert.That(hosts.Count, Is.EqualTo(1));
            Assert.That(Field(hosts[0], "HostId"), Is.EqualTo("character.anbi"));
            Assert.That((IList)Field(hosts[0], "Bindings"), Is.Empty);
        }

        [TestCase("character.accessory.missing.data")]
        [TestCase(BowId)]
        public void SlotLookup_PreservesInvalidExplicitChoicesAndMapsLegacyOnlyToTheDefault(string explicitId)
        {
            object selected = AddSlot("Character", "Suspended", "Additional point");
            object defaultSlot = FindDefaultSlot("Character", "Suspended");
            IList bindings = CreateBindings(CreateBinding("legacy", "Character", null, MedallionId),
                CreateBinding("explicit", "Character", Read<string>(selected, "Id"), explicitId));

            Assert.That(GetSlotResource(defaultSlot, bindings), Is.EqualTo(MedallionId));
            Assert.That(GetSlotResource(selected, bindings), Is.EqualTo(explicitId));
            bindings.RemoveAt(1);
            Assert.That(GetSlotResource(selected, bindings), Is.Null);
        }

        [TestCase("missing-slot")]
        [TestCase("wrong-target")]
        [TestCase("invalid-target")]
        [TestCase("missing-host")]
        [TestCase("missing-resource")]
        [TestCase("wrong-resource-type")]
        [TestCase("wrong-kind")]
        [TestCase("whitespace-resource")]
        public void InvalidSelection_DoesNotChangeAccountRevisionOrSavedDocument(string invalid)
        {
            object account = CreateService("authoring.invalid");
            object selected = AddSlot("Character", "Suspended", "Validated point");
            string slotId = Read<string>(selected, "Id");
            Assert.That(TrySetSlot(account, "Character", "character.anbi", slotId, MedallionId, out _), Is.True);
            string before = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            int revision = Read<int>(account, "AccessoryRevision");
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string savedBefore = File.ReadAllText(file);
            string target = "Character";
            string hostId = "character.anbi";
            string resourceId = C4Id;
            switch (invalid)
            {
                case "missing-slot": slotId = "unknown"; break;
                case "wrong-target": target = "Weapon"; break;
                case "invalid-target": target = "Both"; break;
                case "missing-host": hostId = " "; break;
                case "missing-resource": resourceId = "character.accessory.missing.data"; break;
                case "wrong-resource-type": resourceId = "character.accessory.medallion.prefab"; break;
                case "wrong-kind": resourceId = BowId; break;
                case "whitespace-resource": resourceId = " "; break;
            }

            Assert.That(TrySetSlot(account, target, hostId, slotId, resourceId, out string error), Is.False);

            Assert.That(error, Is.Not.Null.And.Not.Empty);
            Assert.That(JsonUtility.ToJson(Read<object>(account, "Accessories")), Is.EqualTo(before));
            Assert.That(Read<int>(account, "AccessoryRevision"), Is.EqualTo(revision));
            Assert.That(File.ReadAllText(file), Is.EqualTo(savedBefore));
        }

        [Test]
        public void FailedSave_ReportsFailureWithoutChangingEquippedSlot()
        {
            object account = CreateService("authoring.write-failure");
            object selected = AddSlot("Weapon", "Suspended", "Account weapon point");
            string slotId = Read<string>(selected, "Id");
            Assert.That(TrySetSlot(account, "Weapon", "ak", slotId, MedallionId, out _), Is.True);
            string before = JsonUtility.ToJson(Read<object>(account, "Accessories"));
            int revision = Read<int>(account, "AccessoryRevision");
            Directory.Move(_storageDirectory, Path.Combine(_directory, "preserved"));
            File.WriteAllText(_storageDirectory, "阻止写入");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));

            Assert.That(TrySetSlot(account, "Weapon", "ak", slotId, C4Id, out string error), Is.False);

            Assert.That(error, Is.Not.Null.And.Not.Empty);
            Assert.That(JsonUtility.ToJson(Read<object>(account, "Accessories")), Is.EqualTo(before));
            Assert.That(Read<int>(account, "AccessoryRevision"), Is.EqualTo(revision));
        }

        private object CreateService(string accountId)
        {
            return Activator.CreateInstance(_serviceType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { accountId }, null);
        }

        private object AddSlot(string target, string kind, string name)
        {
            return Invoke(_settings, "AddSlot", Parse("AccessoryTargets", target), Parse("AccessoryKind", kind), name);
        }

        private object FindDefaultSlot(string target, string kind)
        {
            foreach (object slot in Read<IEnumerable>(_settings, "Slots"))
            {
                if (Read<object>(slot, "Target").Equals(Parse("AccessoryTargets", target)) &&
                    Read<object>(slot, "Kind").Equals(Parse("AccessoryKind", kind)))
                {
                    return slot;
                }
            }
            Assert.Fail("Default mount not found: " + target + "/" + kind);
            return null;
        }

        private bool TrySetSlot(object account, string target, string hostId, string mountId,
            string resourceId, out string error)
        {
            object[] arguments = { account, _settings, Parse("AccessoryTargets", target), hostId, mountId, resourceId, null };
            bool success = (bool)FindType("AccessoryAccountAuthoring").GetMethod("TrySetSlot").Invoke(null, arguments);
            error = (string)arguments[6];
            return success;
        }

        private string GetSlotResource(object slot, IList bindings)
        {
            return (string)FindType("AccessoryAccountAuthoring").GetMethod("GetSlotDefinitionResourceId")
                .Invoke(null, new object[] { _settings, slot, bindings });
        }

        private static object CreateBinding(string bindingId, string target, string mountId, string resourceId)
        {
            object binding = Activator.CreateInstance(FindType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", bindingId);
            SetField(binding, "DefinitionResourceId", resourceId);
            SetField(binding, "Target", Parse("AccessoryTargets", target));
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

        private static IList GetEffectiveBindings(object service, string target, string hostId)
        {
            return (IList)Invoke(Read<object>(service, "Accessories"), "GetEffectiveBindings", Parse("AccessoryTargets", target), hostId);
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

        private static object Parse(string type, string value)
        {
            return Enum.Parse(FindType(type), value);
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
