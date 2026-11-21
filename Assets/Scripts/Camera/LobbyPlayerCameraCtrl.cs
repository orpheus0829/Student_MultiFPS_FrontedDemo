using System.Collections.Generic;
using UnityEngine;

public sealed class LobbyPlayerCameraCtrl : MonoBehaviour
{
    [SerializeField] private LobbyPlayerInputCtrl _inputCtrl;
    [SerializeField] private LobbyPlayerMoveCtrl _moveCtrl;
    [SerializeField] private Transform _target;
    [SerializeField] private Camera _viewCamera;
    [SerializeField] private Vector3 _pivotOffset = new Vector3(0f, 1.3f, 0f);
    // 视角放大一倍：相机距离与侧向偏移同比减半，保持原来的构图比例，
    // 避免只拉近后角色被侧向偏出画面。
    [SerializeField] private float _distance = 1f;
    [SerializeField] private float _sideOffset = 0.225f;
    [Header("场景挤压")]
    [SerializeField] private LayerMask _collisionMask = ~0;
    [SerializeField, Min(0.01f)] private float _collisionRadius = 0.12f;
    [SerializeField, Min(0f)] private float _collisionPadding = 0.04f;
    [SerializeField, Min(0.01f)] private float _minimumDistance = 0.12f;
    [SerializeField, Min(0.01f)] private float _compressionSpeed = 20f;
    [SerializeField, Min(0.01f)] private float _restoreSpeed = 7f;
    [SerializeField] private float _sensitivity = 0.1f;
    [SerializeField] private float _pitch = 12f;
    private float _yaw;
    private Vector2 _lookInput;
    private float _currentCameraDistance;
    private readonly RaycastHit[] _collisionHits = new RaycastHit[24];
    private readonly HashSet<Collider> _selfColliders = new HashSet<Collider>();

    public Camera ViewCamera => _viewCamera;

    private void Awake()
    {
        if (!_inputCtrl) _inputCtrl = GetComponentInParent<LobbyPlayerInputCtrl>();
        if (!_moveCtrl) _moveCtrl = GetComponentInParent<LobbyPlayerMoveCtrl>();
        if (!_target) _target = transform.root;
        if (!_viewCamera) _viewCamera = GetComponentInChildren<Camera>(true);
        CacheSelfColliders();
        _currentCameraDistance = GetDesiredOffset().magnitude;
    }

    private void OnEnable()
    {
        if (_inputCtrl) _inputCtrl.CommandIssued += Receive;
        if (Application.isPlaying)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void OnDisable()
    {
        if (_inputCtrl) _inputCtrl.CommandIssued -= Receive;
        if (Application.isPlaying)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    private void LateUpdate()
    {
        _yaw += _lookInput.x * _sensitivity;
        _pitch = Mathf.Clamp(_pitch - _lookInput.y * _sensitivity, -30f, 70f);
        Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        if (_moveCtrl) _moveCtrl.SetCameraForward(Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward);
        // Match the combat third-person composition: move the camera to its right
        // so the character sits on the left side of the frame.
        Vector3 localOffset = GetDesiredOffset();
        float desiredDistance = localOffset.magnitude;
        Vector3 pivot = _target.position + _pivotOffset;
        Vector3 offsetDirection = rotation * (localOffset / desiredDistance);
        float allowedDistance = ResolveCameraDistance(pivot, offsetDirection, desiredDistance);
        float speed = allowedDistance < _currentCameraDistance ? _compressionSpeed : _restoreSpeed;
        _currentCameraDistance = Mathf.MoveTowards(
            _currentCameraDistance,
            allowedDistance,
            speed * Time.unscaledDeltaTime);

        if (_viewCamera)
        {
            _viewCamera.transform.SetPositionAndRotation(
                pivot + offsetDirection * _currentCameraDistance,
                rotation);
        }
        _lookInput = Vector2.zero;
    }

    private Vector3 GetDesiredOffset()
    {
        return new Vector3(_sideOffset, 0f, -Mathf.Max(0.01f, _distance));
    }

    private float ResolveCameraDistance(Vector3 origin, Vector3 direction, float desiredDistance)
    {
        int count = Physics.SphereCastNonAlloc(
            origin,
            _collisionRadius,
            direction,
            _collisionHits,
            desiredDistance,
            _collisionMask,
            QueryTriggerInteraction.Ignore);

        float nearestDistance = desiredDistance;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = _collisionHits[i];
            if (!hit.collider || _selfColliders.Contains(hit.collider)) continue;
            nearestDistance = Mathf.Min(nearestDistance, hit.distance - _collisionPadding);
        }

        return Mathf.Clamp(nearestDistance, Mathf.Min(_minimumDistance, desiredDistance), desiredDistance);
    }

    private void CacheSelfColliders()
    {
        _selfColliders.Clear();
        Transform owner = _target ? _target : transform.root;
        Collider[] colliders = owner.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++) _selfColliders.Add(colliders[i]);
    }

    private void OnValidate()
    {
        _distance = Mathf.Max(0.01f, _distance);
        _collisionRadius = Mathf.Max(0.01f, _collisionRadius);
        _collisionPadding = Mathf.Max(0f, _collisionPadding);
        _minimumDistance = Mathf.Max(0.01f, _minimumDistance);
        _compressionSpeed = Mathf.Max(0.01f, _compressionSpeed);
        _restoreSpeed = Mathf.Max(0.01f, _restoreSpeed);
    }

    private void Receive(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.Look) _lookInput = command.Value;
    }
}
