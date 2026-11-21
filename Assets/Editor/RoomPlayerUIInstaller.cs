#if UNITY_EDITOR
using System;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class RoomPlayerUIInstaller
{
    private const string LobbyPlayerPath = "Assets/Prefabs/Characters/LobbyPlayer.prefab";
    private const string PlayerHudPath = "Assets/Prefabs/UI/PlayerHUD/PlayerHUD.prefab";
    private const string PrefabFolder = "Assets/Prefabs/UI/RoomPlayers";
    private const string MaterialFolder = "Assets/Materials/UI";
    private const string NameplatePath = PrefabFolder + "/RoomTeammateNameplate.prefab";
    private const string ImageMaterialPath = MaterialFolder + "/RoomTeammateOverlay.mat";
    private const string TextMaterialPath = MaterialFolder + "/RoomTeammateTextOverlay.mat";
    private const string FontPath = "Assets/Resource/Fonts/NotoSansSC/NotoSansSC SDF.asset";

    [MenuItem("GunDemo/大厅/安装房间玩家与队友状态 UI")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("请先退出播放模式再安装房间玩家 UI。");

        EnsureFolder("Assets/Prefabs/UI", "RoomPlayers");
        EnsureFolder("Assets/Materials", "UI");
        Material imageMaterial = BuildImageMaterial();
        Material textMaterial = BuildTextMaterial();
        RoomTeammateNameplateView nameplate = BuildNameplate(imageMaterial, textMaterial);
        InstallLobbyPlayerIdentity();
        InstallHudController(nameplate);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已安装房间玩家身份、房间人数计分板与可编辑的队友头顶状态 Prefab。");
    }

    private static Material BuildImageMaterial()
    {
        Shader shader = Shader.Find("GunDemo/UI/RoomTeammateOverlay");
        if (!shader) throw new InvalidOperationException("找不到队友 UI 置顶 Shader。");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(ImageMaterialPath);
        if (!material)
        {
            material = new Material(shader) { name = "RoomTeammateOverlay" };
            AssetDatabase.CreateAsset(material, ImageMaterialPath);
        }
        else material.shader = shader;
        material.renderQueue = 5000;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material BuildTextMaterial()
    {
        TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if (!font) throw new InvalidOperationException("TMP 默认字体未配置。");
        Shader shader = Shader.Find("TextMeshPro/Distance Field Overlay");
        if (!shader) throw new InvalidOperationException("找不到 TMP Overlay Shader。");
        Material material = AssetDatabase.LoadAssetAtPath<Material>(TextMaterialPath);
        if (!material)
        {
            material = new Material(font.material) { name = "RoomTeammateTextOverlay" };
            AssetDatabase.CreateAsset(material, TextMaterialPath);
        }
        material.shader = shader;
        material.renderQueue = 5000;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static RoomTeammateNameplateView BuildNameplate(Material imageMaterial, Material textMaterial)
    {
        GameObject root = new GameObject(
            "RoomTeammateNameplate",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(RoomTeammateNameplateView));
        try
        {
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 1000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject contentObject = new GameObject("名牌内容", typeof(RectTransform));
            contentObject.transform.SetParent(root.transform, false);
            RectTransform content = contentObject.GetComponent<RectTransform>();
            content.anchorMin = content.anchorMax = new Vector2(0.5f, 0.5f);
            content.pivot = new Vector2(0.5f, 0f);
            content.sizeDelta = new Vector2(180f, 42f);

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
            TextMeshProUGUI name = CreateText(content, font, textMaterial);
            Image background = CreateImage("生命条", content, Color.black, imageMaterial);
            RectTransform backgroundRect = background.rectTransform;
            backgroundRect.anchorMin = new Vector2(0.08f, 0f);
            backgroundRect.anchorMax = new Vector2(0.92f, 0.27f);
            backgroundRect.offsetMin = Vector2.zero;
            backgroundRect.offsetMax = Vector2.zero;
            Image fill = CreateImage("生命填充", background.transform, Color.white, imageMaterial);
            RectTransform fillRect = fill.rectTransform;
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(3f, 3f);
            fillRect.offsetMax = new Vector2(-3f, -3f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;

            SerializedObject view = new SerializedObject(root.GetComponent<RoomTeammateNameplateView>());
            view.FindProperty("_contentRoot").objectReferenceValue = content;
            view.FindProperty("_nameText").objectReferenceValue = name;
            view.FindProperty("_healthFill").objectReferenceValue = fill;
            view.ApplyModifiedPropertiesWithoutUndo();

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, NameplatePath);
            return prefab.GetComponent<RoomTeammateNameplateView>();
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
        }
    }

    private static TextMeshProUGUI CreateText(
        Transform parent,
        TMP_FontAsset font,
        Material material)
    {
        GameObject target = new GameObject("姓名", typeof(RectTransform), typeof(TextMeshProUGUI));
        target.transform.SetParent(parent, false);
        RectTransform rect = target.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 0.35f);
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        TextMeshProUGUI text = target.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = "玩家名称";
        text.fontSize = 22f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.outlineColor = Color.black;
        text.outlineWidth = 0.22f;
        text.raycastTarget = false;
        text.fontSharedMaterial = material;
        return text;
    }

    private static Image CreateImage(string name, Transform parent, Color color, Material material)
    {
        GameObject target = new GameObject(name, typeof(RectTransform), typeof(Image));
        target.transform.SetParent(parent, false);
        Image image = target.GetComponent<Image>();
        image.color = color;
        image.material = material;
        image.raycastTarget = false;
        return image;
    }

    private static void InstallLobbyPlayerIdentity()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(LobbyPlayerPath);
        try
        {
            PlayerInfo info = EnsureComponent<PlayerInfo>(root);
            SerializedObject playerInfo = new SerializedObject(info);
            playerInfo.FindProperty("_renameGameObject").boolValue = false;
            playerInfo.ApplyModifiedPropertiesWithoutUndo();
            root.name = "LobbyPlayer";
            EnsureComponent<CharacterHealth>(root);
            EnsureComponent<PlayerControlAuthorityCtrl>(root);
            EnsureComponent<RoomPlayerIdentity>(root);
            PrefabUtility.SaveAsPrefabAsset(root, LobbyPlayerPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static void InstallHudController(RoomTeammateNameplateView nameplate)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PlayerHudPath);
        try
        {
            PlayerCombatHudUI hud = root.GetComponentInChildren<PlayerCombatHudUI>(true);
            if (!hud) throw new InvalidOperationException("PlayerHUD 中找不到 PlayerCombatHudUI。");
            RoomTeammateStatusUI controller = hud.GetComponent<RoomTeammateStatusUI>();
            if (!controller) controller = hud.gameObject.AddComponent<RoomTeammateStatusUI>();
            SerializedObject serialized = new SerializedObject(controller);
            serialized.FindProperty("_nameplatePrefab").objectReferenceValue = nameplate;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerHudPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    private static T EnsureComponent<T>(GameObject target) where T : Component
    {
        T component = target.GetComponent<T>();
        return component ? component : target.AddComponent<T>();
    }

    private static void EnsureFolder(string parent, string child)
    {
        string path = parent + "/" + child;
        if (!AssetDatabase.IsValidFolder(path)) AssetDatabase.CreateFolder(parent, child);
    }
}
#endif
