using System;
using UnityEngine;

public enum GameplayOperationKind
{
    Input = 0,
    AimDirection = 1,
    Interaction = 2,
    Signal = 3,
    Purchase = 4,
    WeaponSelection = 5,
    Respawn = 6,
    Authority = 7,
    SpawnProtection = 8,
    MovementLock = 9,
    CameraControl = 10,
    AccessoryEquipment = 11,
    GloveSkin = 12
}

[Serializable]
public struct GameplayOperation
{
    public GameplayOperationKind Kind;
    public GJInputAction Action;
    public PlayerInputPhase Phase;
    public Vector2 Value;
    public Vector3 Origin;
    public Vector3 Direction;
    public string TargetId;
    public string ResourceId;
    public string StringValue;
    public int IntValue;
    public bool BoolValue;
    public MatchReplaySpawnProtection Protection;
}
