using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>实验 Timeline 到正式动作数据的一次性导入入口；不修改实验资产。</summary>
public static class WeaponCameraTimelineImport
{
    private const string TimelineFolder =
        "Assets/Timelines/WeaponCameraExperiment";
    private const string WeaponFolder = "Assets/SO/Weapons/Data";
    private const string ActionFolder = "Assets/SO/Weapons/Actions";
    private const float SamplesPerSecond = 60f;

    private struct ActionSegment
    {
        public string FieldName;
        public float Start;
        public float Duration;
    }

    [MenuItem("工具/Gun Demo/镜头实验/导入正式换弹动作")]
    public static void Import()
    {
        string[] timelineGuids = AssetDatabase.FindAssets(
            "t:TimelineAsset", new[] { TimelineFolder });
        int actionCount = 0;
        int frameCount = 0;
        foreach (string timelineGuid in timelineGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(timelineGuid);
            TimelineAsset timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
            if (!timeline || !TryFindActionSet(path, out WeaponDefinitionSO weapon,
                out WeaponActionSetSO actionSet, out string actionField))
            {
                continue;
            }

            List<ActionSegment> segments = GetActionSegments(
                timeline, weapon, actionField);
            if (segments.Count == 0)
            {
                Debug.LogWarning("[镜头实验导入] 缺少手臂动画：" + path);
                continue;
            }

            SerializedObject serializedSet = new SerializedObject(actionSet);
            GameObject preview = new GameObject("WeaponCameraImportPreview");
            preview.hideFlags = HideFlags.HideAndDontSave;
            PlayableDirector director = preview.AddComponent<PlayableDirector>();
            GameObject camera = new GameObject("CameraMotionPreview");
            camera.hideFlags = HideFlags.HideAndDontSave;
            camera.transform.SetParent(preview.transform, false);
            FirstPersonCameraEffectOrigin origin =
                camera.AddComponent<FirstPersonCameraEffectOrigin>();
            origin.CaptureCurrentPose();
            origin.BindDirector(director);
            try
            {
                director.playOnAwake = false;
                director.playableAsset = timeline;
                foreach (TrackAsset track in timeline.GetOutputTracks())
                {
                    if (track is FirstPersonCameraEffectTrack)
                    {
                        director.SetGenericBinding(track, camera.transform);
                    }
                }
                director.RebuildGraph();

                for (int i = 0; i < segments.Count; i++)
                {
                    ActionSegment segment = segments[i];
                    SerializedProperty action = serializedSet.FindProperty(
                        segment.FieldName);
                    if (action == null)
                    {
                        continue;
                    }
                    action.FindPropertyRelative("_duration").floatValue =
                        segment.Duration;
                    action.FindPropertyRelative("_firstPersonPlaybackSpeed")
                        .floatValue = GetPlaybackSpeed(timeline, segment, true);
                    action.FindPropertyRelative("_weaponPlaybackSpeed")
                        .floatValue = GetPlaybackSpeed(timeline, segment, false);
                    frameCount += BakeFrames(director, camera.transform,
                        action.FindPropertyRelative("_cameraFrames"), segment);
                    if (segment.FieldName != "_inspect")
                    {
                        SerializedProperty markers = action.FindPropertyRelative(
                            "_markers");
                        ImportSignals(action, GetCommitSignals(timeline,
                            markers != null ? markers.arraySize : 0), segment);
                    }
                    actionCount++;
                }
                serializedSet.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(actionSet);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(preview);
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[镜头实验导入] 完成：{actionCount} 段动作，{frameCount} 帧镜头数据。");
    }

    private static bool TryFindActionSet(string timelinePath,
        out WeaponDefinitionSO weapon, out WeaponActionSetSO actionSet,
        out string actionField)
    {
        weapon = null;
        actionSet = null;
        actionField = null;
        string name = Path.GetFileNameWithoutExtension(timelinePath);
        int separator = name.LastIndexOf('_');
        if (separator < 0)
        {
            return false;
        }
        string actionName = name.Substring(separator + 1);
        switch (actionName)
        {
            case "Reload": actionField = "_reload"; break;
            case "EmptyReload": actionField = "_emptyReload"; break;
            case "Inspect": actionField = "_inspect"; break;
            default: return false;
        }
        string weaponKey = name.Substring(0, separator);
        string[] guids = AssetDatabase.FindAssets(
            "t:WeaponDefinitionSO", new[] { WeaponFolder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            WeaponDefinitionSO candidate =
                AssetDatabase.LoadAssetAtPath<WeaponDefinitionSO>(path);
            if (!candidate || candidate.Basic.WeaponId.Replace('-', '_') !=
                weaponKey || candidate.Basic.WeaponId == "kolibri")
            {
                continue;
            }
            weapon = candidate;
            actionSet = AssetDatabase.LoadAssetAtPath<WeaponActionSetSO>(
                ActionFolder + "/" + Path.GetFileName(path));
            return actionSet;
        }
        return false;
    }

    private static List<ActionSegment> GetActionSegments(TimelineAsset timeline,
        WeaponDefinitionSO weapon, string actionField)
    {
        List<TimelineClip> animations = new List<TimelineClip>();
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (!(track is AnimationTrack) ||
                !track.name.Contains("第一人称手臂"))
            {
                continue;
            }
            animations.AddRange(track.GetClips());
            break;
        }
        animations.Sort((first, second) => first.start.CompareTo(second.start));
        List<ActionSegment> segments = new List<ActionSegment>();
        if (animations.Count == 0)
        {
            return segments;
        }
        if (weapon.Ammo.ReloadStyle == WeaponReloadStyle.PerRound &&
            actionField == "_reload" && animations.Count >= 3)
        {
            string[] fields = { "_perRoundStart", "_perRoundInsert",
                "_perRoundEnd" };
            for (int i = 0; i < 3; i++)
            {
                segments.Add(new ActionSegment
                {
                    FieldName = fields[i],
                    Start = (float)animations[i].start,
                    Duration = GetSegmentDuration(timeline,
                        (float)animations[i].start,
                        (float)animations[i].duration)
                });
            }
            return segments;
        }
        float end = 0f;
        for (int i = 0; i < animations.Count; i++)
        {
            end = Mathf.Max(end, (float)animations[i].end);
        }
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (!(track is AnimationTrack))
            {
                continue;
            }
            foreach (TimelineClip clip in track.GetClips())
            {
                end = Mathf.Max(end, (float)clip.end);
            }
        }
        segments.Add(new ActionSegment
        {
            FieldName = actionField,
            Start = 0f,
            Duration = Mathf.Max(0.01f, end)
        });
        return segments;
    }

    private static float GetSegmentDuration(TimelineAsset timeline,
        float start, float armDuration)
    {
        float duration = armDuration;
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (!(track is AnimationTrack))
            {
                continue;
            }
            foreach (TimelineClip clip in track.GetClips())
            {
                if (Mathf.Abs((float)clip.start - start) <= 0.05f)
                {
                    duration = Mathf.Max(duration, (float)clip.duration);
                }
            }
        }
        return Mathf.Max(0.01f, duration);
    }

