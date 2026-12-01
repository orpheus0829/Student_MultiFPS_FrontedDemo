using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class MatchExitPlayModeTests
    {
        [Test]
        public void SceneReplacement_ClearsMatchAndRestoresFinalScoreboardBeforeUnload()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type stateType = GetRuntimeType("MatchState");
            Type scoreboardType = GetRuntimeType("ScoreboardUI");
            Type transitionType = GetRuntimeType("SceneTransitionService");
            Type tacticalType = GetRuntimeType("AITacticalCoordinator");
            Component existingManager = matchType.GetProperty("Current").GetValue(null) as Component;
            Component manager = existingManager;
            GameObject managerHost = null;
            GameObject scoreboardHost = null;
            GameObject resultRoot = null;
            GameObject oldActor = null;

            try
            {
                if (!manager)
                {
                    managerHost = new GameObject("退出测试比赛管理器");
                    manager = managerHost.AddComponent(matchType);
                }

                FieldInfo stateField = GetField(matchType, "_state");
                FieldInfo sceneHandleField = GetField(matchType, "_matchSceneHandle");
                Assert.That(stateField.GetValue(manager).ToString(), Is.EqualTo("Idle"));
                stateField.SetValue(manager, Enum.Parse(stateType, "MatchOver"));
                int activeHandle = SceneManager.GetActiveScene().handle;
                sceneHandleField.SetValue(manager, activeHandle);
                oldActor = new GameObject("旧场景被暂停的角色组件");
                Camera oldActorCamera = oldActor.AddComponent<Camera>();
                oldActorCamera.enabled = false;
                GetField(matchType, "_postMatchGameplaySuspended").SetValue(manager, true);
                IList suspended = GetField(matchType, "_postMatchSuspendedBehaviours")
                    .GetValue(manager) as IList;
                Assert.That(suspended, Is.Not.Null);
                suspended.Add(oldActorCamera);
                MethodInfo ensureBombPlan = tacticalType.GetMethod("EnsureBombPlan");
                MethodInfo getBombPlan = tacticalType.GetMethod("GetBombPlan");
                tacticalType.GetMethod("ClearMatchPlans").Invoke(null, null);
                ensureBombPlan.Invoke(null, new object[] { 1, 1, 0.1f, true });
                Assert.That(getBombPlan.Invoke(null, new object[] { 1 }).ToString(),
                    Is.EqualTo("Eco"));

                scoreboardHost = new GameObject("退出测试战绩板");
                scoreboardHost.SetActive(false);
                GameObject panel = new GameObject("Tab 战绩页");
                panel.transform.SetParent(scoreboardHost.transform);
                GameObject top = new GameObject("顶部比分");
                top.transform.SetParent(scoreboardHost.transform);
                Type labelType = Type.GetType("TMPro.TextMeshProUGUI, Unity.TextMeshPro");
                Assert.That(labelType, Is.Not.Null);
                Component label = new GameObject("比分文字").AddComponent(labelType);
                label.transform.SetParent(top.transform);

                Component scoreboard = scoreboardHost.AddComponent(scoreboardType);
                SetField(scoreboardType, scoreboard, "_panel", panel);
                SetField(scoreboardType, scoreboard, "_topScorePanel", top);
                SetField(scoreboardType, scoreboard, "_friendlyScoreText", label);
                SetField(scoreboardType, scoreboard, "_hostileScoreText", label);
                SetField(scoreboardType, scoreboard, "_scoreCaptionText", label);
                SetField(scoreboardType, scoreboard, "_roundProgressText", label);
                SetField(scoreboardType, scoreboard, "_roundTimerText", label);
                scoreboardHost.SetActive(true);

                resultRoot = new GameObject("退出测试结算页");
                scoreboardType.GetMethod("BeginReplayOverride").Invoke(scoreboard, null);
                scoreboardType.GetMethod("SetPostMatchParent").Invoke(scoreboard,
                    new object[] { resultRoot.transform });
                scoreboardType.GetMethod("SetPostMatchVisible").Invoke(scoreboard,
                    new object[] { true });
                Assert.That(panel.transform.parent, Is.EqualTo(resultRoot.transform));
                Assert.That(panel.activeSelf, Is.True);
                Assert.That(top.activeSelf, Is.True);

                MethodInfo notify = transitionType.GetMethod("NotifySceneReplacementStarting",
                    BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(notify, Is.Not.Null);
                notify.Invoke(null, null);

                Assert.That(matchType.GetProperty("State").GetValue(manager).ToString(),
                    Is.EqualTo("Idle"));
                Assert.That(sceneHandleField.GetValue(manager), Is.EqualTo(-1));
                Assert.That(getBombPlan.Invoke(null, new object[] { 1 }).ToString(),
                    Is.EqualTo("Default"), "新比赛不能继承上一场爆破战术缓存。");
                Assert.That(oldActorCamera.enabled, Is.False,
                    "场景退出不能重新启用旧角色已暂停的行为。");
                Assert.That(panel.transform.parent, Is.EqualTo(scoreboardHost.transform),
                    "旧场景卸载前必须把 Tab 页从结算页收回。");
                Assert.That(panel.activeSelf, Is.False);
                Assert.That(top.activeSelf, Is.False);
                scoreboardType.GetMethod("SetPostMatchCinematic").Invoke(scoreboard,
                    new object[] { false });
                Assert.That(top.activeSelf, Is.False,
                    "赛后舞台 OnDisable 不得把 Idle 比分重新打开。");
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (scoreboardHost) UnityEngine.Object.DestroyImmediate(scoreboardHost);
                if (resultRoot) UnityEngine.Object.DestroyImmediate(resultRoot);
                if (oldActor) UnityEngine.Object.DestroyImmediate(oldActor);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
            }
        }

        [Test]
        public void ActiveSceneFallback_ClearsMatchWhenPreviousSceneIsNotMatchScene()
        {
            Type matchType = GetRuntimeType("MatchManager");
            Type stateType = GetRuntimeType("MatchState");
            Component existingManager = matchType.GetProperty("Current").GetValue(null) as Component;
            Component manager = existingManager;
            GameObject managerHost = null;

            try
            {
                if (!manager)
                {
                    managerHost = new GameObject("场景兜底测试管理器");
                    manager = managerHost.AddComponent(matchType);
                }

                FieldInfo stateField = GetField(matchType, "_state");
                FieldInfo sceneHandleField = GetField(matchType, "_matchSceneHandle");
                Assert.That(stateField.GetValue(manager).ToString(), Is.EqualTo("Idle"));
                stateField.SetValue(manager, Enum.Parse(stateType, "InRound"));
                sceneHandleField.SetValue(manager, int.MaxValue);

                MethodInfo handle = matchType.GetMethod("HandleActiveSceneChanged",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(handle, Is.Not.Null);
                handle.Invoke(manager, new object[] { default(Scene), default(Scene) });

                Assert.That(matchType.GetProperty("State").GetValue(manager).ToString(),
                    Is.EqualTo("Idle"));
                Assert.That(sceneHandleField.GetValue(manager), Is.EqualTo(-1));
            }
            finally
            {
                if (manager) matchType.GetMethod("StopMatch").Invoke(manager, null);
                if (managerHost) UnityEngine.Object.DestroyImmediate(managerHost);
            }
        }

        private static Type GetRuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + name);
            return type;
        }

        private static FieldInfo GetField(Type type, string name)
        {
            FieldInfo field = type.GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "缺少字段: " + name);
            return field;
        }

        private static void SetField(Type type, Component owner, string name, object value)
        {
            GetField(type, name).SetValue(owner, value);
        }
    }
}
