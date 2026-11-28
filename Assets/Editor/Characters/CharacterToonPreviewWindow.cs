using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

public sealed class CharacterToonPreviewWindow : EditorWindow
{
    private const string ShaderName = "GunDemo/Characters/Character Toon Preview";
    private const string CatalogFolder = "Assets/Editor/Characters";
    private const string CatalogPath = CatalogFolder + "/CharacterToonPreviewCatalog.asset";

    private static readonly CharacterSource[] CharacterSources =
    {
        new CharacterSource(
            "安比",
            "Assets/Prefabs/Characters/Models/Anbi.prefab",
            "Assets/Resource/Characters/安比"),
        new CharacterSource(
            "铃",
            "Assets/Prefabs/Characters/Models/Belle.prefab",
            "Assets/Resource/Characters/Belle"),
        new CharacterSource(
            "艾莲",
            "Assets/Prefabs/Characters/Models/Ellen.prefab",
            "Assets/Resource/Characters/Ellen"),
        new CharacterSource(
            "雅",
            "Assets/Prefabs/Characters/Models/Miyabi.prefab",
            "Assets/Resource/Characters/Miyabi"),
        new CharacterSource(
            "朱鸢",
            "Assets/Prefabs/Characters/Models/ZhuYuan.prefab",
            "Assets/Resource/Characters/ZhuYuan"),
        // 安比的自机和大厅身体直接嵌在玩家 Prefab 中，不从 Models/Anbi 加载。
        new CharacterSource(
            "自机安比",
            "Assets/Prefabs/Characters/Player.prefab",
            "Assets/Resource/Characters/安比"),
        new CharacterSource(
            "大厅自机安比",
            "Assets/Prefabs/Characters/LobbyPlayer.prefab",
            "Assets/Resource/Characters/安比"),
        new CharacterSource(
            "艾莲第一人称手臂",
            "Assets/Prefabs/Characters/Arms/Ellen.prefab",
            "Assets/Resource/Characters/Ellen"),
        new CharacterSource(
            "朱鸢第一人称手臂",
            "Assets/Prefabs/Characters/Arms/ZhuYuan.prefab",
            "Assets/Resource/Characters/ZhuYuan"),
        new CharacterSource(
            "铃第一人称手臂",
            "Assets/Prefabs/Characters/Arms/Belle.prefab",
            "Assets/Resource/Characters/Belle"),
        new CharacterSource(
            "雅第一人称手臂",
            "Assets/Prefabs/Characters/Arms/Miyabi.prefab",
            "Assets/Resource/Characters/Miyabi")
    };

    private Vector2 _scrollPosition;

    [MenuItem("工具/Gun Demo/角色材质实验窗口")]
    private static void OpenWindow()
    {
        CharacterToonPreviewWindow window = GetWindow<CharacterToonPreviewWindow>("角色材质实验");
        window.minSize = new Vector2(460f, 430f);
        window.Show();
    }

