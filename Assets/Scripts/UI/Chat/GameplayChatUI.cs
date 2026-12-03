using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class GameplayChatUI : MonoBehaviour
{
    [Header("聊天层级")]
    [SerializeField] private CanvasGroup _historyGroup;
    [SerializeField] private Image _historyBackground;
    [SerializeField] private GameObject _inputRoot;
    [SerializeField] private TMP_InputField _input;
    [SerializeField] private TMP_Text _channelLabel;
    [SerializeField] private ScrollRect _historyScroll;
    [SerializeField] private RectTransform _historyContent;
    [SerializeField] private TMP_Text _entryTemplate;
    [SerializeField, Min(0f)] private float _historyHoldSeconds = 5f;
    [SerializeField, Min(0.1f)] private float _historyFadeSeconds = 1f;

    private static readonly Color TeamColor = new Color32(90, 168, 255, 255);
    private static readonly Color GlobalColor = new Color32(255, 183, 72, 255);
    private static readonly Color SystemColor = new Color32(255, 91, 82, 255);
    private readonly HashSet<int> _knownParticipantSlots = new HashSet<int>();
    private readonly Dictionary<int, string> _knownParticipantNames = new Dictionary<int, string>();
    private readonly List<ChatEntry> _replayEntries = new List<ChatEntry>();
    private bool _replayOverride;
    private GameplayModalSession _modal;
    private MatchManager _match;
    private string _context;
    private string _localId;
    private int _localTeam;
    private bool _open;
    private bool _global;
    private int _nextCountdownNoticeSecond;
    private float _historyVisibleUntil;
    private int _openedFrame;
    private int _channelChangedFrame = -1;

    private void Awake()
    {
        if (_input) _input.onValidateInput += ValidateChatCharacter;
    }

    private char ValidateChatCharacter(string text, int position, char value)
    {
        if (!_open || !InputMgr.instance || !IsChannelTogglePressed(InputMgr.instance))
            return value;
        if (_context == "Match" && _channelChangedFrame != Time.frameCount)
        {
            _channelChangedFrame = Time.frameCount;
            SetChannel(!_global);
        }
        if (value == '\t')
            return '\0';
        return value;
    }

    private void OnEnable()
    {
        _context = SceneManager.GetActiveScene().name == "Lobby" ? "Lobby" : "Match";
        _match = null;
        _global = _context == "Lobby";
        _entryTemplate.gameObject.SetActive(false);
        _inputRoot.SetActive(false);
        _historyGroup.alpha = 0f;
        _historyGroup.blocksRaycasts = false;
        _historyGroup.interactable = false;
        _historyBackground.enabled = false;
        _historyScroll.enabled = false;
        LocalChatService.Changed += HandleRecordsChanged;
        TryBindMatch();
        RefreshIdentity();
        RebuildHistory();
    }

    private void OnDisable()
    {
        _replayOverride = false;
        _replayEntries.Clear();
        LocalChatService.Changed -= HandleRecordsChanged;
        if (_match)
        {
            _match.RosterChanged -= HandleRosterChanged;
            _match.RoundStateChanged -= HandleRoundStateChanged;
        }
        Close();
    }

    private void Update()
    {
        if (_replayOverride)
        {
            return;
        }
        if (_context == "Match" && !_match) TryBindMatch();
        InputMgr manager = InputMgr.instance;
        if (!manager) return;
        if (_open)
        {
            if (manager.WasPressedThisFrame(GJInputAction.Settings))
            {
                Close(true);
                return;
            }
            if (_context == "Match" && IsChannelTogglePressed(manager) &&
                _channelChangedFrame != Time.frameCount)
            {
                _channelChangedFrame = Time.frameCount;
                SetChannel(!_global);
            }
            if (Time.frameCount != _openedFrame &&
                manager.WasPressedThisFrame(GJInputAction.Chat)) Send();
        }
        else if (manager.WasPressedThisFrame(GJInputAction.Chat) && CanOpen())
        {
            Open();
        }

        PublishCountdownNotices();
        if (!_open && _historyGroup.alpha > 0f &&
            Time.unscaledTime > _historyVisibleUntil)
        {
            _historyGroup.alpha = Mathf.MoveTowards(_historyGroup.alpha, 0f,
                Time.unscaledDeltaTime / _historyFadeSeconds);
        }
    }

    private void LateUpdate()
    {
        if (_open && _input && !_input.isFocused)
        {
            _input.ActivateInputField();
            EventSystem.current?.SetSelectedGameObject(_input.gameObject);
        }
    }

    private bool IsChannelTogglePressed(InputMgr manager)
    {
        if (manager.WasPressedThisFrame(GJInputAction.ChatToggleChannel)) return true;

        var action = manager.GetAction(GJInputAction.ChatToggleChannel);
        return action != null && action.bindings.Count > 0 &&
            action.bindings[0].effectivePath == "<Keyboard>/tab" &&
            Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame;
    }

    private bool CanOpen()
    {
        if (_match && _match.State == MatchState.MatchOver) return false;
        return !SceneTransitionService.IsLoading &&
            !GameplayModalSession.IsAnyActiveOrReleasedThisFrame &&
            !Cursor.visible && Cursor.lockState == CursorLockMode.Locked &&
            LocalPlayerLocator.TryGet(out _);
    }

    private void Open()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject player)) return;
        GameplayEventSystemUtility.Ensure();
        _modal = new GameplayModalSession(this, player);
        _modal.Acquire();
        _open = true;
        _openedFrame = Time.frameCount;
        RefreshIdentity();
        SetChannel(_context == "Lobby");
        _inputRoot.SetActive(true);
        _input.text = string.Empty;
        _input.ActivateInputField();
        EventSystem.current?.SetSelectedGameObject(_input.gameObject);
        _historyVisibleUntil = Time.unscaledTime + _historyHoldSeconds;
        _historyGroup.alpha = 1f;
        _historyGroup.interactable = true;
        _historyGroup.blocksRaycasts = true;
        _historyBackground.enabled = true;
        _historyScroll.enabled = true;
        RebuildHistory();
    }

    private void Close(bool restoreCursor = false)
    {
        if (!_open) return;
        _open = false;
        _input.DeactivateInputField();
        _inputRoot.SetActive(false);
        _historyVisibleUntil = Time.unscaledTime + _historyHoldSeconds;
        _historyGroup.interactable = false;
        _historyGroup.blocksRaycasts = false;
        _historyBackground.enabled = false;
        _historyScroll.StopMovement();
        _historyScroll.enabled = false;
        _modal?.Release();
        _modal = null;
        if (restoreCursor) StartCoroutine(RestoreCursorAfterClose());
    }

    private IEnumerator RestoreCursorAfterClose()
    {
        yield return null;
        if (_open || GameplayModalSession.IsAnyActive || SceneTransitionService.IsLoading)
            yield break;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        yield return null;
        if (_open || GameplayModalSession.IsAnyActive || SceneTransitionService.IsLoading)
            yield break;
        if (Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void Send()
    {
        string message = _input.text.Trim();
        if (message.Length > 0)
        {
            RefreshIdentity();
            string name = "玩家";
            if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity identity) &&
                identity.PlayerInfo) name = identity.PlayerInfo.PlayerName;
            else if (_match && _match.LocalParticipant != null)
                name = ParticipantName(_match.LocalParticipant);
            LocalChatService.SubmitLocal(_context, _localId, name, message,
                _global ? ChatChannel.Global : ChatChannel.Team, _localTeam);
        }
        _input.text = string.Empty;
        _input.ActivateInputField();
        EventSystem.current?.SetSelectedGameObject(_input.gameObject);
    }

    private void SetChannel(bool global)
    {
        _global = global || _context == "Lobby";
        _channelLabel.text = _global ? "[全局]" : "[队伍]";
        _channelLabel.color = _global ? GlobalColor : TeamColor;
    }

    private void RefreshIdentity()
    {
        MatchParticipant local = _match ? _match.LocalParticipant : null;
        _localTeam = local != null ? local.Team : -1;
        if (_context == "Match" && local != null)
            _localId = "match." + local.Slot;
        else if (RoomPlayerIdentity.TryGetLocal(out RoomPlayerIdentity identity))
            _localId = identity.ParticipantId;
    }

    private void HandleRecordsChanged(string context)
    {
        if (context != _context || _replayOverride) return;
        _historyVisibleUntil = Time.unscaledTime + _historyHoldSeconds;
        _historyGroup.alpha = 1f;
        RebuildHistory();
    }

    private void RebuildHistory()
    {
        if (!_historyContent || !_entryTemplate) return;
        for (int i = _historyContent.childCount - 1; i >= 0; i--)
        {
            Transform child = _historyContent.GetChild(i);
            if (child != _entryTemplate.transform) Destroy(child.gameObject);
        }
        IReadOnlyList<ChatEntry> entries = _replayOverride ? _replayEntries : LocalChatService.GetRecords(_context);
        for (int i = 0; i < entries.Count; i++)
        {
            ChatEntry entry = entries[i];
            if (!_replayOverride && (entry.Channel == ChatChannel.Team || entry.Channel == ChatChannel.TeamNotice) &&
                entry.Team != _localTeam) continue;
            TMP_Text row = Instantiate(_entryTemplate, _historyContent);
            row.gameObject.SetActive(true);
            row.richText = false;
            row.text = entry.Channel == ChatChannel.Notice || entry.Channel == ChatChannel.TeamNotice
                ? entry.Text : entry.SenderName + ": " + entry.Text;
            row.color = entry.Channel == ChatChannel.Notice || entry.Channel == ChatChannel.TeamNotice ? SystemColor :
                entry.Channel == ChatChannel.Global ? GlobalColor : TeamColor;
        }
        Canvas.ForceUpdateCanvases();
        if (_historyScroll) _historyScroll.verticalNormalizedPosition = 0f;
    }

    public void BeginReplayOverride()
    {
        Close();
        _replayOverride = true;
        _replayEntries.Clear();
        _historyGroup.alpha = 0f;
        RebuildHistory();
    }

    public void ShowReplaySignalNotice(string text, double createdAt)
    {
        if (!_replayOverride || string.IsNullOrWhiteSpace(text))
        {
            return;
        }
        _replayEntries.Add(new ChatEntry(string.Empty, string.Empty, text,
            ChatChannel.Notice, -1, (float)createdAt));
        if (_replayEntries.Count > LocalChatService.MaxEntries)
        {
            _replayEntries.RemoveAt(0);
        }
        RebuildHistory();
    }

    public void ApplyReplayTime(double replayTime)
    {
        if (_replayOverride && _replayEntries.Count > 0)
        {
            float age = (float)replayTime - _replayEntries[_replayEntries.Count - 1].CreatedAt;
            _historyGroup.alpha = Mathf.Clamp01(1f - (age - _historyHoldSeconds) / _historyFadeSeconds);
        }
    }

    public void EndReplayOverride()
    {
        if (!_replayOverride)
        {
            return;
        }
        _replayOverride = false;
        _replayEntries.Clear();
        _historyGroup.alpha = 0f;
        RebuildHistory();
    }

    private void SnapshotRoster()
    {
        _knownParticipantSlots.Clear();
        _knownParticipantNames.Clear();
        if (!_match) return;
        foreach (MatchParticipant participant in _match.Roster)
        {
            _knownParticipantSlots.Add(participant.Slot);
            _knownParticipantNames[participant.Slot] = ParticipantName(participant);
        }
    }

    private void HandleRosterChanged()
    {
        if (!_match || _match.State == MatchState.Idle) return;
        HashSet<int> now = new HashSet<int>();
        foreach (MatchParticipant participant in _match.Roster)
        {
            now.Add(participant.Slot);
            if (!_knownParticipantSlots.Contains(participant.Slot))
                LocalChatService.PublishNotice(_context,
                    ParticipantName(participant) + " 加入了比赛");
            _knownParticipantNames[participant.Slot] = ParticipantName(participant);
        }
        foreach (int slot in _knownParticipantSlots)
            if (!now.Contains(slot))
            {
                string name = _knownParticipantNames.TryGetValue(slot, out string value)
                    ? value : "玩家 " + slot;
                LocalChatService.PublishNotice(_context, name + " 退出了比赛");
                _knownParticipantNames.Remove(slot);
            }
        _knownParticipantSlots.Clear();
        foreach (int slot in now) _knownParticipantSlots.Add(slot);
    }

    private void HandleRoundStateChanged(MatchState state)
    {
        _nextCountdownNoticeSecond = state == MatchState.Countdown
            ? Mathf.Min(5, Mathf.CeilToInt(_match.CountdownRemaining)) : 0;
    }

    private void PublishCountdownNotices()
    {
        if (!_match || _context != "Match" ||
            _match.State != MatchState.Countdown || _nextCountdownNoticeSecond <= 0)
            return;

        int remaining = Mathf.CeilToInt(_match.CountdownRemaining);
        if (remaining <= 0) return;
        while (_nextCountdownNoticeSecond >= remaining)
        {
            LocalChatService.PublishNotice(_context,
                "比赛还有 " + _nextCountdownNoticeSecond + " 秒开始");
            _nextCountdownNoticeSecond--;
        }
    }

    private void TryBindMatch()
    {
        MatchManager match = FindFirstObjectByType<MatchManager>();
        if (!match || match == _match) return;
        _match = match;
        if (_context != "Match") return;
        _match.RosterChanged += HandleRosterChanged;
        _match.RoundStateChanged += HandleRoundStateChanged;
        SnapshotRoster();
        HandleRoundStateChanged(_match.State);
    }

    private static string ParticipantName(MatchParticipant participant)
    {
        return participant.Info ? participant.Info.PlayerName : participant.ConfiguredName;
    }
}
