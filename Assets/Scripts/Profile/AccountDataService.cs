using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public interface IAccountDataStorage
{
    bool TryRead(string accountId, out string json);
    bool TryWrite(string accountId, string json);
}

public sealed class LocalAccountDataStorage : IAccountDataStorage
{
    private readonly string _directory;

    public LocalAccountDataStorage(string directory)
    {
        _directory = directory;
    }

    public bool TryRead(string accountId, out string json)
    {
        json = null;
        string path = GetPath(accountId);
        if (!File.Exists(path))
        {
            return true;
        }
        try
        {
            json = File.ReadAllText(path);
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("读取账户数据失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    public bool TryWrite(string accountId, string json)
    {
        string path = GetPath(accountId);
        string temporaryPath = path + ".tmp";
        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(temporaryPath, json);
            if (File.Exists(path))
            {
                File.Replace(temporaryPath, path, path + ".bak");
            }
            else
            {
                File.Move(temporaryPath, path);
            }
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("保存账户数据失败，原文件保留：" + exception.Message);
            return false;
        }
    }

    private string GetPath(string accountId)
    {
        using (SHA256 algorithm = SHA256.Create())
        {
            byte[] hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(accountId));
            StringBuilder name = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
            {
                name.Append(hash[i].ToString("x2"));
            }
            return Path.Combine(_directory, name + ".json");
        }
    }
}

[Serializable]
public sealed class AccountIdentityData
{
    public string Nickname;
    public string LastModelId;
}

[Serializable]
public sealed class AccountInputActivationData
{
    public string Action;
    public int Mode;
}

[Serializable]
public sealed class AccountInputBindingData
{
    public string CatalogKey;
    public string OverridesJson;
}

[Serializable]
public sealed class AccountPreferencesData
{
    public List<AccountInputBindingData> Bindings =
        new List<AccountInputBindingData>();
    public List<AccountInputActivationData> ActivationModes =
        new List<AccountInputActivationData>();
    public float[] Volumes;
}

[Serializable]
public sealed class AccountRangeData
{
    public bool HasSavedLayout;
    public List<RangeTargetEditData> Targets = new List<RangeTargetEditData>();
}

[Serializable]
public sealed class AccountDataDocument
{
    public int Version = 1;
    public string AccountId;
    public AccountIdentityData Identity = new AccountIdentityData();
    public AccountPreferencesData Preferences = new AccountPreferencesData();
    public PlayerLoadoutProfile Loadout;
    public AccountRangeData ShootingRange = new AccountRangeData();
    public List<MatchHistoryRecord> MatchHistory;
}

public sealed class AccountDataService
{
    private const string OfflineAccountId = "offline.local";
    private static readonly Dictionary<string, AccountDataService> Accounts =
        new Dictionary<string, AccountDataService>(StringComparer.Ordinal);
    private static IAccountDataStorage _storage;

    private readonly string _accountId;
    private readonly AccountDataDocument _data;
    private readonly bool _canSave;
    private bool _dirty;

    public string AccountId { get { return _accountId; } }
    public bool CanSave { get { return _canSave; } }
    public AccountIdentityData Identity { get { return _data.Identity; } }
    public AccountPreferencesData Preferences { get { return _data.Preferences; } }
    public AccountRangeData ShootingRange { get { return _data.ShootingRange; } }
    public PlayerLoadoutProfile Loadout { get { return _data.Loadout; } }
    public List<MatchHistoryRecord> MatchHistory { get { return _data.MatchHistory; } }

    public static AccountDataService Current
    {
        get { return ForAccount(MatchHistoryService.ActiveAccountId); }
    }