    [MenuItem("工具/Gun Demo/角色材质实验/一键开启全体 Toon")]
    public static void ApplyToAllCharacters()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("角色材质实验只能在非播放模式切换。");
            return;
        }

        CharacterToonPreviewCatalog catalog = BuildOrRefreshCatalog();
        int changedSlotCount = ReplacePrefabMaterials(catalog, true);
        HashSet<string> originalNullKeys = new HashSet<string>(catalog.OriginalNullOverrideKeys);
        List<string> generatedNullKeys = CollectOriginalNullOverrideKeys();
        generatedNullKeys.RemoveAll(key => originalNullKeys.Contains(key));
        catalog.ReplaceGeneratedNullOverrideKeys(generatedNullKeys);
        catalog.SetApplied(true);
        SaveCatalog(catalog);
        RefreshOpenViews();
        Debug.Log($"已为全部角色开启 Toon 材质实验，共切换 {changedSlotCount} 个材质槽。原材质资源没有被修改。");
    }

    [MenuItem("工具/Gun Demo/角色材质实验/一键关闭并恢复原材质")]
    public static void RestoreAllCharacters()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("角色材质实验只能在非播放模式切换。");
            return;
        }

        CharacterToonPreviewCatalog catalog = LoadCatalog();
        if (!catalog || catalog.MaterialSlots.Count == 0)
        {
            Debug.Log("没有需要恢复的角色 Toon 材质记录，当前模型保持原样。");
            return;
        }

        int changedSlotCount = ReplacePrefabMaterials(catalog, false);
        catalog.SetApplied(false);
        catalog.ReplaceGeneratedNullOverrideKeys(new List<string>());
        SaveCatalog(catalog);
        RefreshOpenViews();
        Debug.Log($"已关闭全体角色 Toon 材质实验，共恢复 {changedSlotCount} 个材质槽。");
    }

    [MenuItem("工具/Gun Demo/角色材质实验/刷新预览材质但不应用")]
    public static void RefreshPreviewMaterials()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("角色材质实验只能在非播放模式刷新。");
            return;
        }

        CharacterToonPreviewCatalog catalog = BuildOrRefreshCatalog();
        Debug.Log($"角色 Toon 预览材质已刷新，共登记 {catalog.MaterialSlots.Count} 个角色材质槽；没有修改角色 Prefab。", catalog);
    }

    private void OnGUI()
    {
        CharacterToonPreviewCatalog catalog = LoadCatalog();
        bool isApplied = catalog && catalog.IsApplied;

        _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
        GUILayout.Space(12f);
        EditorGUILayout.LabelField("全体角色 Toon 材质实验", EditorStyles.boldLabel);
        GUILayout.Space(4f);

        EditorGUILayout.HelpBox(
            "替换角色模型、自机身体、角色专属第一人称手臂的材质引用；新生成角色沿这些 Prefab 生效。不会修改 FBX、Mesh、骨骼、贴图或原始材质；枪械和通用手套不参与。关闭后按 Renderer 与材质槽恢复。",
            MessageType.Info);

        Color previousColor = GUI.color;
        GUI.color = isApplied ? new Color(0.55f, 0.9f, 0.68f) : new Color(0.9f, 0.72f, 0.55f);
        EditorGUILayout.HelpBox(
            isApplied ? "当前状态：全体角色 Toon 已开启" : "当前状态：原始角色材质（Toon 未应用）",
            MessageType.None);
        GUI.color = previousColor;

        GUILayout.Space(8f);
        using (new EditorGUI.DisabledScope(isApplied || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("一键开启全体角色 Toon", GUILayout.Height(42f)))
            {
                ApplyToAllCharacters();
            }
        }

        using (new EditorGUI.DisabledScope(!isApplied || EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("一键关闭并恢复原材质", GUILayout.Height(42f)))
            {
                RestoreAllCharacters();
            }
        }

        GUILayout.Space(8f);
        if (GUILayout.Button("刷新/补齐预览材质（不应用）", GUILayout.Height(30f)))
        {
            RefreshPreviewMaterials();
        }

        GUILayout.Space(14f);
        EditorGUILayout.LabelField("受控角色", EditorStyles.boldLabel);
        for (int i = 0; i < CharacterSources.Length; i++)
        {
            CharacterSource source = CharacterSources[i];
            EditorGUILayout.LabelField($"• {source.DisplayName}", source.PrefabPath);
        }

        GUILayout.Space(10f);
        EditorGUILayout.LabelField(
            catalog ? $"已登记材质槽：{catalog.MaterialSlots.Count}" : "尚未建立材质登记",
            EditorStyles.miniLabel);
        EditorGUILayout.EndScrollView();
    }

    private static CharacterToonPreviewCatalog BuildOrRefreshCatalog()
    {
        Shader toonShader = Shader.Find(ShaderName);
        if (!toonShader)
        {
            throw new InvalidOperationException($"找不到角色 Toon Shader：{ShaderName}");
        }

        EnsureAssetFolder(CatalogFolder);
        CharacterToonPreviewCatalog catalog = LoadCatalog();
        if (!catalog)
        {
            catalog = CreateInstance<CharacterToonPreviewCatalog>();
            catalog.name = "CharacterToonPreviewCatalog";
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        Dictionary<Material, Material> knownOriginals = BuildKnownOriginalLookup(catalog);
        Dictionary<string, bool> priorOverrides = BuildPriorOverrideLookup(catalog);
        Dictionary<Material, Material> previewByOriginal = new Dictionary<Material, Material>();
        List<CharacterToonMaterialSlot> materialSlots = new List<CharacterToonMaterialSlot>();

        if (!catalog.IsApplied)
        {
            catalog.ReplaceOriginalNullOverrideKeys(CollectOriginalNullOverrideKeys());
        }

        for (int i = 0; i < CharacterSources.Length; i++)
        {
            CollectCharacterSlots(
                CharacterSources[i],
                toonShader,
                knownOriginals,
                priorOverrides,
                catalog.IsApplied,
                previewByOriginal,
                materialSlots);
        }

        catalog.ReplaceSlots(materialSlots);
        SaveCatalog(catalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return catalog;
    }

    private static void CollectCharacterSlots(
        CharacterSource source,
        Shader toonShader,
        Dictionary<Material, Material> knownOriginals,
        Dictionary<string, bool> priorOverrides,
        bool wasApplied,
        Dictionary<Material, Material> previewByOriginal,
        List<CharacterToonMaterialSlot> output)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(source.PrefabPath);
        try
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(root);
            for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
            {
                Renderer renderer = renderers[rendererIndex];
                string rendererPath = AnimationUtility.CalculateTransformPath(renderer.transform, root.transform);
                if (IsExcludedRenderer(source, rendererPath))
                {
                    continue;
                }

                Material[] materials = renderer.sharedMaterials;
                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    Material currentMaterial = materials[materialIndex];
                    if (!currentMaterial)
                    {
                        continue;
                    }

                    Material originalMaterial = ResolveOriginalMaterial(currentMaterial, knownOriginals);
                    if (!originalMaterial || !IsCharacterMaterial(source, originalMaterial))
                    {
                        continue;
                    }

                    Material toonMaterial = GetOrCreateToonMaterial(
                        source,
                        originalMaterial,
                        toonShader,
                        previewByOriginal);
                    output.Add(new CharacterToonMaterialSlot(
                        source.PrefabPath,
                        rendererPath,
                        materialIndex,
                        originalMaterial,
                        toonMaterial,
                        GetOriginalOverrideState(
                            source.PrefabPath,
                            rendererPath,
                            materialIndex,
                            renderer,
                            modifications,
                            priorOverrides,
                            wasApplied)));
                }
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Dictionary<Material, Material> BuildKnownOriginalLookup(CharacterToonPreviewCatalog catalog)
    {
        Dictionary<Material, Material> lookup = new Dictionary<Material, Material>();
        if (!catalog)
        {
            return lookup;
        }

        for (int i = 0; i < catalog.MaterialSlots.Count; i++)
        {
            CharacterToonMaterialSlot slot = catalog.MaterialSlots[i];
            if (slot.ToonMaterial && slot.OriginalMaterial)
            {
                lookup[slot.ToonMaterial] = slot.OriginalMaterial;
            }
        }

        return lookup;
    }

    private static Dictionary<string, bool> BuildPriorOverrideLookup(CharacterToonPreviewCatalog catalog)
    {
        Dictionary<string, bool> lookup = new Dictionary<string, bool>();
        for (int i = 0; i < catalog.MaterialSlots.Count; i++)
        {
            CharacterToonMaterialSlot slot = catalog.MaterialSlots[i];
            lookup[GetSlotKey(slot.PrefabPath, slot.RendererPath, slot.MaterialIndex)] = slot.HadOriginalOverride;
        }

        return lookup;
    }

    private static List<string> CollectOriginalNullOverrideKeys()
    {
        List<string> keys = new List<string>();
        for (int i = 0; i < CharacterSources.Length; i++)
        {
            CharacterSource source = CharacterSources[i];
            GameObject root = PrefabUtility.LoadPrefabContents(source.PrefabPath);
            try
            {
                PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(root);
                if (modifications == null)
                {
                    continue;
                }

                for (int modificationIndex = 0; modificationIndex < modifications.Length; modificationIndex++)
                {
                    PropertyModification modification = modifications[modificationIndex];
                    if (IsEmptyObjectOverride(modification))
                    {
                        keys.Add(GetOverrideKey(source.PrefabPath, modification));
                    }
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        return keys;
    }

    private static string GetOverrideKey(string prefabPath, PropertyModification modification)
    {
        string guid;
        long localId;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(modification.target, out guid, out localId);
        return prefabPath + "|" + guid + "|" + localId + "|" + modification.propertyPath;
    }

    private static bool GetOriginalOverrideState(
        string prefabPath,
        string rendererPath,
        int materialIndex,
        Renderer renderer,
        PropertyModification[] modifications,
        Dictionary<string, bool> priorOverrides,
        bool wasApplied)
    {
        string key = GetSlotKey(prefabPath, rendererPath, materialIndex);
        bool oldState;
        if (wasApplied && priorOverrides.TryGetValue(key, out oldState))
        {
            return oldState;
        }

        UnityEngine.Object sourceRenderer = PrefabUtility.GetCorrespondingObjectFromSource(renderer);
        if (!sourceRenderer || modifications == null)
        {
            return false;
        }

        string propertyPath = $"m_Materials.Array.data[{materialIndex}]";
        for (int i = 0; i < modifications.Length; i++)
        {
            if (modifications[i].target == sourceRenderer && modifications[i].propertyPath == propertyPath)
            {
                return true;
            }
        }

        return false;
    }

    private static string GetSlotKey(string prefabPath, string rendererPath, int materialIndex)
    {
        return prefabPath + "|" + rendererPath + "|" + materialIndex;
    }

    private static Material ResolveOriginalMaterial(
        Material currentMaterial,
        Dictionary<Material, Material> knownOriginals)
    {
        Material originalMaterial;
        if (knownOriginals.TryGetValue(currentMaterial, out originalMaterial))
        {
            return originalMaterial;
        }

        return currentMaterial;
    }

    private static Material GetOrCreateToonMaterial(
        CharacterSource source,
        Material originalMaterial,
        Shader toonShader,
        Dictionary<Material, Material> previewByOriginal)
    {
        Material toonMaterial;
        if (previewByOriginal.TryGetValue(originalMaterial, out toonMaterial))
        {
            return toonMaterial;
        }

        string previewFolder = source.ResourceRoot + "/Materials_ToonPreview";
        EnsureAssetFolder(previewFolder);
        string previewPath = GetPreviewMaterialPath(source, originalMaterial, previewFolder);
        toonMaterial = AssetDatabase.LoadAssetAtPath<Material>(previewPath);
        if (!toonMaterial)
        {
            toonMaterial = CreateToonMaterial(originalMaterial, toonShader);
            AssetDatabase.CreateAsset(toonMaterial, previewPath);
        }
        else if (!toonMaterial.shader || toonMaterial.shader.name != ShaderName)
        {
            toonMaterial.shader = toonShader;
            EditorUtility.SetDirty(toonMaterial);
        }

        previewByOriginal.Add(originalMaterial, toonMaterial);
        return toonMaterial;
    }

    private static Material CreateToonMaterial(Material originalMaterial, Shader toonShader)
    {
        Texture baseTexture = GetTexture(originalMaterial, "_BaseMap", "_MainTex");
        Color baseColor = GetColor(originalMaterial, "_BaseColor", "_Color", Color.white);
        Vector2 textureScale = GetTextureScale(originalMaterial, "_BaseMap", "_MainTex");
        Vector2 textureOffset = GetTextureOffset(originalMaterial, "_BaseMap", "_MainTex");

        Material toonMaterial = new Material(toonShader);
        toonMaterial.name = originalMaterial.name;
        toonMaterial.SetTexture("_BaseMap", baseTexture);
        toonMaterial.SetTextureScale("_BaseMap", textureScale);
        toonMaterial.SetTextureOffset("_BaseMap", textureOffset);
        toonMaterial.SetColor("_BaseColor", baseColor);
        toonMaterial.SetFloat("_MaterialType", InferMaterialType(originalMaterial.name));

        bool alphaClip = originalMaterial.IsKeywordEnabled("_ALPHATEST_ON") ||
                         GetFloat(originalMaterial, "_AlphaClip", 0f) > 0.5f;
        toonMaterial.SetFloat("_AlphaClip", alphaClip ? 1f : 0f);
        toonMaterial.SetFloat("_Cutoff", GetFloat(originalMaterial, "_Cutoff", 0.5f));
        toonMaterial.SetFloat("_Cull", GetFloat(originalMaterial, "_Cull", 2f));
        return toonMaterial;
    }

    private static int ReplacePrefabMaterials(CharacterToonPreviewCatalog catalog, bool useToon)
    {
        int changedSlotCount = 0;
        for (int sourceIndex = 0; sourceIndex < CharacterSources.Length; sourceIndex++)
        {
            CharacterSource source = CharacterSources[sourceIndex];
            GameObject root = PrefabUtility.LoadPrefabContents(source.PrefabPath);
            bool prefabChanged = false;
            try
            {
                for (int slotIndex = 0; slotIndex < catalog.MaterialSlots.Count; slotIndex++)
                {
                    CharacterToonMaterialSlot slot = catalog.MaterialSlots[slotIndex];
                    if (!string.Equals(slot.PrefabPath, source.PrefabPath, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Transform rendererTransform = root.transform.Find(slot.RendererPath);
                    if (!rendererTransform || !rendererTransform.TryGetComponent(out Renderer renderer))
                    {
                        Debug.LogWarning($"角色材质实验找不到 Renderer：{source.PrefabPath} / {slot.RendererPath}");
                        continue;
                    }

                    Material[] materials = renderer.sharedMaterials;
                    if (slot.MaterialIndex < 0 || slot.MaterialIndex >= materials.Length)
                    {
                        Debug.LogWarning($"角色材质实验材质槽越界：{source.PrefabPath} / {slot.RendererPath} [{slot.MaterialIndex}]");
                        continue;
                    }

                    Material expectedCurrent = useToon ? slot.OriginalMaterial : slot.ToonMaterial;
                    Material targetMaterial = useToon ? slot.ToonMaterial : slot.OriginalMaterial;
                    if (materials[slot.MaterialIndex] == targetMaterial)
                    {
                        continue;
                    }

                    // 开启期间若用户手工改过某个槽，关闭时保留手工结果，不强行覆盖。
                    if (materials[slot.MaterialIndex] != expectedCurrent)
                    {
                        Debug.LogWarning(
                            $"角色材质实验跳过已被手工修改的槽：{source.PrefabPath} / {slot.RendererPath} [{slot.MaterialIndex}]");
                        continue;
                    }

                    materials[slot.MaterialIndex] = targetMaterial;
                    renderer.sharedMaterials = materials;
                    changedSlotCount++;
                    prefabChanged = true;
                }

                if (prefabChanged)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, source.PrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }


            if (prefabChanged && !useToon)
            {
                CleanupRestoredPrefab(source.PrefabPath, catalog);
            }
        }

        return changedSlotCount;
    }

    private static bool RemoveRestoredMaterialOverrides(
        GameObject root,
        string prefabPath,
        CharacterToonPreviewCatalog catalog)
    {
        PropertyModification[] modifications = PrefabUtility.GetPropertyModifications(root);
        if (modifications == null || modifications.Length == 0)
        {
            return false;
        }

        HashSet<string> introducedKeys = new HashSet<string>();
        for (int i = 0; i < catalog.MaterialSlots.Count; i++)
        {
            CharacterToonMaterialSlot slot = catalog.MaterialSlots[i];
            if (slot.PrefabPath != prefabPath || slot.HadOriginalOverride)
            {
                continue;
            }

            Transform rendererTransform = root.transform.Find(slot.RendererPath);
            if (!rendererTransform || !rendererTransform.TryGetComponent(out Renderer renderer))
            {
                continue;
            }

            Material[] currentMaterials = renderer.sharedMaterials;
            if (slot.MaterialIndex >= currentMaterials.Length ||
                currentMaterials[slot.MaterialIndex] != slot.OriginalMaterial)
            {
                // 用户在实验期间改过材质槽时，不移除该槽的覆盖记录。
                continue;
            }

            UnityEngine.Object sourceRenderer = PrefabUtility.GetCorrespondingObjectFromSource(renderer);
            if (sourceRenderer)
            {
                introducedKeys.Add(sourceRenderer.GetInstanceID() + "/m_Materials.Array.data[" + slot.MaterialIndex + "]");
            }
        }

        List<PropertyModification> retained = new List<PropertyModification>(modifications.Length);
        for (int i = 0; i < modifications.Length; i++)
        {
            PropertyModification modification = modifications[i];
            string key = modification.target
                ? modification.target.GetInstanceID() + "/" + modification.propertyPath
                : string.Empty;
            if (!introducedKeys.Contains(key))
            {
                retained.Add(modification);
            }
        }

        if (retained.Count != modifications.Length)
        {
            PrefabUtility.SetPropertyModifications(root, retained.ToArray());
            return true;
        }

        return false;
    }

    private static void CleanupRestoredPrefab(string prefabPath, CharacterToonPreviewCatalog catalog)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            bool materialChanged = RemoveRestoredMaterialOverrides(root, prefabPath, catalog);
            if (materialChanged)
            {
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        RemoveGeneratedNullOverrideLines(prefabPath, catalog);
    }

    private static void RemoveGeneratedNullOverrideLines(
        string prefabPath,
        CharacterToonPreviewCatalog catalog)
    {
        if (catalog.GeneratedNullOverrideKeys.Count == 0)
        {
            return;
        }

        HashSet<string> generatedKeys = new HashSet<string>(catalog.GeneratedNullOverrideKeys);
        string absolutePath = Path.GetFullPath(prefabPath);
        string sourceText = File.ReadAllText(absolutePath);
        const string pattern =
            @"(?m)^    - target: \{fileID: (?<fileId>-?\d+), guid: (?<guid>[0-9a-f]+), type: 3\}\r?\n" +
            @"      propertyPath: (?<path>_[^\r\n]+)\r?\n" +
            @"      value: ?\r?\n" +
            @"      objectReference: \{fileID: 0\}\r?\n";

        string cleanedText = Regex.Replace(sourceText, pattern, match =>
        {
            string key = prefabPath + "|" + match.Groups["guid"].Value + "|" +
                         match.Groups["fileId"].Value + "|" + match.Groups["path"].Value;
            return generatedKeys.Contains(key) ? string.Empty : match.Value;
        });

        if (cleanedText == sourceText)
        {
            return;
        }

        File.WriteAllText(absolutePath, cleanedText);
        AssetDatabase.ImportAsset(prefabPath, ImportAssetOptions.ForceUpdate);
    }

    private static bool IsEmptyObjectOverride(PropertyModification modification)
    {
        return modification.target &&
               modification.propertyPath.StartsWith("_", StringComparison.Ordinal) &&
               !modification.objectReference &&
               string.IsNullOrEmpty(modification.value);
    }

    private static bool IsCharacterMaterial(CharacterSource source, Material material)
    {
        string materialPath = AssetDatabase.GetAssetPath(material);
        return !string.IsNullOrEmpty(materialPath) &&
               materialPath.StartsWith(source.ResourceRoot + "/", StringComparison.OrdinalIgnoreCase) &&
               materialPath.IndexOf("/Materials_ToonPreview/", StringComparison.OrdinalIgnoreCase) < 0;
    }

    private static bool IsExcludedRenderer(CharacterSource source, string rendererPath)
    {
        if (source.PrefabPath == "Assets/Prefabs/Characters/Player.prefab" &&
            rendererPath.EndsWith("/FirstPersonSleeve", StringComparison.Ordinal))
        {
            return false;
        }

        return rendererPath.StartsWith("CameraPitchPivot/", StringComparison.Ordinal) ||
               rendererPath.IndexOf("第一人称", StringComparison.Ordinal) >= 0 ||
               rendererPath.IndexOf("第三人称武器挂点", StringComparison.Ordinal) >= 0;
    }

    private static string GetPreviewMaterialPath(
        CharacterSource source,
        Material originalMaterial,
        string previewFolder)
    {
        string cleanName = SanitizeFileName(originalMaterial.name);

        // 朱鸢已经有逐材质人工调好的版本，保持原路径与参数，不重新覆盖。
        if (string.Equals(source.DisplayName, "朱鸢", StringComparison.Ordinal))
        {
            string tunedPath = previewFolder + "/" + cleanName + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(tunedPath))
            {
                return tunedPath;
            }
        }

        string guid;
        long localId;
        AssetDatabase.TryGetGUIDAndLocalFileIdentifier(originalMaterial, out guid, out localId);
        string identity = localId != 0 ? localId.ToString() : guid.Substring(0, Math.Min(8, guid.Length));
        return previewFolder + "/" + cleanName + "_" + identity + "_Toon.mat";
    }

    private static string SanitizeFileName(string value)
    {
        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalidCharacters.Length; i++)
        {
            value = value.Replace(invalidCharacters[i], '_');
        }

        return string.IsNullOrWhiteSpace(value) ? "CharacterMaterial" : value;
    }

    private static int InferMaterialType(string materialName)
    {
        string name = materialName.ToLowerInvariant();
        if (ContainsAny(name, "睫", "眉", "牙", "口腔", "眼影", "lash", "brow", "teeth", "mouth"))
        {
            return 6;
        }

        if (ContainsAny(name, "眼", "瞳", "eye", "hitomi", "shirome"))
        {
            return 5;
        }

        if (ContainsAny(name, "脸", "face"))
        {
            return 0;
        }

        if (ContainsAny(name, "皮", "肤", "脖", "手", "嘴", "舌", "skin", "hada"))
        {
            return 1;
        }

        if (ContainsAny(name, "发", "hair"))
        {
            return 2;
        }

        if (ContainsAny(name, "金属", "耳机", "metal", "weapon"))
        {
            return 4;
        }

        return 3;
    }

    private static bool ContainsAny(string value, params string[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            if (value.IndexOf(candidates[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static Texture GetTexture(Material material, string primary, string fallback)
    {
        if (material.HasProperty(primary))
        {
            return material.GetTexture(primary);
        }

        return material.HasProperty(fallback) ? material.GetTexture(fallback) : null;
    }

    private static Color GetColor(Material material, string primary, string fallback, Color defaultValue)
    {
        if (material.HasProperty(primary))
        {
            return material.GetColor(primary);
        }

        return material.HasProperty(fallback) ? material.GetColor(fallback) : defaultValue;
    }

    private static float GetFloat(Material material, string property, float defaultValue)
    {
        return material.HasProperty(property) ? material.GetFloat(property) : defaultValue;
    }

    private static Vector2 GetTextureScale(Material material, string primary, string fallback)
    {
        if (material.HasProperty(primary))
        {
            return material.GetTextureScale(primary);
        }

        return material.HasProperty(fallback) ? material.GetTextureScale(fallback) : Vector2.one;
    }

    private static Vector2 GetTextureOffset(Material material, string primary, string fallback)
    {
        if (material.HasProperty(primary))
        {
            return material.GetTextureOffset(primary);
        }

        return material.HasProperty(fallback) ? material.GetTextureOffset(fallback) : Vector2.zero;
    }

    private static CharacterToonPreviewCatalog LoadCatalog()
    {
        return AssetDatabase.LoadAssetAtPath<CharacterToonPreviewCatalog>(CatalogPath);
    }

    private static void SaveCatalog(CharacterToonPreviewCatalog catalog)
    {
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssetIfDirty(catalog);
    }

    private static void EnsureAssetFolder(string folderPath)
    {
        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }

            current = next;
        }
    }

    private static void RefreshOpenViews()
    {
        AssetDatabase.SaveAssets();
        SceneView.RepaintAll();
        InternalEditorUtility.RepaintAllViews();
    }

    private sealed class CharacterSource
    {
        public string DisplayName { get; }
        public string PrefabPath { get; }
        public string ResourceRoot { get; }

        public CharacterSource(string displayName, string prefabPath, string resourceRoot)
        {
            DisplayName = displayName;
            PrefabPath = prefabPath;
            ResourceRoot = resourceRoot;
        }
    }
}
