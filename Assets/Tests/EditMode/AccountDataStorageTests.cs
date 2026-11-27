using System;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AccountDataStorageTests
    {
        private string _directory;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(),
                "GunDemoAccountDataTests", Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void LocalStorageKeepsAccountsSeparateAndPreservesPreviousVersion()
        {
            Type storageType = GetRuntimeType("LocalAccountDataStorage");
            object storage = Activator.CreateInstance(storageType, _directory);
            Assert.That(TryRead(storageType, storage, "offline.local", out string missing), Is.True);
            Assert.That(missing, Is.Null);

            Assert.That(TryWrite(storageType, storage, "offline.local", "first"), Is.True);
            Assert.That(TryWrite(storageType, storage, "friend.local", "other"), Is.True);
            Assert.That(TryWrite(storageType, storage, "offline.local", "second"), Is.True);
            Assert.That(TryRead(storageType, storage, "offline.local", out string current), Is.True);
            Assert.That(current, Is.EqualTo("second"));
            Assert.That(TryRead(storageType, storage, "friend.local", out string other), Is.True);
            Assert.That(other, Is.EqualTo("other"));
            Assert.That(Directory.GetFiles(_directory, "*.bak").Length, Is.EqualTo(1));
        }

        [Test]
        public void AccountDocumentSeparatesIdentityPreferencesAndRangeLayout()
        {
            Type documentType = GetRuntimeType("AccountDataDocument");
            object source = Activator.CreateInstance(documentType);
            SetField(source, "AccountId", "offline.local");
            object identity = GetField(source, "Identity");
            SetField(identity, "Nickname", "测试玩家");
            SetField(identity, "LastModelId", "character.ellen");
            object preferences = GetField(source, "Preferences");
            SetField(preferences, "Volumes", new[] { 0.5f, 0.3f });
            object range = GetField(source, "ShootingRange");
            SetField(range, "HasSavedLayout", true);

            object loaded = JsonUtility.FromJson(JsonUtility.ToJson(source), documentType);
            object loadedIdentity = GetField(loaded, "Identity");
            Assert.That(GetField(loadedIdentity, "Nickname"), Is.EqualTo("测试玩家"));
            Assert.That(GetField(loadedIdentity, "LastModelId"),
                Is.EqualTo("character.ellen"));
            object loadedPreferences = GetField(loaded, "Preferences");
            Assert.That(((float[])GetField(loadedPreferences, "Volumes"))[0],
                Is.EqualTo(0.5f));
            Assert.That(GetField(GetField(loaded, "ShootingRange"), "HasSavedLayout"),
                Is.EqualTo(true));
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null);
            return type;
        }

        private static object GetField(object owner, string fieldName)
        {
            return owner.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public).GetValue(owner);
        }

        private static void SetField(object owner, string fieldName, object value)
        {
            owner.GetType().GetField(fieldName,
                BindingFlags.Instance | BindingFlags.Public).SetValue(owner, value);
        }

        private static bool TryWrite(Type type, object storage, string accountId, string json)
        {
            return (bool)type.GetMethod("TryWrite").Invoke(storage,
                new object[] { accountId, json });
        }

        private static bool TryRead(Type type, object storage, string accountId,
            out string json)
        {
            object[] arguments = { accountId, null };
            bool success = (bool)type.GetMethod("TryRead").Invoke(storage, arguments);
            json = arguments[1] as string;
            return success;
        }
    }
}
