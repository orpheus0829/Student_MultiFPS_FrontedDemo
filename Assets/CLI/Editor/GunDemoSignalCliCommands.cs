using System;
using System.Collections.Generic;
using Unity.Pipeline.Commands;
using UnityEditor;

public static class GunDemoSignalCliCommands
{
    [CliGroupCommand("gundemo", "检查信号轮盘与单点识别是否共用有效选项", Name = "inspect_signals",
        Tags = new[] { "gundemo/signals" })]
    public static object InspectSignals()
    {
        SignalCatalogSO catalog = AssetDatabase.LoadAssetAtPath<SignalCatalogSO>("Assets/SO/Signals/SignalCatalog.asset");
        List<string> problems = new List<string>();
        List<object> options = new List<object>();
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        int wheelCount = 0;
        if (!catalog)
        {
            problems.Add("缺少统一信号数据盒");
        }
        else
        {
            for (int i = 0; i < catalog.Signals.Count; i++)
            {
                SignalDefinition signal = catalog.Signals[i];
                if (signal == null || string.IsNullOrWhiteSpace(signal.Id) || !ids.Add(signal.Id))
                {
                    problems.Add("信号 ID 为空或重复，索引 " + i);
                    continue;
                }
                if (signal.ShowInWheel)
                {
                    wheelCount++;
                }
                if (signal.QuickPriority > 0 && !signal.ShowInWheel)
                {
                    problems.Add(signal.Id + " 已退出轮盘，单点将不会使用它");
                }
                options.Add(new { signal.Id, signal.Label, signal.ShowInWheel, signal.QuickPriority,
                    signal.TargetKind, signal.RecognitionRadius, signal.Range, signal.Duration });
            }
            SignalDefinition fallback = catalog.Find(catalog.QuickFallbackId);
            if (fallback == null || !fallback.ShowInWheel)
            {
                problems.Add("单点兜底没有指向轮盘已有选项");
            }
        }
        MatchReplayClip clip = MatchManager.Current ? MatchManager.Current.BestReplayClip : null;
        int signalSamples = 0;
        int signalEvents = 0;
        if (clip != null)
        {
            for (int i = 0; i < clip.Frames.Count; i++)
            {
                signalSamples += clip.Frames[i].Signals != null ? clip.Frames[i].Signals.Count : 0;
            }
            for (int i = 0; i < clip.Events.Count; i++)
            {
                if (clip.Events[i].Type == MatchReplayEventType.Signal)
                {
                    signalEvents++;
                }
            }
        }
        return new { Passed = problems.Count == 0, WheelCount = wheelCount, Options = options,
            Replay = new { Version = MatchReplayClip.CurrentVersion, HasClip = clip != null,
                SignalSamples = signalSamples, SignalEvents = signalEvents }, Problems = problems };
    }
}
