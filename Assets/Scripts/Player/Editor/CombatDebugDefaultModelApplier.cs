using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
internal static class CombatDebugDefaultModelApplier
{
    private const float ApplyTimeoutSeconds = 20f;
    private static double _deadline;
    private static bool _multiplePlayersReported;

    static CombatDebugDefaultModelApplier()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            _deadline = EditorApplication.timeSinceStartup + ApplyTimeoutSeconds;
            _multiplePlayersReported = false;
            EditorApplication.update += ApplyUntilReady;
        }
        else if (change == PlayModeStateChange.ExitingPlayMode)
        {
            EditorApplication.update -= ApplyUntilReady;
        }
    }

    private static void ApplyUntilReady()
    {
        if (Object.FindFirstObjectByType<LobbyCharacterModelCtrl>())
        {
            EditorApplication.update -= ApplyUntilReady;
            return;
        }

        string modelId = CombatDebugDefaultModelStore.Load();
        if (string.IsNullOrEmpty(modelId))
        {
            EditorApplication.update -= ApplyUntilReady;
            return;
        }

        if (EditorApplication.timeSinceStartup > _deadline)
        {
            EditorApplication.update -= ApplyUntilReady;
            Debug.LogWarning("战斗调试：等待本地玩家超时，未应用默认角色。");
            return;
        }

        PlayerInputCtrl localPlayer = FindLocalPlayer();
        if (!localPlayer)
        {
            return;
        }

        PlayerCharacterModelCtrl models =
            localPlayer.GetComponent<PlayerCharacterModelCtrl>();
        if (!models || string.IsNullOrEmpty(models.CurrentModelId) || models.IsSwitching)
        {
            return;
        }

        EditorApplication.update -= ApplyUntilReady;
        if (!string.Equals(models.CurrentModelId, modelId, System.StringComparison.Ordinal))
        {
            _ = models.SwitchModelAsync(modelId);
        }
    }

    private static PlayerInputCtrl FindLocalPlayer()
    {
        PlayerInputCtrl[] players = Object.FindObjectsByType<PlayerInputCtrl>(
            FindObjectsSortMode.None);
        PlayerInputCtrl localPlayer = null;
        int enabledCount = 0;
        for (int i = 0; i < players.Length; i++)
        {
            if (!players[i].enabled)
            {
                continue;
            }

            enabledCount++;
            if (enabledCount == 1)
            {
                localPlayer = players[i];
            }
        }

        if (enabledCount > 1)
        {
            if (!_multiplePlayersReported)
            {
                _multiplePlayersReported = true;
                Debug.LogError("发现多个本地玩家，已放弃应用默认角色");
            }
            return null;
        }

        return localPlayer;
    }
}
