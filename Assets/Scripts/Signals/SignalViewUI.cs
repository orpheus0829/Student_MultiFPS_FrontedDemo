using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SignalViewUI : MonoBehaviour
{
    public const string ResourceId = "ui.signal.view";

    [SerializeField] private RectTransform _wheel;
    [SerializeField] private CanvasGroup _wheelGroup;
    [SerializeField] private SignalWheelItemUI _itemTemplate;
    [SerializeField] private RectTransform _pointer;
    [SerializeField] private TMP_Text _centerLabel;
    [SerializeField] private SignalMarkerUI _markerTemplate;
    [SerializeField, Min(0.1f)] private float _mouseSensitivity = 1.3f;
    [SerializeField, Min(1f)] private float _deadZone = 38f;

    private readonly List<SignalWheelItemUI> _items = new List<SignalWheelItemUI>();
    private readonly Dictionary<long, SignalMarkerUI> _markers = new Dictionary<long, SignalMarkerUI>();
    private readonly HashSet<long> _active = new HashSet<long>();
    private readonly List<long> _expired = new List<long>();
    private readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
    private readonly Dictionary<string, Task<Sprite>> _loadingSprites = new Dictionary<string, Task<Sprite>>();
    private ResourceScope _resources;
    private MatchReplayPortraitCatalogSO _portraits;
    private PlayerInfo _viewer;
    private PlayerSignalCtrl _playerSignals;
    private TacticalSignalMgr _manager;
    private Vector2 _selection;
    private bool _open;
    private float _openedAt;
    private float _closedAt;

    public string SelectedId { get; private set; }
    public bool IsOpen { get { return _open; } }

    private void Awake()
    {
        _itemTemplate.gameObject.SetActive(false);
        _markerTemplate.gameObject.SetActive(false);
        _wheelGroup.alpha = 0f;
        _wheelGroup.blocksRaycasts = false;
        _wheel.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (_open)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - _openedAt) / 0.16f);
            float scale = 1f + 2.70158f * Mathf.Pow(t - 1f, 3f) + 1.70158f * Mathf.Pow(t - 1f, 2f);
            _wheel.localScale = Vector3.one * Mathf.Max(0.05f, scale);
            _wheelGroup.alpha = Mathf.Clamp01(t * 4f);
        }
        else if (_wheel.gameObject.activeSelf)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - _closedAt) / 0.13f);
            _wheelGroup.alpha = 1f - t;
            _wheel.localScale = Vector3.one * (1f - t * 0.12f);
            if (t >= 1f)
            {
                _wheel.gameObject.SetActive(false);
            }
        }
    }

    private void LateUpdate()
    {
        if (!_manager || !_viewer)
        {
            return;
        }
        Camera camera = _playerSignals ? _playerSignals.ViewCamera : PlayerViewEndpoint.ActiveViewCamera;
        _active.Clear();
        IReadOnlyList<SignalMessage> messages = _manager.Messages;
        for (int i = 0; i < messages.Count; i++)
        {
            SignalMessage message = messages[i];
            if (!TacticalSignalMgr.CanObserve(message, _viewer))
            {
                continue;
            }
            _active.Add(message.Sequence);
            if (!_markers.TryGetValue(message.Sequence, out SignalMarkerUI marker))
            {
                marker = Instantiate(_markerTemplate, _markerTemplate.transform.parent);
                marker.Configure(message);
                marker.gameObject.SetActive(true);
                _markers.Add(message.Sequence, marker);
                _ = LoadMarkerIconAsync(marker, message);
            }
            marker.Refresh(camera, _viewer);
        }
        RemoveInactiveMarkers();
    }

    private void RemoveInactiveMarkers()
    {
        _expired.Clear();
        foreach (KeyValuePair<long, SignalMarkerUI> pair in _markers)
        {
            if (!_active.Contains(pair.Key))
            {
                Destroy(pair.Value.gameObject);
                _expired.Add(pair.Key);
            }
        }
        for (int i = 0; i < _expired.Count; i++)
        {
            _markers.Remove(_expired[i]);
        }
    }

    private void OnDestroy()
    {
        if (_manager)
        {
            _manager.Published -= HandlePublished;
        }
        _resources?.Dispose();
    }

    public async Task ConfigureAsync(SignalCatalogSO catalog, PlayerInfo viewer)
    {
        _viewer = viewer;
        _playerSignals = viewer.GetComponent<PlayerSignalCtrl>();
        _manager = TacticalSignalMgr.instance;
        _manager.Published += HandlePublished;
        _resources = new ResourceScope(ResourceMgr.instance);
        int count = 0;
        for (int i = 0; i < catalog.Signals.Count; i++)
        {
            if (catalog.Signals[i] != null && catalog.Signals[i].ShowInWheel)
            {
                count++;
            }
        }
        for (int i = 0; i < catalog.Signals.Count; i++)
        {
            SignalDefinition definition = catalog.Signals[i];
            if (definition == null || !definition.ShowInWheel)
            {
                continue;
            }
            SignalWheelItemUI item = Instantiate(_itemTemplate, _itemTemplate.transform.parent);
            item.Configure(definition, _items.Count, count, _wheel.sizeDelta.x * 0.5f);
            item.gameObject.SetActive(true);
            _items.Add(item);
            _ = SetIconAsync(item.Icon, definition.IconResourceId);
        }
        _itemTemplate.transform.SetAsFirstSibling();
        if (!string.IsNullOrWhiteSpace(catalog.PortraitCatalogId))
        {
            _portraits = await _resources.LoadAsync<MatchReplayPortraitCatalogSO>(catalog.PortraitCatalogId);
        }
    }

    public async Task ConfigureReplayAsync(MatchReplayClip clip)
    {
        _resources = new ResourceScope(ResourceMgr.instance);
        SignalCatalogSO catalog = await _resources.LoadAsync<SignalCatalogSO>(SignalCatalogSO.ResourceId);
        if (!this || _resources.IsDisposed)
        {
            return;
        }
        if (catalog && !string.IsNullOrWhiteSpace(catalog.PortraitCatalogId))
        {
            _portraits = await _resources.LoadAsync<MatchReplayPortraitCatalogSO>(catalog.PortraitCatalogId);
        }
        _resources.Release<SignalCatalogSO>(SignalCatalogSO.ResourceId);
        for (int i = 0; this && !_resources.IsDisposed && i < clip.Frames.Count; i++)
        {
            MatchReplayFrame frame = clip.Frames[i];
            MatchReplayActorFrame viewer = FindReplayViewer(frame, clip.HighlightSlot);
            for (int j = 0; frame.Signals != null && j < frame.Signals.Count; j++)
            {
                MatchReplaySignalFrame signal = frame.Signals[j];
                if (signal.CanObserve(viewer, frame.RoundIndex))
                {
                    await SetIconAsync(null, ResolveMarkerIconId(signal.IconResourceId, signal.EnemyModelId));
                }
            }
        }
    }

    public void ApplyReplaySnapshot(MatchReplayFrame current, MatchReplayFrame next,
        float blend, double replayTime, int viewerSlot, Camera camera)
    {
        _active.Clear();
        MatchReplayActorFrame viewer = FindReplayViewer(current, viewerSlot);
        for (int i = 0; current.Signals != null && i < current.Signals.Count; i++)
        {
            MatchReplaySignalFrame signal = current.Signals[i];
            if (!signal.CanObserve(viewer, current.RoundIndex) || replayTime < signal.CreatedAt)
            {
                continue;
            }
            _active.Add(signal.Sequence);
            if (!_markers.TryGetValue(signal.Sequence, out SignalMarkerUI marker))
            {
                marker = Instantiate(_markerTemplate, _markerTemplate.transform.parent);
                marker.Configure(signal.Color, !string.IsNullOrWhiteSpace(signal.EnemyModelId));
                marker.gameObject.SetActive(true);
                _markers.Add(signal.Sequence, marker);
                _ = SetIconAsync(marker.Icon, ResolveMarkerIconId(signal.IconResourceId, signal.EnemyModelId));
            }
            MatchReplaySignalFrame following = next != null && next.RoundIndex == current.RoundIndex &&
                next.MatchState == current.MatchState ? MatchReplaySignalFrame.Find(next, signal.Sequence) : null;
            Vector3 position = following != null
                ? Vector3.Lerp(signal.Position, following.Position, blend) : signal.Position;
            marker.Refresh(camera, position, (float)(replayTime - signal.CreatedAt), signal.Duration);
        }
        RemoveInactiveMarkers();
    }

    private static MatchReplayActorFrame FindReplayViewer(MatchReplayFrame frame, int slot)
    {
        for (int i = 0; frame != null && frame.Actors != null && i < frame.Actors.Count; i++)
        {
            if (frame.Actors[i].Slot == slot)
            {
                return frame.Actors[i];
            }
        }
        return null;
    }

    public void Open()
    {
        _open = true;
        _openedAt = Time.unscaledTime;
        _selection = Vector2.zero;
        SelectedId = null;
        _wheel.gameObject.SetActive(true);
        _wheel.localScale = Vector3.one * 0.05f;
        _pointer.anchoredPosition = Vector2.zero;
        _centerLabel.text = "信号\n<size=16>移向选项 · 松开发送</size>";
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].SetSelected(false);
        }
    }

    public void MoveSelection(Vector2 delta)
    {
        if (!_open)
        {
            return;
        }
        _selection = Vector2.ClampMagnitude(_selection + delta * _mouseSensitivity, _wheel.sizeDelta.x * 0.37f);
        _pointer.anchoredPosition = _selection;
        int index = RadialSliceGraphic.FindSlice(_selection, _items.Count, _deadZone);
        SelectedId = index >= 0 ? _items[index].Definition.Id : null;
        _centerLabel.text = index >= 0 ? _items[index].Definition.Label : "信号\n<size=16>移向选项 · 松开发送</size>";
        for (int i = 0; i < _items.Count; i++)
        {
            _items[i].SetSelected(i == index);
        }
    }

    public void Close()
    {
        _open = false;
        _closedAt = Time.unscaledTime;
    }

    private void HandlePublished(SignalMessage message)
    {
        if (!TacticalSignalMgr.CanObserve(message, _viewer))
        {
            return;
        }
        string context = _viewer.gameObject.scene.name == "Lobby" ? "Lobby" : "Match";
        LocalChatService.PublishSignalNotice(context, message.Notice, message.SenderTeam);
        if (message.Voice != null && message.Sender.TryGetComponent(out CombatVoiceCtrl voice))
        {
            voice.SpeakSignal(message.Voice.Text, message.Voice.AudioResourceId);
        }
    }

    private async Task LoadMarkerIconAsync(SignalMarkerUI marker, SignalMessage message)
    {
        if (marker)
        {
            await SetIconAsync(marker.Icon, ResolveMarkerIconId(message.IconResourceId, message.EnemyModelId));
        }
    }

    private string ResolveMarkerIconId(string icon, string modelId)
    {
        if (_portraits && !string.IsNullOrWhiteSpace(modelId))
        {
            string portrait = _portraits.FindResourceId(modelId);
            if (!string.IsNullOrWhiteSpace(portrait))
            {
                icon = portrait;
            }
        }
        return icon;
    }

    private async Task SetIconAsync(Image image, string id)
    {
        if (string.IsNullOrWhiteSpace(id) || _resources.IsDisposed)
        {
            return;
        }
        try
        {
            Sprite sprite;
            if (!_sprites.TryGetValue(id, out sprite))
            {
                if (!_loadingSprites.TryGetValue(id, out Task<Sprite> loading))
                {
                    loading = _resources.LoadAsync<Sprite>(id);
                    _loadingSprites.Add(id, loading);
                }
                sprite = await loading;
                _loadingSprites.Remove(id);
                if (!this || _resources.IsDisposed)
                {
                    return;
                }
                _sprites[id] = sprite;
            }
            if (image)
            {
                image.sprite = sprite;
                image.enabled = sprite;
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("信号剪影加载失败：" + id + " " + exception.Message);
        }
    }
}
