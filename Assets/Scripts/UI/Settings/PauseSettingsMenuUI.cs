using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PauseSettingsMenuUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _rootGroup;
    [SerializeField] private GameObject _pausePage;
    [SerializeField] private GameObject _settingsPage;
    [SerializeField] private GameObject _returnLobbyButton;
    [SerializeField] private Button _resumeButton;
    [SerializeField] private Button _settingsButton;
    [SerializeField] private Button _quitButton;
    [SerializeField] private Button _lobbyButton;
    [SerializeField] private Button _closeButton;
    [SerializeField] private Button _volumeTab;
    [SerializeField] private Button _bindingsTab;
    [SerializeField] private Button _aboutTab;
    [SerializeField] private GameObject _volumePage;
    [SerializeField] private GameObject _bindingsPage;
    [SerializeField] private GameObject _aboutPage;
    [SerializeField] private Slider _masterSlider;
    [SerializeField] private Slider _musicSlider;
    [SerializeField] private Slider _sfxSlider;
    [SerializeField] private ScrollRect _bindingsScroll;
    [SerializeField] private RectTransform _bindingContent;
    [SerializeField] private GameObject _bindingRowTemplate;
    [SerializeField] private TMP_Text _bindingStatus;
    [SerializeField] private Button _resetAllButton;
    [SerializeField] private Image _volumeTabBackground;
    [SerializeField] private Image _bindingsTabBackground;
    [SerializeField] private Image _aboutTabBackground;

    private static readonly Color TabSelected = new Color32(242, 209, 112, 255);
    private static readonly Color TabIdle = new Color32(48, 48, 50, 255);
    private GameplayModalSession _modal;
    private InputBindingService _bindings;
    private MatchPostGameUI _postGameUi;
    private bool _open;
    private bool _showSettings;
    private int _tab;
    private int _openedFrame;
    private bool _bindingsBuilt;
    private bool _externalSettings;
    private Action _onClosed;

    public bool IsOpen { get { return _open; } }

    private void Awake()
    {
        SetRootVisible(false);
        _resumeButton.onClick.AddListener(Close);
        _settingsButton.onClick.AddListener(ShowSettings);
        _quitButton.onClick.AddListener(QuitGame);
        _lobbyButton.onClick.AddListener(ReturnLobby);
        _closeButton.onClick.AddListener(BackToPause);
        _volumeTab.onClick.AddListener(() => SelectTab(0));
        _bindingsTab.onClick.AddListener(() => SelectTab(1));
        _aboutTab.onClick.AddListener(() => SelectTab(2));
        _masterSlider.onValueChanged.AddListener(value => AudioMgr.instance.SetVolume(GJAudioVolumeChannel.Master, value));
        _musicSlider.onValueChanged.AddListener(value => AudioMgr.instance.SetVolume(GJAudioVolumeChannel.Music, value));
        _sfxSlider.onValueChanged.AddListener(value => AudioMgr.instance.SetVolume(GJAudioVolumeChannel.Sfx, value));
        if (_resetAllButton) _resetAllButton.onClick.AddListener(ResetAllBindings);
    }

    private void Update()
    {
        if (_open && IsFinalResultVisible())
        {
            Close();
            return;
        }

        if (!InputMgr.instance || !InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings) ||
            InputMgr.instance.BindingService?.IsRebinding == true || Time.frameCount == _openedFrame)
            return;

        if (_open)
        {
            if (_showSettings) BackToPause();
            else Close();
            return;
        }

        if (!CanOpen()) return;
        Open();
    }

    private bool CanOpen()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (sceneName != "Lobby" && !sceneName.StartsWith("BattleField", StringComparison.Ordinal))
            return false;
        if (SceneTransitionService.IsLoading || GameplayModalSession.IsAnyActiveOrReleasedThisFrame ||
            Cursor.lockState != CursorLockMode.Locked || Cursor.visible)
            return false;
        if (IsFinalResultVisible()) return false;
        CharacterSelectionManager selection = FindFirstObjectByType<CharacterSelectionManager>();
        if (selection && selection.IsOpen) return false;
        ScoreboardUI scoreboard = FindFirstObjectByType<ScoreboardUI>();
        if (scoreboard && scoreboard.IsVisible) return false;
        return TryGetMenuPlayer(out _);
    }

    private bool IsFinalResultVisible()
    {
        if (!_postGameUi)
        {
            MatchManager match = MatchManager.Current;
            if (!match || match.State != MatchState.MatchOver)
            {
                return false;
            }
            _postGameUi = FindFirstObjectByType<MatchPostGameUI>(FindObjectsInactive.Include);
        }

        Transform resultRoot = _postGameUi ? _postGameUi.ResultRoot : null;
        return resultRoot && resultRoot.gameObject.activeInHierarchy;
    }

    private static bool TryGetMenuPlayer(out GameObject player)
    {
        if (LocalPlayerLocator.TryGet(out player))
        {
            return true;
        }

        MatchManager match = MatchManager.Current;
        MatchParticipant local = match ? match.LocalParticipant : null;
        player = local != null && local.Info ? local.Info.gameObject : null;
        return player;
    }

    private void Open()
    {
        if (!TryGetMenuPlayer(out GameObject player)) return;
        OpenForPlayer(player, false, null);
    }

    public bool OpenSettings(GameObject interactor, Action onClosed = null)
    {
        if (_open || !interactor || SceneTransitionService.IsLoading || IsFinalResultVisible())
            return false;
        OpenForPlayer(interactor, true, onClosed);
        ShowSettings();
        return true;
    }

    public void CloseExternalSettings()
    {
        if (_open && _externalSettings) Close();
    }

    private void OpenForPlayer(GameObject player, bool externalSettings, Action onClosed)
    {
        GameplayEventSystemUtility.Ensure();
        _modal = new GameplayModalSession(this, player);
        _modal.Acquire();
        _open = true;
        _showSettings = false;
        _externalSettings = externalSettings;
        _onClosed = onClosed;
        _openedFrame = Time.frameCount;
        SetRootVisible(true);
        _pausePage.SetActive(true);
        _settingsPage.SetActive(false);
        _returnLobbyButton.SetActive(SceneManager.GetActiveScene().name != "Lobby");
    }

    private void Close()
    {
        if (!_open) return;
        _bindings?.CancelRebind();
        _open = false;
        _showSettings = false;
        SetRootVisible(false);
        _modal?.Release();
        _modal = null;
        _externalSettings = false;
        Action onClosed = _onClosed;
        _onClosed = null;
        onClosed?.Invoke();
    }

    private void ShowSettings()
    {
        _showSettings = true;
        _pausePage.SetActive(false);
        _settingsPage.SetActive(true);
        _masterSlider.SetValueWithoutNotify(AudioMgr.instance.GetVolume(GJAudioVolumeChannel.Master));
        _musicSlider.SetValueWithoutNotify(AudioMgr.instance.GetVolume(GJAudioVolumeChannel.Music));
        _sfxSlider.SetValueWithoutNotify(AudioMgr.instance.GetVolume(GJAudioVolumeChannel.Sfx));
        _bindings = InputMgr.instance.BindingService;
        SelectTab(0);
    }

    private void BackToPause()
    {
        if (_externalSettings)
        {
            Close();
            return;
        }
        _bindings?.CancelRebind();
        _showSettings = false;
        _settingsPage.SetActive(false);
        _pausePage.SetActive(true);
    }

    private void SelectTab(int tab)
    {
        _tab = tab;
        _volumePage.SetActive(tab == 0);
        _bindingsPage.SetActive(tab == 1);
        _aboutPage.SetActive(tab == 2);
        _volumeTabBackground.color = tab == 0 ? TabSelected : TabIdle;
        _bindingsTabBackground.color = tab == 1 ? TabSelected : TabIdle;
        _aboutTabBackground.color = tab == 2 ? TabSelected : TabIdle;
        SetTabTextColor(_volumeTab, tab == 0);
        SetTabTextColor(_bindingsTab, tab == 1);
        SetTabTextColor(_aboutTab, tab == 2);
        if (tab == 1)
        {
            if (_bindingsBuilt) RefreshVisibleBindingRows();
            else
            {
                RefreshBindings();
                _bindingsBuilt = true;
            }
        }
    }

    private static void SetTabTextColor(Button button, bool selected)
    {
        TMP_Text label = button ? button.GetComponentInChildren<TMP_Text>(true) : null;
        if (label) label.color = selected ? new Color32(31, 31, 34, 255) : Color.white;
    }

    private void RefreshBindings()
    {
        if (!_bindingContent || !_bindingRowTemplate || _bindings == null) return;
        float scrollPosition = _bindingsScroll ? _bindingsScroll.verticalNormalizedPosition : 1f;
        for (int i = _bindingContent.childCount - 1; i >= 0; i--)
        {
            Transform child = _bindingContent.GetChild(i);
            if (child.gameObject != _bindingRowTemplate) Destroy(child.gameObject);
        }
        _bindingRowTemplate.SetActive(false);
        foreach (GJInputAction action in Enum.GetValues(typeof(GJInputAction)))
        {
            if (action == GJInputAction.Look) continue;
            var infos = _bindings.GetBindings(action);
            bool modeShown = false;
            for (int i = 0; i < infos.Count; i++)
            {
                InputBindingInfo info = infos[i];
                if (info.IsComposite) continue;
                GameObject row = Instantiate(_bindingRowTemplate, _bindingContent);
                row.name = action + "_" + info.BindingIndex;
                row.SetActive(true);
                bool showMode = !modeShown && InputMgr.CanChangeActivationMode(action);
                if (showMode) modeShown = true;
                row.GetComponent<InputBindingRowUI>().Configure(this, action, info.BindingIndex,
                    ActionName(action, info), BindingName(info), ModeName(action), showMode);
            }
        }
        if (_bindingStatus) _bindingStatus.text = string.Empty;
        if (_bindingsScroll)
        {
            Canvas.ForceUpdateCanvases();
            _bindingsScroll.verticalNormalizedPosition = scrollPosition;
        }
    }

    public void Rebind(InputBindingRowUI row)
    {
        if (!row || _bindings == null || _bindings.IsRebinding) return;
        if (_bindingStatus) _bindingStatus.text = string.Empty;
        row.ShowListening();
        if (_bindings.StartRebind(row.Action, row.BindingIndex,
            result =>
            {
                _openedFrame = Time.frameCount;
                RefreshBindingRow(row);
                if (_bindingStatus) _bindingStatus.text = result.IsSuccessful ? string.Empty : "按键冲突";
            },
            () =>
            {
                _openedFrame = Time.frameCount;
                RefreshBindingRow(row);
                if (_bindingStatus) _bindingStatus.text = string.Empty;
            }) == null)
        {
            RefreshBindingRow(row);
        }
    }

    public void ToggleMode(InputBindingRowUI row)
    {
        if (!row) return;
        GJInputAction action = row.Action;
        InputActivationMode current = InputMgr.instance.GetActivationMode(action);
        InputMgr.instance.SetActivationMode(action,
            current == InputActivationMode.Toggle ? InputActivationMode.Hold : InputActivationMode.Toggle);
        row.SetModeName(ModeName(action), true);
    }

    public void ResetBinding(InputBindingRowUI row)
    {
        if (!row || _bindings == null) return;
        _bindings.ResetBinding(row.Action, row.BindingIndex);
        RefreshBindingRow(row);
    }

    private void ResetAllBindings()
    {
        _bindings?.ResetAll();
        InputMgr.instance.ResetActivationModes();
        RefreshVisibleBindingRows();
        if (_bindingStatus) _bindingStatus.text = string.Empty;
    }

    private void RefreshVisibleBindingRows()
    {
        foreach (InputBindingRowUI row in _bindingContent.GetComponentsInChildren<InputBindingRowUI>(true))
        {
            if (row.gameObject == _bindingRowTemplate) continue;
            RefreshBindingRow(row);
            row.SetModeName(ModeName(row.Action), InputMgr.CanChangeActivationMode(row.Action) &&
                IsFirstBindingRow(row));
        }
    }

    private void RefreshBindingRow(InputBindingRowUI row)
    {
        if (!row || _bindings == null) return;
        var infos = _bindings.GetBindings(row.Action);
        for (int i = 0; i < infos.Count; i++)
        {
            if (infos[i].BindingIndex != row.BindingIndex) continue;
            row.SetBindingName(BindingName(infos[i]));
            return;
        }
    }

    private bool IsFirstBindingRow(InputBindingRowUI row)
    {
        for (int i = 0; i < _bindingContent.childCount; i++)
        {
            InputBindingRowUI candidate = _bindingContent.GetChild(i).GetComponent<InputBindingRowUI>();
            if (candidate && candidate.gameObject == _bindingRowTemplate) continue;
            if (candidate && candidate != row && candidate.Action == row.Action &&
                candidate.BindingIndex < row.BindingIndex) return false;
        }
        return true;
    }

    private static string ModeName(GJInputAction action)
    {
        return InputMgr.CanChangeActivationMode(action)
            ? InputMgr.instance.GetActivationMode(action) == InputActivationMode.Toggle ? "点击切换" : "按住生效"
            : string.Empty;
    }

    private static string BindingName(InputBindingInfo info)
    {
        return string.IsNullOrWhiteSpace(info.DisplayName) ? "未绑定" : info.DisplayName;
    }

    private static string ActionName(GJInputAction action, InputBindingInfo info)
    {
        string name = ActionName(action);
        if (!info.IsPartOfComposite) return name;
        switch (info.Name)
        {
            case "up": return name + " · 上";
            case "down": return name + " · 下";
            case "left": return name + " · 左";
            case "right": return name + " · 右";
            default: return name;
        }
    }

    private static string ActionName(GJInputAction action)
    {
        switch (action)
        {
            case GJInputAction.Move: return "移动";
            case GJInputAction.Look: return "视角";
            case GJInputAction.JumpVault: return "跳跃 / 翻越";
            case GJInputAction.Sprint: return "疾跑";
            case GJInputAction.Fire: return "开火";
            case GJInputAction.Aim: return "开镜";
            case GJInputAction.Reload: return "换弹";
            case GJInputAction.Inspect: return "检视";
            case GJInputAction.Scoreboard: return "战绩板";
            case GJInputAction.Settings: return "设置 / 返回";
            case GJInputAction.CycleWeapon: return "切换武器";
            case GJInputAction.Slide: return "滑铲";
            case GJInputAction.ToggleView: return "切换视角";
            case GJInputAction.Punch: return "近战";
            case GJInputAction.Interact: return "互动";
            case GJInputAction.OpenShop: return "打开商店";
            case GJInputAction.DropWeapon: return "丢弃武器";
            case GJInputAction.PickupWeapon: return "拾取武器";
            case GJInputAction.LobbyStartGame: return "开始比赛";
            case GJInputAction.LobbyLoadout: return "战备配置";
            case GJInputAction.LobbySwitchCharacter: return "切换角色";
            case GJInputAction.LobbyToggleArea: return "进入大厅 / 靶场";
            case GJInputAction.LobbyAccessories: return "饰品";
            case GJInputAction.LobbyFriends: return "好友";
            case GJInputAction.LobbyReturnWorld: return "回到自己的世界";
            case GJInputAction.Chat: return "聊天 / 发送";
            case GJInputAction.ChatToggleChannel: return "切换聊天频道";
            case GJInputAction.Signal: return "信号轮盘（长按）";
            case GJInputAction.QuickSignal: return "快捷标记";
            default: return action.ToString();
        }
    }

    private void ReturnLobby()
    {
        Close();
        SceneTransitionService.LoadScene(SceneTransitionService.LobbyResourceId);
    }

    private void QuitGame()
    {
        Close();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void SetRootVisible(bool visible)
    {
        if (!_rootGroup) return;
        _rootGroup.alpha = visible ? 1f : 0f;
        _rootGroup.interactable = visible;
        _rootGroup.blocksRaycasts = visible;
    }

    private void OnDestroy()
    {
        Close();
    }
}
