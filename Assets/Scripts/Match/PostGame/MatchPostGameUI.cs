using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MatchPostGameUI : MonoBehaviour
{
    [SerializeField, InspectorName("总画布组")] private CanvasGroup _rootGroup;
    [SerializeField, InspectorName("黑屏")] private Image _blackout;
    [SerializeField, InspectorName("白闪")] private Image _whiteFlash;
    [SerializeField, InspectorName("终局灰色遮罩")] private Image _matchEndOverlay;
    [SerializeField, InspectorName("终局胜败文字")] private TMP_Text _matchEndText;
    [SerializeField, InspectorName("全场最佳标题根节点")] private RectTransform _highlightTitleRoot;
    [SerializeField, InspectorName("全场最佳固定文字")] private TMP_Text _highlightCaption;
    [SerializeField, InspectorName("全场最佳玩家名")] private TMP_Text _highlightPlayerName;
    [SerializeField, InspectorName("回放 HUD 根节点")] private CanvasGroup _replayHud;
    [SerializeField, InspectorName("回放顶部遮罩")] private GameObject _replayHeaderRoot;
    [SerializeField, InspectorName("回放顶部类型标题")] private TMP_Text _replayCaption;
    [SerializeField, InspectorName("回放顶部玩家名")] private TMP_Text _replayHeaderPlayerName;
    [SerializeField, InspectorName("回放顶部比分")] private TMP_Text _replayHeaderScore;
    [SerializeField, InspectorName("回放顶部时间")] private TMP_Text _replayHeaderTime;
    [SerializeField, InspectorName("回放玩家卡片")] private GameObject _replayPlayerCard;
    [SerializeField, InspectorName("回放玩家头像")] private Image _replayPlayerPortrait;
    [SerializeField, InspectorName("头像缺失时角色文字")] private TMP_Text _replayPortraitFallback;
    [SerializeField, InspectorName("回放卡片玩家名")] private TMP_Text _replayCardPlayerName;
    [SerializeField, InspectorName("回放卡片KDA")] private TMP_Text _replayCardKda;
    [SerializeField, InspectorName("回放血量")] private Slider _replayHealth;
    [SerializeField, InspectorName("回放护甲")] private Slider _replayArmor;
    [SerializeField, InspectorName("回放头盔状态")] private TMP_Text _replayHelmet;
    [SerializeField, InspectorName("回放弹药")] private TMP_Text _replayAmmo;
    [SerializeField, InspectorName("回放击杀反馈")] private TMP_Text _replayKillFeedback;
    [SerializeField, InspectorName("结算根节点")] private GameObject _resultRoot;
    [SerializeField, InspectorName("返回大厅按钮")] private Button _returnButton;

    public Button ReturnButton { get { return _returnButton; } }
    public Transform ResultRoot { get { return _resultRoot ? _resultRoot.transform : null; } }
    public float BlackAlpha
    {
        get { return _blackout ? _blackout.color.a : 0f; }
        set { SetImageAlpha(_blackout, value); }
    }
    public float WhiteAlpha
    {
        get { return _whiteFlash ? _whiteFlash.color.a : 0f; }
        set { SetImageAlpha(_whiteFlash, value); }
    }

    private void Awake()
    {
        if (_rootGroup)
        {
            _rootGroup.alpha = 1f;
            _rootGroup.interactable = true;
            _rootGroup.blocksRaycasts = true;
        }
        BlackAlpha = 0f;
        WhiteAlpha = 0f;
        SetMatchEndVisible(false);
        ConfigureSingleLine(_highlightCaption);
        ConfigureSingleLine(_highlightPlayerName);
        ConfigureSingleLine(_replayCaption);
        ConfigureSingleLine(_replayHeaderPlayerName);
        ConfigureSingleLine(_replayCardPlayerName);
        ConfigureSingleLine(_replayCardKda);
        SetHighlightTitle(string.Empty, false);
        SetReplayHud(false);
        if (_replayKillFeedback) _replayKillFeedback.gameObject.SetActive(false);
        SetResultVisible(false);
    }

    public void ShowReplayKillFeedback(string victimName, bool headshot)
    {
        if (!_replayKillFeedback)
        {
            return;
        }
        _replayKillFeedback.text = headshot
            ? "爆头击杀  " + (victimName ?? string.Empty)
            : "击杀  " + (victimName ?? string.Empty);
        _replayKillFeedback.gameObject.SetActive(true);
        CancelInvoke(nameof(HideReplayKillFeedback));
        Invoke(nameof(HideReplayKillFeedback), 1.2f);
    }

    public void SetMatchEndVisible(bool visible)
    {
        if (_matchEndOverlay)
        {
            _matchEndOverlay.gameObject.SetActive(visible);
        }
        if (_matchEndText)
        {
            _matchEndText.gameObject.SetActive(false);
        }
    }

    public void ShowMatchEndText(bool victory)
    {
        if (!_matchEndText)
        {
            return;
        }

        _matchEndText.text = victory ? "胜利" : "战败";
        _matchEndText.color = victory
            ? new Color(1f, 0.81f, 0.2f, 1f)
            : new Color(1f, 0.24f, 0.22f, 1f);
        _matchEndText.gameObject.SetActive(true);
    }

    public float MatchEndTextStartX
    {
        get
        {
            if (!_matchEndText)
            {
                return 1350f;
            }

            RectTransform parent = _matchEndText.rectTransform.parent as RectTransform;
            return parent
                ? (parent.rect.width + _matchEndText.rectTransform.rect.width) * 0.5f + 32f
                : 1350f;
        }
    }

    public void SetMatchEndTextPosition(float x)
    {
        if (_matchEndText)
        {
            _matchEndText.rectTransform.anchoredPosition =
                new Vector2(x, _matchEndText.rectTransform.anchoredPosition.y);
        }
    }

    public void SetMatchEndTextAlpha(float alpha)
    {
        if (!_matchEndText)
        {
            return;
        }

        Color color = _matchEndText.color;
        color.a = Mathf.Clamp01(alpha);
        _matchEndText.color = color;
    }

    private void HideReplayKillFeedback()
    {
        if (_replayKillFeedback)
        {
            _replayKillFeedback.gameObject.SetActive(false);
        }
    }

    public void SetHighlightTitle(string playerName, bool visible)
    {
        SetHighlightTitle(playerName, visible, MatchReplayKind.MatchBest);
    }

    public void SetHighlightTitle(string playerName, bool visible, MatchReplayKind kind)
    {
        if (_highlightCaption)
        {
            _highlightCaption.text = MatchReplayClip.GetTitle(kind) + "：";
        }
        if (_replayCaption)
        {
            _replayCaption.text = MatchReplayClip.GetTitle(kind) + "：";
        }
        if (_highlightPlayerName)
        {
            _highlightPlayerName.text = playerName ?? string.Empty;
        }
        if (_highlightTitleRoot)
        {
            _highlightTitleRoot.gameObject.SetActive(visible);
            if (visible)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(_highlightTitleRoot);
            }
        }
    }

    public void SetHighlightTitlePosition(float normalizedProgress)
    {
        if (!_highlightTitleRoot)
        {
            return;
        }
        float progress = Mathf.Clamp01(normalizedProgress);
        Vector2 position = _highlightTitleRoot.anchoredPosition;
        position.x = Mathf.Lerp(-900f, 80f, progress);
        _highlightTitleRoot.anchoredPosition = position;
        CanvasGroup group = _highlightTitleRoot.GetComponent<CanvasGroup>();
        if (group)
        {
            group.alpha = Mathf.SmoothStep(0f, 1f, progress);
        }
    }

    public void SetHighlightTitleExitPosition(float normalizedProgress)
    {
        if (!_highlightTitleRoot)
        {
            return;
        }
        float progress = Mathf.Clamp01(normalizedProgress);
        Vector2 position = _highlightTitleRoot.anchoredPosition;
        position.x = Mathf.Lerp(80f, 280f, progress);
        _highlightTitleRoot.anchoredPosition = position;
        CanvasGroup group = _highlightTitleRoot.GetComponent<CanvasGroup>();
        if (group)
        {
            group.alpha = 1f - Mathf.SmoothStep(0f, 1f, progress);
        }
    }

    public void SetReplayHud(bool visible)
    {
        if (!_replayHud)
        {
            return;
        }
        _replayHud.alpha = visible ? 1f : 0f;
        _replayHud.interactable = false;
        _replayHud.blocksRaycasts = false;
        if (_replayHeaderRoot) _replayHeaderRoot.SetActive(visible);
        if (_replayPlayerCard) _replayPlayerCard.SetActive(visible);
    }

    public void SetReplayHeader(bool visible)
    {
        if (_replayHeaderRoot) _replayHeaderRoot.SetActive(visible);
        if (_replayPlayerCard) _replayPlayerCard.SetActive(visible);
    }

    public void UpdateReplayHud(
        MatchReplayActorFrame actor,
        MatchReplayFrame frame,
        string playerName)
    {
        if (actor == null)
        {
            return;
        }
        if (_replayHealth)
        {
            _replayHealth.value = Mathf.Clamp01(actor.HealthNormalized);
        }
        if (_replayArmor)
        {
            _replayArmor.gameObject.SetActive(actor.ArmorNormalized > 0f);
            _replayArmor.value = Mathf.Clamp01(actor.ArmorNormalized);
        }
        if (_replayHelmet)
        {
            _replayHelmet.gameObject.SetActive(actor.HasHelmet);
            _replayHelmet.text = "头盔";
        }
        if (_replayAmmo)
        {
            _replayAmmo.text = string.Format(
                "{0:00}  /  {1:000}",
                Mathf.Max(0, actor.MagazineAmmo),
                Mathf.Max(0, actor.ReserveAmmo));
        }
        if (_replayHeaderPlayerName) _replayHeaderPlayerName.text = playerName ?? string.Empty;
        if (_replayHeaderScore && frame != null)
            _replayHeaderScore.text = frame.FriendlyScore + "  :  " + frame.HostileScore;
        if (_replayHeaderTime && frame != null)
        {
            int seconds = Mathf.Max(0, Mathf.CeilToInt(frame.RoundTimeRemaining));
            _replayHeaderTime.text = string.Format("{0:00}:{1:00}", seconds / 60, seconds % 60);
        }
    }

    public void SetResultVisible(bool visible)
    {
        if (_resultRoot)
        {
            _resultRoot.SetActive(visible);
        }
    }

    public void SetReplayPlayerCard(
        string playerName,
        int kills,
        int deaths,
        int assists,
        Sprite portrait,
        string fallbackText)
    {
        if (_replayCardPlayerName)
        {
            _replayCardPlayerName.text = playerName ?? string.Empty;
        }
        if (_replayCardKda)
        {
            _replayCardKda.text = string.Format(
                "K:{0}  D:{1}  A:{2}", kills, deaths, assists);
        }
        if (_replayPlayerPortrait)
        {
            _replayPlayerPortrait.sprite = portrait;
            _replayPlayerPortrait.gameObject.SetActive(portrait);
        }
        if (_replayPortraitFallback)
        {
            _replayPortraitFallback.text = fallbackText ?? string.Empty;
            _replayPortraitFallback.gameObject.SetActive(!portrait);
        }
    }

    private static void SetImageAlpha(Image image, float alpha)
    {
        if (!image)
        {
            return;
        }
        Color color = image.color;
        color.a = Mathf.Clamp01(alpha);
        image.color = color;
        image.raycastTarget = color.a > 0.01f;
    }

    private static void ConfigureSingleLine(TMP_Text text)
    {
        if (!text)
        {
            return;
        }
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.maxVisibleLines = 1;
    }
}
