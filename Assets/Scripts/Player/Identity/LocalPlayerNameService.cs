using System;
using UnityEngine;

public static class LocalPlayerNameService
{
    private const string PlayerPrefsKey = "gundemo.local_player.name.v1";
    private const int MaxLength = 16;

    public static event Action<string> Changed;

    public static string CurrentName
    {
        get
        {
            AccountDataService account = AccountDataService.Current;
            if (string.IsNullOrWhiteSpace(account.Identity.Nickname) &&
                account.AccountId == MatchHistoryService.OfflineAccountId &&
                PlayerPrefs.HasKey(PlayerPrefsKey))
            {
                account.Identity.Nickname = PlayerPrefs.GetString(PlayerPrefsKey);
                account.SaveChanged();
            }
            return account.Identity.Nickname ?? string.Empty;
        }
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

        AccountDataService account = AccountDataService.Current;
        account.Identity.Nickname = normalized;
        if (!account.SaveChanged()) return false;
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
