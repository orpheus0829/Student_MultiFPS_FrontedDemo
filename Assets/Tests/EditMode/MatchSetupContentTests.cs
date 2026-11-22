using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class MatchSetupContentTests
{
    [Test]
    public void MatchSetupPrefabs_KeepAuthoredCanvasHierarchyAndUiRenderers()
    {
        GameObject tablet = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/MatchSetup/MatchSetupTablet.prefab");
        Assert.That(tablet, Is.Not.Null);
        Assert.That(tablet.GetComponent<Canvas>(), Is.Not.Null);
        Transform motion = tablet.transform.Find("TabletMotionRoot");
        Transform mask = motion.Find("ScreenMask");
        Assert.That(mask.Find("ScreenContentRoot/Header"), Is.Not.Null);
        Assert.That(mask.Find("ScreenContentRoot/Pages/ModePage"), Is.Not.Null);
        Assert.That(mask.Find("ScreenContentRoot/Pages/MapPage"), Is.Not.Null);
        Assert.That(mask.Find("ScreenContentRoot/Pages/TeamPage"), Is.Not.Null);
        Assert.That(motion.GetChild(motion.childCount - 1).name, Is.EqualTo("TabletFrame"));

        Component[] rounded = tablet.GetComponentsInChildren<Component>(true)
            .Where(item => item && item.GetType().Name == "RoundedRectGraphic")
            .ToArray();
        Assert.That(rounded.Length, Is.GreaterThan(0));
        Assert.That(rounded.All(item => item.GetComponent<CanvasRenderer>()), Is.True);
    }

    [Test]
    public void MatchSetupTablet_LoadingAndAiOptionsHaveClearAuthoredPresentation()
    {
        GameObject tablet = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Prefabs/UI/MatchSetup/MatchSetupTablet.prefab");
        Assert.That(tablet, Is.Not.Null);

        Transform loading = tablet.transform.Find(
            "TabletMotionRoot/ScreenMask/LoadingOverlay/LoadingImage");
        Assert.That(loading, Is.Not.Null);
        RectTransform loadingRect = loading as RectTransform;
        Assert.That(loadingRect.anchorMin, Is.EqualTo(Vector2.zero));
        Assert.That(loadingRect.anchorMax, Is.EqualTo(Vector2.one));
        Assert.That(loadingRect.sizeDelta, Is.EqualTo(Vector2.zero));

        Component[] dropdowns = tablet.GetComponentsInChildren<Component>(true)
            .Where(item => item && item.GetType().Name == "TMP_Dropdown")
            .ToArray();
        Assert.That(dropdowns.Length, Is.GreaterThanOrEqualTo(2));
        for (int i = 0; i < dropdowns.Length; i++)
        {
            if (dropdowns[i].name != "ModelDropdown" &&
                dropdowns[i].name != "DifficultyDropdown")
            {
                continue;
            }

            SerializedObject dropdown = new SerializedObject(dropdowns[i]);
            RectTransform templateTransform = dropdown.FindProperty("m_Template")
                .objectReferenceValue as RectTransform;
            Image field = dropdowns[i].GetComponent<Image>();
            Graphic template = templateTransform
                ? templateTransform.GetComponent<Graphic>()
                : null;
            Assert.That(field, Is.Not.Null);
            Assert.That(template, Is.Not.Null);
            Assert.That(Vector4.Distance(field.color, Color.white),
                Is.GreaterThan(0.1f));
            Assert.That(Vector4.Distance(field.color, template.color),
                Is.GreaterThan(0.4f));
            Component caption = dropdown.FindProperty("m_CaptionText")
                .objectReferenceValue as Component;
            SerializedProperty captionColor = caption
                ? new SerializedObject(caption).FindProperty("m_fontColor")
                : null;
            Assert.That(captionColor, Is.Not.Null);
            Assert.That(captionColor.colorValue.grayscale, Is.LessThan(0.3f));
        }
    }

    [Test]
    public void TestHall_IsNotAFormalBuildScene()
    {
        Assert.That(
            EditorBuildSettings.scenes.Any(scene =>
                scene.path == "Assets/Scenes/Test Hall.unity" && scene.enabled),
            Is.False);
        Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(
            "Assets/Scenes/Test Hall.unity"), Is.Not.Null);
    }

    [Test]
    public void LobbyMaps_HaveRegisteredPreviewIdsAndExcludeExample()
    {
        for (int index = 1; index <= 5; index++)
        {
            Object map = AssetDatabase.LoadMainAssetAtPath(
                $"Assets/SO/Maps/BattleField{index}.asset");
            SerializedObject serialized = new SerializedObject(map);
            Assert.That(serialized.FindProperty("_isLobbySelectable").boolValue, Is.True);
            Assert.That(serialized.FindProperty("_previewResourceId").stringValue,
                Is.EqualTo($"ui.match.map.battlefield{index}.preview"));
        }
        Object example = AssetDatabase.LoadMainAssetAtPath(
            "Assets/SO/Maps/Example.asset");
        SerializedObject serializedExample = new SerializedObject(example);
        Assert.That(serializedExample.FindProperty("_isLobbySelectable").boolValue, Is.False);
    }

    [Test]
    public void FormalBattlefields_KeepAuthoredLocalCombatPlayer()
    {
        for (int index = 1; index <= 5; index++)
        {
            string path = $"Assets/Scenes/BattleField{index}.unity";
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            int playerCount = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                playerCount += roots[rootIndex]
                    .GetComponentsInChildren<Component>(true)
                    .Count(item => item &&
                        item.GetType().Name == "PlayerControlAuthorityCtrl");
            }
            EditorSceneManager.CloseScene(scene, true);
            Assert.That(playerCount, Is.EqualTo(1), path);
        }
    }

}
