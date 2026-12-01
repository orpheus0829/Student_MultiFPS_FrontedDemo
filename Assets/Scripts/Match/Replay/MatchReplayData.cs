using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class MatchReplayActorFrame
{
    public int Slot;
    public string PlayerName;
    public string ModelId;
    public string BodyResourceId;
    public string ArmsResourceId;
    public string WeaponResourceId;
    // 玩家玩法根与第三人称可视根不是同一个 Transform。回放必须分别记录，
    // 否则 PlayerAnimationView 恢复本地高度时会把角色吸回赛后舞台原点。
    public bool HasBodyRootPose;
    public Vector3 BodyRootLocalPosition;
    public Quaternion BodyRootLocalRotation;
    public Vector3 BodyRootLocalScale;
    public bool HasFirstPersonRootCameraPose;
    public Vector3 FirstPersonRootCameraLocalPosition;
    public Quaternion FirstPersonRootCameraLocalRotation;
    public Vector3 FirstPersonRootCameraLocalScale;
    public bool HasFirstPersonWeaponPose;
    public Vector3 FirstPersonWeaponLocalPosition;
    public Quaternion FirstPersonWeaponLocalRotation;
    public Vector3 FirstPersonWeaponLocalScale;
    // 第一人称武器的最终画面姿态。程序化 IK 不属于 Animator 状态机，
    // 因此用相机空间记录最终枪械根，回放时不再猜测腕骨坐标轴。
    public bool HasFirstPersonWeaponCameraPose;
    public Vector3 FirstPersonWeaponCameraLocalPosition;
    public Quaternion FirstPersonWeaponCameraLocalRotation;
    public Vector3 FirstPersonWeaponCameraLocalScale;
    public bool HasFirstPersonWeaponMountPose;
    public Vector3 FirstPersonWeaponMountLocalPosition;
    public Quaternion FirstPersonWeaponMountLocalRotation;
    public Vector3 FirstPersonWeaponMountLocalScale;
    public Vector3 FirstPersonWeaponHandLocalPosition;
    public Quaternion FirstPersonWeaponHandLocalRotation;
    public Vector3 FirstPersonWeaponHandLocalScale;
    public Vector3 FirstPersonWeaponIkRootLocalPosition;
    public Quaternion FirstPersonWeaponIkRootLocalRotation;
    public Vector3 FirstPersonWeaponIkRootLocalScale;
    public bool HasFirstPersonAnimatorPose;
    public Vector3 FirstPersonAnimatorLocalPosition;
    public Quaternion FirstPersonAnimatorLocalRotation;
    public Vector3 FirstPersonAnimatorLocalScale;
    // 第一人称 KINEMATION 的最终双臂骨骼快照。路径相对第一人称 Animator 根。
    public string[] FirstPersonProceduralBonePaths = Array.Empty<string>();
    public Vector3[] FirstPersonProceduralBoneLocalPositions = Array.Empty<Vector3>();
    public Quaternion[] FirstPersonProceduralBoneLocalRotations = Array.Empty<Quaternion>();
    public Vector3[] FirstPersonProceduralBoneLocalScales = Array.Empty<Vector3>();
    public Vector2 Move;
    public float MoveSpeed;
    public bool IsGrounded;
    public float VerticalSpeed;
    public bool IsSprinting;
    public bool IsVaulting;
    public bool IsSliding;
    public float ThirdPersonUpperBodyPitch;
    public bool HasThirdPersonWeaponPose;
    public Vector3 ThirdPersonWeaponHandLocalPosition;
    public Quaternion ThirdPersonWeaponHandLocalRotation;
    public Vector3 ThirdPersonWeaponHandLocalScale;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 CameraPosition;
    public Quaternion CameraRotation;
    public float CameraFieldOfView;
    public float HealthNormalized;
    public float AimProgress;
    public float CrosshairSpreadDegrees;
    public int MagazineAmmo;
    public int ReserveAmmo;
    public int AnimatorStateHash;
    public float AnimatorNormalizedTime;
    public int[] AnimatorLayerStateHashes = Array.Empty<int>();
    public float[] AnimatorLayerNormalizedTimes = Array.Empty<float>();
    public int[] FirstPersonLayerStateHashes = Array.Empty<int>();
    public float[] FirstPersonLayerNormalizedTimes = Array.Empty<float>();
    public int FirstPersonWeaponStateHash;
    public float FirstPersonWeaponNormalizedTime;
    public int WeaponActionType = -1;
    public float WeaponActionProgress;
    public float ArmorNormalized;
    public bool HasHelmet;
    public bool IsBombSelected;
    public bool IsBombPlanting;
    public bool IsMeleeActive;
    public float MeleeProgress;
    public bool IsAlive;
    public bool IsThirdPerson;
}

[Serializable]
public sealed class MatchReplayBombFrame
{
    public bool Exists;
    public BombEntityState State;
    public Vector3 Position;
    public Quaternion Rotation;
    public Vector3 Scale;
    public int CarrierSlot = -1;
    public int DefuserSlot = -1;
}

