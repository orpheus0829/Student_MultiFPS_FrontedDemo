using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Runtime mobile controls. The same action commands used by keyboard and gamepad are
/// submitted to the local PlayerOperationRouter, so touch input follows the normal gameplay path.
/// </summary>
[DisallowMultipleComponent]
public sealed class MobileControlSystem : MonoBehaviour
{
    private enum ControlContext
    {
        Lobby = 0,
        Combat = 1
    }

    [Serializable]
    private sealed class LayoutEntry
    {
        public string Action;
        public Vector2 Position = new Vector2(0.5f, 0.5f);
        public float Size = 96f;
    }

    [Serializable]
    private sealed class LayoutDocument
    {
        public List<LayoutEntry> Entries = new List<LayoutEntry>();
    }

    private sealed class RuntimeButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IPointerClickHandler, IBeginDragHandler, IDragHandler
    {
        public MobileControlSystem Owner;
        public GJInputAction Action;
        public bool IsHold = true;
        public RectTransform Rect;
        public Image Background;
        public Text Label;
        public Outline SelectionOutline;
        public bool IsDragging;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Owner == null) return;
            if (Owner._editing)
            {
                Owner.SelectButton(this);
                return;
            }
            Owner.SubmitButton(Action);
            if (Background) Background.color = Owner._pressedColor;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (Owner == null || Owner._editing) return;
            if (IsHold) Owner.Submit(Action, PlayerInputPhase.Canceled);
            if (Background) Background.color = Owner._idleColor;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (Owner == null || Owner._editing || IsHold) return;
            Owner.Submit(Action, PlayerInputPhase.Canceled);
            if (Background) Background.color = Owner._idleColor;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (Owner && Owner._editing)
            {
                IsDragging = true;
                Owner.SelectButton(this);
            }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (Owner && Owner._editing && IsDragging)
            {
                Owner.DragButton(this, eventData);
            }
        }
    }

    private sealed class TouchLookArea : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        public MobileControlSystem Owner;
        public void OnPointerDown(PointerEventData eventData) { }
        public void OnDrag(PointerEventData eventData)
        {
            if (Owner == null || Owner._editing) return;
            Owner.Submit(GJInputAction.Look, PlayerInputPhase.Performed, eventData.delta * 0.65f);
        }
    }

    private sealed class Joystick : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        public MobileControlSystem Owner;
        public RectTransform Area;
        public RectTransform Knob;
        private bool _held;

        public void OnPointerDown(PointerEventData eventData)
        {
            _held = true;
            OnDrag(eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _held = false;
            Knob.anchoredPosition = Vector2.zero;
            Owner.Submit(GJInputAction.Move, PlayerInputPhase.Performed, Vector2.zero);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_held || Owner == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, eventData.position,
                eventData.pressEventCamera, out Vector2 point)) return;
            float radius = Mathf.Max(1f, Area.rect.width * 0.32f);
            Vector2 value = Vector2.ClampMagnitude(point / radius, 1f);
            Knob.anchoredPosition = value * radius * 0.48f;
            Owner.Submit(GJInputAction.Move, PlayerInputPhase.Performed, value);
        }
    }

    private const string Prefix = "GunDemo.MobileControls.";
    private const int PlanCount = 3;
    private readonly Dictionary<string, RuntimeButton> _buttons = new Dictionary<string, RuntimeButton>();
    private readonly Dictionary<string, Button> _editorButtons = new Dictionary<string, Button>();
    private readonly List<LayoutEntry> _defaultCombat = new List<LayoutEntry>();
    private readonly List<LayoutEntry> _defaultLobby = new List<LayoutEntry>();
    private ControlContext _context = ControlContext.Combat;
    private int _plan;
    private bool _editing;
    private RuntimeButton _selected;
    private Slider _sizeSlider;
    private RectTransform _playArea;
    private RectTransform _buttonLayer;
    private PlayerOperationRouter _router;
    private Canvas _canvas;
    private Image _editorBackdrop;
    private GameObject _editorPanel;
    private float _nextPlayerSearch;
    private readonly Color _idleColor = new Color(0.28f, 0.30f, 0.33f, 0.66f);
    private readonly Color _pressedColor = new Color(0.85f, 0.88f, 0.94f, 0.98f);
    private Sprite _buttonSprite;
    private readonly Dictionary<string, Sprite> _buttonSprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);

    public bool IsLayoutEditorOpen { get { return _editing; } }
    public static MobileControlSystem Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (FindFirstObjectByType<MobileControlSystem>() != null) return;
        GameObject root = new GameObject("MobileControlSystem");
        root.AddComponent<MobileControlSystem>();
        DontDestroyOnLoad(root);
    }

    private void Awake()
    {
        Instance = this;
        BuildDefaults();
        BuildCanvas();
        if (_canvas) _canvas.enabled = ShouldShowControls();
        ApplyContextForScene();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!ShouldShowControls())
        {
            if (_canvas) _canvas.enabled = false;
            return;
        }
        if (_canvas) _canvas.enabled = true;
        if (Time.unscaledTime >= _nextPlayerSearch && (!_router || !_router.isActiveAndEnabled))
        {
            _nextPlayerSearch = Time.unscaledTime + 0.5f;
            TryBindPlayer();
        }
        if (_editing) return;
        ControlContext next = IsLobbyScene() ? ControlContext.Lobby : ControlContext.Combat;
        if (next != _context)
        {
            _context = next;
            ApplyLayout();
        }
    }

    private bool ShouldShowControls()
    {
#if UNITY_EDITOR
        return Application.isPlaying && (Application.platform == RuntimePlatform.Android ||
            PlayerPrefs.GetInt(Prefix + "PreviewInEditor", 0) != 0);
#else
        return Application.platform == RuntimePlatform.Android;
#endif
    }

    private void TryBindPlayer()
    {
        if (LocalPlayerLocator.TryGet(out GameObject player) && player)
        {
            _router = PlayerOperationRouter.GetOrAdd(player);
        }
    }

    private void BuildCanvas()
    {
        GameObject canvasObject = new GameObject("MobileControlsCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);
        _canvas = canvasObject.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 300;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        GameObject backdropObject = new GameObject("LayoutEditorBackdrop", typeof(RectTransform), typeof(Image));
        backdropObject.transform.SetParent(canvasObject.transform, false);
        _editorBackdrop = backdropObject.GetComponent<Image>();
        _editorBackdrop.color = new Color32(18, 18, 20, 250);
        _editorBackdrop.raycastTarget = false;
        Stretch(backdropObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        backdropObject.SetActive(false);

        _playArea = CreateRect("PlayArea", canvasObject.transform);
        Stretch(_playArea, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Image touchAreaImage = _playArea.gameObject.AddComponent<Image>();
        touchAreaImage.color = new Color(1f, 1f, 1f, 0.001f);
        touchAreaImage.raycastTarget = true;
        TouchLookArea touchLookArea = _playArea.gameObject.AddComponent<TouchLookArea>();
        touchLookArea.Owner = this;
        _buttonLayer = CreateRect("ButtonLayer", _playArea);
        Stretch(_buttonLayer, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        Texture2D buttonTexture = Resources.Load<Texture2D>("UI/Mobile/MobileButtonBase");
        if (!buttonTexture) buttonTexture = Resources.Load<Texture2D>("UI/Mobile/MobileControlButton");
        if (buttonTexture)
        {
            _buttonSprite = Sprite.Create(buttonTexture, new Rect(0f, 0f, buttonTexture.width, buttonTexture.height), new Vector2(0.5f, 0.5f), 100f);
        }
        BuildButtons();
        BuildEditorPanel(canvasObject.transform);
    }

    private void BuildButtons()
    {
        List<LayoutEntry> entries = new List<LayoutEntry>();
        entries.AddRange(_defaultCombat);
        for (int i = 0; i < _defaultLobby.Count; i++)
        {
            if (!entries.Exists(entry => entry.Action == _defaultLobby[i].Action))
            {
                entries.Add(_defaultLobby[i]);
            }
        }
        for (int i = 0; i < entries.Count; i++)
        {
            LayoutEntry entry = entries[i];
            GameObject buttonObject = new GameObject(entry.Action, typeof(RectTransform), typeof(Image), typeof(RuntimeButton));
            buttonObject.transform.SetParent(_buttonLayer, false);
            RuntimeButton button = buttonObject.GetComponent<RuntimeButton>();
            button.Owner = this;
            button.Action = ParseAction(entry.Action);
            button.IsHold = IsHoldAction(button.Action);
            button.Rect = buttonObject.GetComponent<RectTransform>();
            button.Background = buttonObject.GetComponent<Image>();
            button.Background.color = _idleColor;
            button.Background.raycastTarget = true;
            button.Background.type = Image.Type.Simple;
            Sprite actionSprite = LoadActionSprite(entry.Action);
            button.Background.sprite = actionSprite ? actionSprite : _buttonSprite;
            button.Background.preserveAspect = true;
            button.SelectionOutline = buttonObject.AddComponent<Outline>();
            button.SelectionOutline.effectColor = new Color32(242, 209, 112, 255);
            button.SelectionOutline.effectDistance = new Vector2(5f, 5f);
            button.SelectionOutline.useGraphicAlpha = false;
            button.SelectionOutline.enabled = false;
            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(buttonObject.transform, false);
            button.Label = labelObject.GetComponent<Text>();
            button.Label.alignment = TextAnchor.MiddleCenter;
            button.Label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            button.Label.fontSize = 22;
            button.Label.color = Color.white;
            button.Label.text = ActionLabel(button.Action);
            labelObject.SetActive(!actionSprite);
            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            Stretch(labelRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _buttons.Add(entry.Action, button);
        }
        GameObject joystickObject = new GameObject("MoveJoystick", typeof(RectTransform), typeof(Image), typeof(Joystick));
        joystickObject.transform.SetParent(_buttonLayer, false);
        RectTransform joystickRect = joystickObject.GetComponent<RectTransform>();
        Image joystickImage = joystickObject.GetComponent<Image>();
        joystickImage.color = new Color(0.06f, 0.08f, 0.10f, 0.78f);
        joystickImage.sprite = _buttonSprite;
        joystickImage.preserveAspect = true;
        Joystick joystick = joystickObject.GetComponent<Joystick>();
        joystick.Owner = this;
        joystick.Area = joystickRect;
        GameObject knobObject = new GameObject("Knob", typeof(RectTransform), typeof(Image));
        knobObject.transform.SetParent(joystickObject.transform, false);
        joystick.Knob = knobObject.GetComponent<RectTransform>();
        Image knobImage = knobObject.GetComponent<Image>();
        knobImage.color = new Color(0.72f, 0.75f, 0.78f, 0.88f);
        ApplyRect(joystickRect, new Vector2(0.14f, 0.18f), 210f);
        ApplyRect(joystick.Knob, new Vector2(0.5f, 0.5f), 82f);
    }

    private Sprite LoadActionSprite(string action)
    {
        if (string.IsNullOrWhiteSpace(action)) return null;
        if (_buttonSprites.TryGetValue(action, out Sprite cached)) return cached;
        Texture2D texture = Resources.Load<Texture2D>("UI/Mobile/Buttons/" + action);
        if (!texture) return null;
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f);
        _buttonSprites.Add(action, sprite);
        return sprite;
    }

    private void BuildEditorPanel(Transform parent)
    {
        _editorPanel = new GameObject("LayoutEditorTools", typeof(RectTransform), typeof(Image));
        _editorPanel.transform.SetParent(parent, false);
        RectTransform rect = _editorPanel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0f, 92f);
        _editorPanel.GetComponent<Image>().color = new Color32(31, 31, 34, 245);

        CreateEditorTitle();
        CreateEditorButton("Lobby", "大厅", new Vector2(0.22f, 0.5f), () => SetContext(true));
        CreateEditorButton("Combat", "战斗", new Vector2(0.29f, 0.5f), () => SetContext(false));
        CreateEditorButton("Plan1", "方案1", new Vector2(0.39f, 0.5f), () => SelectPlan(0));
        CreateEditorButton("Plan2", "方案2", new Vector2(0.46f, 0.5f), () => SelectPlan(1));
        CreateEditorButton("Plan3", "方案3", new Vector2(0.53f, 0.5f), () => SelectPlan(2));
        CreateEditorButton("Save", "保存", new Vector2(0.85f, 0.5f), SaveLayout);
        CreateEditorButton("Close", "退出", new Vector2(0.94f, 0.5f), () => CloseLayoutEditor(false));

        GameObject sliderObject = new GameObject("SelectedButtonSize", typeof(RectTransform), typeof(Slider));
        sliderObject.transform.SetParent(_editorPanel.transform, false);
        _sizeSlider = sliderObject.GetComponent<Slider>();
        _sizeSlider.minValue = 52f;
        _sizeSlider.maxValue = 180f;
        _sizeSlider.onValueChanged.AddListener(OnSizeChanged);
        RectTransform sliderRect = sliderObject.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0.68f, 0.5f);
        sliderRect.anchorMax = new Vector2(0.68f, 0.5f);
        sliderRect.sizeDelta = new Vector2(300f, 28f);
        BuildSliderVisuals();
        _sizeSlider.gameObject.SetActive(false);
        _editorPanel.SetActive(false);
    }

    private void CreateEditorTitle()
    {
        GameObject titleObject = new GameObject("Title", typeof(RectTransform), typeof(TextMeshProUGUI));
        titleObject.transform.SetParent(_editorPanel.transform, false);
        RectTransform rect = titleObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.025f, 0.5f);
        rect.anchorMax = new Vector2(0.025f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(190f, 52f);
        TMP_Text title = titleObject.GetComponent<TMP_Text>();
        title.fontSize = 30;
        title.alignment = TextAlignmentOptions.MidlineLeft;
        title.color = Color.white;
        title.text = "按键布局";
        title.raycastTarget = false;
    }

    private void CreateEditorButton(string name, string text, Vector2 anchor, UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(_editorPanel.transform, false);
        RectTransform buttonRect = buttonObject.GetComponent<RectTransform>();
        buttonRect.anchorMin = anchor;
        buttonRect.anchorMax = anchor;
        buttonRect.sizeDelta = new Vector2(112f, 48f);
        Image image = buttonObject.GetComponent<Image>();
        image.color = new Color32(48, 48, 50, 245);
        Button button = buttonObject.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(action);
        _editorButtons[name] = button;
        GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(buttonObject.transform, false);
        TMP_Text label = labelObject.GetComponent<TMP_Text>();
        label.fontSize = 20;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.text = text;
        Stretch(labelObject.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
    }
    private void BuildSliderVisuals()
    {
        GameObject trackObject = new GameObject("Track", typeof(RectTransform), typeof(Image));
        trackObject.transform.SetParent(_sizeSlider.transform, false);
        RectTransform trackRect = trackObject.GetComponent<RectTransform>();
        Stretch(trackRect, new Vector2(0f, 0.3f), new Vector2(1f, 0.7f), Vector2.zero, Vector2.zero);
        trackObject.GetComponent<Image>().color = new Color32(68, 68, 72, 255);

        GameObject fillObject = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        fillObject.transform.SetParent(trackObject.transform, false);
        RectTransform fillRect = fillObject.GetComponent<RectTransform>();
        Stretch(fillRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        fillObject.GetComponent<Image>().color = new Color32(242, 209, 112, 255);

        GameObject handleObject = new GameObject("Handle", typeof(RectTransform), typeof(Image));
        handleObject.transform.SetParent(_sizeSlider.transform, false);
        RectTransform handleRect = handleObject.GetComponent<RectTransform>();
        handleRect.sizeDelta = new Vector2(28f, 28f);
        handleObject.GetComponent<Image>().color = new Color32(248, 248, 248, 255);
        _sizeSlider.fillRect = fillRect;
        _sizeSlider.handleRect = handleRect;
        _sizeSlider.targetGraphic = handleObject.GetComponent<Image>();
    }

    private void ClearSelectedButton()
    {
        if (_selected && _selected.Background) _selected.Background.color = _idleColor;
        if (_selected && _selected.SelectionOutline) _selected.SelectionOutline.enabled = false;
        _selected = null;
        if (_sizeSlider) _sizeSlider.gameObject.SetActive(false);
    }

    private void RefreshToolbarState()
    {
        SetToolbarButtonState("Lobby", _context == ControlContext.Lobby);
        SetToolbarButtonState("Combat", _context == ControlContext.Combat);
        SetToolbarButtonState("Plan1", _plan == 0);
        SetToolbarButtonState("Plan2", _plan == 1);
        SetToolbarButtonState("Plan3", _plan == 2);
    }

    private void SetToolbarButtonState(string key, bool selected)
    {
        if (!_editorButtons.TryGetValue(key, out Button button) || !button) return;
        Image image = button.GetComponent<Image>();
        if (image) image.color = selected
            ? new Color32(242, 209, 112, 255)
            : new Color32(48, 48, 50, 245);
        TMP_Text label = button.GetComponentInChildren<TMP_Text>(true);
        if (label) label.color = selected ? new Color32(31, 31, 34, 255) : Color.white;
    }

    private void SetPlayAreaForEditor(bool editing)
    {
        if (!_playArea) return;
        _playArea.offsetMin = Vector2.zero;
        _playArea.offsetMax = editing ? new Vector2(0f, -92f) : Vector2.zero;
    }
    private void BuildDefaults()
    {
        _defaultCombat.Add(new LayoutEntry { Action = "Fire", Position = new Vector2(0.88f, 0.25f), Size = 112f });
        _defaultCombat.Add(new LayoutEntry { Action = "Aim", Position = new Vector2(0.76f, 0.25f), Size = 94f });
        _defaultCombat.Add(new LayoutEntry { Action = "Reload", Position = new Vector2(0.88f, 0.40f), Size = 78f });
        _defaultCombat.Add(new LayoutEntry { Action = "CycleWeapon", Position = new Vector2(0.76f, 0.40f), Size = 78f });
        _defaultCombat.Add(new LayoutEntry { Action = "Slide", Position = new Vector2(0.70f, 0.18f), Size = 80f });
        _defaultCombat.Add(new LayoutEntry { Action = "Sprint", Position = new Vector2(0.30f, 0.22f), Size = 84f });
        _defaultCombat.Add(new LayoutEntry { Action = "JumpVault", Position = new Vector2(0.61f, 0.17f), Size = 80f });
        _defaultCombat.Add(new LayoutEntry { Action = "Punch", Position = new Vector2(0.63f, 0.34f), Size = 76f });
        _defaultCombat.Add(new LayoutEntry { Action = "ThrowTactical", Position = new Vector2(0.52f, 0.18f), Size = 74f });
        _defaultCombat.Add(new LayoutEntry { Action = "ThrowDamage", Position = new Vector2(0.52f, 0.30f), Size = 74f });
        _defaultCombat.Add(new LayoutEntry { Action = "Scoreboard", Position = new Vector2(0.94f, 0.92f), Size = 68f });
        _defaultCombat.Add(new LayoutEntry { Action = "ToggleView", Position = new Vector2(0.84f, 0.92f), Size = 68f });
        _defaultCombat.Add(new LayoutEntry { Action = "Interact", Position = new Vector2(0.72f, 0.92f), Size = 68f });
        _defaultCombat.Add(new LayoutEntry { Action = "Settings", Position = new Vector2(0.06f, 0.92f), Size = 68f });
    }

    private void ApplyContextForScene()
    {
        _context = IsLobbyScene() ? ControlContext.Lobby : ControlContext.Combat;
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        LayoutDocument document = LoadLayout(_context, _plan);
        Dictionary<string, LayoutEntry> entries = new Dictionary<string, LayoutEntry>(StringComparer.Ordinal);
        for (int i = 0; i < document.Entries.Count; i++) entries[document.Entries[i].Action] = document.Entries[i];
        foreach (KeyValuePair<string, RuntimeButton> pair in _buttons)
        {
            if (!entries.TryGetValue(pair.Key, out LayoutEntry entry))
            {
                pair.Value.gameObject.SetActive(false);
                continue;
            }
            pair.Value.gameObject.SetActive(true);
            ApplyRect(pair.Value.Rect, entry.Position, entry.Size);
        }
        RuntimeButton selected = _selected;
        if (selected && entries.TryGetValue(selected.name, out LayoutEntry selectedEntry) && _sizeSlider)
            _sizeSlider.SetValueWithoutNotify(selectedEntry.Size);
    }

    public void SetContext(bool lobby)
    {
        if (_editing) SaveLayout();
        _context = lobby ? ControlContext.Lobby : ControlContext.Combat;
        ClearSelectedButton();
        ApplyLayout();
        RefreshToolbarState();
    }

    public void SelectPlan(int plan)
    {
        if (_editing) SaveLayout();
        _plan = Mathf.Clamp(plan, 0, PlanCount - 1);
        ClearSelectedButton();
        ApplyLayout();
        RefreshToolbarState();
    }

    public void OpenLayoutEditor()
    {
        _editing = true;
        if (_editorBackdrop) _editorBackdrop.gameObject.SetActive(true);
        if (_editorPanel) _editorPanel.SetActive(true);
        SetPlayAreaForEditor(true);
        ApplyLayout();
        RefreshToolbarState();
    }

    public void CloseLayoutEditor(bool save)
    {
        if (save) SaveLayout();
        _editing = false;
        ClearSelectedButton();
        if (_editorPanel) _editorPanel.SetActive(false);
        if (_editorBackdrop) _editorBackdrop.gameObject.SetActive(false);
        SetPlayAreaForEditor(false);
        ApplyContextForScene();
    }

    public void SaveLayout()
    {
        LayoutDocument document = new LayoutDocument();
        foreach (KeyValuePair<string, RuntimeButton> pair in _buttons)
        {
            if (!pair.Value.gameObject.activeSelf) continue;
            document.Entries.Add(new LayoutEntry
            {
                Action = pair.Key,
                Position = NormalizedPosition(pair.Value.Rect),
                Size = pair.Value.Rect.rect.width
            });
        }
        PlayerPrefs.SetString(StorageKey(_context, _plan), JsonUtility.ToJson(document));
        PlayerPrefs.Save();
    }

    private void SelectButton(RuntimeButton button)
    {
        if (_selected && _selected.SelectionOutline) _selected.SelectionOutline.enabled = false;
        if (_selected && _selected.Background) _selected.Background.color = _idleColor;
        _selected = button;
        if (_sizeSlider)
        {
            _sizeSlider.gameObject.SetActive(true);
            _sizeSlider.SetValueWithoutNotify(button.Rect.rect.width);
        }
        if (button.Background) button.Background.color = Color.white;
        if (button.SelectionOutline) button.SelectionOutline.enabled = true;
    }

    private void DragButton(RuntimeButton button, PointerEventData eventData)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_buttonLayer, eventData.position,
            eventData.pressEventCamera, out Vector2 local)) return;
        Vector2 areaSize = _buttonLayer.rect.size;
        float halfButton = button.Rect.rect.width * 0.5f;
        float minX = halfButton / Mathf.Max(1f, areaSize.x);
        float minY = halfButton / Mathf.Max(1f, areaSize.y);
        float maxX = 1f - minX;
        float maxY = 1f - minY;
        Vector2 normalized = new Vector2((local.x + areaSize.x * 0.5f) / Mathf.Max(1f, areaSize.x),
            (local.y + areaSize.y * 0.5f) / Mathf.Max(1f, areaSize.y));
        normalized.x = Mathf.Clamp(normalized.x, minX, maxX);
        normalized.y = Mathf.Clamp(normalized.y, minY, maxY);
        button.Rect.anchorMin = normalized;
        button.Rect.anchorMax = normalized;
        button.Rect.anchoredPosition = Vector2.zero;
    }

    private void OnSizeChanged(float value)
    {
        if (!_selected) return;
        ApplyRect(_selected.Rect, NormalizedPosition(_selected.Rect), value);
        ClampButtonToPlayArea(_selected.Rect);
    }

    private void ClampButtonToPlayArea(RectTransform rect)
    {
        if (!rect || !_buttonLayer) return;
        Vector2 areaSize = _buttonLayer.rect.size;
        float halfButton = rect.rect.width * 0.5f;
        float minX = halfButton / Mathf.Max(1f, areaSize.x);
        float minY = halfButton / Mathf.Max(1f, areaSize.y);
        Vector2 position = NormalizedPosition(rect);
        position.x = Mathf.Clamp(position.x, minX, 1f - minX);
        position.y = Mathf.Clamp(position.y, minY, 1f - minY);
        rect.anchorMin = position;
        rect.anchorMax = position;
        rect.anchoredPosition = Vector2.zero;
    }

    private void SubmitButton(GJInputAction action)
    {
        if (_context == ControlContext.Lobby && IsLobbyShortcut(action))
        {
            LobbyShortcutButtonUI[] shortcutButtons = FindObjectsByType<LobbyShortcutButtonUI>(FindObjectsSortMode.None);
            for (int i = 0; i < shortcutButtons.Length; i++)
            {
                if (shortcutButtons[i] && shortcutButtons[i].Action == action && shortcutButtons[i].gameObject.activeInHierarchy)
                {
                    shortcutButtons[i].Press();
                    return;
                }
            }
            return;
        }
        if (action == GJInputAction.CycleWeapon)
        {
            Submit(action, PlayerInputPhase.Performed, Vector2.up);
            return;
        }
        Submit(action, PlayerInputPhase.Started);
    }

    private static bool IsLobbyShortcut(GJInputAction action)
    {
        return action == GJInputAction.LobbyStartGame || action == GJInputAction.LobbyLoadout ||
            action == GJInputAction.LobbySwitchCharacter || action == GJInputAction.LobbyToggleArea ||
            action == GJInputAction.LobbyFriends;
    }
    private void Submit(GJInputAction action, PlayerInputPhase phase, Vector2 value = default)
    {
        if (action == GJInputAction.Settings)
        {
            if (phase == PlayerInputPhase.Started)
            {
                _ = OpenMobileSettingsAsync();
            }
            return;
        }

        if (!_router || !_router.isActiveAndEnabled) return;
        _router.SubmitInput(new PlayerInputCommand(action, phase, value));
    }

    private async System.Threading.Tasks.Task OpenMobileSettingsAsync()
    {
        if (!LocalPlayerLocator.TryGet(out GameObject player) || !player) return;
        PauseSettingsMenuUI menu = await PauseSettingsMenuBootstrap.GetOrCreateMenuAsync();
        if (menu) menu.OpenSettings(player);
    }

    private LayoutDocument LoadLayout(ControlContext context, int plan)
    {
        if (context == ControlContext.Lobby) return new LayoutDocument();
        string json = PlayerPrefs.GetString(StorageKey(context, plan), string.Empty);
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                LayoutDocument loaded = JsonUtility.FromJson<LayoutDocument>(json);
                if (loaded != null && loaded.Entries != null && loaded.Entries.Count > 0)
                {
                    if (!loaded.Entries.Exists(entry => entry.Action == "Settings"))
                    {
                        loaded.Entries.Add(new LayoutEntry { Action = "Settings", Position = new Vector2(0.06f, 0.92f), Size = 68f });
                    }
                    return loaded;
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("手机按键布局读取失败，将使用默认布局：" + exception.Message);
            }
        }
        List<LayoutEntry> defaults = context == ControlContext.Lobby ? _defaultLobby : _defaultCombat;
        LayoutDocument result = new LayoutDocument();
        for (int i = 0; i < defaults.Count; i++) result.Entries.Add(new LayoutEntry { Action = defaults[i].Action, Position = defaults[i].Position, Size = defaults[i].Size });
        return result;
    }

    private string StorageKey(ControlContext context, int plan)
    {
        return Prefix + (context == ControlContext.Lobby ? "Lobby" : "Combat") + ".Plan" + (plan + 1);
    }

    private static bool IsHoldAction(GJInputAction action)
    {
        return action == GJInputAction.Fire || action == GJInputAction.Aim || action == GJInputAction.Sprint ||
            action == GJInputAction.Slide || action == GJInputAction.ThrowTactical || action == GJInputAction.ThrowDamage;
    }

    private static GJInputAction ParseAction(string value)
    {
        if (Enum.TryParse(value, out GJInputAction action)) return action;
        return GJInputAction.Interact;
    }

    private static string ActionLabel(GJInputAction action)
    {
        switch (action)
        {
            case GJInputAction.Fire: return "●";
            case GJInputAction.Aim: return "◎";
            case GJInputAction.Reload: return "↻";
            case GJInputAction.CycleWeapon: return "⇄";
            case GJInputAction.Slide: return "▰";
            case GJInputAction.Sprint: return "⚡";
            case GJInputAction.JumpVault: return "▲";
            case GJInputAction.Punch: return "✦";
            case GJInputAction.ThrowTactical: return "◈";
            case GJInputAction.ThrowDamage: return "◆";
            case GJInputAction.Scoreboard: return "≡";
            case GJInputAction.Settings: return "⚙";
            case GJInputAction.ToggleView: return "◉";
            case GJInputAction.Interact: return "↗";
            case GJInputAction.LobbyStartGame: return "▶";
            case GJInputAction.LobbyLoadout: return "▣";
            case GJInputAction.LobbySwitchCharacter: return "♙";
            case GJInputAction.LobbyToggleArea: return "⌂";
            case GJInputAction.LobbyFriends: return "☻";
            default: return action.ToString();
        }
    }

    private static bool IsLobbyScene()
    {
        string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        return string.Equals(scene, "Lobby", StringComparison.Ordinal);
    }

    private static RectTransform CreateRect(string name, Transform parent)
    {
        GameObject objectRoot = new GameObject(name, typeof(RectTransform));
        objectRoot.transform.SetParent(parent, false);
        return objectRoot.GetComponent<RectTransform>();
    }

    private static void Stretch(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void ApplyRect(RectTransform rect, Vector2 normalized, float size)
    {
        rect.anchorMin = normalized;
        rect.anchorMax = normalized;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(Mathf.Clamp(size, 52f, 180f), Mathf.Clamp(size, 52f, 180f));
    }

    private static Vector2 NormalizedPosition(RectTransform rect)
    {
        return new Vector2(Mathf.Clamp01(rect.anchorMin.x), Mathf.Clamp01(rect.anchorMin.y));
    }
}




