using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-10000)]
public class InputMgr : BaseMgr<InputMgr>
{
    public static Func<string, IInputBindingStorage> BindingStorageFactory;
    public static Func<IInputActivationStorage> ActivationStorageFactory;

    private readonly Dictionary<GJInputAction, InputAction> _actions = new Dictionary<GJInputAction, InputAction>();

    private InputActionCatalogSO _catalog;
    private InputActionAsset _asset;
    private InputBindingService _bindingService;
    private readonly Dictionary<GJInputAction, InputActivationMode> _activationOverrides =
        new Dictionary<GJInputAction, InputActivationMode>();
    private IInputActivationStorage _activationStorage;

    protected override bool Ddol
    {
        get
        {
            return true;
        }
    }

    public InputActionAsset Asset
    {
        get
        {
            return _asset;
        }
    }

    public InputBindingService BindingService
    {
        get
        {
            return _bindingService;
        }
    }

    public void Configure(InputActionCatalogSO catalog)
    {
        if (_catalog == catalog && _asset)
        {
            return;
        }

        DisposeRuntime();
        _catalog = catalog;

        if (!_catalog)
        {
            _catalog = ScriptableObject.CreateInstance<InputActionCatalogSO>();
            _catalog.ResetToDefaults();
        }

        _asset = _catalog.BuildAsset();
        _activationStorage = ActivationStorageFactory != null
            ? ActivationStorageFactory() : new PlayerPrefsInputActivationStorage();
        LoadActivationModes();
        _bindingService = new InputBindingService(
            _asset,
            BindingStorageFactory != null
                ? BindingStorageFactory(_catalog.BindingStorageKey)
                : new PlayerPrefsInputBindingStorage(_catalog.BindingStorageKey));
        _actions.Clear();

        foreach (GJInputAction id in System.Enum.GetValues(typeof(GJInputAction)))
        {
            InputAction action = _asset.FindAction(id.ToString());
            if (action != null)
            {
                _actions[id] = action;
            }
        }

        _asset.Enable();
    }

    public Vector2 ReadVector2(GJInputAction id)
    {
        return GetAction(id)?.ReadValue<Vector2>() ?? Vector2.zero;
    }

    public bool IsPressed(GJInputAction id)
    {
        return GetAction(id)?.IsPressed() ?? false;
    }

    public bool WasPressedThisFrame(GJInputAction id)
    {
        return GetAction(id)?.WasPressedThisFrame() ?? false;
    }

    public bool WasReleasedThisFrame(GJInputAction id)
    {
        return GetAction(id)?.WasReleasedThisFrame() ?? false;
    }

    public InputActivationMode GetActivationMode(GJInputAction id)
    {
        return _activationOverrides.TryGetValue(id, out InputActivationMode mode)
            ? mode : _catalog?.Find(id)?.ActivationMode ?? InputActivationMode.Press;
    }

    public bool SetActivationMode(GJInputAction id, InputActivationMode mode)
    {
        if (!CanChangeActivationMode(id) ||
            (mode != InputActivationMode.Hold && mode != InputActivationMode.Toggle))
        {
            return false;
        }
        _activationOverrides[id] = mode;
        _activationStorage.Save(ActivationKey(id), (int)mode);
        return true;
    }

    public static bool CanChangeActivationMode(GJInputAction id)
    {
        return id == GJInputAction.Sprint || id == GJInputAction.Aim ||
            id == GJInputAction.Slide || id == GJInputAction.Scoreboard || id == GJInputAction.Interact;
    }

    public void ResetActivationModes()
    {
        foreach (GJInputAction id in System.Enum.GetValues(typeof(GJInputAction)))
        {
            if (CanChangeActivationMode(id)) _activationStorage.Delete(ActivationKey(id));
        }
        _activationOverrides.Clear();
    }

    private void LoadActivationModes()
    {
        _activationOverrides.Clear();
        foreach (GJInputAction id in System.Enum.GetValues(typeof(GJInputAction)))
        {
            if (!CanChangeActivationMode(id) ||
                !_activationStorage.TryLoad(ActivationKey(id), out int saved)) continue;
            if (saved == (int)InputActivationMode.Hold || saved == (int)InputActivationMode.Toggle)
                _activationOverrides[id] = (InputActivationMode)saved;
        }
    }

    private string ActivationKey(GJInputAction id)
    {
        return "GunDemo.InputActivation." + _catalog.BindingStorageKey + "." + id;
    }

    public InputAction GetAction(GJInputAction id)
    {
        if (!_asset)
        {
            Configure(_catalog);
        }

        return _actions.TryGetValue(id, out InputAction action) ? action : null;
    }

    private void OnDestroy()
    {
        DisposeRuntime();
    }

    private void DisposeRuntime()
    {
        _bindingService?.Dispose();
        _bindingService = null;

        if (_asset)
        {
            _asset.Disable();
            if (Application.isPlaying)
            {
                Destroy(_asset);
            }
            else
            {
                DestroyImmediate(_asset);
            }
            _asset = null;
        }

        _actions.Clear();
    }
}
