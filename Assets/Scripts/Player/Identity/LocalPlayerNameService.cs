using System;
using UnityEngine;

public static class LocalPlayerNameService
{
    private const string PlayerPrefsKey = "gundemo.local_player.name.v1";
    private const int MaxLength = 16;

    public static event Action<string> Changed;

    public static string CurrentName
    {
        get { return PlayerPrefs.GetString(PlayerPrefsKey, string.Empty); }
    }

    public static bool HasName
    {
        get { return !string.IsNullOrWhiteSpace(CurrentName); }
    }

    public static bool TrySetName(string value)
    {
        string normalized = value == null ? string.Empty : value.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxLength)
        {
            return false;
        }

        PlayerPrefs.SetString(PlayerPrefsKey, normalized);
        PlayerPrefs.Save();
        ApplyToActiveLocalPlayer();
        Changed?.Invoke(normalized);
        return true;
    }

    public static void ApplyToActiveLocalPlayer()
    {
        if (!HasName || !RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity identity) ||
            !identity.PlayerInfo)
        {
            return;
        }

        identity.PlayerInfo.SetPlayerName(CurrentName);
    }
}
