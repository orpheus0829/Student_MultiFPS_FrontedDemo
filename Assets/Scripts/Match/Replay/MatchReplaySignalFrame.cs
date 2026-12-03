using System;
using UnityEngine;

[Serializable]
public sealed class MatchReplaySignalFrame
{
    public long Sequence;
    public int SenderSlot = -1;
    public int SenderTeam = -1;
    public int RoundIndex;
    public bool AllowsTeamObservers;
    public string SignalId;
    public Vector3 Position;
    public Color Color;
    public double CreatedAt;
    public float Duration;
    public string IconResourceId;
    public string EnemyModelId;
    public string Notice;

    public bool CanObserve(MatchReplayActorFrame viewer, int roundIndex)
    {
        return viewer != null && RoundIndex == roundIndex &&
            (viewer.Slot == SenderSlot || AllowsTeamObservers &&
                SenderTeam >= 0 && viewer.Team == SenderTeam);
    }

    public static MatchReplaySignalFrame Capture(SignalMessage message, MatchManager match)
    {
        MatchParticipant sender = match ? match.GetParticipant(message.Sender) : null;
        if (sender == null || sender.Team != message.SenderTeam ||
            message.RoundIndex != match.RoundIndex)
        {
            return null;
        }
        return new MatchReplaySignalFrame
        {
            Sequence = message.Sequence,
            SenderSlot = sender.Slot,
            SenderTeam = message.SenderTeam,
            RoundIndex = message.RoundIndex,
            AllowsTeamObservers = match.Config != null && match.Config.Mode &&
                match.Config.Mode.Kind != ModeKind.Solo,
            SignalId = message.SignalId,
            Position = message.Position,
            Color = message.Color,
            CreatedAt = message.MatchCreatedAt,
            Duration = message.Duration,
            IconResourceId = message.IconResourceId,
            EnemyModelId = message.EnemyModelId,
            Notice = message.Notice
        };
    }

    public static MatchReplaySignalFrame Find(MatchReplayFrame frame, long sequence)
    {
        for (int i = 0; frame != null && frame.Signals != null && i < frame.Signals.Count; i++)
        {
            MatchReplaySignalFrame signal = frame.Signals[i];
            if (signal.Sequence == sequence)
            {
                return signal;
            }
        }
        return null;
    }
}
