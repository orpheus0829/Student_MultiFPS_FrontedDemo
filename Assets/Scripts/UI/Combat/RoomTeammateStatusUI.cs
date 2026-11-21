using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RoomTeammateStatusUI : MonoBehaviour
{
    [SerializeField, InspectorName("队友头顶状态预制体")]
    private RoomTeammateNameplateView _nameplatePrefab;

    private readonly Dictionary<RoomPlayerIdentity, RoomTeammateNameplateView> _plates =
        new Dictionary<RoomPlayerIdentity, RoomTeammateNameplateView>();
    private readonly List<RoomPlayerIdentity> _remove = new List<RoomPlayerIdentity>();
    private RoomPlayerIdentity _localPlayer;
    private Camera _camera;
    private float _nextRefreshTime;

    private void OnEnable()
    {
        RoomPlayerIdentity.RosterChanged += RefreshRoster;
        RefreshRoster();
    }

    private void OnDisable()
    {
        RoomPlayerIdentity.RosterChanged -= RefreshRoster;
        Clear();
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefreshTime) return;
        _nextRefreshTime = Time.unscaledTime + 0.25f;
        RefreshRoster();
    }

    private void RefreshRoster()
    {
        ResolveLocalReferences();
        _remove.Clear();
        foreach (RoomPlayerIdentity player in _plates.Keys)
        {
            if (!player || player == _localPlayer || !player.isActiveAndEnabled)
                _remove.Add(player);
        }
        for (int i = 0; i < _remove.Count; i++) RemovePlate(_remove[i]);

        if (!_nameplatePrefab || !_localPlayer || !_camera) return;
        IReadOnlyList<RoomPlayerIdentity> players = RoomPlayerIdentity.Active;
        for (int i = 0; i < players.Count; i++)
        {
            RoomPlayerIdentity player = players[i];
            if (!player || player == _localPlayer || _plates.ContainsKey(player)) continue;
            RoomTeammateNameplateView plate = Instantiate(_nameplatePrefab);
            plate.name = "队友状态_" + (player.PlayerInfo ? player.PlayerInfo.PlayerName : "玩家");
            plate.Bind(player, _camera);
            _plates.Add(player, plate);
        }
    }

    private void ResolveLocalReferences()
    {
        if (!_localPlayer) RoomPlayerIdentity.TryGetLocal(out _localPlayer);
        if (_localPlayer) _camera = _localPlayer.GetComponentInChildren<Camera>(true);
        if (!_camera) _camera = Camera.main;
    }

    private void RemovePlate(RoomPlayerIdentity player)
    {
        if (!_plates.TryGetValue(player, out RoomTeammateNameplateView plate)) return;
        if (plate) Destroy(plate.gameObject);
        _plates.Remove(player);
    }

    private void Clear()
    {
        foreach (RoomTeammateNameplateView plate in _plates.Values)
            if (plate) Destroy(plate.gameObject);
        _plates.Clear();
        _remove.Clear();
    }
}
