using System.ComponentModel;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

public enum FirstPersonCameraEffectType
{
    [InspectorName("向上短冲击")] PunchUp,
    [InspectorName("向下短冲击")] PunchDown,
    [InspectorName("向左短冲击")] PunchLeft,
    [InspectorName("向右短冲击")] PunchRight,
    [InspectorName("向前短冲击")] PunchForward,
    [InspectorName("向后短冲击")] PunchBack,
    [InspectorName("左倾短冲击")] RollLeft,
    [InspectorName("右倾短冲击")] RollRight,
    [InspectorName("左斜冲击")] DiagonalLeft,
    [InspectorName("右斜冲击")] DiagonalRight,
    [InspectorName("双拍冲击")] DoublePunch,
    [InspectorName("水平摆动")] HorizontalSway,
    [InspectorName("垂直摆动")] VerticalSway,
    [InspectorName("轻微颤动")] LightTremor,
    [InspectorName("沉重颤动")] HeavyTremor,
    [InspectorName("向左瞟视")] GlanceLeft,
    [InspectorName("向右瞟视")] GlanceRight,
    [InspectorName("向上瞟视")] GlanceUp,
    [InspectorName("向下瞟视")] GlanceDown,
    [InspectorName("自定义瞟视")] CustomGlance,
    [InspectorName("自定义冲击")] CustomPunch,
    [InspectorName("左上瞟视")] GlanceUpperLeft,
    [InspectorName("右上瞟视")] GlanceUpperRight,
    [InspectorName("左下瞟视")] GlanceLowerLeft,
    [InspectorName("右下瞟视")] GlanceLowerRight,
    [InspectorName("向前探视")] GlanceForward,
    [InspectorName("向后缩视")] GlanceBackward,
    [InspectorName("左右交替晃动")] AlternatingSway,
    [InspectorName("轻微呼吸起伏")] BreathingSway
}

public enum FirstPersonCameraEffectTiming
{
    [InspectorName("片段起点触发")] AtClipStart,
    [InspectorName("延展至整个片段")] FillClip
}

public enum FirstPersonCameraEffectEase
{
    [InspectorName("匀速")] Linear,
    [InspectorName("先慢后快")] EaseIn,
    [InspectorName("先快后慢")] EaseOut,
    [InspectorName("慢快慢")] EaseInOut,
    [InspectorName("自定义曲线")] Custom
}

public enum FirstPersonCameraGlancePhase
{
    [InspectorName("完整往返（旧片段）")] RoundTrip,
    [InspectorName("移出")] MoveOut,
    [InspectorName("停留")] Hold,
    [InspectorName("归位")] Return
}

[DisplayName("第一人称镜头效果片段")]
public sealed class FirstPersonCameraEffectClip : PlayableAsset, ITimelineClipAsset
{
    [Header("效果")]
    [SerializeField] private FirstPersonCameraEffectType _effectType =
        FirstPersonCameraEffectType.PunchDown;
    [SerializeField] private FirstPersonCameraEffectTiming _timing =
        FirstPersonCameraEffectTiming.AtClipStart;
    [SerializeField, Min(0.01f), Tooltip("起点触发时的实际持续时间；整段模式由 Timeline Clip 长度决定。")]
    private float _startEffectDuration = 0.24f;
    [SerializeField, Min(0f)] private float _strength = 1f;

    [Header("自定义方向")]
    [SerializeField, Tooltip("相机局部坐标中的最大位移，单位米。")]
    private Vector3 _customPosition = new Vector3(0.015f, 0f, 0f);
    [SerializeField, Tooltip("相机局部 Pitch/Yaw/Roll，单位度。")]
    private Vector3 _customRotation = new Vector3(0f, 2.4f, 0f);

