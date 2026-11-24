using System;
using UnityEngine;

[Serializable]
public sealed class RoomParticipantState
{
    [SerializeField, InspectorName("参与者 ID")] private string _participantId;
    [SerializeField, InspectorName("显示名称")] private string _displayName;
    [SerializeField, InspectorName("本地玩家")] private bool _isLocalPlayer;
    [SerializeField, InspectorName("角色模型 ID")] private string _modelId;
    [SerializeField, InspectorName("玩家战备快照")] private PlayerLoadoutSnapshot _loadout;

    private readonly RoomPlayerIdentity _identity;

    public string ParticipantId { get { return _participantId; } }
    public string DisplayName { get { return _displayName; } }
    public bool IsLocalPlayer { get { return _isLocalPlayer; } }
    public string ModelId { get { return _modelId; } }
    public PlayerLoadoutSnapshot Loadout { get { return _loadout; } }
    public RoomPlayerIdentity Identity { get { return _identity; } }

    public RoomParticipantState(
        string participantId,
        string displayName,
        bool isLocalPlayer,
        RoomPlayerIdentity identity = null,
        string modelId = "",
        PlayerLoadoutSnapshot loadout = null)
    {
        _participantId = participantId ?? string.Empty;
        _displayName = string.IsNullOrWhiteSpace(displayName) ? "玩家" : displayName.Trim();
        _isLocalPlayer = isLocalPlayer;
        _identity = identity;
        _modelId = modelId ?? string.Empty;
        _loadout = loadout;
    }
}
