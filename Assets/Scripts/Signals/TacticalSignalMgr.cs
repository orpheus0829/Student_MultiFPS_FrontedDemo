using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public sealed class SignalMessage
{
    public long Sequence { get; internal set; }
    public PlayerInfo Sender { get; internal set; }
    public int SenderTeam { get; internal set; }
    public int RoundIndex { get; internal set; }
    public string SignalId { get; internal set; }
    public Vector3 Position { get; internal set; }
    public Color Color { get; internal set; }
    public float CreatedAt { get; internal set; }
    public double MatchCreatedAt { get; internal set; }
    public float Duration { get; internal set; }
    public string IconResourceId { get; internal set; }
    public string WeaponResourceId { get; internal set; }
    public string EnemyModelId { get; internal set; }
    public string Notice { get; internal set; }
    public SignalCharacterLine Voice { get; internal set; }
    internal Transform FollowTarget { get; set; }
    internal Vector3 FollowLocalPosition { get; set; }
    internal SignalTargetKind TargetKind { get; set; }
    internal CharacterHealth TargetHealth { get; set; }
    internal BombEntity TargetBomb { get; set; }
    internal DroppedWeaponEntity TargetWeapon { get; set; }
}

public sealed class TacticalSignalMgr : BaseMgr<TacticalSignalMgr>
{
    private readonly List<SignalMessage> _messages = new List<SignalMessage>();
    private readonly Dictionary<PlayerInfo, float> _nextSendTimes = new Dictionary<PlayerInfo, float>();
    private long _sequence;
    private ResourceScope _resources;

    public IReadOnlyList<SignalMessage> Messages { get { return _messages; } }
    public event Action<SignalMessage> Published;

    protected override void Awake()
    {
        base.Awake();
        _resources = new ResourceScope(ResourceMgr.instance);
    }

    private void OnDestroy()
    {
        _resources?.Dispose();
        Published = null;
    }

    private void Update()
    {
        for (int i = _messages.Count - 1; i >= 0; i--)
        {
            SignalMessage message = _messages[i];
            RefreshTarget(message);
            if (Time.unscaledTime > message.CreatedAt + message.Duration + 0.6f ||
                !IsCurrent(message))
            {
                _messages.RemoveAt(i);
            }
        }
    }

    public bool TrySend(SignalCatalogSO catalog, PlayerInfo sender, Ray ray, string selectedId = null)
    {
        if (!catalog || !sender || !sender.isActiveAndEnabled ||
            !sender.TryGetComponent(out CharacterHealth health) || health.IsDead ||
            _nextSendTimes.TryGetValue(sender, out float next) && Time.unscaledTime < next ||
            !IsPlayable())
        {
            return false;
        }
        SignalTarget target;
        SignalDefinition definition;
        if (string.IsNullOrEmpty(selectedId))
        {
            definition = SignalTargetResolver.ResolveQuick(catalog, sender, ray, out target);
        }
        else
        {
            definition = catalog.Find(selectedId);
            if (definition == null || !definition.ShowInWheel)
            {
                return false;
            }
            target = SignalTargetResolver.Resolve(sender, ray, definition);
        }
        if (definition == null)
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        MatchParticipant participant = match ? match.GetParticipant(sender) : null;
        SignalMessage message = new SignalMessage
        {
            Sequence = ++_sequence,
            Sender = sender,
            SenderTeam = participant != null ? participant.Team : -1,
            RoundIndex = match ? match.RoundIndex : 0,
            SignalId = definition.Id,
            Position = target.Position,
            Color = definition.Color,
            CreatedAt = Time.unscaledTime,
            Duration = definition.Duration,
            IconResourceId = target.Recognized || string.IsNullOrWhiteSpace(definition.FallbackIconResourceId)
                ? definition.IconResourceId : definition.FallbackIconResourceId,
            EnemyModelId = SignalTargetResolver.GetModelId(target.Enemy),
            WeaponResourceId = target.WeaponResourceId,
            Notice = definition.FormatNotice(sender.PlayerName),
            Voice = definition.FindLine(SignalTargetResolver.GetModelId(sender)),
            FollowTarget = target.FollowTarget,
            FollowLocalPosition = target.FollowTarget ? target.FollowTarget.InverseTransformPoint(target.Position) : Vector3.zero,
            TargetKind = definition.TargetKind
        };
        if (message.FollowTarget)
        {
            message.TargetHealth = message.FollowTarget.GetComponent<CharacterHealth>();
            message.TargetBomb = message.FollowTarget.GetComponent<BombEntity>();
            message.TargetWeapon = message.FollowTarget.GetComponent<DroppedWeaponEntity>();
        }
        _nextSendTimes[sender] = Time.unscaledTime + catalog.Cooldown;
        _ = PublishAsync(message, definition);
        return true;
    }

