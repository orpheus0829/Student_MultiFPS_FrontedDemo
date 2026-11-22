using UnityEngine;

public sealed class GameplayModalSession
{
    private readonly object _owner;
    private readonly GameObject _player;
    private CursorLockMode _previousLockMode;
    private bool _previousCursorVisible;
    private bool _active;

    public GameplayModalSession(object owner, GameObject player)
    {
        _owner = owner;
        _player = player;
    }

    public void Acquire()
    {
        if (_active)
        {
            return;
        }
        _active = true;
        _previousLockMode = Cursor.lockState;
        _previousCursorVisible = Cursor.visible;
        if (_player)
        {
            _player.GetComponent<PlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, true);
            _player.GetComponent<PlayerActionCtrl>()?.SetGameplayInputBlocked(_owner, true);
            _player.GetComponent<PlayerMoveCtrl>()?.SetExternalLock(_owner, true);
            _player.GetComponent<LobbyPlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, true);
            _player.GetComponent<LobbyPlayerMoveCtrl>()?.SetExternalLock(_owner, true);
        }
        CameraControlAuthority.Acquire(_owner);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void Release()
    {
        if (!_active)
        {
            return;
        }
        _active = false;
        if (_player)
        {
            _player.GetComponent<PlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, false);
            _player.GetComponent<PlayerActionCtrl>()?.SetGameplayInputBlocked(_owner, false);
            _player.GetComponent<PlayerMoveCtrl>()?.SetExternalLock(_owner, false);
            _player.GetComponent<LobbyPlayerInputCtrl>()?.SetGameplayInputBlocked(_owner, false);
            _player.GetComponent<LobbyPlayerMoveCtrl>()?.SetExternalLock(_owner, false);
        }
        CameraControlAuthority.Release(_owner);
        Cursor.lockState = _previousLockMode;
        Cursor.visible = _previousCursorVisible;
    }
}
