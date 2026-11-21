using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RangeTargetManagerInteraction : MonoBehaviour, IWorldInteraction
{
    [Header("场景范围")]
    [SerializeField] private Transform _shootingRange;
    [SerializeField] private Transform _lineShooting;
    [SerializeField] private Transform _lineLimit;
    [Tooltip("可选。拖拽并调整这个 BoxCollider，用它限制靶子的最近、最远和左右活动范围。")]
    [SerializeField] private BoxCollider _targetMovementBounds;
    [Header("生成")]
    [SerializeField] private GameObject _targetPrefab;
    [SerializeField] private RangeTargetManagerPanel _panelPrefab;

    private RangeTargetManagerPanel _panel;
    private GameObject _interactor;
    private bool _open;
    private LobbyPlayerInputCtrl _lobbyInput;
    private LobbyPlayerMoveCtrl _lobbyMove;
    private LobbyPlayerCameraCtrl _lobbyCamera;
    private bool _lobbyInputWasEnabled;
    private bool _lobbyMoveWasEnabled;
    private bool _lobbyCameraWasEnabled;

    public bool CanInteract(GameObject interactor)
    {
        ResolveSceneReferences();
        return !_open && interactor && _shootingRange && _lineShooting && _lineLimit &&
            _targetPrefab && _panelPrefab;
    }

    private void Start()
    {
        // Existing scene targets need the assigned movement area even if the
        // player never opens the management tablet.
        GetTargets();
    }

    public void Interact(GameObject interactor)
    {
        if (!CanInteract(interactor)) return;
        _interactor = interactor;
        _panel = Instantiate(_panelPrefab);
        _panel.Open(this);
        _open = true;
        SetPlayerLocked(true);
    }

    private void Update()
    {
        if (_open && InputMgr.instance.WasPressedThisFrame(GJInputAction.Settings))
            Close();
    }

    private void OnDisable()
    {
        if (_open) Close();
    }

    public IReadOnlyList<RangeTargetCtrl> GetTargets()
    {
        ResolveSceneReferences();
        RangeTargetCtrl[] targets = _shootingRange
            ? _shootingRange.GetComponentsInChildren<RangeTargetCtrl>(true)
            : Array.Empty<RangeTargetCtrl>();
        for (int i = 0; i < targets.Length; i++)
            targets[i].SetMovementBounds(_targetMovementBounds);
        return targets;
    }

    public float MinimumPlacementDistance
    {
        get
        {
            ResolveSceneReferences();
            return TryGetMovementBoundsInterval(out float minimum, out _)
                ? Mathf.Max(0f, minimum) : 0f;
        }
    }

    public float MaximumPlacementDistance
    {
        get
        {
            ResolveSceneReferences();
            if (!_lineShooting) return 0f;
            if (TryGetMovementBoundsInterval(out _, out float maximum))
                return Mathf.Max(MinimumPlacementDistance, maximum);
            if (!_lineLimit) return 0f;
            return Mathf.Max(0f, Vector3.Dot(
                _lineLimit.position - _lineShooting.position, _lineShooting.right));
        }
    }

    public float GetPlacementDistance(RangeTargetCtrl target)
    {
        if (!target || !_lineShooting) return 0f;
        return Mathf.Clamp(Vector3.Dot(
            target.transform.position - _lineShooting.position,
            _lineShooting.right), MinimumPlacementDistance, MaximumPlacementDistance);
    }

    public float GetMaximumMoveDistance(
        RangeTargetMoveAxis moveAxis,
        float placementDistance)
    {
        ResolveSceneReferences();
        if (!_lineShooting || !_targetMovementBounds ||
            moveAxis == RangeTargetMoveAxis.Stationary)
            return 0f;

        Vector3 placementAxis = _lineShooting.right.normalized;
        if (moveAxis == RangeTargetMoveAxis.LocalForward)
        {
            float distance = Mathf.Clamp(placementDistance,
                MinimumPlacementDistance, MaximumPlacementDistance);
            return Mathf.Max(0f, Mathf.Min(
                distance - MinimumPlacementDistance,
                MaximumPlacementDistance - distance));
        }

        Vector3 lateralAxis = Vector3.Cross(Vector3.up, placementAxis).normalized;
        if (lateralAxis.sqrMagnitude <= 0.0001f ||
            !TryGetBoundsProjectionInterval(lateralAxis, _lineShooting.position,
                out float minimum, out float maximum))
            return 0f;
        float center = (minimum + maximum) * 0.5f;
        return Mathf.Max(0f, Mathf.Min(center - minimum, maximum - center));
    }

    public RangeTargetCtrl CreateTarget(RangeTargetEditData data)
    {
        ResolveSceneReferences();
        if (!_shootingRange || !_lineShooting || !_targetPrefab) return null;
        GameObject instance = Instantiate(_targetPrefab, _shootingRange);
        RangeTargetCtrl target = instance.GetComponent<RangeTargetCtrl>();
        if (!target) target = instance.AddComponent<RangeTargetCtrl>();
        ApplyTarget(target, data);
        return target;
    }

    public void ApplyTarget(RangeTargetCtrl target, RangeTargetEditData data)
    {
        if (!target || !_lineShooting) return;
        float distance = Mathf.Clamp(data.PlacementDistance,
            MinimumPlacementDistance, MaximumPlacementDistance);
        Vector3 placementDirection = _lineShooting.right.normalized;
        Vector3 basePosition = _lineShooting.position + placementDirection * distance;
        if (_targetMovementBounds)
        {
            Vector3 lateralAxis = Vector3.Cross(Vector3.up, placementDirection).normalized;
            if (lateralAxis.sqrMagnitude > 0.0001f)
            {
                float lateralOffset = Vector3.Dot(
                    _targetMovementBounds.bounds.center - _lineShooting.position,
                    lateralAxis);
                basePosition += lateralAxis * lateralOffset;
            }
        }
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(placementDirection, Vector3.up);
        Quaternion targetRotation = target.transform.rotation;
        if (horizontalDirection.sqrMagnitude > 0.0001f)
            targetRotation = Quaternion.LookRotation(-horizontalDirection.normalized, Vector3.up);
        target.transform.SetPositionAndRotation(basePosition, targetRotation);
        target.SetMovementBounds(_targetMovementBounds);
        target.ApplyConfiguration(data.Name, data.Health, data.MoveAxis,
            data.MoveDistance, data.MoveSpeed, data.AutoWander, data.ReverseOnObstacle,
            data.FallAngle, data.FallDuration, data.DeathDuration, data.StandUpDuration);
    }

    public void DeleteTarget(RangeTargetCtrl target)
    {
        if (target) Destroy(target.gameObject);
    }

    public string NextDefaultName()
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<RangeTargetCtrl> targets = GetTargets();
        for (int i = 0; i < targets.Count; i++) names.Add(targets[i].DisplayName);
        int index = 1;
        while (names.Contains("训练标靶" + index)) index++;
        return "训练标靶" + index;
    }

    public void Close()
    {
        if (!_open) return;
        _open = false;
        if (_panel) Destroy(_panel.gameObject);
        _panel = null;
        SetPlayerLocked(false);
    }

    public void NotifyPanelDestroyed(RangeTargetManagerPanel panel)
    {
        if (_panel != panel) return;
        _panel = null;
        if (!_open) return;
        _open = false;
        SetPlayerLocked(false);
    }

    private void SetPlayerLocked(bool locked)
    {
        if (!_interactor) return;
        PlayerInputCtrl input = _interactor.GetComponent<PlayerInputCtrl>();
        PlayerActionCtrl actions = _interactor.GetComponent<PlayerActionCtrl>();
        PlayerMoveCtrl move = _interactor.GetComponent<PlayerMoveCtrl>();
        input?.SetGameplayInputBlocked(this, locked);
        actions?.SetGameplayInputBlocked(this, locked);
        move?.SetExternalLock(this, locked);
        SetLobbyPlayerLocked(locked);
        if (locked) CameraControlAuthority.Acquire(this); else CameraControlAuthority.Release(this);
        Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = locked;
    }

    private void SetLobbyPlayerLocked(bool locked)
    {
        if (locked)
        {
            _lobbyInput = _interactor.GetComponent<LobbyPlayerInputCtrl>();
            _lobbyMove = _interactor.GetComponent<LobbyPlayerMoveCtrl>();
            _lobbyCamera = _interactor.GetComponentInChildren<LobbyPlayerCameraCtrl>(true);
            _lobbyInputWasEnabled = _lobbyInput && _lobbyInput.enabled;
            _lobbyMoveWasEnabled = _lobbyMove && _lobbyMove.enabled;
            _lobbyCameraWasEnabled = _lobbyCamera && _lobbyCamera.enabled;
            if (_lobbyInput) _lobbyInput.enabled = false;
            if (_lobbyMove) _lobbyMove.enabled = false;
            if (_lobbyCamera) _lobbyCamera.enabled = false;
            return;
        }

        if (_lobbyInput) _lobbyInput.enabled = _lobbyInputWasEnabled;
        if (_lobbyMove) _lobbyMove.enabled = _lobbyMoveWasEnabled;
        if (_lobbyCamera) _lobbyCamera.enabled = _lobbyCameraWasEnabled;
        _lobbyInput = null;
        _lobbyMove = null;
        _lobbyCamera = null;
    }

    private void ResolveSceneReferences()
    {
        if (!_shootingRange)
        {
            GameObject root = GameObject.Find("ShootingRange");
            if (root) _shootingRange = root.transform;
        }
        if (_shootingRange && !_lineShooting) _lineShooting = FindChild(_shootingRange, "LineShooting");
        if (_shootingRange && !_lineLimit) _lineLimit = FindChild(_shootingRange, "LineLimit");
    }

    private static Transform FindChild(Transform root, string childName)
    {
        Transform[] children = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
            if (children[i].name == childName) return children[i];
        return null;
    }

    private bool TryGetMovementBoundsInterval(out float minimum, out float maximum)
    {
        minimum = 0f;
        maximum = 0f;
        if (!_targetMovementBounds || !_targetMovementBounds.enabled || !_lineShooting)
            return false;

        if (!TryGetBoundsProjectionInterval(
            _lineShooting.right.normalized,
            _lineShooting.position,
            out minimum,
            out maximum) || maximum < 0f)
            return false;
        minimum = Mathf.Max(0f, minimum);
        return maximum >= minimum;
    }

    private bool TryGetBoundsProjectionInterval(
        Vector3 direction,
        Vector3 origin,
        out float minimum,
        out float maximum)
    {
        minimum = 0f;
        maximum = 0f;
        if (!_targetMovementBounds || !_targetMovementBounds.enabled ||
            direction.sqrMagnitude <= 0.0001f)
            return false;

        direction.Normalize();
        Transform boundsTransform = _targetMovementBounds.transform;
        Vector3 halfSize = _targetMovementBounds.size * 0.5f;
        minimum = float.PositiveInfinity;
        maximum = float.NegativeInfinity;
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    Vector3 localCorner = _targetMovementBounds.center +
                        Vector3.Scale(halfSize, new Vector3(x, y, z));
                    Vector3 worldCorner = boundsTransform.TransformPoint(localCorner);
                    float projection = Vector3.Dot(worldCorner - origin, direction);
                    minimum = Mathf.Min(minimum, projection);
                    maximum = Mathf.Max(maximum, projection);
                }
            }
        }
        return maximum >= minimum;
    }
}

[Serializable]
public struct RangeTargetEditData
{
    public string Name;
    public float Health;
    public RangeTargetMoveAxis MoveAxis;
    public float MoveDistance;
    public float MoveSpeed;
    public bool AutoWander;
    public bool ReverseOnObstacle;
    public float PlacementDistance;
    public float FallAngle;
    public float FallDuration;
    public float DeathDuration;
    public float StandUpDuration;
}
