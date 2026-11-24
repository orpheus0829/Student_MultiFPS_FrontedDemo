using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class PlayerLoadoutProfileService
{
    private const string ProfileDirectoryName = "Profiles";
    private const string ProfileFileName = "player-loadout.json";

    private static PlayerLoadoutProfileService _instance;
    private static readonly Dictionary<string, PlayerLoadoutProfileService> ParticipantServices =
        new Dictionary<string, PlayerLoadoutProfileService>(StringComparer.Ordinal);

    private PlayerLoadoutProfile _profile;
    private readonly string _profilePath;

    public static PlayerLoadoutProfileService Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new PlayerLoadoutProfileService();
            }
            return _instance;
        }
    }

    public PlayerLoadoutProfile Profile { get { return _profile; } }
    public string ProfilePath
    {
        get
        {
            return _profilePath;
        }
    }

    public event Action ProfileChanged;

    private PlayerLoadoutProfileService()
        : this(string.Empty)
    {
    }

    private PlayerLoadoutProfileService(string participantId)
    {
        string fileName = string.IsNullOrWhiteSpace(participantId)
            ? ProfileFileName
            : "player-loadout-" + SanitizeFileName(participantId) + ".json";
        _profilePath = Path.Combine(
            Application.persistentDataPath,
            ProfileDirectoryName,
            fileName);
        _profile = LoadProfile();
    }

    public static PlayerLoadoutProfileService ForInteractor(GameObject interactor)
    {
        if (!interactor || !interactor.TryGetComponent(out RoomPlayerIdentity identity) ||
            string.IsNullOrWhiteSpace(identity.ParticipantId))
        {
            return Instance;
        }
        if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local) && identity == local)
        {
            return Instance;
        }
        if (!ParticipantServices.TryGetValue(
                identity.ParticipantId,
                out PlayerLoadoutProfileService service))
        {
            service = new PlayerLoadoutProfileService(identity.ParticipantId);
            ParticipantServices.Add(identity.ParticipantId, service);
        }
        return service;
    }

    public PlayerLoadoutSnapshot CreateSnapshot()
    {
        return _profile.CreateSnapshot();
    }

    public PlayerLoadoutProfile CreateEditableCopy()
    {
        PlayerLoadoutProfile copy = JsonUtility.FromJson<PlayerLoadoutProfile>(
            JsonUtility.ToJson(_profile));
        if (copy == null)
        {
            copy = PlayerLoadoutProfile.CreateDefault();
        }
        copy.Normalize();
        return copy;
    }

    public bool ApplyEditedProfile(
        PlayerLoadoutProfile editedProfile,
        bool saveImmediately = true)
    {
        if (editedProfile == null)
        {
            return false;
        }
        PlayerLoadoutProfile copy = JsonUtility.FromJson<PlayerLoadoutProfile>(
            JsonUtility.ToJson(editedProfile));
        if (copy == null)
        {
            return false;
        }
        copy.Normalize();
        _profile = copy;
        if (saveImmediately && !Save())
        {
            return false;
        }
        ProfileChanged?.Invoke();
        return true;
    }

    public bool IsBombWeaponAllowed(BombShopColumn column, string resourceId)
    {
        return CreateSnapshot().IsBombWeaponAllowed(column, resourceId);
    }

    /// <summary>
    /// 资源 ID 按选择时间从旧到新传入；超过三个时自动移除最早选择项。
    /// </summary>
    public void SetBombSelection(
        BombShopColumn column,
        IEnumerable<string> orderedResourceIds,
        bool saveImmediately = true)
    {
        _profile.SetBombSelection(column, orderedResourceIds);
        Commit(saveImmediately);
    }

    public bool SetRegularPlan(
        int planNumber,
        string sidearmResourceId,
        string primaryResourceId,
        bool saveImmediately = true)
    {
        if (!_profile.SetRegularPlan(
                planNumber,
                sidearmResourceId,
                primaryResourceId))
        {
            return false;
        }
        Commit(saveImmediately);
        return true;
    }

    public RegularLoadoutPlan CreateRegularPlan(bool saveImmediately = true)
    {
        RegularLoadoutPlan plan = _profile.CreateRegularPlan();
        if (plan == null)
        {
            return null;
        }
        Commit(saveImmediately);
        return plan;
    }

    public bool DeleteRegularPlan(int planNumber, bool saveImmediately = true)
    {
        if (!_profile.DeleteRegularPlan(planNumber))
        {
            return false;
        }
        Commit(saveImmediately);
        return true;
    }

    public bool SetActiveRegularPlan(int planNumber, bool saveImmediately = true)
    {
        if (!_profile.SetActiveRegularPlan(planNumber))
        {
            return false;
        }
        Commit(saveImmediately);
        return true;
    }

    public bool Save()
    {
        try
        {
            string directory = Path.GetDirectoryName(ProfilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
            File.WriteAllText(ProfilePath, JsonUtility.ToJson(_profile, true));
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("保存玩家战备失败：" + exception.Message);
            return false;
        }
    }

    private PlayerLoadoutProfile LoadProfile()
    {
        try
        {
            if (!File.Exists(ProfilePath))
            {
                return PlayerLoadoutProfile.CreateDefault();
            }
            string json = File.ReadAllText(ProfilePath);
            PlayerLoadoutProfile loaded = JsonUtility.FromJson<PlayerLoadoutProfile>(json);
            if (loaded == null)
            {
                return PlayerLoadoutProfile.CreateDefault();
            }
            loaded.Normalize();
            return loaded;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("读取玩家战备失败，使用默认战备：" + exception.Message);
            return PlayerLoadoutProfile.CreateDefault();
        }
    }

    private void Commit(bool saveImmediately)
    {
        _profile.Normalize();
        if (saveImmediately)
        {
            Save();
        }
        ProfileChanged?.Invoke();
    }

    private static string SanitizeFileName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        char[] characters = value.Trim().ToCharArray();
        for (int i = 0; i < characters.Length; i++)
        {
            if (Array.IndexOf(invalid, characters[i]) >= 0)
            {
                characters[i] = '_';
            }
        }
        string sanitized = new string(characters);
        return sanitized.Length > 80 ? sanitized.Substring(0, 80) : sanitized;
    }
}