    [Header("瞟视节奏")]
    [SerializeField] private FirstPersonCameraGlancePhase _glancePhase =
        FirstPersonCameraGlancePhase.RoundTrip;
    [SerializeField, Range(0.05f, 0.8f)] private float _glanceEnterPortion = 0.3f;
    [SerializeField, Range(0f, 0.8f)] private float _glanceHoldPortion = 0.25f;
    [SerializeField] private FirstPersonCameraEffectEase _glanceEase =
        FirstPersonCameraEffectEase.EaseOut;
    [SerializeField] private AnimationCurve _customEase = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Header("摆动节奏")]
    [SerializeField, Range(0.25f, 8f)] private float _cycles = 2f;

    public FirstPersonCameraEffectType EffectType
    {
        get
        {
            return _effectType;
        }
    }

    public FirstPersonCameraGlancePhase GlancePhase
    {
        get
        {
            return _glancePhase;
        }
    }

    public bool IsChainedGlance
    {
        get
        {
            return IsGlance() && _glancePhase != FirstPersonCameraGlancePhase.RoundTrip;
        }
    }

    public ClipCaps clipCaps
    {
        get
        {
            return ClipCaps.Blending;
        }
    }

    public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
    {
        ScriptPlayable<FirstPersonCameraEffectBehaviour> playable =
            ScriptPlayable<FirstPersonCameraEffectBehaviour>.Create(graph);
        playable.GetBehaviour().Clip = this;
        return playable;
    }

    public void SetType(FirstPersonCameraEffectType type)
    {
        _effectType = type;
    }

    public void Evaluate(double localTime, double clipDuration,
        out Vector3 position, out Vector3 rotation)
    {
        position = Vector3.zero;
        rotation = Vector3.zero;
        float duration = _timing == FirstPersonCameraEffectTiming.FillClip
            ? (float)clipDuration
            : _startEffectDuration;
        if (duration <= 0f || localTime < 0d ||
            (localTime > duration && (!IsGlance() ||
            _glancePhase == FirstPersonCameraGlancePhase.RoundTrip)))
        {
            return;
        }

        float progress = Mathf.Clamp01((float)localTime / duration);
        ResolveDirection(out Vector3 directionPosition, out Vector3 directionRotation);
        float weight = IsGlance()
            ? EvaluateGlance(progress)
            : IsOscillation()
                ? EvaluateOscillation(progress)
                : EvaluatePunch(progress);
        position = directionPosition * (_strength * weight);
        rotation = directionRotation * (_strength * weight);
    }

    public float EvaluateGlanceProgress(double localTime, double clipDuration)
    {
        float duration = _timing == FirstPersonCameraEffectTiming.FillClip
            ? (float)clipDuration
            : _startEffectDuration;
        if (duration <= 0f)
        {
            return 1f;
        }
        return Ease(Mathf.Clamp01((float)localTime / duration));
    }

    private bool IsGlance()
    {
        switch (_effectType)
        {
            case FirstPersonCameraEffectType.GlanceLeft:
            case FirstPersonCameraEffectType.GlanceRight:
            case FirstPersonCameraEffectType.GlanceUp:
            case FirstPersonCameraEffectType.GlanceDown:
            case FirstPersonCameraEffectType.CustomGlance:
            case FirstPersonCameraEffectType.GlanceUpperLeft:
            case FirstPersonCameraEffectType.GlanceUpperRight:
            case FirstPersonCameraEffectType.GlanceLowerLeft:
            case FirstPersonCameraEffectType.GlanceLowerRight:
            case FirstPersonCameraEffectType.GlanceForward:
            case FirstPersonCameraEffectType.GlanceBackward:
                return true;
            default:
                return false;
        }
    }

    private bool IsOscillation()
    {
        switch (_effectType)
        {
            case FirstPersonCameraEffectType.HorizontalSway:
            case FirstPersonCameraEffectType.VerticalSway:
            case FirstPersonCameraEffectType.LightTremor:
            case FirstPersonCameraEffectType.HeavyTremor:
            case FirstPersonCameraEffectType.AlternatingSway:
            case FirstPersonCameraEffectType.BreathingSway:
                return true;
            default:
                return false;
        }
    }

    private float EvaluatePunch(float progress)
    {
        // 蓄力极短、迅速顶到位、略微反冲再回正；双拍也保持确定性。
        float pulse = EvaluateSinglePunch(progress);
        if (_effectType == FirstPersonCameraEffectType.DoublePunch)
        {
            pulse = EvaluateSinglePunch(Mathf.Clamp01(progress * 2f)) *
                (progress <= 0.5f ? 1f : 0f) +
                EvaluateSinglePunch(Mathf.Clamp01((progress - 0.5f) * 2f)) *
                (progress >= 0.5f ? 0.65f : 0f);
        }
        return pulse;
    }

    private static float EvaluateSinglePunch(float progress)
    {
        if (progress < 0.18f)
        {
            return progress / 0.18f;
        }
        if (progress < 0.36f)
        {
            return Mathf.Lerp(1f, -0.14f, (progress - 0.18f) / 0.18f);
        }
        float recovery = (progress - 0.36f) / 0.64f;
        return -0.14f * (1f - recovery) * (1f - recovery);
    }

    private float EvaluateOscillation(float progress)
    {
        float envelope = Mathf.Min(1f, progress / 0.12f,
            (1f - progress) / 0.18f);
        float primary = Mathf.Sin(progress * _cycles * Mathf.PI * 2f);
        if (_effectType == FirstPersonCameraEffectType.BreathingSway)
        {
            primary = 0.5f - 0.5f * Mathf.Cos(progress * _cycles * Mathf.PI * 2f);
        }
        else if (_effectType == FirstPersonCameraEffectType.AlternatingSway)
        {
            primary *= Mathf.Cos(progress * Mathf.PI);
        }
        if (_effectType == FirstPersonCameraEffectType.LightTremor ||
            _effectType == FirstPersonCameraEffectType.HeavyTremor)
        {
            primary = 0.72f * primary +
                0.28f * Mathf.Sin(progress * _cycles * Mathf.PI * 4f + 0.6f);
        }
        return Mathf.Max(0f, envelope) * primary;
    }

    private float EvaluateGlance(float progress)
    {
        switch (_glancePhase)
        {
            case FirstPersonCameraGlancePhase.MoveOut:
                return Ease(progress);
            case FirstPersonCameraGlancePhase.Hold:
                return 1f;
            case FirstPersonCameraGlancePhase.Return:
                return 1f - Ease(progress);
        }

        float leaveStart = Mathf.Clamp(_glanceEnterPortion + _glanceHoldPortion,
            _glanceEnterPortion, 0.95f);
        if (progress < _glanceEnterPortion)
        {
            return Ease(progress / _glanceEnterPortion);
        }
        if (progress < leaveStart)
        {
            return 1f;
        }
        return 1f - Ease((progress - leaveStart) / (1f - leaveStart));
    }

    private float Ease(float progress)
    {
        float t = Mathf.Clamp01(progress);
        switch (_glanceEase)
        {
            case FirstPersonCameraEffectEase.EaseIn:
                return t * t;
            case FirstPersonCameraEffectEase.EaseOut:
                return 1f - (1f - t) * (1f - t);
            case FirstPersonCameraEffectEase.EaseInOut:
                return t * t * (3f - 2f * t);
            case FirstPersonCameraEffectEase.Custom:
                if (_customEase == null || _customEase.length == 0)
                {
                    return t;
                }
                float start = _customEase.Evaluate(0f);
                float end = _customEase.Evaluate(1f);
                return Mathf.Abs(end - start) > 0.0001f
                    ? (_customEase.Evaluate(t) - start) / (end - start)
                    : t;
            default:
                return t;
        }
    }

    private void ResolveDirection(out Vector3 position, out Vector3 rotation)
    {
        position = Vector3.zero;
        rotation = Vector3.zero;
        switch (_effectType)
        {
            case FirstPersonCameraEffectType.PunchUp:
                position.y = 0.014f; rotation.x = -1.1f; break;
            case FirstPersonCameraEffectType.PunchDown:
                position.y = -0.018f; rotation.x = 1.3f; break;
            case FirstPersonCameraEffectType.PunchLeft:
                position.x = -0.014f; rotation.y = -0.8f; break;
            case FirstPersonCameraEffectType.PunchRight:
                position.x = 0.014f; rotation.y = 0.8f; break;
            case FirstPersonCameraEffectType.PunchForward:
                position.z = 0.018f; rotation.x = -0.45f; break;
            case FirstPersonCameraEffectType.PunchBack:
                position.z = -0.024f; rotation.x = 0.65f; break;
            case FirstPersonCameraEffectType.RollLeft:
                position.x = -0.008f; rotation.z = 1.1f; break;
            case FirstPersonCameraEffectType.RollRight:
                position.x = 0.008f; rotation.z = -1.1f; break;
            case FirstPersonCameraEffectType.DiagonalLeft:
                position = new Vector3(-0.012f, -0.012f, -0.012f);
                rotation = new Vector3(1f, -0.5f, 0.6f); break;
            case FirstPersonCameraEffectType.DiagonalRight:
                position = new Vector3(0.012f, -0.012f, -0.012f);
                rotation = new Vector3(1f, 0.5f, -0.6f); break;
            case FirstPersonCameraEffectType.DoublePunch:
                position = new Vector3(0f, -0.015f, -0.018f);
                rotation = new Vector3(1.1f, 0f, 0.2f); break;
            case FirstPersonCameraEffectType.HorizontalSway:
                position.x = 0.012f; rotation.y = 0.7f; break;
            case FirstPersonCameraEffectType.VerticalSway:
                position.y = 0.012f; rotation.x = 0.65f; break;
            case FirstPersonCameraEffectType.LightTremor:
                position = new Vector3(0.004f, 0.004f, 0f);
                rotation = new Vector3(0.25f, 0.2f, 0.2f); break;
            case FirstPersonCameraEffectType.HeavyTremor:
                position = new Vector3(0.009f, 0.009f, -0.004f);
                rotation = new Vector3(0.7f, 0.5f, 0.45f); break;
            case FirstPersonCameraEffectType.GlanceLeft:
                position.x = -0.018f; rotation.y = -2.4f; break;
            case FirstPersonCameraEffectType.GlanceRight:
                position.x = 0.018f; rotation.y = 2.4f; break;
            case FirstPersonCameraEffectType.GlanceUp:
                position.y = 0.012f; rotation.x = -1.8f; break;
            case FirstPersonCameraEffectType.GlanceDown:
                position.y = -0.012f; rotation.x = 1.8f; break;
            case FirstPersonCameraEffectType.GlanceUpperLeft:
                position = new Vector3(-0.014f, 0.010f, 0f);
                rotation = new Vector3(-1.3f, -1.7f, 0f); break;
            case FirstPersonCameraEffectType.GlanceUpperRight:
                position = new Vector3(0.014f, 0.010f, 0f);
                rotation = new Vector3(-1.3f, 1.7f, 0f); break;
            case FirstPersonCameraEffectType.GlanceLowerLeft:
                position = new Vector3(-0.014f, -0.010f, 0f);
                rotation = new Vector3(1.3f, -1.7f, 0f); break;
            case FirstPersonCameraEffectType.GlanceLowerRight:
                position = new Vector3(0.014f, -0.010f, 0f);
                rotation = new Vector3(1.3f, 1.7f, 0f); break;
            case FirstPersonCameraEffectType.GlanceForward:
                position.z = 0.026f; rotation.x = -0.5f; break;
            case FirstPersonCameraEffectType.GlanceBackward:
                position.z = -0.026f; rotation.x = 0.5f; break;
            case FirstPersonCameraEffectType.AlternatingSway:
                position.x = 0.014f; rotation.y = 0.8f; break;
            case FirstPersonCameraEffectType.BreathingSway:
                position.y = 0.006f; rotation.x = 0.3f; break;
            default:
                position = _customPosition; rotation = _customRotation; break;
        }
    }

    private void OnValidate()
    {
        _startEffectDuration = Mathf.Max(0.01f, _startEffectDuration);
        _strength = Mathf.Max(0f, _strength);
        _glanceEnterPortion = Mathf.Clamp(_glanceEnterPortion, 0.05f, 0.8f);
        _glanceHoldPortion = Mathf.Clamp(_glanceHoldPortion, 0f,
            0.95f - _glanceEnterPortion);
        _cycles = Mathf.Clamp(_cycles, 0.25f, 8f);
    }
}