    private AccountDataService(string accountId)
    {
        _accountId = accountId;
        if (Storage.TryRead(accountId, out string json))
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                _data = new AccountDataDocument { AccountId = accountId };
                _canSave = true;
            }
            else
            {
                try
                {
                    AccountDataDocument loaded = JsonUtility.FromJson<AccountDataDocument>(json);
                    if (loaded != null && loaded.Version == 1 &&
                        string.Equals(loaded.AccountId, accountId, StringComparison.Ordinal))
                    {
                        _data = loaded;
                        _canSave = true;
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogError("账户数据无法解析，原文件保留：" + exception.Message);
                }
            }
        }
        if (_data == null)
        {
            Debug.LogError("账户数据未能安全加载，本次禁止覆盖存档：" + accountId);
            _data = new AccountDataDocument { AccountId = accountId };
        }
        if (_data.Identity == null) _data.Identity = new AccountIdentityData();
        if (_data.Preferences == null) _data.Preferences = new AccountPreferencesData();
        if (_data.Preferences.ActivationModes == null)
            _data.Preferences.ActivationModes = new List<AccountInputActivationData>();
        if (_data.Preferences.Bindings == null)
            _data.Preferences.Bindings = new List<AccountInputBindingData>();
        if (_data.ShootingRange == null) _data.ShootingRange = new AccountRangeData();
        if (_data.ShootingRange.Targets == null)
            _data.ShootingRange.Targets = new List<RangeTargetEditData>();
    }

    public static AccountDataService ForAccount(string accountId)
    {
        string key = string.IsNullOrWhiteSpace(accountId)
            ? OfflineAccountId : accountId.Trim();
        if (!Accounts.TryGetValue(key, out AccountDataService service))
        {
            service = new AccountDataService(key);
            Accounts.Add(key, service);
        }
        return service;
    }

    public static void ConfigureStorage(IAccountDataStorage storage)
    {
        if (storage == null) throw new ArgumentNullException(nameof(storage));
        if (Accounts.Count != 0)
            throw new InvalidOperationException("账户已加载，不能中途更换存储端。");
        _storage = storage;
    }

    public bool Save()
    {
        if (!_canSave) return false;
        if (!_dirty) return true;
        if (!Storage.TryWrite(_accountId, JsonUtility.ToJson(_data, true))) return false;
        _dirty = false;
        return true;
    }

    public bool SaveChanged()
    {
        _dirty = true;
        return Save();
    }

    public bool SetLoadout(PlayerLoadoutProfile profile, bool saveImmediately = true)
    {
        if (profile == null || !_canSave) return false;
        _data.Loadout = profile;
        _dirty = true;
        return !saveImmediately || Save();
    }

    public bool SetMatchHistory(List<MatchHistoryRecord> records)
    {
        if (records == null || !_canSave) return false;
        _data.MatchHistory = records;
        return SaveChanged();
    }

    public bool SetRangeLayout(List<RangeTargetEditData> targets)
    {
        if (targets == null || !_canSave) return false;
        _data.ShootingRange.Targets = targets;
        _data.ShootingRange.HasSavedLayout = true;
        return SaveChanged();
    }

    public static void SaveAll()
    {
        foreach (AccountDataService service in Accounts.Values)
        {
            service.Save();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        _ = Current;
        InputMgr.BindingStorageFactory = CreateInputBindingStorage;
        InputMgr.ActivationStorageFactory = CreateInputActivationStorage;
        AudioMgr.VolumeStorageFactory = CreateAudioVolumeStorage;
        Application.quitting -= SaveAll;
        Application.quitting += SaveAll;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntime()
    {
        Application.quitting -= SaveAll;
        Accounts.Clear();
        _storage = null;
        InputMgr.BindingStorageFactory = null;
        InputMgr.ActivationStorageFactory = null;
        AudioMgr.VolumeStorageFactory = null;
    }

    private static IInputBindingStorage CreateInputBindingStorage(string catalogKey)
    {
        return new AccountInputBindingStorage(Current, catalogKey);
    }

    private static IInputActivationStorage CreateInputActivationStorage()
    {
        return new AccountInputActivationStorage(Current);
    }

    private static IAudioVolumeStorage CreateAudioVolumeStorage()
    {
        return new AccountAudioVolumeStorage(Current);
    }

    private static IAccountDataStorage Storage
    {
        get
        {
            if (_storage == null)
            {
                _storage = new LocalAccountDataStorage(Path.Combine(
                    Application.persistentDataPath, "Profiles", "Accounts"));
            }
            return _storage;
        }
    }
}