    private static float GetPlaybackSpeed(TimelineAsset timeline,
        ActionSegment segment, bool firstPersonArms)
    {
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (!(track is AnimationTrack) ||
                track.name.Contains("第一人称手臂") != firstPersonArms)
            {
                continue;
            }
            foreach (TimelineClip clip in track.GetClips())
            {
                if (Mathf.Abs((float)clip.start - segment.Start) > 0.05f)
                {
                    continue;
                }
                AnimationPlayableAsset animation =
                    clip.asset as AnimationPlayableAsset;
                if (animation && animation.clip)
                {
                    return Mathf.Max(0.01f,
                        animation.clip.length / segment.Duration);
                }
            }
        }
        return 1f;
    }

    private static int BakeFrames(PlayableDirector director, Transform camera,
        SerializedProperty frames, ActionSegment segment)
    {
        int intervals = Mathf.Max(1,
            Mathf.CeilToInt(segment.Duration * SamplesPerSecond));
        frames.arraySize = intervals + 1;
        for (int i = 0; i <= intervals; i++)
        {
            float localTime = segment.Duration * i / intervals;
            director.time = segment.Start + localTime;
            director.Evaluate();
            Vector3 euler = camera.localEulerAngles;
            SerializedProperty frame = frames.GetArrayElementAtIndex(i);
            frame.FindPropertyRelative("_time").floatValue = localTime;
            frame.FindPropertyRelative("_position").vector3Value =
                camera.localPosition;
            frame.FindPropertyRelative("_rotation").vector3Value = new Vector3(
                Mathf.DeltaAngle(0f, euler.x),
                Mathf.DeltaAngle(0f, euler.y),
                Mathf.DeltaAngle(0f, euler.z));
        }
        return frames.arraySize;
    }

    private static List<float> GetCommitSignals(TimelineAsset timeline,
        int expectedCount)
    {
        List<SignalEmitter> all = new List<SignalEmitter>();
        List<SignalEmitter> edited = new List<SignalEmitter>();
        foreach (TrackAsset track in timeline.GetOutputTracks())
        {
            if (!(track is SignalTrack))
            {
                continue;
            }
            foreach (IMarker marker in track.GetMarkers())
            {
                SignalEmitter signal = marker as SignalEmitter;
                if (!signal || !signal.asset)
                {
                    continue;
                }
                all.Add(signal);
                if (!string.IsNullOrWhiteSpace(signal.name))
                {
                    edited.Add(signal);
                }
            }
        }
        all.Sort((first, second) => first.time.CompareTo(second.time));
        edited.Sort((first, second) => first.time.CompareTo(second.time));
        List<SignalEmitter> selected = new List<SignalEmitter>();
        if (edited.Count == 0)
        {
            selected.AddRange(all);
        }
        else if (edited.Count >= expectedCount)
        {
            selected.AddRange(edited);
        }
        else
        {
            for (int i = 0; i < all.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(all[i].name))
                {
                    selected.Add(all[i]);
                }
            }
            for (int i = 0; i < edited.Count; i++)
            {
                int nearest = -1;
                double distance = double.MaxValue;
                for (int j = 0; j < selected.Count; j++)
                {
                    double candidate = Math.Abs(selected[j].time - edited[i].time);
                    if (candidate < distance)
                    {
                        distance = candidate;
                        nearest = j;
                    }
                }
                if (nearest >= 0)
                {
                    selected.RemoveAt(nearest);
                }
                selected.Add(edited[i]);
            }
            selected.Sort((first, second) => first.time.CompareTo(second.time));
        }
        List<float> times = new List<float>();
        for (int i = 0; i < selected.Count; i++)
        {
            times.Add((float)selected[i].time);
        }
        return times;
    }

    private static void ImportSignals(SerializedProperty action,
        List<float> signals, ActionSegment segment)
    {
        SerializedProperty markers = action.FindPropertyRelative("_markers");
        if (markers == null || markers.arraySize == 0 || signals.Count == 0)
        {
            return;
        }
        int markerType = markers.GetArrayElementAtIndex(0)
            .FindPropertyRelative("_markerType").enumValueIndex;
        if (markerType != (int)WeaponActionMarkerType.AmmoCommit &&
            markerType != (int)WeaponActionMarkerType.InsertRound)
        {
            return;
        }
        List<float> inSegment = new List<float>();
        float end = segment.Start + segment.Duration;
        for (int i = 0; i < signals.Count; i++)
        {
            if (signals[i] >= segment.Start - 0.001f &&
                signals[i] <= end + 0.001f)
            {
                inSegment.Add(Mathf.Clamp01(
                    (signals[i] - segment.Start) / segment.Duration));
            }
        }
        if (inSegment.Count == 0)
        {
            return;
        }
        if (markerType == (int)WeaponActionMarkerType.AmmoCommit)
        {
            inSegment.RemoveRange(1, inSegment.Count - 1);
        }
        markers.arraySize = inSegment.Count;
        for (int i = 0; i < inSegment.Count; i++)
        {
            SerializedProperty marker = markers.GetArrayElementAtIndex(i);
            marker.FindPropertyRelative("_markerType").enumValueIndex = markerType;
            marker.FindPropertyRelative("_progress").floatValue = inSegment[i];
        }
    }
}
