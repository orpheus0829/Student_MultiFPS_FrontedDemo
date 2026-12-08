using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct MatchReplayTimestamp
{
    public double MatchTime;
    public int RoundIndex;
    public double RoundTime;
    public long Tick;
    public long Sequence;
}

[Serializable]
public sealed class GameplaySimulationStep
{
    public string TargetId;
    public string MethodName;
    public int FrameCount;
    public float DeltaTime;
    public float UnscaledDeltaTime;
    public float TimeScale;
    public double Time;
    public double UnscaledTime;
}

public enum MatchReplayInstructionKind
{
    Step = 0,
    Operation = 1,
    Bootstrap = 2,
    AsyncContinuation = 3,
    Lifecycle = 4
}

[Serializable]
public sealed class MatchReplayInstruction
{
    public MatchReplayTimestamp Stamp;
    public MatchReplayInstructionKind Kind;
    public int ActorSlot = -1;
    public int BootstrapIndex = -1;
    public string ContinuationId;
    public GameplaySimulationStep Step;
    public GameplayOperation Operation;
    public GameplayMatchLifecycleState Lifecycle;
}

[Serializable]
public sealed class MatchReplayActorBootstrap
{
    public int Slot;
    public int Team;
    public int Score;
    public int Kills;
    public string PlayerName;
    public string ModelId;
    public AccountAccessoryData Accessories = new AccountAccessoryData();
    public string GloveSkinResourceId;
    public string PrefabResourceId = "character.ai_player.prefab";
    public Vector3 Position;
    public Quaternion Rotation;
    public Quaternion CameraRotation;
    public FirstPersonCameraSimulationState Camera;
    public FirstPersonCameraMotionSimulationState CameraMotion;
    public string PrimaryWeaponResourceId;
    public string SidearmWeaponResourceId;
    public int CurrentWeaponIndex;
    public float Health;
    public float MaxHealth;
    public CharacterHealthSimulationState HealthState;
    public float Armor;
    public bool HasHelmet;
    public int MagazineAmmo;
    public int ReserveAmmo;
    public bool IsAlive;
    public bool IsThirdPerson;
    public bool MovementLocked;
    public CombatVoiceSimulationState Voice;
    public GameplayOperation[] InitialInputs = Array.Empty<GameplayOperation>();
    public PlayerMoveSimulationState Move;
    public PlayerAimSimulationState Aim;
    public WeaponCombatSimulationState Combat;
    public WeaponActionSimulationState Action;
    public PlayerAnimationSimulationState Animation;
    public PlayerKinemationSimulationState Kinemation;
    public MatchReplaySpawnProtection Protection;
}

[Serializable]
public sealed class MatchReplaySpawnProtection
{
    public bool Enabled;
    public string ZoneId;
    public bool HoldWhileInside;
    public float Duration;
    public float ExitGraceDuration;
    public float RemainingTime;
}

[Serializable]
public sealed class MatchReplayBootstrap
{
    public MatchReplayTimestamp Stamp;
    public GameplaySimulationStep Clock;
    public string SceneName;
    public ModeKind Mode;
    public uint RandomState;
    public uint PresentationRandomState;
    public MatchState MatchState;
    public int FriendlyScore;
    public int HostileScore;
    public int FriendlyTeam = -1;
    public int CompletedRoundCount;
    public int TotalRoundCount;
    public float RoundTimeRemaining;
    public float RuleTimeRemaining;
    public bool HasTimeLimit;
    public List<MatchReplayActorBootstrap> Actors = new List<MatchReplayActorBootstrap>();
    public List<MatchReplayWorldBootstrap> WorldObjects = new List<MatchReplayWorldBootstrap>();
    public List<GameplaySpawnSequence> SpawnSequences = new List<GameplaySpawnSequence>();
    public MatchReplayBombBootstrap Bomb;
}

[Serializable]
public sealed class MatchReplayWorldBootstrap
{
    public string ObjectId;
    public string SourcePath;
    public Vector3 LocalPosition;
    public Quaternion LocalRotation;
    public Vector3 LocalScale;
    public bool ActiveSelf;
    public bool HasDoor;
    public DoorSimulationState Door;
    public bool HasHealth;
    public CharacterHealthSimulationState HealthState;
    public float Health;
    public float MaxHealth;
    public bool IsAlive;
    public bool HasRangeTarget;
    public RangeTargetSimulationState RangeTarget;
}
