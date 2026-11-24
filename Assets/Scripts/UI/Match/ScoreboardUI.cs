using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ScoreboardUI : MonoBehaviour
{
    [Header("顶部比分（Prefab层级）")]
    [SerializeField] private GameObject _topScorePanel;
    [SerializeField] private TMP_Text _friendlyScoreText;
    [SerializeField] private TMP_Text _hostileScoreText;
    [SerializeField] private TMP_Text _scoreCaptionText;
    [SerializeField] private TMP_Text _roundProgressText;
    [SerializeField] private TMP_Text _roundTimerText;
    [Header("TAB战绩（Prefab层级）")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private RectTransform _panelRect;
    [SerializeField] private TMP_Text _titleText;
    [SerializeField] private TMP_Text _summaryText;
    [SerializeField] private GameObject _statHeader;
    [SerializeField] private ScoreboardPlayerRowUI[] _rows;

    private readonly List<MatchParticipant> _sorted = new List<MatchParticipant>();
    private PlayerInputCtrl _input;
    private LobbyPlayerInputCtrl _lobbyInput;
    private PlayerCrosshairUI _crosshair;
    private MatchManager _manager;
    private bool _crosshairWasActive;
    private bool _hasCrosshairVisibilitySnapshot;
    private bool _visible;
    private float _nextTopRefreshTime;

    private void Awake()
    {
        SetVisible(false);
        if (_topScorePanel) _topScorePanel.SetActive(false);
        ClearRows();
    }

    private void OnEnable()
    {
        _manager = MatchManager.Instance;
        _manager.RosterChanged += Refresh;
        _manager.ParticipantStatChanged += HandleParticipantChanged;
        _manager.RoundStateChanged += HandleStateChanged;
        RoomPlayerIdentity.RosterChanged += Refresh;
        TryBindLocalPlayer();
    }

    private void Update()
    {
        if (!_input && !_lobbyInput) TryBindLocalPlayer();
        if (Time.unscaledTime < _nextTopRefreshTime) return;
        _nextTopRefreshTime = Time.unscaledTime + 0.1f;
        RefreshTopScore();
    }

    private void OnDisable()
    {
        if (_manager)
        {
            _manager.RosterChanged -= Refresh;
            _manager.ParticipantStatChanged -= HandleParticipantChanged;
            _manager.RoundStateChanged -= HandleStateChanged;
            _manager = null;
        }
        RoomPlayerIdentity.RosterChanged -= Refresh;
        if (_input) _input.CommandIssued -= HandleCommand;
        if (_lobbyInput) _lobbyInput.CommandIssued -= HandleCommand;
        _input = null;
        _lobbyInput = null;
        SetVisible(false);
    }

    private void TryBindLocalPlayer()
    {
        GameObject player = null;
        if (!LocalPlayerLocator.TryGet(out player) &&
            RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity roomPlayer))
            player = roomPlayer.gameObject;
        if (!player) return;
        player.TryGetComponent(out PlayerInputCtrl input);
        player.TryGetComponent(out LobbyPlayerInputCtrl lobbyInput);
        if (_input == input && _lobbyInput == lobbyInput) return;
        if (_input) _input.CommandIssued -= HandleCommand;
        if (_lobbyInput) _lobbyInput.CommandIssued -= HandleCommand;
        _input = input;
        _lobbyInput = lobbyInput;
        if (_input) _input.CommandIssued += HandleCommand;
        if (_lobbyInput) _lobbyInput.CommandIssued += HandleCommand;
        BindCrosshair(GetComponentInChildren<PlayerCrosshairUI>(true));
    }

    private void HandleCommand(PlayerInputCommand command)
    {
        if (command.Action != GJInputAction.Scoreboard) return;
        if (command.Phase == PlayerInputPhase.Started) SetVisible(true);
        else if (command.Phase == PlayerInputPhase.Canceled) SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        bool changed = _visible != visible;
        _visible = visible;
        if (_panel) _panel.SetActive(visible);
        if (changed) ApplyCrosshairVisibility(visible);
        if (visible) Refresh();
    }

    private void Refresh()
    {
        RefreshTopScore();
        if (!_panel) return;
        if (!_manager || _manager.State == MatchState.Idle) RefreshRoomRoster();
        else RefreshMatchRoster();
    }

    private void RefreshMatchRoster()
    {
        if (_panelRect) _panelRect.sizeDelta = new Vector2(1160f, 720f);
        _sorted.Clear();
        for (int i = 0; i < _manager.Roster.Count; i++) _sorted.Add(_manager.Roster[i]);
        bool solo = GetScoreStyle() == "solo";
        _sorted.Sort(solo ? CompareSoloParticipants : CompareParticipants);
        MatchParticipant local = FindLocalParticipant();
        if (_titleText) _titleText.text = "对局战绩";
        if (_summaryText)
        {
            string modeName = _manager.Config != null && _manager.Config.Mode
                ? _manager.Config.Mode.DisplayName : "比赛";
            _summaryText.text = string.Format("{0}  ·  {1} 名参赛者", modeName, _sorted.Count);
        }
        if (_statHeader) _statHeader.SetActive(true);
        ClearRows();
        int count = Mathf.Min(_rows == null ? 0 : _rows.Length, _sorted.Count);
        for (int i = 0; i < count; i++)
        {
            MatchParticipant participant = _sorted[i];
            bool friendly = participant.IsLocalPlayer ||
                (!solo && local != null && participant.Team == local.Team);
            string displayName = participant.Info ? participant.Info.PlayerName :
                string.IsNullOrWhiteSpace(participant.ConfiguredName)
                    ? "空位 " + participant.Slot : participant.ConfiguredName;
            if (participant.IsAI) displayName += "  <color=#E6C85B>AI</color>";
            bool alive = participant.IsBound && participant.Health && !participant.Health.IsDead;
            _rows[i].Bind(i + 1, displayName, participant.Kills, participant.Deaths,
                participant.Assists, participant.Score, friendly,
                participant.IsLocalPlayer, alive, false);
        }
    }

    private void RefreshRoomRoster()
    {
        IReadOnlyList<RoomPlayerIdentity> players = RoomPlayerIdentity.Active;
        RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity local);
        int count = 0;
        for (int i = 0; i < players.Count; i++)
            if (players[i] && players[i].isActiveAndEnabled) count++;
        if (_panelRect)
            _panelRect.sizeDelta = new Vector2(1160f, Mathf.Clamp(250f + count * 54f, 340f, 720f));
        if (_titleText) _titleText.text = "当前房间";
        if (_summaryText) _summaryText.text = string.Format("{0} 名玩家在线", count);
        if (_statHeader) _statHeader.SetActive(false);
        ClearRows();
        int row = 0;
        for (int i = 0; i < players.Count && row < (_rows == null ? 0 : _rows.Length); i++)
        {
            RoomPlayerIdentity player = players[i];
            if (!player || !player.isActiveAndEnabled) continue;
            bool isLocal = player == local;
            string playerName = player.PlayerInfo ? player.PlayerInfo.PlayerName : "玩家";
            _rows[row].Bind(row + 1, playerName, 0, 0, 0, 0,
                true, isLocal, true, true);
            row++;
        }
    }

    private void RefreshTopScore()
    {
        if (!_topScorePanel || !_friendlyScoreText || !_hostileScoreText ||
            !_scoreCaptionText || !_roundProgressText || !_roundTimerText) return;
        if (!_manager || _manager.State == MatchState.Idle || _manager.Config == null ||
            !_manager.Config.Mode)
        {
            _topScorePanel.SetActive(false);
            return;
        }
        _topScorePanel.SetActive(true);
        RefreshRoundTimer();
        ModeDefinitionSO mode = _manager.Config.Mode;
        string style = GetScoreStyle();
        if (style == "rounds")
        {
            SetTopScores(_manager.GetTeamRoundWins(0), _manager.GetTeamRoundWins(1),
                mode.DisplayName);
            return;
        }
        if (style == "solo")
        {
            int localKills = 0;
            for (int i = 0; i < _manager.Roster.Count; i++)
            {
                MatchParticipant p = _manager.Roster[i];
                if (p.IsLocalPlayer) localKills = p.Kills;
            }
            // 个人战顶部改成「自己的击杀 / 本局目标分」，
            // 目标分与 SoloRules 判定胜利用的是同一个配置项。
            int scoreToWin = _manager.Config.Registry.GetInt(
                "solo.scoreToWin",
                mode.ScoreToWin > 0 ? mode.ScoreToWin : 30);
            SetTopScores(localKills, scoreToWin, mode.DisplayName);
            return;
        }
        SetTopScores(_manager.GetTeamScore(0), _manager.GetTeamScore(1),
            mode.DisplayName);
    }

    private void SetTopScores(int friendly, int hostile, string caption)
    {
        _friendlyScoreText.text = friendly.ToString("00");
        _hostileScoreText.text = hostile.ToString("00");
        _scoreCaptionText.text = caption;
        _roundProgressText.text = string.Format(
            "{0}/{1}",
            Mathf.Clamp(_manager.CompletedRoundCount, 0, _manager.TotalRoundCount),
            _manager.TotalRoundCount);
    }

    private string GetScoreStyle()
    {
        if (!_manager || _manager.Config == null || !_manager.Config.Mode) return "team";
        string fallback = _manager.Config.Mode.Kind == ModeKind.Bomb ? "rounds" :
            _manager.Config.Mode.Kind == ModeKind.Solo ? "solo" : "team";
        string rulesType = _manager.Config.Registry.GetString("rules.type", fallback);
        return _manager.Config.Registry.GetString("hud.scoreStyle",
            rulesType == "bomb" ? "rounds" : rulesType);
    }

    private void RefreshRoundTimer()
    {
        _roundTimerText.gameObject.SetActive(true);
        if (_manager.State != MatchState.InRound && _manager.State != MatchState.Countdown)
        {
            float configuredDuration = GetConfiguredRoundDuration();
            int configuredSeconds = _manager.State == MatchState.Preparing
                ? Mathf.CeilToInt(configuredDuration)
                : 0;
            _roundTimerText.text = string.Format(
                "{0:00}:{1:00}", configuredSeconds / 60, configuredSeconds % 60);
            _roundTimerText.color = Color.white;
            return;
        }
        int totalSeconds = Mathf.CeilToInt(_manager.State == MatchState.Countdown
            ? _manager.CountdownRemaining
            : _manager.RoundTimeRemaining);
        if (totalSeconds <= 0 && GetScoreStyle() == "team" &&
            _manager.GetTeamScore(0) == _manager.GetTeamScore(1))
        {
            _roundTimerText.text = "加时";
            _roundTimerText.color = new Color(1f, 0.76f, 0.2f, 1f);
            return;
        }
        _roundTimerText.text = string.Format("{0:00}:{1:00}", totalSeconds / 60, totalSeconds % 60);
        _roundTimerText.color = _manager.IsObjectiveTimerActive
            ? new Color(1f, 0.18f, 0.12f, 1f) : Color.white;
    }

    private float GetConfiguredRoundDuration()
    {
        if (!_manager || _manager.Config == null || !_manager.Config.Mode)
        {
            return 0f;
        }
        ModeDefinitionSO mode = _manager.Config.Mode;
        string key = mode.Kind == ModeKind.Bomb ? "bomb.roundTimeLimit" :
            mode.Kind == ModeKind.Solo ? "solo.roundTimeLimit" :
            "tdm.roundTimeLimit";
        return Mathf.Max(0f, _manager.Config.Registry.GetFloat(key, mode.RoundTimeLimit));
    }

    private MatchParticipant FindLocalParticipant()
    {
        if (!_manager) return null;
        for (int i = 0; i < _manager.Roster.Count; i++)
            if (_manager.Roster[i].IsLocalPlayer) return _manager.Roster[i];
        return null;
    }

    private void ClearRows()
    {
        if (_rows == null) return;
        for (int i = 0; i < _rows.Length; i++) if (_rows[i]) _rows[i].Clear();
    }

    private static int CompareParticipants(MatchParticipant a, MatchParticipant b)
    {
        int team = a.Team.CompareTo(b.Team);
        if (team != 0) return team;
        int kills = b.Kills.CompareTo(a.Kills);
        return kills != 0 ? kills : a.Slot.CompareTo(b.Slot);
    }

    private static int CompareSoloParticipants(MatchParticipant a, MatchParticipant b)
    {
        int kills = b.Kills.CompareTo(a.Kills);
        if (kills != 0) return kills;
        int deaths = a.Deaths.CompareTo(b.Deaths);
        if (deaths != 0) return deaths;
        int assists = b.Assists.CompareTo(a.Assists);
        return assists != 0 ? assists : a.Slot.CompareTo(b.Slot);
    }

    private void BindCrosshair(PlayerCrosshairUI crosshair)
    {
        if (_crosshair == crosshair) return;
        if (_visible) RestoreCrosshairVisibility();
        _crosshair = crosshair;
        if (_visible) CaptureAndHideCrosshair();
    }
    private void ApplyCrosshairVisibility(bool visible)
    {
        if (visible) CaptureAndHideCrosshair(); else RestoreCrosshairVisibility();
    }
    private void CaptureAndHideCrosshair()
    {
        if (!_crosshair || _hasCrosshairVisibilitySnapshot) return;
        _crosshairWasActive = _crosshair.gameObject.activeSelf;
        _hasCrosshairVisibilitySnapshot = true;
        if (_crosshairWasActive) _crosshair.gameObject.SetActive(false);
    }
    private void RestoreCrosshairVisibility()
    {
        if (!_hasCrosshairVisibilitySnapshot) return;
        if (_crosshair) _crosshair.gameObject.SetActive(_crosshairWasActive);
        _hasCrosshairVisibilitySnapshot = false;
    }
    private void HandleParticipantChanged(MatchParticipant participant) { Refresh(); }
    private void HandleStateChanged(MatchState state) { if (_visible) Refresh(); }
}
