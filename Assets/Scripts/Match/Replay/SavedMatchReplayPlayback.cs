using System;
using System.Collections.Generic;
using UnityEngine;

public static class SavedMatchReplayPlayback
{
    private static ResourceScope _resources;
    private static ModeDefinitionSO _mode;
    private static MatchPostGameStage _stage;
    private static bool _opening;

    public static bool IsActive { get { return _opening || _stage && _stage.IsSavedReplayActive; } }

    public static bool Play(AccountDataService account, AccountReplayRecord record,
        AccountReplayService library = null)
    {
        return Open(account, record, null, library);
    }

    public static bool Download(AccountDataService account, AccountReplayRecord record,
        AccountReplayService library = null)
    {
        if (record == null) return false;
        try
        {
            return Open(account, record, ReplayVideoExportSettings.CreateOutputPath(record), library);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("回放视频下载地址不可用：" + exception.Message);
            return false;
        }
    }

    private static bool Open(AccountDataService account, AccountReplayRecord record, string videoPath,
        AccountReplayService library)
    {
        if (account == null || record == null || _opening || IsActive || SceneTransitionService.IsLoading)
            return false;
        library = library ?? AccountReplayService.CreateLocalService();
        if (!library.TryLoadClip(account.AccountId, record.ReplayId, out MatchReplayClip clip))
            return false;
        string sceneName = clip.Bootstraps[0].SceneName;
        if (string.IsNullOrWhiteSpace(sceneName)) return false;
        _opening = true;
        bool started = SceneTransitionService.LoadScene(string.IsNullOrWhiteSpace(clip.SceneResourceId)
            ? "scene." + sceneName.ToLowerInvariant() : clip.SceneResourceId,
            prepare: async scene =>
            {
                Release();
                _resources = new ResourceScope(ResourceMgr.instance);
                MatchReplayBootstrap bootstrap = clip.Bootstraps[0];
                _mode = ScriptableObject.CreateInstance<ModeDefinitionSO>();
                _mode.ConfigureBuiltIn(bootstrap.Mode, clip.ModeId, record.ModeName,
                    Mathf.Max(1, bootstrap.Actors.Count), 1, true, 0f,
                    bootstrap.Mode == ModeKind.Bomb ? WinConditionType.RoundWins : WinConditionType.Score,
                    1, 0f, string.Empty, string.Empty, clip.RuleSettings);
                List<MatchSlotConfig> slots = new List<MatchSlotConfig>();
                foreach (MatchReplayActorBootstrap actor in bootstrap.Actors)
                    slots.Add(new MatchSlotConfig(actor.Slot, actor.Team, actor.PlayerName,
                        false, actor.Slot == clip.HighlightOwnerSlot, actor.ModelId));
                MatchManager.Instance.ConfigureSavedReplay(new MatchConfig(_mode, slots));
                _stage = UnityEngine.Object.FindFirstObjectByType<MatchPostGameStage>(
                    FindObjectsInactive.Include);
                if (!_stage)
                {
                    GameObject stageObject = await _resources.InstantiateAsync("match.post_game.stage");
                    if (!stageObject || !stageObject.TryGetComponent(out _stage))
                        throw new InvalidOperationException("缺少回放展示舞台。");
                }
                _stage.gameObject.SetActive(true);
                await _stage.PrepareSavedReplayAsync(clip);
                SceneTransitionService.SceneReplacementStarting += Release;
            },
            onRevealed: () =>
            {
                _opening = false;
                _stage?.PlayPreparedSavedReplay(videoPath,
                    string.IsNullOrWhiteSpace(videoPath) ? null : path =>
                        library.SetDownloadedVideoPath(account.AccountId, record.ReplayId, path));
            },
            onFailed: exception =>
            {
                _opening = false;
                Release();
                Debug.LogWarning("最佳回放无法播放，返回大厅：" + exception.Message);
                SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId);
            });
        if (!started) _opening = false;
        return started;
    }

    private static void Release()
    {
        SceneTransitionService.SceneReplacementStarting -= Release;
        _stage = null;
        _resources?.Dispose();
        _resources = null;
        if (_mode) UnityEngine.Object.Destroy(_mode);
        _mode = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRuntime()
    {
        Release();
        _opening = false;
    }
}
