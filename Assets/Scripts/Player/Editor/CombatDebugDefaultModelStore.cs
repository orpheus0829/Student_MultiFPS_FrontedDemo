using UnityEditor;

internal static class CombatDebugDefaultModelStore
{
    private const string DefaultModelKey = "GunDemo.CombatDebug.DefaultModelId";

    public static string Load()
    {
        return EditorPrefs.GetString(DefaultModelKey, string.Empty);
    }

    public static void Save(string modelId)
    {
        if (string.IsNullOrEmpty(modelId))
        {
            EditorPrefs.DeleteKey(DefaultModelKey);
            return;
        }

        EditorPrefs.SetString(DefaultModelKey, modelId);
    }

    public static void Clear()
    {
        EditorPrefs.DeleteKey(DefaultModelKey);
    }
}
