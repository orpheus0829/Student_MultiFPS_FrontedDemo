using UnityEngine;

/// <summary>
/// 游戏内回放与全场最佳系统的总开关。
/// 玩家在设置-游戏页中调整，持久化到 PlayerPrefs，默认关闭。
/// 关闭时不录制对局回放数据、不保存个人回放、赛后跳过全场最佳回放。
/// </summary>
public static class MatchReplaySwitch
{
    public const string EnabledKey = "GunDemo.Game.MatchReplaySystem";

    public static bool Enabled
    {
        get { return PlayerPrefs.GetInt(EnabledKey, 0) != 0; }
    }

    public static void SetEnabled(bool enabled)
    {
        PlayerPrefs.SetInt(EnabledKey, enabled ? 1 : 0);
        PlayerPrefs.Save();
    }
}
