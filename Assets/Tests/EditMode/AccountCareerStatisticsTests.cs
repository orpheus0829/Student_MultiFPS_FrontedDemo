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
    public sealed class AccountCareerStatisticsTests
    {
        private string _directory;
        private string _storageDirectory;
        private object _account;
        private object _previousStorage;
        private FieldInfo _storageField;
        private string _accountId;

        [SetUp]
        public void SetUp()
        {
            _directory = Path.Combine(Path.GetTempPath(), "GunDemoCareerTests", Guid.NewGuid().ToString("N"));
            _storageDirectory = Path.Combine(_directory, "storage");
            Type accountType = RuntimeType("AccountDataService");
            _storageField = accountType.GetField("_storage", BindingFlags.Static | BindingFlags.NonPublic);
            _previousStorage = _storageField.GetValue(null);
            _storageField.SetValue(null, Activator.CreateInstance(RuntimeType("LocalAccountDataStorage"), _storageDirectory));
            _accountId = "career.test." + Guid.NewGuid().ToString("N");
            _account = ReloadAccount();
        }

        [TearDown]
        public void TearDown()
        {
            _storageField?.SetValue(null, _previousStorage);
            if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
        }

        [Test]
        public void SettledMatchesAccumulateOnceAndSurviveHistoryTrimmingAndReload()
        {
            object first = Record("career.one", true, true, 12, 3, 5, 4, 6, 0);
            object second = Record("career.two", false, true, 5, 5, 2, 1, 2, 1);
            Assert.That(Save(first), Is.True);
            Assert.That(Save(second), Is.True);
            Assert.That(((IList)Property(_account, "MatchHistory")).Count, Is.EqualTo(1));
            Assert.That(Save(first), Is.True);
            object statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "TotalMatches"), Is.EqualTo(2));
            Assert.That(Property(statistics, "Wins"), Is.EqualTo(1));
            Assert.That(Property(statistics, "Losses"), Is.EqualTo(1));
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(17));
            Assert.That(Property(statistics, "Deaths"), Is.EqualTo(8));
            Assert.That(Property(statistics, "Assists"), Is.EqualTo(7));
            Assert.That(Property(statistics, "HeadshotKills"), Is.EqualTo(5));
            Assert.That(Property(statistics, "HighlightCount"), Is.EqualTo(1));
            Assert.That(Property(statistics, "BestKillStreak"), Is.EqualTo(6));
            Assert.That(Property(statistics, "BestMatchKills"), Is.EqualTo(12));
            Assert.That((float)Property(statistics, "WinRate"), Is.EqualTo(.5f));
            Assert.That((float)Property(statistics, "HeadshotRate"), Is.EqualTo(5f / 17f).Within(.0001f));
            Assert.That((float)Property(statistics, "KillDeathRatio"), Is.EqualTo(17f / 8f));
            Assert.That((float)Property(statistics, "KillDeathAssistRatio"), Is.EqualTo(3f));
            Assert.That((float)Property(statistics, "AverageKills"), Is.EqualTo(8.5f));
            statistics.GetType().GetField("_kills", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(statistics, 999);
            Assert.That(Property(Property(_account, "CareerStatistics"), "Kills"), Is.EqualTo(17));
            object reloaded = Property(ReloadAccount(), "CareerStatistics");
            Assert.That(Property(reloaded, "TotalMatches"), Is.EqualTo(2));
            Assert.That(Property(reloaded, "Kills"), Is.EqualTo(17));
        }

        [Test]
        public void FailedSaveDoesNotAdvanceCareerOrHistory()
        {
            Assert.That(Save(Record("career.saved", true, true, 8, 2, 1, 3, 5, 0)), Is.True);
            Directory.Move(_storageDirectory, Path.Combine(_directory, "backup"));
            File.WriteAllText(_storageDirectory, "阻止创建存储目录");
            LogAssert.Expect(LogType.Error, new Regex("保存账户数据失败"));
            Assert.That(Save(Record("career.failed", false, true, 99, 1, 0, 20, 20, 0)), Is.False);
            object statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "TotalMatches"), Is.EqualTo(1));
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(8));
            Assert.That(((IList)Property(_account, "MatchHistory")).Count, Is.EqualTo(1));
        }

        [Test]
        public void LegacyMigrationDoesNotInventHeadshotsAndRetainedHistoryCannotEraseCareer()
        {
            IList records = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(RuntimeType("MatchHistoryRecord")));
            records.Add(Record("career.legacy", true, false, 20, 10, 3, 0, 0, -1));
            Assert.That(_account.GetType().GetMethod("SetMatchHistory").Invoke(_account, new[] { records }), Is.True);
            object statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(20));
            Assert.That(Property(statistics, "HasDetailedStatistics"), Is.False);
            Assert.That(Property(statistics, "IncludesLegacyMatches"), Is.True);
            records.Clear();
            Assert.That(_account.GetType().GetMethod("SetMatchHistory").Invoke(_account, new[] { records }), Is.True);
            Assert.That(Save(Record("career.current", true, true, 10, 2, 4, 4, 5, 0)), Is.True);
            statistics = Property(_account, "CareerStatistics");
            Assert.That(Property(statistics, "TotalMatches"), Is.EqualTo(2));
            Assert.That(Property(statistics, "Kills"), Is.EqualTo(30));
            Assert.That(Property(statistics, "LongestWinStreak"), Is.EqualTo(2));
            Assert.That((float)Property(statistics, "HeadshotRate"), Is.EqualTo(.4f));
        }

        [Test]
        public void MatchKillCountersShareOneRecordPathAndDeathEndsKillStreak()
        {
            object slot = Activator.CreateInstance(RuntimeType("MatchSlotConfig"));
            Type participantType = RuntimeType("MatchParticipant");
            object participant = Activator.CreateInstance(participantType, BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { slot }, null);
            MethodInfo kill = participantType.GetMethod("RecordKill", BindingFlags.Instance | BindingFlags.NonPublic);
            kill.Invoke(participant, new object[] { 100, true });
            kill.Invoke(participant, new object[] { 100, true });
            participantType.GetMethod("AddDeath", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(participant, null);
            kill.Invoke(participant, new object[] { 100, false });
            Assert.That(Property(participant, "Kills"), Is.EqualTo(3));
            Assert.That(Property(participant, "HeadshotKills"), Is.EqualTo(2));
            Assert.That(Property(participant, "BestKillStreak"), Is.EqualTo(2));
            Assert.That(Property(participant, "Deaths"), Is.EqualTo(1));
        }

        private bool Save(object record)
        {
            return (bool)_account.GetType().GetMethod("SettleMatch").Invoke(_account, new[] { record, (object)1 });
        }

        private object ReloadAccount()
        {
            return Activator.CreateInstance(RuntimeType("AccountDataService"), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { _accountId }, null);
        }

        private static object Record(string id, bool win, bool detailed, int kills, int deaths, int assists, int headshots, int streak, int highlight)
        {
            string json = "{\"_matchId\":\"" + id + "\",\"_outcome\":" + (win ? 1 : 0) + ",\"_localSlot\":0,\"_hasCareerDetails\":" +
                (detailed ? "true" : "false") + ",\"_highlightSlot\":" + highlight + ",\"_players\":[{\"_slot\":0,\"_kills\":" + kills +
                ",\"_deaths\":" + deaths + ",\"_assists\":" + assists + ",\"_headshotKills\":" + headshots + ",\"_bestKillStreak\":" + streak + ",\"_score\":1500}]}";
            return JsonUtility.FromJson(json, RuntimeType("MatchHistoryRecord"));
        }

        private static object Property(object value, string name)
        {
            return value.GetType().GetProperty(name).GetValue(value);
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null);
            return type;
        }
    }
}
