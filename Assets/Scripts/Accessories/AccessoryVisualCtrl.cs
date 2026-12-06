using System;
using UnityEngine;

[DefaultExecutionOrder(1600)]
[DisallowMultipleComponent]
public sealed class AccessoryVisualCtrl : MonoBehaviour
{
    private const int CordSegments = 24;
    private AccessoryDefinitionSO _definition;
    private Transform _model;
    private Transform _anchor;
    private Transform _socket;
    private TubePathRenderer _cord;
    private ElasticTetherSolver _solver;
    private ElasticTetherSettings _solverSettings;
    private AccessoryMountBinding _binding;
    private AccessoryMountPoint _mount;
    private Vector3 _socketScale = Vector3.one;
    private Vector3 _cordExitEulerAngles;
    private bool _needsPoseReset = true;
    private readonly Vector3[] _linePoints = new Vector3[CordSegments];

    private void OnEnable()
    {
        ResetPose();
    }

    private void LateUpdate()
    {
        if (Application.isPlaying)
        {
            TickSimulation(Time.deltaTime);
        }
    }

    private void OnDisable()
    {
        if (_cord)
        {
            _cord.SetVisible(false);
        }
        SetSocketVisible(false);
    }

    public void Initialize(AccessoryDefinitionSO definition, Transform modelWrapper, Transform anchor, TubePathRenderer cord)
    {
        if (!definition || !modelWrapper || !anchor)
        {
            throw new ArgumentException("挂件表现需要数据、模型容器与附着位置。");
        }
        if (_cord && _cord != cord)
        {
            _cord.SetVisible(false);
        }
        _definition = definition;
        _model = modelWrapper;
        _anchor = anchor;
        _binding = null;
        _mount = null;
        _needsPoseReset = true;
        _cord = cord;
        _solverSettings = new ElasticTetherSettings();
        RefreshSolverSettings();
        _solver = new ElasticTetherSolver(_solverSettings);
        if (_cord)
        {
            _cord.Width = definition.CordWidth;
            _cord.Color = definition.CordColor;
        }
        ResetPose();
    }

    public void ResetPose()
    {
        if (!_definition || !_model || !_anchor || _solver == null)
        {
            return;
        }
        if (!UpdateMount())
        {
            return;
        }
        _solver.Reset(GetFreeAnchor(), GetRestDirection());
        ApplyPose();
    }

    public void BeginUnfolding()
    {
        if (!_definition || _definition.Kind != AccessoryKind.Suspended || !_model || !_anchor || _solver == null)
        {
            return;
        }
        if (!UpdateMount())
        {
            return;
        }
        _solver.ResetCollapsed(GetFreeAnchor(), GetRestDirection());
        ApplyPose();
    }

    public void TickSimulation(float deltaTime)
    {
        if (!_definition || !_model || !_anchor || _solver == null)
        {
            if (_cord)
            {
                _cord.SetVisible(false);
            }
            SetSocketVisible(false);
            return;
        }
        if (!UpdateMount())
        {
            return;
        }
        if (_definition.Kind == AccessoryKind.Suspended)
        {
            _solver.Step(GetFreeAnchor(), GetRestDirection(), deltaTime);
        }
        ApplyPose();
    }

    public void BindMount(AccessoryMountBinding binding, AccessoryMountPoint mount)
    {
        _binding = binding;
        _mount = mount;
        ResetPose();
    }

    public void BindSocket(Transform socket)
    {
        if (_socket && _socket != socket)
        {
            _socket.gameObject.SetActive(false);
        }
        _socket = socket;
        RefreshSocket();
    }

    public void ConfigureSocket(Vector3 socketScale, Vector3 exitEulerAngles)
    {
        if (!IsFinite(socketScale) || !IsFinite(exitEulerAngles) ||
            socketScale.x <= 0f || socketScale.y <= 0f || socketScale.z <= 0f)
        {
            throw new ArgumentException("底座缩放必须大于零，出绳方向必须是有效旋转。");
        }
        _socketScale = socketScale;
        _cordExitEulerAngles = exitEulerAngles;
        ResetPose();
    }

