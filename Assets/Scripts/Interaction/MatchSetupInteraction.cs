using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

[DisallowMultipleComponent]
public sealed class MatchSetupInteraction : MonoBehaviour, IWorldInteraction
{
    [Header("房间")]
    [SerializeField] private RoomSessionCtrl _roomSession;

    [Header("模式与地图数据")]
    [SerializeField] private MapCatalogSO _mapCatalog;
    [SerializeField] private List<ModeDefinitionSO> _modes = new List<ModeDefinitionSO>();

    [Header("界面与准备区")]
    [SerializeField] private MatchSetupTabletView _panelPrefab;
    [SerializeField] private MatchPreparationCtrl _preparationZone;

    private MatchSetupTabletView _panel;
    private MatchSetupService _service;
    private GameplayModalSession _modalSession;
    private GameObject _interactor;
    private bool _open;

    public string LocalParticipantId
    {
        get { return _roomSession ? _roomSession.LocalParticipantId : string.Empty; }
    }

    public bool CanInteract(GameObject interactor)
    {
        return !_open && interactor && _roomSession && _mapCatalog &&
            _panelPrefab && _preparationZone && !_preparationZone.IsPreparing;
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor))
        {
            return;
        }
        _roomSession.RefreshOfflineRoster();
        if (!_roomSession.IsLocalHost)
        {
            WordNote.Show("只有房主可选择模式", 2.2f);
            return;
        }

        EnsureEventSystem();
        _interactor = interactor;
        _service = new MatchSetupService(_roomSession);
        _panel = Instantiate(_panelPrefab);
#if UNITY_EDITOR
        _panel.gameObject.hideFlags = HideFlags.DontSaveInEditor;
#endif
        _panel.Configure(this, _service, _mapCatalog, _modes);
        _open = true;
        _modalSession = new GameplayModalSession(this, _interactor);
        _modalSession.Acquire();
        _panel.Open();
    }

    private void OnDisable()
    {
        if (!_open)
        {
            return;
        }
        _open = false;
        if (_panel)
        {
            Destroy(_panel.gameObject);
            _panel = null;
        }
        ReleaseModal();
    }

    public bool BeginPreparation(MatchConfig config)
    {
        return _preparationZone && _roomSession &&
            _preparationZone.Begin(config, _roomSession);
    }

    public void NotifyPanelClosed(MatchSetupTabletView panel)
    {
        if (_panel != panel)
        {
            return;
        }
        _panel = null;
        _open = false;
        ReleaseModal();
        if (panel)
        {
            Destroy(panel.gameObject);
        }
    }

    private void ReleaseModal()
    {
        _modalSession?.Release();
        _modalSession = null;
        _service = null;
        _interactor = null;
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current)
        {
            if (!EventSystem.current.TryGetComponent(out InputSystemUIInputModule _))
            {
                EventSystem.current.gameObject.AddComponent<InputSystemUIInputModule>();
            }
            return;
        }
        new GameObject(
            "EventSystem",
            typeof(EventSystem),
            typeof(InputSystemUIInputModule));
    }
}
