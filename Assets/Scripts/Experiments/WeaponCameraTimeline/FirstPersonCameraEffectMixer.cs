using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

public sealed class FirstPersonCameraEffectMixer : PlayableBehaviour
{
    private struct ChainedClip
    {
        public TimelineClip TimelineClip;
        public FirstPersonCameraEffectClip Effect;
        public Vector3 InitialPosition;
        public Vector3 InitialRotation;
    }

    private Transform _target;
    private FirstPersonCameraEffectOrigin _origin;
    private Vector3 _originalPosition;
    private Quaternion _originalRotation;
    private readonly List<ChainedClip> _chainedClips = new List<ChainedClip>();

    public void SetClips(IEnumerable<TimelineClip> clips)
    {
        _chainedClips.Clear();
        foreach (TimelineClip timelineClip in clips)
        {
            FirstPersonCameraEffectClip effect =
                timelineClip.asset as FirstPersonCameraEffectClip;
            if (effect && effect.IsChainedGlance)
            {
                _chainedClips.Add(new ChainedClip
                {
                    TimelineClip = timelineClip,
                    Effect = effect
                });
            }
        }
        _chainedClips.Sort(CompareClipStart);
        for (int i = 0; i < _chainedClips.Count; i++)
        {
            ChainedClip chainedClip = _chainedClips[i];
            EvaluateChainedUntil(chainedClip.TimelineClip.start, i,
                out chainedClip.InitialPosition,
                out chainedClip.InitialRotation);
            _chainedClips[i] = chainedClip;
        }
    }

    public override void ProcessFrame(Playable playable, FrameData info, object playerData)
    {
        Transform target = playerData as Transform;
        if (!target)
        {
            Restore();
            return;
        }
        if (_target != target)
        {
            Restore();
            _target = target;
            if (target.TryGetComponent(out _origin))
            {
                _originalPosition = _origin.LocalPosition;
                _originalRotation = _origin.LocalRotation;
            }
            else
            {
                _originalPosition = target.localPosition;
                _originalRotation = target.localRotation;
            }
        }

        EvaluateChained(playable.GetTime(), out Vector3 position,
            out Vector3 rotation);
        for (int i = 0; i < playable.GetInputCount(); i++)
        {
            float weight = playable.GetInputWeight(i);
            if (weight <= 0f)
            {
                continue;
            }
            ScriptPlayable<FirstPersonCameraEffectBehaviour> input =
                (ScriptPlayable<FirstPersonCameraEffectBehaviour>)playable.GetInput(i);
            FirstPersonCameraEffectBehaviour behaviour = input.GetBehaviour();
            if (behaviour.Clip && behaviour.Clip.IsChainedGlance)
            {
                continue;
            }
            behaviour.Evaluate(input, out Vector3 partPosition,
                out Vector3 partRotation);
            position += partPosition * weight;
            rotation += partRotation * weight;
        }
        if (_origin)
        {
            _origin.SetLayer(this, position, rotation);
        }
        else
        {
            _target.localPosition = _originalPosition + position;
            _target.localRotation = _originalRotation * Quaternion.Euler(rotation);
        }
    }

    public override void OnPlayableDestroy(Playable playable)
    {
        Restore();
    }

    public override void OnGraphStop(Playable playable)
    {
        Restore();
    }

    private void EvaluateChained(double time, out Vector3 position,
        out Vector3 rotation)
    {
        EvaluateChainedUntil(time, _chainedClips.Count, out position,
            out rotation);
    }

    private void EvaluateChainedUntil(double time, int clipCount,
        out Vector3 position, out Vector3 rotation)
    {
        position = Vector3.zero;
        rotation = Vector3.zero;
        for (int i = 0; i < clipCount; i++)
        {
            ChainedClip chainedClip = _chainedClips[i];
            TimelineClip timelineClip = chainedClip.TimelineClip;
            if (time < timelineClip.start)
            {
                break;
            }

            FirstPersonCameraEffectClip effect = chainedClip.Effect;
            if (!effect || !effect.IsChainedGlance)
            {
                continue;
            }

            double localTime = Mathf.Min((float)(time - timelineClip.start),
                (float)timelineClip.duration);
            Vector3 targetPosition = chainedClip.InitialPosition;
            Vector3 targetRotation = chainedClip.InitialRotation;
            switch (effect.GlancePhase)
            {
                case FirstPersonCameraGlancePhase.MoveOut:
                    effect.Evaluate(timelineClip.duration, timelineClip.duration,
                        out targetPosition, out targetRotation);
                    break;
                case FirstPersonCameraGlancePhase.Return:
                    targetPosition = Vector3.zero;
                    targetRotation = Vector3.zero;
                    break;
            }

            float progress = effect.GlancePhase == FirstPersonCameraGlancePhase.Hold
                ? 0f
                : effect.EvaluateGlanceProgress(localTime, timelineClip.duration);
            Vector3 newPosition = Vector3.LerpUnclamped(
                chainedClip.InitialPosition, targetPosition, progress);
            Vector3 newRotation = Vector3.LerpUnclamped(
                chainedClip.InitialRotation, targetRotation, progress);

            if (i > 0)
            {
                TimelineClip previousClip = _chainedClips[i - 1].TimelineClip;
                double overlapEnd = System.Math.Min(previousClip.end,
                    timelineClip.end);
                if (overlapEnd > timelineClip.start && time < overlapEnd)
                {
                    float blendProgress = Mathf.Clamp01((float)
                        ((time - timelineClip.start) /
                        (overlapEnd - timelineClip.start)));
                    AnimationCurve blendCurve = timelineClip.mixInCurve;
                    float blend = blendCurve != null
                        ? Mathf.Clamp01(blendCurve.Evaluate(blendProgress))
                        : blendProgress;
                    position = Vector3.LerpUnclamped(position, newPosition, blend);
                    rotation = Vector3.LerpUnclamped(rotation, newRotation, blend);
                    continue;
                }
            }

            position = newPosition;
            rotation = newRotation;
        }
    }

    private static int CompareClipStart(ChainedClip first, ChainedClip second)
    {
        return first.TimelineClip.start.CompareTo(second.TimelineClip.start);
    }

    private void Restore()
    {
        if (_origin)
        {
            _origin.RemoveLayer(this);
        }
        else if (_target)
        {
            _target.localPosition = _originalPosition;
            _target.localRotation = _originalRotation;
        }
        _target = null;
        _origin = null;
    }
}
