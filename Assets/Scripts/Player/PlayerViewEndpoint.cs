using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class PlayerViewEndpoint : MonoBehaviour
{
    [SerializeField] private PlayerControlAuthorityCtrl _authority;
    [SerializeField] private FirstPersonCameraCtrl _cameraController;
    [SerializeField] private Camera _viewCamera;
    [SerializeField] private AudioListener _audioListener;
    [SerializeField] private PlayerWeaponViewCtrl _weaponView;
    [SerializeField] private FirstPersonWeaponOverlayCtrl _weaponOverlay;
    [SerializeField] private PlayerKinemationViewCtrl _kinemationView;

    private readonly HashSet<object> _observers = new HashSet<object>();
    private static Camera _activeViewCamera;

    public Camera ViewCamera { get { return _viewCamera; } }
    public bool IsThirdPerson { get { return _cameraController && _cameraController.IsThirdPerson; } }
    public static Camera ActiveViewCamera { get { return _activeViewCamera; } }

    public static event Action<Camera> ActiveViewCameraChanged;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        if (_authority) _authority.AuthorityChanged += HandleAuthorityChanged;
        RefreshAuthorityOutput();
    }

    private void OnDisable()
    {
        if (_authority) _authority.AuthorityChanged -= HandleAuthorityChanged;
        ApplyOutput(false);
        if (_weaponView) _weaponView.SetObservedPresentation(false);
    }

    private void LateUpdate()
    {
        if (_observers.Count > 0 &&
            (!_authority || !_authority.IsLocallyControlled) &&
            _cameraController)
        {
            _cameraController.RefreshExternalView();
        }
    }

    public void AcquireObservation(object owner)
    {
        if (owner == null) return;
        CacheReferences();
        _observers.Add(owner);
        ApplyOutput(true);
        RefreshPresentation();
    }

    public void ReleaseObservation(object owner)
    {
        if (owner != null) _observers.Remove(owner);
        CacheReferences();
        bool local = _authority && _authority.IsLocallyControlled;
        ApplyOutput(local || _observers.Count > 0);
        RefreshPresentation();
    }

    public void SetCameraOutput(bool visible)
    {
        CacheReferences();
        ApplyOutput(visible);
    }

    public void RefreshAuthorityOutput()
    {
        CacheReferences();
        bool local = _authority && _authority.IsLocallyControlled;
        ApplyOutput(local || _observers.Count > 0);
        RefreshPresentation();
    }

    public void RefreshPresentation()
    {
        bool observed = _observers.Count > 0;
        bool locallyControlled = _authority && _authority.IsLocallyControlled;
        // 第一人称程序化握持只属于真正消费该角色视角的一端。AI 平时无需承担
        // KINEMATION 开销，但一旦被观战或附身，必须先恢复真实握持再开放枪械表现。
        if (_kinemationView)
            _kinemationView.enabled = locallyControlled || observed;
        if (_weaponView) _weaponView.SetObservedPresentation(observed);
        if (_cameraController) _cameraController.RefreshExternalView();
    }

    private void ApplyOutput(bool visible)
    {
        if (_viewCamera) _viewCamera.enabled = visible;
        if (_weaponOverlay) _weaponOverlay.SetOutputEnabled(visible);
        if (_audioListener) _audioListener.enabled = visible;

        if (visible && _viewCamera)
        {
            SetActiveViewCamera(_viewCamera);
        }
        else if (!visible && _activeViewCamera == _viewCamera)
        {
            SetActiveViewCamera(null);
        }
    }

    private void CacheReferences()
    {
        if (!_authority) TryGetComponent(out _authority);
        if (!_cameraController) _cameraController = GetComponentInChildren<FirstPersonCameraCtrl>(true);
        if (!_viewCamera && _cameraController) _viewCamera = _cameraController.ViewCamera;
        if (!_audioListener && _viewCamera) _audioListener = _viewCamera.GetComponent<AudioListener>();
        if (!_weaponView) TryGetComponent(out _weaponView);
        if (!_weaponOverlay && _viewCamera) _weaponOverlay =
            _viewCamera.GetComponent<FirstPersonWeaponOverlayCtrl>();
        if (!_kinemationView) TryGetComponent(out _kinemationView);
    }

    private void HandleAuthorityChanged(PlayerControlAuthority authority)
    {
        RefreshAuthorityOutput();
    }

    private static void SetActiveViewCamera(Camera camera)
    {
        if (_activeViewCamera == camera) return;
        _activeViewCamera = camera;
        ActiveViewCameraChanged?.Invoke(camera);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        _activeViewCamera = null;
        ActiveViewCameraChanged = null;
    }
}
