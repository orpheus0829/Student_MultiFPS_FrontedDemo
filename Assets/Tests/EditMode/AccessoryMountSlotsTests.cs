using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AccessoryMountSlotsTests
    {
        private readonly List<ScriptableObject> _objects = new List<ScriptableObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (ScriptableObject asset in _objects)
            {
                UnityEngine.Object.DestroyImmediate(asset);
            }
            _objects.Clear();
        }

        [Test]
        public void SerializationBeforeLegacyLoad_DoesNotCommitDefaultsAndLoseLoadedPoses()
        {
            ScriptableObject settings = CreateSettings();
            SetPrivate(settings, "_slots", null);
            SetPrivate(settings, "_slotsMigrated", false);
            SetPrivate(settings, "_characterSuspended", null);
            SetPrivate(settings, "_characterWear", null);
            SetPrivate(settings, "_weaponSuspended", null);
            SetPrivate(settings, "_weaponWear", null);

            Invoke(settings, "OnBeforeSerialize");

            Assert.That(ReadPrivate<bool>(settings, "_slotsMigrated"), Is.False);
            Assert.That(ReadPrivate<object>(settings, "_slots"), Is.Null);
            string legacyJson = "{\"_characterSuspended\":{\"_bone\":0,\"_position\":{\"x\":0.18,\"y\":-0.08,\"z\":0.1},\"_socketScale\":{\"x\":1,\"y\":1,\"z\":1}}," +
                "\"_characterWear\":{\"_bone\":54,\"_position\":{\"x\":-0.09,\"y\":0.04,\"z\":0.11},\"_socketScale\":{\"x\":1,\"y\":1,\"z\":1}}," +
                "\"_weaponSuspended\":{\"_bone\":54,\"_position\":{\"x\":-0.3579812,\"y\":0.23347393,\"z\":-0.10656312},\"_socketScale\":{\"x\":1,\"y\":1,\"z\":1}}," +
                "\"_weaponWear\":{\"_bone\":54,\"_position\":{\"x\":0.51,\"y\":0,\"z\":-0.15},\"_socketScale\":{\"x\":1,\"y\":1,\"z\":1}}}";

            JsonUtility.FromJsonOverwrite(legacyJson, settings);

            Assert.That(GetSlots(settings).Count, Is.EqualTo(4));
            object character = GetPoint(settings, "Character", "Suspended");
            Assert.That(Read<HumanBodyBones>(character, "Bone"), Is.EqualTo(HumanBodyBones.Hips));
            AssertVector(Read<Vector3>(character, "Position"), new Vector3(0.18f, -0.08f, 0.1f));
            AssertVector(Read<Vector3>(GetPoint(settings, "Character", "Wear"), "Position"), new Vector3(-0.09f, 0.04f, 0.11f));
            AssertVector(Read<Vector3>(GetPoint(settings, "Weapon", "Suspended"), "Position"), new Vector3(-0.3579812f, 0.23347393f, -0.10656312f));
            AssertVector(Read<Vector3>(GetPoint(settings, "Weapon", "Wear"), "Position"), new Vector3(0.51f, 0f, -0.15f));
        }

        [Test]
        public void LegacyPoints_MigrateOnceWithStableIdsAndIndependentPoses()
        {
            ScriptableObject settings = CreateSettings();
            object legacy = CreatePoint(new Vector3(0.17f, -0.21f, 0.39f));
            Invoke(legacy, "SetBone", HumanBodyBones.LeftHand);
            Invoke(legacy, "SetSocketPose", new Vector3(1.4f, 0.7f, 1.2f), new Vector3(13f, 29f, -17f));
            SetPrivate(settings, "_slots", Activator.CreateInstance(typeof(List<>).MakeGenericType(FindType("AccessoryMountSlot"))));
            SetPrivate(settings, "_slotsMigrated", false);
            SetPrivate(settings, "_characterSuspended", legacy);

            Invoke(settings, "OnAfterDeserialize");

            IList slots = GetSlots(settings);
            Assert.That(slots.Count, Is.EqualTo(4));
            object migrated = Read<object>(slots[0], "Point");
            Assert.That(migrated, Is.Not.SameAs(legacy));
            Assert.That(Read<HumanBodyBones>(migrated, "Bone"), Is.EqualTo(HumanBodyBones.LeftHand));
            AssertVector(Read<Vector3>(migrated, "Position"), new Vector3(0.17f, -0.21f, 0.39f));
            AssertVector(Read<Vector3>(migrated, "SocketScale"), new Vector3(1.4f, 0.7f, 1.2f));
            AssertVector(Read<Vector3>(migrated, "CordExitEulerAngles"), new Vector3(13f, 29f, -17f));
            string id = Read<string>(slots[0], "Id");
            Invoke(legacy, "SetPose", Vector3.zero, Vector3.zero);
            Invoke(settings, "OnBeforeSerialize");
            Invoke(settings, "OnAfterDeserialize");
            Assert.That(GetSlots(settings).Count, Is.EqualTo(4));
            Assert.That(Read<string>(GetSlots(settings)[0], "Id"), Is.EqualTo(id));
            AssertVector(Read<Vector3>(migrated, "Position"), new Vector3(0.17f, -0.21f, 0.39f));
        }

        [Test]
        public void AddedPoints_HaveUniquePersistentIdsAndSupportMultiplePointsOfTheSameKind()
        {
            ScriptableObject settings = CreateSettings();
            object first = AddSlot(settings, "Character", "Wear", "左肩");
            object second = AddSlot(settings, "Character", "Wear", " 右肩 ");
            string firstId = Read<string>(first, "Id");
            string secondId = Read<string>(second, "Id");
            Assert.That(Guid.TryParseExact(firstId, "N", out _), Is.True);
            Assert.That(Guid.TryParseExact(secondId, "N", out _), Is.True);
            Assert.That(firstId, Is.Not.EqualTo(secondId));
            Assert.That(Read<string>(second, "DisplayName"), Is.EqualTo("右肩"));
            Invoke(Read<object>(second, "Point"), "SetPose", Vector3.one * 0.3f, Vector3.up * 15f);

            ScriptableObject restored = CreateSettings();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), restored);

            object saved = Invoke(restored, "FindSlot", secondId);
            Assert.That(saved, Is.Not.Null);
            Assert.That(GetSlots(restored).Count, Is.EqualTo(6));
            Assert.That(Read<string>(saved, "DisplayName"), Is.EqualTo("右肩"));
            AssertVector(Read<Vector3>(Read<object>(saved, "Point"), "Position"), Vector3.one * 0.3f);
            Assert.That(Invoke(restored, "FindSlot", firstId), Is.Not.Null);
        }

        [Test]
        public void RemovingEveryPoint_DoesNotRestoreDefaultsOnAccessOrReload()
        {
            ScriptableObject settings = CreateSettings();
            List<string> ids = new List<string>();
            foreach (object slot in GetSlots(settings))
            {
                ids.Add(Read<string>(slot, "Id"));
            }
            foreach (string id in ids)
            {
                Assert.That(Invoke(settings, "RemoveSlot", id), Is.True);
                Assert.That(Invoke(settings, "RemoveSlot", id), Is.False);
            }
            Assert.That(GetSlots(settings).Count, Is.Zero);
            Assert.That(GetPoint(settings, "Character", "Suspended"), Is.Null);
            Assert.That(GetPoint(settings, "Weapon", "Wear"), Is.Null);

            ScriptableObject restored = CreateSettings();
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), restored);

            Assert.That(GetSlots(restored).Count, Is.Zero);
            Assert.That(Invoke(restored, "FindSlot", ids[0]), Is.Null);
            AddSlot(restored, "Weapon", "Wear", "新位置");
            Assert.That(GetSlots(restored).Count, Is.EqualTo(1));
        }

        [TestCase("missing")]
        [TestCase("removed")]
        [TestCase("target")]
        [TestCase("kind")]
        [TestCase("invalid-point")]
        [TestCase("whitespace")]
        public void ExplicitMountId_NeverFallsBackToAnotherPoint(string invalid)
        {
            ScriptableObject settings = CreateSettings();
            object slot = AddSlot(settings, "Character", "Wear", "指定点");
            string id = Read<string>(slot, "Id");
            object target = Parse("AccessoryTargets", "Character");
            object kind = Parse("AccessoryKind", "Wear");
            switch (invalid)
            {
                case "missing": id = "unknown"; break;
                case "removed": Invoke(settings, "RemoveSlot", id); break;
                case "target": target = Parse("AccessoryTargets", "Weapon"); break;
                case "kind": kind = Parse("AccessoryKind", "Suspended"); break;
                case "invalid-point": SetPrivate(Read<object>(slot, "Point"), "_position", Vector3.one * float.NaN); break;
                case "whitespace": id = " "; break;
            }

            object point = ResolveMount(settings, id, target, kind);

            Assert.That(point, Is.Null);
        }

        [Test]
        public void ExplicitMountId_ReadsTheLatestSharedPointAndReturnsIndependentSnapshots()
        {
            ScriptableObject settings = CreateSettings();
            object slot = AddSlot(settings, "Weapon", "Wear", "侧面");
            object shared = Read<object>(slot, "Point");
            Invoke(shared, "SetPose", Vector3.one * 0.27f, Vector3.up * 19f);
            object point = ResolveMount(settings, Read<string>(slot, "Id"), Parse("AccessoryTargets", "Weapon"),
                Parse("AccessoryKind", "Wear"));

            AssertVector(Read<Vector3>(point, "Position"), Vector3.one * 0.27f);
            Assert.That(point, Is.Not.SameAs(shared));
            Invoke(shared, "SetPose", Vector3.zero, Vector3.zero);
            AssertVector(Read<Vector3>(point, "Position"), Vector3.one * 0.27f);
            object updated = ResolveMount(settings, Read<string>(slot, "Id"), Parse("AccessoryTargets", "Weapon"),
                Parse("AccessoryKind", "Wear"));
            AssertVector(Read<Vector3>(updated, "Position"), Vector3.zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void EquipmentWithoutMountId_UsesSharedDefaultRegardlessOfOldAccountPose(bool includeOldPose)
        {
            ScriptableObject settings = CreateSettings();
            object target = Parse("AccessoryTargets", "Character");
            object kind = Parse("AccessoryKind", "Suspended");
            string oldPose = includeOldPose
                ? ",\"Mount\":{\"_bone\":17,\"_position\":{\"x\":0.45,\"y\":0.45,\"z\":0.45},\"_socketScale\":{\"x\":2,\"y\":2,\"z\":2}}"
                : string.Empty;
            string json = "{\"BindingId\":\"saved-accessory\",\"DefinitionResourceId\":\"character.accessory.test\",\"Target\":1" + oldPose + "}";
            object equipment = JsonUtility.FromJson(json, FindType("AccessoryEquipmentData"));
            string mountId = (string)equipment.GetType().GetField("MountId").GetValue(equipment);
            object shared = GetPoint(settings, "Character", "Suspended");
            Invoke(shared, "SetPose", Vector3.one * 0.12f, Vector3.zero);

            object point = ResolveMount(settings, mountId, target, kind);

            Assert.That(mountId, Is.Null);
            AssertVector(Read<Vector3>(point, "Position"), Vector3.one * 0.12f);
            Assert.That(point, Is.Not.SameAs(shared));
            Assert.That(equipment.GetType().GetField("Mount"), Is.Null);
        }

        [Test]
        public void EquipmentWithoutMountId_DoesNotUseAnotherCategoryWhenDefaultWasRemoved()
        {
            ScriptableObject settings = CreateSettings();
            object slot = GetSlots(settings)[0];
            Assert.That(Read<object>(slot, "Target"), Is.EqualTo(Parse("AccessoryTargets", "Character")));
            Assert.That(Read<object>(slot, "Kind"), Is.EqualTo(Parse("AccessoryKind", "Suspended")));
            Invoke(settings, "RemoveSlot", Read<string>(slot, "Id"));

            object point = ResolveMount(settings, null, Parse("AccessoryTargets", "Character"),
                Parse("AccessoryKind", "Suspended"));

            Assert.That(point, Is.Null);
        }

        [TestCase(0, 0)]
        [TestCase(3, 0)]
        [TestCase(1, -1)]
        [TestCase(2, 2)]
        public void AddSlot_RejectsInvalidTargetAndKind(int target, int kind)
        {
            ScriptableObject settings = CreateSettings();
            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(delegate
            {
                Invoke(settings, "AddSlot", Enum.ToObject(FindType("AccessoryTargets"), target),
                    Enum.ToObject(FindType("AccessoryKind"), kind), "安装点");
            });
            Assert.That(exception.InnerException, Is.TypeOf<ArgumentOutOfRangeException>());
        }

        private ScriptableObject CreateSettings()
        {
            ScriptableObject settings = ScriptableObject.CreateInstance(FindType("AccessoryMountSettingsSO"));
            _objects.Add(settings);
            return settings;
        }

        private static object AddSlot(object settings, string target, string kind, string displayName)
        {
            return Invoke(settings, "AddSlot", Parse("AccessoryTargets", target), Parse("AccessoryKind", kind), displayName);
        }

        private static object GetPoint(object settings, string target, string kind)
        {
            return Invoke(settings, "GetPoint", Parse("AccessoryTargets", target), Parse("AccessoryKind", kind));
        }

        private static object CreatePoint(Vector3 position)
        {
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", position, new Vector3(5f, 13f, -21f));
            return point;
        }

        private static object ResolveMount(object settings, string id, object target, object kind)
        {
            return FindType("AccessoryDisplayCtrl").GetMethod("ResolveMount", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { settings, id, target, kind });
        }

        private static IList GetSlots(object settings)
        {
            return (IList)Read<object>(settings, "Slots");
        }

        private static object Parse(string type, string value)
        {
            return Enum.Parse(FindType(type), value);
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static void SetPrivate(object target, string field, object value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static T ReadPrivate<T>(object target, string field)
        {
            return (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method).Invoke(target, arguments);
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.00001f));
        }

        private static Type FindType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }
    }
}
