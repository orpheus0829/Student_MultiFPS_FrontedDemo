using System;

public enum KillFeedKind
{
    Neutral = 0,
    LocalKill = 1,
    Assist = 2
}

[Serializable]
public struct KillFeedMessage
{
    private readonly PlayerInfo _killer;
    private readonly PlayerInfo _victim;
    private readonly string _killerName;
    private readonly string _victimName;
    private readonly string _weaponSpriteToken;
    private readonly bool _isHeadshot;
    private readonly KillFeedKind _kind;

    public PlayerInfo Killer { get { return _killer; } }
    public PlayerInfo Victim { get { return _victim; } }

    public string KillerName
    {
        get
        {
            return _killerName;
        }
    }

    public string VictimName
    {
        get
        {
            return _victimName;
        }
    }

    public string WeaponSpriteToken
    {
        get
        {
            return _weaponSpriteToken;
        }
    }

    public bool IsHeadshot
    {
        get
        {
            return _isHeadshot;
        }
    }

    public KillFeedKind Kind { get { return _kind; } }
    public KillFeedMessage(
        string killerName,
        string victimName,
        string weaponSpriteToken,
        bool isHeadshot)
    {
        _killer = null;
        _victim = null;
        _killerName = killerName;
        _victimName = victimName;
        _weaponSpriteToken = weaponSpriteToken;
        _isHeadshot = isHeadshot;
        _kind = KillFeedKind.Neutral;
    }

    public KillFeedMessage(
        string killerName,
        string victimName,
        string weaponSpriteToken,
        bool isHeadshot,
        KillFeedKind kind)
    {
        _killer = null;
        _victim = null;
        _killerName = killerName;
        _victimName = victimName;
        _weaponSpriteToken = weaponSpriteToken;
        _isHeadshot = isHeadshot;
        _kind = kind;
    }

    public KillFeedMessage(
        PlayerInfo killer,
        PlayerInfo victim,
        string weaponSpriteToken,
        bool isHeadshot,
        KillFeedKind kind)
    {
        _killer = killer;
        _victim = victim;
        _killerName = killer ? killer.PlayerName : string.Empty;
        _victimName = victim ? victim.PlayerName : string.Empty;
        _weaponSpriteToken = weaponSpriteToken;
        _isHeadshot = isHeadshot;
        _kind = kind;
    }
}