    private bool UpdateMount()
    {
        if (_mount != null)
        {
            _socketScale = _mount.SocketScale;
            _cordExitEulerAngles = _mount.CordExitEulerAngles;
        }
        RefreshSolverSettings();
        if (_binding != null && _mount != null && _anchor)
        {
            if (!_binding.IsVisible || !_binding.SupportsPoint(_mount))
            {
                if (_cord)
                {
                    _cord.SetVisible(false);
                }
                SetSocketVisible(false);
                _model.gameObject.SetActive(false);
                _needsPoseReset = true;
                return false;
            }
            Pose pose = _binding.GetPose(_mount);
            _anchor.SetPositionAndRotation(pose.position, pose.rotation);
        }
        _model.gameObject.SetActive(true);
        if (_needsPoseReset)
        {
            _solver.Reset(GetFreeAnchor(), GetRestDirection());
            _needsPoseReset = false;
        }
        return true;
    }

    private void ApplyPose()
    {
        _model.localScale = _definition.ModelScale;
        Quaternion rotation = _anchor.rotation * Quaternion.Euler(_definition.ModelEulerAngles);
        Vector3 position = _anchor.position + _anchor.rotation * _definition.ModelPosition;
        bool suspended = _definition.Kind == AccessoryKind.Suspended;
        if (suspended)
        {
            Vector3 restDirection = _anchor.rotation * _definition.RestDirection;
            rotation = Quaternion.FromToRotation(restDirection, _solver.Direction) * rotation;
            _model.SetPositionAndRotation(_solver.Position, rotation);
            position = _solver.Position - _model.TransformVector(_definition.CordPoint);
        }
        _model.SetPositionAndRotation(position, rotation);
        RefreshSocket();
        if (!_cord)
        {
            return;
        }
        _cord.SetVisible(suspended && isActiveAndEnabled);
        if (!suspended)
        {
            return;
        }
        Vector3 end = _model.TransformPoint(_definition.CordPoint);
        ElasticTetherCurve.Fill(_linePoints, _anchor.position, GetExitDirection(),
            GetFixedLength(), end, _solverSettings.Gravity, _solverSettings.Length);
        _cord.SetPositions(_linePoints);
    }

    private void RefreshSolverSettings()
    {
        if (!_definition || _solverSettings == null || _definition.Cord == null)
        {
            return;
        }
        ElasticTetherSettings source = _definition.Cord;
        _solverSettings.Length = source.Length - GetFixedLength();
        _solverSettings.SpringFrequency = source.SpringFrequency;
        _solverSettings.DampingRatio = source.DampingRatio;
        _solverSettings.Gravity = source.Gravity;
        _solverSettings.MaxSwingAngle = source.MaxSwingAngle;
        _solverSettings.MaxStretchRatio = source.MaxStretchRatio;
        _solverSettings.TeleportDistance = source.TeleportDistance;
    }

    private Vector3 GetFreeAnchor()
    {
        return _anchor.position + GetExitDirection() * GetFixedLength();
    }

    private Vector3 GetExitDirection()
    {
        return _anchor.rotation * Quaternion.Euler(_cordExitEulerAngles) * Vector3.forward;
    }

    private float GetFixedLength()
    {
        return _definition.GetCordExitLength(_socketScale, _cordExitEulerAngles);
    }

    private Vector3 GetRestDirection()
    {
        Vector3 gravity = _solverSettings.Gravity;
        return gravity.sqrMagnitude > 0.00000001f ? gravity.normalized : _anchor.rotation * _definition.RestDirection;
    }

    private void RefreshSocket()
    {
        if (!_socket)
        {
            return;
        }
        bool visible = _definition && _definition.Kind == AccessoryKind.Suspended && _anchor &&
            _model && _model.gameObject.activeSelf && isActiveAndEnabled;
        SetSocketVisible(visible);
        if (!visible)
        {
            return;
        }
        _socket.SetPositionAndRotation(_anchor.position, _anchor.rotation);
        Vector3 size = _definition.GetSocketSize(_socketScale);
        Vector3 parentScale = _socket.parent ? _socket.parent.lossyScale : Vector3.one;
        _socket.localScale = new Vector3(
            size.x / Mathf.Max(Mathf.Abs(parentScale.x), 0.000001f),
            size.y / Mathf.Max(Mathf.Abs(parentScale.y), 0.000001f),
            size.z / Mathf.Max(Mathf.Abs(parentScale.z), 0.000001f));
    }

    private void SetSocketVisible(bool visible)
    {
        if (_socket)
        {
            _socket.gameObject.SetActive(visible);
        }
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
