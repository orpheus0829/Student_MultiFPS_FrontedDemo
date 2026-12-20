using System;

public enum MatchParticipantChangeKind
{
    Health,
    Armor,
    Weapons,
    Ammo,
    Throwables,
    Respawn
}

// 每条消息只携带 Kind 对应的数据。比赛时钟用于排序，模拟时钟用于推算计时器。
[Serializable]
public struct MatchParticipantChange
{
    public MatchParticipantChangeKind Kind;
    public int Slot;
    public int RoundIndex;
    public double MatchTime;
    public double SimulationTime;

    public CharacterHealthSimulationState Health;
    public float Armor;
    public bool HasHelmet;

    public string PrimaryWeaponResourceId;
    public string SidearmWeaponResourceId;
    public int CurrentWeaponIndex;
    public bool HasBombSlot;
    public WeaponRespawnLoadout RespawnLoadout;
    public string CurrentWeaponId;
    public WeaponAmmoSimulationState Ammo;
    public ThrowableInventoryState Throwables;

    public string SpawnZoneObjectId;
    public bool AutoRespawnEnabled;
    public float RespawnDelay;
    public float RespawnRemaining;
    public int RespawnQueueOrder;
}
