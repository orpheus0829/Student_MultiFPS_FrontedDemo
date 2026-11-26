using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class MatchHistoryServiceTests
    {
        private string _directory;
        private object _service;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(
                Path.GetTempPath(),
                "GunDemoMatchHistoryTests-" + Guid.NewGuid().ToString("N"));
            _service = Activator.CreateInstance(GetRuntimeType("MatchHistoryService"),
                _directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }

        [Test]
        public void RecordsAreIsolatedByAccountAndOldestArePruned()
        {
            Assert.That(AddRecord(_service, "account.a", MakeRecord("first"), 2), Is.True);
            Assert.That(AddRecord(_service, "account.a", MakeRecord("second"), 2), Is.True);
            Assert.That(AddRecord(_service, "account.a", MakeRecord("third"), 2), Is.True);
            Assert.That(AddRecord(_service, "account.b", MakeRecord("other"), 2), Is.True);

            object reloaded = Activator.CreateInstance(GetRuntimeType("MatchHistoryService"),
                _directory);
            IList accountA = GetRecords(reloaded, "account.a", 2);
            IList accountB = GetRecords(reloaded, "account.b", 2);
            Assert.That(accountA.Count, Is.EqualTo(2));
            Assert.That(GetMatchId(accountA[0]), Is.EqualTo("third"));
            Assert.That(GetMatchId(accountA[1]), Is.EqualTo("second"));
            Assert.That(accountB.Count, Is.EqualTo(1));
            Assert.That(GetMatchId(accountB[0]), Is.EqualTo("other"));

            Assert.That(GetRecords(reloaded, "account.a", 1).Count, Is.EqualTo(1));
            object loadedAgain = Activator.CreateInstance(
                GetRuntimeType("MatchHistoryService"), _directory);
            IList remaining = GetRecords(loadedAgain, "account.a", 2);
            Assert.That(remaining.Count, Is.EqualTo(1));
            Assert.That(GetMatchId(remaining[0]), Is.EqualTo("third"));
        }

        [Test]
        public void SameMatchIsNotWrittenTwice()
        {
            object record = MakeRecord("same-match");
            Assert.That(AddRecord(_service, "account.a", record, 3), Is.True);
            Assert.That(AddRecord(_service, "account.a", record, 3), Is.True);
            Assert.That(GetRecords(_service, "account.a", 3).Count, Is.EqualTo(1));
        }

        private static object MakeRecord(string id)
        {
            return JsonUtility.FromJson("{\"_matchId\":\"" + id + "\"}",
                GetRuntimeType("MatchHistoryRecord"));
        }

        private static bool AddRecord(object service, string accountId,
            object record, int maximumCount)
        {
            return (bool)service.GetType().GetMethod("AddRecord").Invoke(
                service, new[] { accountId, record, (object)maximumCount });
        }

        private static IList GetRecords(object service, string accountId,
            int maximumCount)
        {
            return (IList)service.GetType().GetMethod("GetRecords").Invoke(
                service, new object[] { accountId, maximumCount });
        }

        private static string GetMatchId(object record)
        {
            return (string)record.GetType().GetProperty("MatchId").GetValue(record);
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }
    }
}
