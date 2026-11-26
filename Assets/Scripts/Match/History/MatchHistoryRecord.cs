using System;
using System.Collections.Generic;
using UnityEngine;

public enum MatchHistoryOutcome
{
    Loss = 0,
    Win = 1,
    Draw = 2
}

[Serializable]
public sealed class MatchHistoryPlayerRecord
{
    [SerializeField] private int _slot;
    [SerializeField] private int _team;
    [SerializeField] private bool _isAI;
    [SerializeField] private string _playerName;
    [SerializeField] private string _modelId;
    [SerializeField] private int _kills;
    [SerializeField] private int _deaths;
    [SerializeField] private int _assists;
    [SerializeField] private int _score;

    public int Slot { get { return _slot; } }
    public int Team { get { return _team; } }
    public bool IsAI { get { return _isAI; } }
    public string PlayerName { get { return _playerName; } }
    public string ModelId { get { return _modelId; } }
    public int Kills { get { return _kills; } }
    public int Deaths { get { return _deaths; } }
    public int Assists { get { return _assists; } }
    public int Score { get { return _score; } }

    public MatchHistoryPlayerRecord(MatchParticipant participant)
    {
        _slot = participant.Slot;
        _team = participant.Team;
        _isAI = participant.IsAI;
        _playerName = participant.Info ? participant.Info.PlayerName : participant.ConfiguredName;
        _modelId = participant.ConfiguredModelId;
        _kills = participant.Kills;
        _deaths = participant.Deaths;
        _assists = participant.Assists;
        _score = participant.Score;
    }
}

[Serializable]
public sealed class MatchHistoryRecord
{
    [SerializeField] private string _matchId;
    [SerializeField] private string _finishedAtUtc;
    [SerializeField] private string _modeId;
    [SerializeField] private string _modeName;
    [SerializeField] private string _mapId;
    [SerializeField] private string _mapName;
    [SerializeField] private int _localSlot;
    [SerializeField] private int _winningTeam;
    [SerializeField] private MatchHistoryOutcome _outcome;
    [SerializeField] private List<MatchHistoryPlayerRecord> _players =
        new List<MatchHistoryPlayerRecord>();

    public string MatchId { get { return _matchId; } }
    public string FinishedAtUtc { get { return _finishedAtUtc; } }
    public string ModeId { get { return _modeId; } }
    public string ModeName { get { return _modeName; } }
    public string MapId { get { return _mapId; } }
    public string MapName { get { return _mapName; } }
    public int LocalSlot { get { return _localSlot; } }
    public int WinningTeam { get { return _winningTeam; } }
    public MatchHistoryOutcome Outcome { get { return _outcome; } }
    public IReadOnlyList<MatchHistoryPlayerRecord> Players { get { return _players; } }

    public MatchHistoryRecord(
        MatchConfig config,
        IReadOnlyList<MatchParticipant> roster,
        MatchParticipant local,
        int winningTeam)
    {
        _matchId = Guid.NewGuid().ToString("N");
        _finishedAtUtc = DateTime.UtcNow.ToString("O");
        _modeId = config.Mode ? config.Mode.ModeId : string.Empty;
        _modeName = config.Mode ? config.Mode.DisplayName : string.Empty;
        _mapId = config.Map ? config.Map.MapId : string.Empty;
        _mapName = config.Map ? config.Map.DisplayName : string.Empty;
        _localSlot = local.Slot;
        _winningTeam = winningTeam;
        _outcome = winningTeam < 0 ? MatchHistoryOutcome.Draw :
            winningTeam == local.Team ? MatchHistoryOutcome.Win :
            MatchHistoryOutcome.Loss;
        for (int i = 0; i < roster.Count; i++)
        {
            if (roster[i] != null)
            {
                _players.Add(new MatchHistoryPlayerRecord(roster[i]));
            }
        }
    }
}
