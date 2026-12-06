using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class AccountAccessoryDataTests
    {
        private string _directory;
        private string _storageDirectory;
        private Type _serviceType;
        private FieldInfo _storageField;
        private object _previousStorage;
        private object _storage;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoAccountAccessoryTests", Guid.NewGuid().ToString("N"));
            _storageDirectory = Path.Combine(_directory, "storage");
            _serviceType = FindType("AccountDataService");
            _storageField = _serviceType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            _previousStorage = _storageField.GetValue(null);
            _storage = Activator.CreateInstance(FindType("LocalAccountDataStorage"), _storageDirectory);
            _storageField.SetValue(null, _storage);
        }

        [TearDown]
        public void TearDown()
        {
            if (_storageField != null)
            {
                _storageField.SetValue(null, _previousStorage);
            }
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Test]
        public void MultipleBindings_PersistAcrossReloadAndStayIsolatedBetweenAccounts()
        {
            object first = CreateService("accessory.first");
            IList bindings = CreateBindings(
                CreateBinding(" chest ", "Character", "hand-slot"),
                CreateBinding("shoulder", "Character", "shoulder-slot"),
                CreateBinding("weapon", "Weapon", null));

            Assert.That(SetBindings(first, bindings), Is.True);
            Assert.That(Read<int>(first, "AccessoryRevision"), Is.EqualTo(1));
            object reloaded = CreateService("accessory.first");
            IList saved = GetBindings(reloaded);
            Assert.That(saved.Count, Is.EqualTo(3));
            Assert.That(Field(saved[0], "BindingId"), Is.EqualTo("chest"));
            Assert.That(Field(saved[0], "MountId"), Is.EqualTo("hand-slot"));
            Assert.That(Field(saved[1], "MountId"), Is.EqualTo("shoulder-slot"));
            Assert.That(Field(saved[2], "MountId"), Is.Null.Or.Empty);

            object second = CreateService("accessory.second");
            Assert.That(GetBindings(second).Count, Is.Zero);
            Assert.That(SetBindings(second, CreateBindings(CreateBinding("other", "Weapon", "weapon-slot"))), Is.True);
            Assert.That(GetBindings(CreateService("accessory.first")).Count, Is.EqualTo(3));
            Assert.That(GetBindings(CreateService("accessory.second")).Count, Is.EqualTo(1));
            Assert.That(Read<int>(first, "AccessoryRevision"), Is.EqualTo(1));
        }

        [Test]
        public void SubmittedAndReturnedSnapshots_CannotMutateEquippedSelections()
        {
            object service = CreateService("accessory.snapshot");
            object entry = CreateBinding("body", "Character", "hand-slot");
            IList bindings = CreateBindings(entry, CreateBinding("default", "Weapon", null));
            Assert.That(SetBindings(service, bindings), Is.True);

            SetField(entry, "DefinitionResourceId", "changed.external");
            SetField(entry, "MountId", "changed-input");
            bindings.Clear();
            IList snapshot = GetBindings(service);
            Assert.That(snapshot.Count, Is.EqualTo(2));
            Assert.That(Field(snapshot[0], "DefinitionResourceId"), Is.EqualTo("character.accessory.medallion.data"));
            Assert.That(Field(snapshot[0], "MountId"), Is.EqualTo("hand-slot"));
            SetField(snapshot[0], "MountId", "changed-snapshot");
            SetField(snapshot[0], "BindingId", "changed.snapshot");
            snapshot.Clear();

            IList current = GetBindings(service);
            Assert.That(current.Count, Is.EqualTo(2));
            Assert.That(Field(current[0], "BindingId"), Is.EqualTo("body"));
            Assert.That(Field(current[0], "MountId"), Is.EqualTo("hand-slot"));
            Assert.That(Invoke(service, "SetNickname", "挂件测试"), Is.True);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[1], "MountId"), Is.Null);
            Assert.That(Field(GetBindings(CreateService("accessory.snapshot"))[1], "MountId"), Is.Null.Or.Empty);
        }

        [Test]
        public void FailedWrite_RetainsPreviousBindingsRevisionAndSavedDocument()
        {
            object service = CreateService("accessory.rollback");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("saved", "Character", "hand-slot"))), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string previousJson = File.ReadAllText(file);
            string preservedDirectory = Path.Combine(_directory, "preserved");
            Directory.Move(_storageDirectory, preservedDirectory);
            File.WriteAllText(_storageDirectory, "阻止创建目录");

            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
            bool success = SetBindings(service, CreateBindings(CreateBinding("failed", "Weapon", "weapon-slot")));

            Assert.That(success, Is.False);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("saved"));
            Assert.That(File.ReadAllText(Path.Combine(preservedDirectory, Path.GetFileName(file))), Is.EqualTo(previousJson));
        }

        [Test]
        public void OldVersionOneDocumentWithoutAccessories_LoadsAndPreservesExistingData()
        {
            string json = "{\"Version\":1,\"AccountId\":\"accessory.legacy\",\"Identity\":{\"Nickname\":\"旧账户\",\"LastModelId\":\"character.ellen\"}}";
            Assert.That(Invoke(_storage, "TryWrite", "accessory.legacy", json), Is.True);

            object service = CreateService("accessory.legacy");

            Assert.That(Read<bool>(service, "CanSave"), Is.True);
            Assert.That(GetBindings(service).Count, Is.Zero);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.Zero);
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("new", "Character", null))), Is.True);
            object reloaded = CreateService("accessory.legacy");
            Assert.That(Read<string>(reloaded, "Nickname"), Is.EqualTo("旧账户"));
            Assert.That(Read<string>(reloaded, "LastModelId"), Is.EqualTo("character.ellen"));
            Assert.That(Field(GetBindings(reloaded)[0], "MountId"), Is.Null.Or.Empty);
        }

        [TestCase("null-list")]
        [TestCase("null-binding")]
        [TestCase("empty-id")]
        [TestCase("duplicate-id")]
        [TestCase("empty-resource")]
        [TestCase("target-none")]
        [TestCase("target-both")]
        [TestCase("target-invalid")]
        public void InvalidBindings_AreRejectedWithoutChangingAccountOrDisk(string invalid)
        {
            object service = CreateService("accessory.invalid");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("saved", "Character", null))), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string previousJson = File.ReadAllText(file);
            object binding = CreateBinding("candidate", "Character", "hand-slot");
            IList bindings = CreateBindings(binding);
            switch (invalid)
            {
                case "null-list": bindings = null; break;
                case "null-binding": bindings.Add(null); break;
                case "empty-id": SetField(binding, "BindingId", " "); break;
                case "duplicate-id": bindings.Add(CreateBinding(" candidate ", "Weapon", null)); break;
                case "empty-resource": SetField(binding, "DefinitionResourceId", " "); break;
                case "target-none": SetField(binding, "Target", Enum.ToObject(FindType("AccessoryTargets"), 0)); break;
                case "target-both": SetField(binding, "Target", Enum.ToObject(FindType("AccessoryTargets"), 3)); break;
                case "target-invalid": SetField(binding, "Target", Enum.ToObject(FindType("AccessoryTargets"), 17)); break;
            }

            Assert.That(SetBindings(service, bindings), Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("saved"));
            Assert.That(File.ReadAllText(file), Is.EqualTo(previousJson));
        }

        [TestCase("Character", "hand-slot")]
        [TestCase("Weapon", "weapon-slot")]
        [TestCase("Character", null)]
        public void LegacyAccountMountOverrides_AreIgnoredAndExcludedFromAllLaterSaves(string target, string mountId)
        {
            object binding = CreateBinding("legacy", target, mountId);
            string bindingJson = JsonUtility.ToJson(binding);
            bindingJson = bindingJson.Substring(0, bindingJson.Length - 1) +
                ",\"Mount\":{\"_bone\":10,\"_position\":{\"x\":99,\"y\":88,\"z\":77}," +
                "\"_socketScale\":{\"x\":200,\"y\":200,\"z\":200}},\"_usesDefaultMount\":false}";
            string json = "{\"Version\":1,\"AccountId\":\"accessory.legacy-mount\",\"Accessories\":{\"Bindings\":[" +
                bindingJson + "]}}";
            Assert.That(Invoke(_storage, "TryWrite", "accessory.legacy-mount", json), Is.True);

            object service = CreateService("accessory.legacy-mount");

            Assert.That(GetBindings(service).Count, Is.EqualTo(1));
            Assert.That(Field(GetBindings(service)[0], "MountId") ?? string.Empty, Is.EqualTo(mountId ?? string.Empty));
            string snapshot = JsonUtility.ToJson(Read<object>(service, "Accessories"));
            Assert.That(snapshot, Does.Not.Contain("\"Mount\""));
            Assert.That(snapshot, Does.Not.Contain("_usesDefaultMount"));
            Assert.That(Invoke(service, "SetNickname", "迁移测试"), Is.True);
            string saved = File.ReadAllText(Directory.GetFiles(_storageDirectory, "*.json")[0]);
            Assert.That(saved, Does.Not.Contain("\"Mount\""));
            Assert.That(saved, Does.Not.Contain("_position"));
            Assert.That(saved, Does.Not.Contain("_socketScale"));
            Assert.That(Field(GetBindings(CreateService("accessory.legacy-mount"))[0], "MountId") ?? string.Empty,
                Is.EqualTo(mountId ?? string.Empty));
        }

        [Test]
        public void EmptyBindings_RemoveAllEquipmentAndPersistTheRemoval()
        {
            object service = CreateService("accessory.clear");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("saved", "Character", "hand-slot"))), Is.True);

            Assert.That(SetBindings(service, CreateBindings()), Is.True);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(2));
            Assert.That(GetBindings(CreateService("accessory.clear")).Count, Is.Zero);
        }

        [Test]
        public void MountId_IsNormalizedPersistedAndClonedWithoutAnyPositionData()
        {
            object service = CreateService("accessory.slot");
            object binding = CreateBinding("body", "Character", null);
            SetField(binding, "MountId", "  fixed-slot  ");

            Assert.That(SetBindings(service, CreateBindings(binding)), Is.True);

            SetField(binding, "MountId", "changed-input");
            IList saved = GetBindings(CreateService("accessory.slot"));
            Assert.That(Field(saved[0], "MountId"), Is.EqualTo("fixed-slot"));
            Assert.That(JsonUtility.ToJson(saved[0]), Does.Not.Contain("\"Mount\""));
            SetField(saved[0], "MountId", "changed-output");
            Assert.That(Field(GetBindings(service)[0], "MountId"), Is.EqualTo("fixed-slot"));
        }

        [Test]
        public void HostSelectionsAndExplicitEmptyOverridesPersistWhileUnconfiguredHostsKeepLegacyEquipment()
        {
            object service = CreateService("accessory.hosts");
            Assert.That(SetBindings(service, CreateBindings(
                CreateBinding("legacy-body", "Character", "hand-slot"),
                CreateBinding("legacy-weapon", "Weapon", "weapon-slot"))), Is.True);
            Assert.That(SetHostBindings(service, "Character", " character.anbi ",
                CreateBinding("anbi-guitar", "Character", "hand-slot")), Is.True);
            Assert.That(SetHostBindings(service, "Character", "character.belle"), Is.True);
            Assert.That(SetHostBindings(service, "Weapon", "ak",
                CreateBinding("ak-headset", "Weapon", "weapon-slot")), Is.True);
            Assert.That(SetHostBindings(service, "Weapon", "pdw90"), Is.True);

            object reloaded = CreateService("accessory.hosts");

            Assert.That(GetEffectiveBindings(reloaded, "Character", "character.anbi").Count, Is.EqualTo(1));
            Assert.That(Field(GetEffectiveBindings(reloaded, "Character", "character.anbi")[0], "BindingId"), Is.EqualTo("anbi-guitar"));
            Assert.That(GetEffectiveBindings(reloaded, "Character", "character.belle").Count, Is.Zero);
            Assert.That(Field(GetEffectiveBindings(reloaded, "Character", "character.ellen")[0], "BindingId"), Is.EqualTo("legacy-body"));
            Assert.That(Field(GetEffectiveBindings(reloaded, "Weapon", "ak")[0], "BindingId"), Is.EqualTo("ak-headset"));
            Assert.That(GetEffectiveBindings(reloaded, "Weapon", "pdw90").Count, Is.Zero);
            Assert.That(Field(GetEffectiveBindings(reloaded, "Weapon", "mp5")[0], "BindingId"), Is.EqualTo("legacy-weapon"));
            Assert.That(GetHosts(reloaded).Count, Is.EqualTo(4));
            Assert.That(GetHosts(CreateService("accessory.unrelated")).Count, Is.Zero);
            Assert.That(JsonUtility.ToJson(Read<object>(reloaded, "Accessories")), Does.Not.Contain("_position"));
        }

        [Test]
        public void ChangingLegacyEquipmentPreservesHostOverridesAndResettingAHostRestoresInheritance()
        {
            object service = CreateService("accessory.inheritance");
            Assert.That(SetHostBindings(service, "Character", "character.anbi"), Is.True);
            Assert.That(SetHostBindings(service, "Weapon", "ak", CreateBinding("ak", "Weapon", "gun-slot")), Is.True);

            Assert.That(SetBindings(service, CreateBindings(CreateBinding("shared", "Character", "body-slot"))), Is.True);

            Assert.That(GetEffectiveBindings(service, "Character", "character.anbi").Count, Is.Zero);
            Assert.That(GetEffectiveBindings(service, "Weapon", "ak").Count, Is.EqualTo(1));
            Assert.That(GetHosts(service).Count, Is.EqualTo(2));
            Assert.That(Invoke(service, "ResetAccessoryHostBindings", ParseTarget("Character"), "character.anbi"), Is.True);
            Assert.That(Field(GetEffectiveBindings(service, "Character", "character.anbi")[0], "BindingId"), Is.EqualTo("shared"));
            Assert.That(GetHosts(CreateService("accessory.inheritance")).Count, Is.EqualTo(1));
        }

        [Test]
        public void HostSelectionInputsSnapshotsAndEffectiveQueriesCannotMutateSavedEquipment()
        {
            object service = CreateService("accessory.host-snapshots");
            object binding = CreateBinding("saved", "Character", "body-slot");
            IList inputs = CreateBindings(binding);
            Assert.That(Invoke(service, "SetAccessoryHostBindings", ParseTarget("Character"), "character.anbi", inputs), Is.True);
            SetField(binding, "DefinitionResourceId", "changed.input");
            inputs.Clear();
            object snapshot = Read<object>(service, "Accessories");
            IList effective = (IList)Invoke(snapshot, "GetEffectiveBindings", ParseTarget("Character"), "character.anbi");
            SetField(effective[0], "MountId", "changed.query");
            effective.Clear();
            IList hosts = (IList)Field(snapshot, "Hosts");
            SetField(((IList)Field(hosts[0], "Bindings"))[0], "DefinitionResourceId", "changed.snapshot");
            hosts.Clear();

            IList current = GetEffectiveBindings(service, "Character", "character.anbi");

            Assert.That(current.Count, Is.EqualTo(1));
            Assert.That(Field(current[0], "DefinitionResourceId"), Is.EqualTo("character.accessory.medallion.data"));
            Assert.That(Field(current[0], "MountId"), Is.EqualTo("body-slot"));
            Assert.That(GetHosts(CreateService("accessory.host-snapshots")).Count, Is.EqualTo(1));
        }

        [TestCase("empty-host")]
        [TestCase("combined-target")]
        [TestCase("wrong-binding-target")]
        [TestCase("null-list")]
        [TestCase("null-binding")]
        [TestCase("duplicate-binding")]
        public void InvalidHostEquipmentCannotChangeAccountRevisionOrDocument(string invalid)
        {
            object service = CreateService("accessory.invalid-host");
            Assert.That(SetHostBindings(service, "Weapon", "ak", CreateBinding("saved", "Weapon", "slot")), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string expected = File.ReadAllText(file);
            string hostId = "character.anbi";
            object target = ParseTarget("Character");
            IList bindings = CreateBindings(CreateBinding("candidate", "Character", "slot"));
            switch (invalid)
            {
                case "empty-host": hostId = "  "; break;
                case "combined-target": target = ParseTarget("Both"); break;
                case "wrong-binding-target": SetField(bindings[0], "Target", ParseTarget("Weapon")); break;
                case "null-list": bindings = null; break;
                case "null-binding": bindings.Add(null); break;
                case "duplicate-binding": bindings.Add(CreateBinding("candidate", "Character", "other-slot")); break;
            }

            Assert.That(Invoke(service, "SetAccessoryHostBindings", target, hostId, bindings), Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(1));
            Assert.That(GetHosts(service).Count, Is.EqualTo(1));
            Assert.That(File.ReadAllText(file), Is.EqualTo(expected));
        }

        [Test]
        public void DuplicateHostKeysAreRejectedButCharacterAndWeaponMayShareTheSameHostId()
        {
            object data = Activator.CreateInstance(FindType("AccountAccessoryData"));
            IList hosts = (IList)Field(data, "Hosts");
            hosts.Add(CreateHost("Character", "shared-id"));
            hosts.Add(CreateHost("Weapon", "shared-id"));
            Assert.That(TryCreateEquipment(data), Is.True);
            hosts.Add(CreateHost("Character", " shared-id "));
            Assert.That(TryCreateEquipment(data), Is.False);
        }

        [Test]
        public void ClearingAccessoriesRemovesGenericAndAllHostOverridesWithoutChangingOtherAccountData()
        {
            object service = CreateService("accessory.clear-partition");
            Assert.That(Invoke(service, "SetNickname", "保留昵称"), Is.True);
            Assert.That(Invoke(service, "SetLastModelId", "character.anbi"), Is.True);
            object loadout = FindType("PlayerLoadoutProfile").GetMethod("CreateDefault").Invoke(null, null);
            Assert.That(Invoke(service, "SetLoadout", loadout, true), Is.True);
            string expectedLoadout = JsonUtility.ToJson(Read<object>(service, "Loadout"));
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", "Character", "slot"))), Is.True);
            Assert.That(SetHostBindings(service, "Character", "character.anbi", CreateBinding("anbi", "Character", "slot")), Is.True);
            Assert.That(SetHostBindings(service, "Weapon", "ak"), Is.True);
            object other = CreateService("accessory.other");
            Assert.That(SetHostBindings(other, "Weapon", "ak", CreateBinding("other", "Weapon", "slot")), Is.True);
            int revision = Read<int>(service, "AccessoryRevision");

            Assert.That(Invoke(service, "ClearAccessories"), Is.True);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(revision + 1));
            object reloaded = CreateService("accessory.clear-partition");
            Assert.That(GetBindings(reloaded).Count, Is.Zero);
            Assert.That(GetHosts(reloaded).Count, Is.Zero);
            Assert.That(Read<string>(reloaded, "Nickname"), Is.EqualTo("保留昵称"));
            Assert.That(Read<string>(reloaded, "LastModelId"), Is.EqualTo("character.anbi"));
            Assert.That(JsonUtility.ToJson(Read<object>(reloaded, "Loadout")), Is.EqualTo(expectedLoadout));
            Assert.That(GetHosts(CreateService("accessory.other")).Count, Is.EqualTo(1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedHostSaveOrClearLeavesAllEquipmentAndRevisionUntouched(bool clear)
        {
            object service = CreateService("accessory.host-rollback");
            Assert.That(SetBindings(service, CreateBindings(CreateBinding("legacy", "Weapon", "slot"))), Is.True);
            Assert.That(SetHostBindings(service, "Character", "character.anbi", CreateBinding("saved", "Character", "slot")), Is.True);
            string file = Directory.GetFiles(_storageDirectory, "*.json")[0];
            string previousJson = File.ReadAllText(file);
            string preservedDirectory = Path.Combine(_directory, "preserved");
            Directory.Move(_storageDirectory, preservedDirectory);
            File.WriteAllText(_storageDirectory, "阻止创建目录");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));

            bool result = clear ? (bool)Invoke(service, "ClearAccessories") : SetHostBindings(service, "Character", "character.anbi");
            Assert.That(result, Is.False);

            Assert.That(Read<int>(service, "AccessoryRevision"), Is.EqualTo(2));
            Assert.That(Field(GetEffectiveBindings(service, "Character", "character.anbi")[0], "BindingId"), Is.EqualTo("saved"));
            Assert.That(Field(GetBindings(service)[0], "BindingId"), Is.EqualTo("legacy"));
            Assert.That(File.ReadAllText(Path.Combine(preservedDirectory, Path.GetFileName(file))), Is.EqualTo(previousJson));
        }

        [Test]
        public void WhitespaceMountId_IsRejectedWithoutChangingEquipment()
        {
            object service = CreateService("accessory.whitespace-slot");
            object binding = CreateBinding("body", "Character", null);
            SetField(binding, "MountId", "   ");

            Assert.That(SetBindings(service, CreateBindings(binding)), Is.False);

            Assert.That(GetBindings(service).Count, Is.Zero);
            Assert.That(Read<int>(service, "AccessoryRevision"), Is.Zero);
        }

        private object CreateService(string accountId)
        {
            return Activator.CreateInstance(_serviceType, BindingFlags.Instance | BindingFlags.NonPublic,
                null, new object[] { accountId }, null);
        }

        private static object CreateBinding(string bindingId, string target, string mountId)
        {
            object binding = Activator.CreateInstance(FindType("AccessoryEquipmentData"));
            SetField(binding, "BindingId", bindingId);
            SetField(binding, "DefinitionResourceId", "character.accessory.medallion.data");
            SetField(binding, "Target", Enum.Parse(FindType("AccessoryTargets"), target));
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

        private static IList GetBindings(object service)
        {
            return (IList)Field(Read<object>(service, "Accessories"), "Bindings");
        }

        private static IList GetHosts(object service)
        {
            return (IList)Field(Read<object>(service, "Accessories"), "Hosts");
        }

        private static IList GetEffectiveBindings(object service, string target, string hostId)
        {
            return (IList)Invoke(Read<object>(service, "Accessories"), "GetEffectiveBindings", ParseTarget(target), hostId);
        }

        private static bool SetHostBindings(object service, string target, string hostId, params object[] bindings)
        {
            return (bool)Invoke(service, "SetAccessoryHostBindings", ParseTarget(target), hostId, CreateBindings(bindings));
        }

        private static object CreateHost(string target, string hostId)
        {
            object host = Activator.CreateInstance(FindType("AccessoryHostEquipmentData"));
            SetField(host, "Target", ParseTarget(target));
            SetField(host, "HostId", hostId);
            return host;
        }

        private static bool TryCreateEquipment(object source)
        {
            return (bool)FindType("AccountAccessoryData").GetMethod("TryCreateEquipment").Invoke(null, new object[] { source, null });
        }

        private static object ParseTarget(string target)
        {
            return Enum.Parse(FindType("AccessoryTargets"), target);
        }

        private static bool SetBindings(object service, IList bindings)
        {
            return (bool)Invoke(service, "SetAccessoryBindings", bindings);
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
            return target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public).Invoke(target, arguments);
        }

        private static Type FindType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Missing type: " + name);
            return type;
        }
    }
}
