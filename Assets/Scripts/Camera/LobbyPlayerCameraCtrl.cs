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
    [SerializeField] private float _sensitivity = 0.1f;
    [SerializeField] private float _pitch = 12f;
    private float _yaw;
    private Vector2 _lookInput;

    private void Awake()
    {
        if (!_inputCtrl) _inputCtrl = GetComponentInParent<LobbyPlayerInputCtrl>();
        if (!_moveCtrl) _moveCtrl = GetComponentInParent<LobbyPlayerMoveCtrl>();
        if (!_target) _target = transform.root;
        if (!_viewCamera) _viewCamera = GetComponentInChildren<Camera>(true);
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
        Vector3 forward = rotation * Vector3.forward;
        if (_moveCtrl) _moveCtrl.SetCameraForward(Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward);
        // Match the combat third-person composition: move the camera to its right
        // so the character sits on the left side of the frame.
        Vector3 cameraOffset = rotation * new Vector3(_sideOffset, 0f, -_distance);
        if (_viewCamera) _viewCamera.transform.SetPositionAndRotation(_target.position + _pivotOffset + cameraOffset, rotation);
        _lookInput = Vector2.zero;
    }

    private void Receive(PlayerInputCommand command)
    {
        if (command.Action == GJInputAction.Look) _lookInput = command.Value;
    }
}