    private async Task PublishAsync(SignalMessage message, SignalDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(message.WeaponResourceId))
        {
            try
            {
                WeaponDefinitionSO weapon = await _resources.LoadAsync<WeaponDefinitionSO>(message.WeaponResourceId);
                if (weapon)
                {
                    message.Notice = definition.FormatNotice(message.Sender ? message.Sender.PlayerName : string.Empty,
                        weapon.Basic.WeaponName);
                    if (!string.IsNullOrWhiteSpace(weapon.Basic.SilhouetteResourceId))
                    {
                        message.IconResourceId = weapon.Basic.SilhouetteResourceId;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("读取标记枪械失败：" + exception.Message);
            }
            finally
            {
                _resources.Release<WeaponDefinitionSO>(message.WeaponResourceId);
            }
        }
        if (!this || !IsCurrent(message))
        {
            return;
        }
        message.CreatedAt = Time.unscaledTime;
        RefreshTarget(message);
        if (_messages.Count >= 16)
        {
            _messages.RemoveAt(0);
        }
        _messages.Add(message);
        MatchManager match = MatchManager.Current;
        if (match && match.GetParticipant(message.Sender) != null)
        {
            message.MatchCreatedAt = match.MatchTimelineTime;
            match.RecordSignal(message);
        }
        SignalReactionDispatcher.React(message, definition);
        Published?.Invoke(message);
    }

    private static void RefreshTarget(SignalMessage message)
    {
        Transform target = message.FollowTarget;
        if (!target)
        {
            return;
        }
        bool valid = target.gameObject.activeInHierarchy && message.Sender &&
            target.gameObject.scene == message.Sender.gameObject.scene;
        if (message.TargetKind == SignalTargetKind.Enemy)
        {
            valid &= CombatDamage.CanDamage(message.TargetHealth, message.Sender);
        }
        else if (message.TargetKind == SignalTargetKind.Bomb)
        {
            BombEntity bomb = message.TargetBomb;
            valid &= bomb && bomb.isActiveAndEnabled &&
                (bomb.State == BombEntityState.OnGround || bomb.State == BombEntityState.Planted);
        }
        else if (message.TargetKind == SignalTargetKind.Weapon)
        {
            DroppedWeaponEntity weapon = message.TargetWeapon;
            valid &= weapon && weapon.isActiveAndEnabled;
        }
        if (!valid)
        {
            message.FollowTarget = null;
            return;
        }
        message.Position = target.TransformPoint(message.FollowLocalPosition);
    }

    public static bool CanObserve(SignalMessage message, PlayerInfo viewer)
    {
        if (message == null || !IsCurrent(message) ||
            !SignalTargetResolver.CanObserve(message.Sender, viewer))
        {
            return false;
        }
        MatchManager match = MatchManager.Current;
        MatchParticipant sender = match ? match.GetParticipant(message.Sender) : null;
        return sender == null ? message.SenderTeam < 0 : sender.Team == message.SenderTeam;
    }

    private static bool IsCurrent(SignalMessage message)
    {
        MatchManager match = MatchManager.Current;
        return message.Sender && (!match || match.RoundIndex == message.RoundIndex) && IsPlayable();
    }

    public static bool IsPlayable()
    {
        MatchManager match = MatchManager.Current;
        return !SceneTransitionService.IsLoading && (!match || match.State != MatchState.MatchOver &&
            match.State != MatchState.RoundOver);
    }
}
