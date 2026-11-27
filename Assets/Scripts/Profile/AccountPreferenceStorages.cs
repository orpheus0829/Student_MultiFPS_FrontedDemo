using System;
using UnityEngine;

public sealed class AccountInputBindingStorage : IInputBindingStorage
{
    private readonly AccountDataService _account;
    private readonly string _catalogKey;

    public AccountInputBindingStorage(AccountDataService account, string catalogKey)
    {
        _account = account;
        _catalogKey = catalogKey;
    }

    public bool TryLoad(out string json)
    {
        AccountInputBindingData entry = FindEntry();
        if (entry != null)
        {
            json = entry.OverridesJson;
            return !string.IsNullOrWhiteSpace(json);
        }

        PlayerPrefsInputBindingStorage legacy =
            new PlayerPrefsInputBindingStorage(_catalogKey);
        if (!legacy.TryLoad(out json)) return false;
        Save(json);
        return true;
    }

    public void Save(string json)
    {
        if (!_account.CanSave) return;
        AccountInputBindingData entry = FindEntry();
        if (entry == null)
        {
            entry = new AccountInputBindingData { CatalogKey = _catalogKey };
            _account.Preferences.Bindings.Add(entry);
        }
        entry.OverridesJson = json ?? string.Empty;
        _account.SaveChanged();
    }

    public void Delete()
    {
        Save(string.Empty);
    }

    private AccountInputBindingData FindEntry()
    {
        for (int i = 0; i < _account.Preferences.Bindings.Count; i++)
        {
            AccountInputBindingData entry = _account.Preferences.Bindings[i];
            if (entry != null && string.Equals(entry.CatalogKey,
                _catalogKey, StringComparison.Ordinal)) return entry;
        }
        return null;
    }
}

public sealed class AccountInputActivationStorage : IInputActivationStorage
{
    private readonly AccountDataService _account;

    public AccountInputActivationStorage(AccountDataService account)
    {
        _account = account;
    }

    public bool TryLoad(string key, out int mode)
    {
        AccountInputActivationData entry = FindEntry(key);
        if (entry != null)
        {
            mode = entry.Mode;
            return mode >= 0;
        }

        PlayerPrefsInputActivationStorage legacy =
            new PlayerPrefsInputActivationStorage();
        if (!legacy.TryLoad(key, out mode)) return false;
        Save(key, mode);
        return true;
    }

    public void Save(string key, int mode)
    {
        if (!_account.CanSave) return;
        AccountInputActivationData entry = FindEntry(key);
        if (entry == null)
        {
            entry = new AccountInputActivationData { Action = key };
            _account.Preferences.ActivationModes.Add(entry);
        }
        entry.Mode = mode;
        _account.SaveChanged();
    }

    public void Delete(string key)
    {
        Save(key, -1);
    }

    private AccountInputActivationData FindEntry(string key)
    {
        for (int i = 0; i < _account.Preferences.ActivationModes.Count; i++)
        {
            AccountInputActivationData entry = _account.Preferences.ActivationModes[i];
            if (entry != null && string.Equals(entry.Action, key,
                StringComparison.Ordinal)) return entry;
        }
        return null;
    }
}

public sealed class AccountAudioVolumeStorage : IAudioVolumeStorage
{
    private readonly AccountDataService _account;

    public AccountAudioVolumeStorage(AccountDataService account)
    {
        _account = account;
    }

    public bool TryLoad(GJAudioVolumeChannel channel, out float volume)
    {
        int index = (int)channel;
        float[] saved = _account.Preferences.Volumes;
        if (saved != null && index >= 0 && index < saved.Length && saved[index] >= 0f)
        {
            volume = saved[index];
            return true;
        }

        PlayerPrefsAudioVolumeStorage legacy = new PlayerPrefsAudioVolumeStorage();
        if (!legacy.TryLoad(channel, out volume)) return false;
        Save(channel, volume);
        return true;
    }

    public void Save(GJAudioVolumeChannel channel, float volume)
    {
        if (!_account.CanSave) return;
        int index = (int)channel;
        if (index < 0 || index > 31) return;
        if (_account.Preferences.Volumes == null ||
            _account.Preferences.Volumes.Length <= index)
        {
            float[] values = new float[Math.Max(index + 1, 6)];
            for (int i = 0; i < values.Length; i++) values[i] = -1f;
            if (_account.Preferences.Volumes != null)
                Array.Copy(_account.Preferences.Volumes, values,
                    _account.Preferences.Volumes.Length);
            _account.Preferences.Volumes = values;
        }
        _account.Preferences.Volumes[index] = Mathf.Clamp01(volume);
        _account.SaveChanged();
    }

    public void Flush()
    {
        _account.Save();
    }
}
