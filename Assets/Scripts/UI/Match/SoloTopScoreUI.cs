using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public sealed class SoloTopScoreEntryUI
{
    [SerializeField] private GameObject _root;
    [SerializeField] private Image _portrait;
    [SerializeField] private Sprite _unresolvedPortrait;
    [SerializeField] private TMP_Text _portraitFallback;
    [SerializeField] private TMP_Text _name;
    [SerializeField] private TMP_Text _score;

    public void Bind(MatchParticipant participant, Sprite portrait, bool unresolved)
    {
        if (_root) _root.SetActive(unresolved || participant != null);
        if (participant == null && !unresolved) return;

        if (_portrait)
        {
            _portrait.sprite = unresolved ? _unresolvedPortrait : portrait;
            _portrait.preserveAspect = true;
            // 人数剪影原图偏蓝，用逐通道着色还原为中性灰。
            _portrait.color = unresolved ? new Color(0.95f, 0.43f, 0.28f, 1f) : portrait ? Color.white :
                new Color(0.27f, 0.29f, 0.34f, 1f);
        }
        if (_portraitFallback)
        {
            _portraitFallback.gameObject.SetActive(!unresolved && !portrait);
            if (!unresolved)
            {
                _portraitFallback.text = participant.ConfiguredModelId == "character.miyabi"
                    ? "雅" : !string.IsNullOrEmpty(participant.ConfiguredName)
                        ? participant.ConfiguredName.Substring(0, 1) : "?";
            }
        }
        if (_name)
        {
            _name.text = unresolved ? "───" : participant.Info ? participant.Info.PlayerName :
                participant.ConfiguredName;
            _name.color = unresolved ? new Color(0.7f, 0.72f, 0.75f) : participant.IsLocalPlayer
                ? new Color(0.25f, 0.69f, 1f)
                : new Color(1f, 0.29f, 0.27f);
        }
        if (_score) _score.text = unresolved ? "?" : participant.Kills.ToString();
    }
}

[DisallowMultipleComponent]
public sealed class SoloTopScoreUI : MonoBehaviour
{
    private const string PortraitCatalogId = "ui.match.replay.portrait_catalog";

    [Header("个人战顶部计分")]
    [SerializeField] private TMP_Text _modeName;
    [SerializeField] private TMP_Text _targetScore;
    [SerializeField] private TMP_Text _unrankedLocalScore;
    [SerializeField] private SoloTopScoreEntryUI[] _entries;

    private readonly List<MatchParticipant> _ranking = new List<MatchParticipant>();
    private readonly Dictionary<string, Sprite> _portraits = new Dictionary<string, Sprite>();
    private readonly HashSet<string> _loadingPortraits = new HashSet<string>();
    private readonly HashSet<string> _loadedResourceIds = new HashSet<string>();
    private MatchReplayPortraitCatalogSO _catalog;
    private int _loadVersion;

    private void OnEnable()
    {
        _loadVersion++;
        _ = LoadCatalogAsync(_loadVersion);
    }

    private void OnDisable()
    {
        _loadVersion++;
        ResourceMgr resources = ResourceMgr.Existing;
        if (resources)
        {
            foreach (string id in _loadedResourceIds)
            {
                resources.Release<Sprite>(id);
            }
            if (_catalog)
            {
                resources.Release<MatchReplayPortraitCatalogSO>(PortraitCatalogId);
            }
        }
        _loadedResourceIds.Clear();
        _loadingPortraits.Clear();
        _portraits.Clear();
        _catalog = null;
    }

    public void Refresh(MatchManager match)
    {
        if (!match || match.Config == null || !match.Config.Mode) return;

        ModeDefinitionSO mode = match.Config.Mode;
        if (_modeName) _modeName.text = mode.DisplayName;
        if (_targetScore)
        {
            _targetScore.text = match.Config.Registry.GetInt(
                "solo.scoreToWin", mode.ScoreToWin > 0 ? mode.ScoreToWin : 30).ToString();
        }

        _ranking.Clear();
        MatchParticipant local = null;
        for (int i = 0; i < match.Roster.Count; i++)
        {
            MatchParticipant participant = match.Roster[i];
            _ranking.Add(participant);
            if (participant.IsLocalPlayer) local = participant;
        }
        _ranking.Sort(CompareParticipants);

        bool localRanked = false;
        int scoredCount = 0;
        while (scoredCount < _ranking.Count && _ranking[scoredCount].Kills > 0)
        {
            scoredCount++;
        }
        for (int i = 0; i < _entries.Length; i++)
        {
            MatchParticipant participant = i < scoredCount ? _ranking[i] : null;
            bool unresolved = participant == null;
            if (participant == local) localRanked = true;
            Sprite portrait = null;
            if (participant != null && !unresolved)
            {
                string modelId = GetModelId(participant);
                if (!string.IsNullOrWhiteSpace(modelId))
                {
                    _portraits.TryGetValue(modelId, out portrait);
                    if (!portrait && _catalog && _loadingPortraits.Add(modelId))
                    {
                        _ = LoadPortraitAsync(modelId, _loadVersion);
                    }
                }
            }
            _entries[i]?.Bind(participant, portrait, unresolved);
        }
        if (_unrankedLocalScore)
        {
            _unrankedLocalScore.gameObject.SetActive(
                local != null && scoredCount > 0 && !localRanked);
            if (local != null && scoredCount > 0 && !localRanked)
            {
                string playerName = local.Info ? local.Info.PlayerName : local.ConfiguredName;
                _unrankedLocalScore.text = playerName + ":" + local.Kills;
            }
        }
    }

    private async Task LoadCatalogAsync(int version)
    {
        try
        {
            MatchReplayPortraitCatalogSO catalog = await ResourceMgr.instance
                .LoadAsync<MatchReplayPortraitCatalogSO>(PortraitCatalogId);
            if (!this || !isActiveAndEnabled || version != _loadVersion)
            {
                if (catalog) ResourceMgr.instance.Release<MatchReplayPortraitCatalogSO>(PortraitCatalogId);
                return;
            }
            _catalog = catalog;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("个人战头像目录加载失败：" + exception.Message, this);
        }
    }

    private async Task LoadPortraitAsync(string modelId, int version)
    {
        string resourceId = _catalog.FindResourceId(modelId);
        if (string.IsNullOrWhiteSpace(resourceId)) return;
        try
        {
            Sprite portrait = await ResourceMgr.instance.LoadAsync<Sprite>(resourceId);
            if (!this || !isActiveAndEnabled || version != _loadVersion)
            {
                if (portrait) ResourceMgr.instance.Release<Sprite>(resourceId);
                return;
            }
            if (portrait)
            {
                _loadedResourceIds.Add(resourceId);
                _portraits[modelId] = portrait;
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("个人战头像加载失败：" + exception.Message, this);
        }
    }

    private static string GetModelId(MatchParticipant participant)
    {
        if (participant.Info && participant.Info.TryGetComponent(
                out PlayerCharacterModelCtrl models))
        {
            return models.CurrentModelId;
        }
        return participant.ConfiguredModelId;
    }

    private static int CompareParticipants(MatchParticipant a, MatchParticipant b)
    {
        int kills = b.Kills.CompareTo(a.Kills);
        if (kills != 0) return kills;
        int order = a.ScoreReachedSequence.CompareTo(b.ScoreReachedSequence);
        if (order != 0) return order;
        return a.Slot.CompareTo(b.Slot);
    }
}
