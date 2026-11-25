using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace GunDemo.Tests
{
    public sealed class MatchPostGameContentTests
    {
        private const string StagePath =
            "Assets/Prefabs/Match/PostGame/赛后展示点.prefab";

        [Test]
        public void StagePrefab_KeepsAuthoredHierarchyAndRequiredReferences()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePath);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.transform.Find("胜利队伍展示/五人90度弧形站位"), Is.Not.Null);
            Assert.That(prefab.transform.Find("全场最佳登场/最佳角色固定站位"), Is.Not.Null);
            Assert.That(prefab.transform.Find("历史第一人称回放/回放替身世界"), Is.Not.Null);
            Assert.That(prefab.transform.Find("赛后UI/全场最佳标题"), Is.Not.Null);
            Assert.That(
                prefab.transform.Find("赛后UI/回放顶部遮罩/下边缘分界线"),
                Is.Not.Null);
            Assert.That(
                prefab.transform.Find("赛后UI/最终结算/结算按钮层/确认返回大厅"),
                Is.Not.Null);
            Assert.That(prefab.transform.Find("快速黑屏层/快速黑屏"), Is.Not.Null);
            Assert.That(prefab.transform.Find("重生白闪层/重生白闪"), Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Camera>(true).Length, Is.EqualTo(4));
            Assert.That(prefab.GetComponentsInChildren<Collider>(true), Is.Empty);

            Component stage = prefab.GetComponents<Component>()
                .FirstOrDefault(component => component &&
                    component.GetType().Name == "MatchPostGameStage");
            Assert.That(stage, Is.Not.Null);
            SerializedObject serialized = new SerializedObject(stage);
            Assert.That(serialized.FindProperty("_victorySlots").arraySize, Is.EqualTo(5));
            Assert.That(serialized.FindProperty("_victoryDirector").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_highlightIntroDirector").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_replayRoot").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_resultCamera").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_poseCatalog").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_ui").objectReferenceValue, Is.Not.Null);
        }

        [Test]
        public void StagePrefab_UsesRealCanvasControlsAndEditableTimelines()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePath);
            Assert.That(prefab.GetComponentInChildren<Canvas>(true), Is.Not.Null);
            Assert.That(prefab.GetComponentsInChildren<Button>(true).Length, Is.GreaterThanOrEqualTo(1));
            Assert.That(prefab.GetComponentsInChildren<Slider>(true).Length, Is.GreaterThanOrEqualTo(1));

            Object victory = AssetDatabase.LoadMainAssetAtPath(
                "Assets/Timelines/PostGame/VictoryTeamPresentation.playable");
            Object highlight = AssetDatabase.LoadMainAssetAtPath(
                "Assets/Timelines/PostGame/HighlightHeroIntro.playable");
            Assert.That(victory, Is.Not.Null);
            Assert.That(highlight, Is.Not.Null);
            Assert.That(victory.GetType().Name, Is.EqualTo("TimelineAsset"));
            Assert.That(highlight.GetType().Name, Is.EqualTo("TimelineAsset"));

            int rifleIdleClips = 0;
            System.Collections.IEnumerable tracks =
                (System.Collections.IEnumerable)victory.GetType()
                    .GetMethod("GetOutputTracks")
                    .Invoke(victory, null);
            foreach (object track in tracks)
            {
                if (track.GetType().Name != "AnimationTrack") continue;
                System.Collections.IEnumerable clips =
                    (System.Collections.IEnumerable)track.GetType()
                        .GetMethod("GetClips")
                        .Invoke(track, null);
                foreach (object clip in clips)
                {
                    string displayName = (string)clip.GetType()
                        .GetProperty("displayName")
                        .GetValue(clip);
                    if (displayName == "Rifle_Idle_GunDown") rifleIdleClips++;
                }
            }
            Assert.That(rifleIdleClips, Is.EqualTo(5));
        }

        [Test]
        public void VictorySlots_AreSeparatedAndFaceThePresentationCamera()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StagePath);
            Transform cameraAnchor = prefab.transform.Find("胜利队伍展示/胜利镜头轨道");
            Transform arc = prefab.transform.Find("胜利队伍展示/五人90度弧形站位");
            Assert.That(cameraAnchor, Is.Not.Null);
            Assert.That(arc.childCount, Is.EqualTo(5));

            float minimumSeparation = float.MaxValue;
            for (int i = 0; i < arc.childCount; i++)
            {
                Transform slot = arc.GetChild(i);
                Vector3 toCamera = cameraAnchor.localPosition - slot.localPosition;
                toCamera.y = 0f;
                Assert.That(
                    Vector3.Dot(slot.forward, toCamera.normalized),
                    Is.GreaterThan(0.95f));
                for (int j = i + 1; j < arc.childCount; j++)
                {
                    minimumSeparation = Mathf.Min(
                        minimumSeparation,
                        Vector3.Distance(slot.localPosition, arc.GetChild(j).localPosition));
                }
            }
            Assert.That(minimumSeparation, Is.GreaterThan(1f));
        }

        [Test]
        public void PlayerHud_HasAuthoredPostMatchVisibilityGate()
        {
            GameObject hud = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab");
            Component gate = hud.GetComponents<Component>()
                .FirstOrDefault(component => component &&
                    component.GetType().Name == "MatchHudPresentationGate");
            Assert.That(gate, Is.Not.Null);
            SerializedObject serialized = new SerializedObject(gate);
            Assert.That(serialized.FindProperty("_gameplayRoots").arraySize, Is.EqualTo(5));
            Assert.That(serialized.FindProperty("_scoreboardRoot").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("_combatHud").objectReferenceValue, Is.Not.Null);
        }
    }
}