[Serializable]
public sealed class MatchReplayFrame
{
    public double Time;
    public MatchState MatchState;
    public int FriendlyScore;
    public int HostileScore;
    public int FriendlyAlive;
    public int HostileAlive;
    public int CompletedRoundCount;
    public int TotalRoundCount;
    public float RoundTimeRemaining;
    public MatchReplayBombFrame Bomb = new MatchReplayBombFrame();
    public List<MatchReplayActorFrame> Actors = new List<MatchReplayActorFrame>();
}

public enum MatchReplayEventType
{
    Damage = 0,
    Shot = 1,
    Subtitle = 2,
    Respawn = 3,
    Projectile = 4
}

[Serializable]
public sealed class MatchReplayEvent
{
    public MatchReplayEventType Type;
    public double Time;
    public int AttackerSlot = -1;
    public int VictimSlot = -1;
    public string WeaponResourceId;
    public string WeaponName;
    // TMP 击杀播报图集中的稳定精灵名称。它与面向玩家显示的武器名不是同一字段。
    public string WeaponSpriteToken;
    public Vector3 HitPoint;
    public Vector3 HitDirection;
    public Vector3 Origin;
    public Vector3 Direction;
    public float ProjectileSpeed;
    public float ProjectileTravelDistance;
    public float Damage;
    public bool WasHeadshot;
    public bool WasKill;
    public string SpeakerName;
    public string SubtitleText;
    public float SubtitleDuration;
    public float SubtitleHearingDistance;
}

[Serializable]
public sealed class MatchReplayClip
{
    public const int CurrentVersion = 12;

    public int Version = CurrentVersion;
    public string ModeId;
    public string MapId;
    // 回放相机与替身跟随实际行动身体；身份、pose 和最终 KDA 读取归属槽位。
    public int HighlightSlot = -1;
    public int HighlightOwnerSlot = -1;
    public string HighlightPlayerName;
    public int FinalKills;
    public int FinalDeaths;
    public int FinalAssists;
    public double StartTime;
    public double PeakTime;
    public double EndTime;
    public List<MatchReplayFrame> Frames = new List<MatchReplayFrame>();
    public List<MatchReplayEvent> Events = new List<MatchReplayEvent>();

    public float Duration
    {
        get { return Mathf.Max(0f, (float)(EndTime - StartTime)); }
    }

    public bool IsValid
    {
        get
        {
            return Version == CurrentVersion && HighlightSlot >= 0 &&
                HighlightOwnerSlot >= 0 && Frames != null && Frames.Count > 1;
        }
    }
}

public interface IMatchReplayTransport
{
    void Publish(MatchReplayClip clip);
    bool TryGetAuthoritativeClip(out MatchReplayClip clip);
}

public sealed class LocalMatchReplayTransport : IMatchReplayTransport
{
    private MatchReplayClip _clip;

    public void Publish(MatchReplayClip clip)
    {
        _clip = clip;
    }

    public bool TryGetAuthoritativeClip(out MatchReplayClip clip)
    {
        clip = _clip;
        return clip != null && clip.IsValid;
    }
}

/// <summary>
/// 回放轨迹连续性门禁。出生、复活、回合换边和位置纠正都属于离散跳变，
/// 只能在采样边界瞬切，不能把两个点连成一条空中飞行轨迹。
/// </summary>
public static class MatchReplayPoseUtility
{
    private const float MaximumContinuousHorizontalSpeed = 20f;
    private const float MaximumContinuousVerticalSpeed = 12f;
    private const float MaximumContinuousStepDistance = 3f;

    public static bool CanInterpolate(
        MatchReplayActorFrame current,
        MatchReplayActorFrame next,
        double sampleDeltaTime,
        bool sameMatchState)
    {
        if (current == null || next == null || !sameMatchState ||
            current.IsAlive != next.IsAlive || sampleDeltaTime <= 0d)
        {
            return false;
        }

        Vector3 delta = next.Position - current.Position;
        if (delta.sqrMagnitude > MaximumContinuousStepDistance *
            MaximumContinuousStepDistance)
        {
            return false;
        }

        float seconds = Mathf.Max(0.0001f, (float)sampleDeltaTime);
        float horizontalSpeed = new Vector2(delta.x, delta.z).magnitude / seconds;
        float verticalSpeed = Mathf.Abs(delta.y) / seconds;
        return horizontalSpeed <= MaximumContinuousHorizontalSpeed &&
            verticalSpeed <= MaximumContinuousVerticalSpeed;
    }
}

public static class MatchReplayLifeUtility
{
    public static bool IsRespawnTransition(
        MatchReplayActorFrame previous,
        MatchReplayActorFrame current)
    {
        return previous != null && current != null &&
            previous.Slot == current.Slot && !previous.IsAlive && current.IsAlive;
    }
}
