using System;

public static class CombatVoiceEvents
{
    // 未按本地听者裁剪的权威语音字幕事件，供比赛历史记录使用。
    public static event Action<PlayerInfo, string, float, float> LinePublished;
    // 已按本地听者友方身份与距离筛选；由 UI 自行决定同屏字幕的排队表现。
    public static event Action<PlayerInfo, string, float, bool> LineStarted;

    public static void RaiseLinePublished(PlayerInfo speaker, string subtitle,
        float duration, float hearingDistance)
    {
        LinePublished?.Invoke(speaker, subtitle, duration, hearingDistance);
    }

    public static void RaiseLineStarted(PlayerInfo speaker, string subtitle,
        float duration, bool isLocal)
    {
        LineStarted?.Invoke(speaker, subtitle, duration, isLocal);
    }
}
