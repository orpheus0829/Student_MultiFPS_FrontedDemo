using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class MatchReplayRecorder
{
    private readonly MatchHighlightConfig _config;
    private readonly List<MatchReplayFrame> _frameBuffer = new List<MatchReplayFrame>();
    private readonly List<MatchReplayEvent> _eventBuffer = new List<MatchReplayEvent>();
    private readonly List<MatchReplayFrame> _candidateFrames = new List<MatchReplayFrame>();
    private readonly List<MatchReplayEvent> _candidateEvents = new List<MatchReplayEvent>();
    private readonly Dictionary<WeaponCombatCtrl, Action<WeaponDefinitionSO>> _shotHandlers =
        new Dictionary<WeaponCombatCtrl, Action<WeaponDefinitionSO>>();
    private readonly Dictionary<WeaponCombatCtrl,
        Action<WeaponDefinitionSO, WeaponProjectileCtrl, Ray>> _projectileHandlers =
        new Dictionary<WeaponCombatCtrl,
            Action<WeaponDefinitionSO, WeaponProjectileCtrl, Ray>>();
    private readonly Dictionary<WeaponProjectileCtrl,
        Action<WeaponProjectileCtrl, Vector3>> _projectileFinishHandlers =
        new Dictionary<WeaponProjectileCtrl, Action<WeaponProjectileCtrl, Vector3>>();
    private MatchHighlightPeak _candidatePeak;
    private double _candidateStart;
    private double _candidateEnd;
    private double _nextSampleTime;
    private double _currentMatchTime;

    public MatchReplayRecorder(MatchHighlightConfig config)
    {
        _config = config ?? new MatchHighlightConfig(null);
        CombatVoiceEvents.LinePublished += RecordSubtitle;
    }

    public void Tick(
        double matchTime,
        IReadOnlyList<MatchParticipant> roster,
        MatchManager manager)
    {
        _currentMatchTime = matchTime;
        EnsureShotSubscriptions(roster);
        if (!_config.Enabled || roster == null || matchTime < _nextSampleTime)
        {
            return;
        }

        _nextSampleTime = matchTime + 1d / _config.SampleRate;
        MatchReplayFrame frame = CaptureFrame(matchTime, roster, manager);
        if (_frameBuffer.Count > 0)
        {
            RecordRespawns(_frameBuffer[_frameBuffer.Count - 1], frame);
        }
        _frameBuffer.Add(frame);
        TrimBuffer(matchTime);
        if (_candidatePeak != null && matchTime >= _candidateStart &&
            matchTime <= _candidateEnd)
        {
            _candidateFrames.Add(frame);
        }
    }

    public void RecordDamage(double matchTime, DamageResult result, MatchManager manager)
    {
        if (!_config.Enabled || result == null || !result.WasApplied || manager == null)
        {
            return;
        }

        MatchParticipant attacker = manager.GetParticipant(result.Instigator);
        MatchParticipant victim = manager.GetParticipant(result.Victim);
        MatchReplayEvent replayEvent = new MatchReplayEvent
        {
            Type = MatchReplayEventType.Damage,
            Time = matchTime,
            AttackerSlot = attacker != null ? attacker.Slot : -1,
            VictimSlot = victim != null ? victim.Slot : -1,
            WeaponResourceId = ResolveDamageWeaponResourceId(attacker, result.SourceId),
            WeaponName = result.SourceName,
            WeaponSpriteToken = result.SourceIconId,
            HitPoint = result.HitPoint,
            HitDirection = result.HitDirection,
            HasHitPoint = result.HasHitPoint,
            Damage = result.AppliedDamage,
            WasHeadshot = result.WasHeadshot,
            WasKill = result.WasKill
        };
        _eventBuffer.Add(replayEvent);
        if (_candidatePeak != null && matchTime >= _candidateStart &&
            matchTime <= _candidateEnd)
        {
            _candidateEvents.Add(replayEvent);
        }
    }

    public void SelectPeak(MatchHighlightPeak peak)
    {
        if (!_config.Enabled || peak == null)
        {
            return;
        }

        _candidatePeak = peak;
        double desiredStart = Math.Min(
            peak.PeakTime - _config.PreRollDuration,
            peak.FirstEventTime);
        _candidateStart = Math.Max(0d, desiredStart);
        _candidateEnd = peak.PeakTime + _config.PostRollDuration;
        if (_candidateEnd - _candidateStart > _config.MaximumClipDuration)
        {
            _candidateStart = _candidateEnd - _config.MaximumClipDuration;
        }

        _candidateFrames.Clear();
        _candidateEvents.Clear();
        CopyRange(_frameBuffer, _candidateFrames, _candidateStart, _candidateEnd);
        CopyRange(_eventBuffer, _candidateEvents, _candidateStart, _candidateEnd);
    }

    public void RecordSignal(double matchTime, SignalMessage message, MatchManager manager)
    {
        if (!_config.Enabled || message == null || !manager)
        {
            return;
        }
        MatchReplaySignalFrame signal = MatchReplaySignalFrame.Capture(message, manager);
        if (signal == null)
        {
            return;
        }
        MatchReplayEvent replayEvent = new MatchReplayEvent
        {
            Type = MatchReplayEventType.Signal,
            Time = matchTime,
            AttackerSlot = signal.SenderSlot,
            Signal = signal
        };
        _eventBuffer.Add(replayEvent);
        if (_candidatePeak != null && matchTime >= _candidateStart &&
            matchTime <= _candidateEnd)
        {
            _candidateEvents.Add(replayEvent);
        }
    }

    public MatchReplayClip BuildClip(
        MatchConfig matchConfig,
        IReadOnlyList<MatchParticipant> roster)
    {
        if (!_config.Enabled || _candidatePeak == null || _candidateFrames.Count < 2)
        {
            return null;
        }

        MatchReplayClip clip = new MatchReplayClip
        {
            ModeId = matchConfig != null && matchConfig.Mode
                ? matchConfig.Mode.ModeId : string.Empty,
            MapId = matchConfig != null && matchConfig.Map
                ? matchConfig.Map.MapId : string.Empty,
            HighlightSlot = _candidatePeak.ActorSlot,
            HighlightOwnerSlot = _candidatePeak.ParticipantSlot,
            HighlightPlayerName = _candidatePeak.PlayerName,
            StartTime = _candidateFrames[0].Time,
            PeakTime = _candidatePeak.PeakTime,
            EndTime = _candidateFrames[_candidateFrames.Count - 1].Time,
            Frames = new List<MatchReplayFrame>(_candidateFrames),
            Events = BuildClipEvents(_candidatePeak.ActorSlot)
        };
        if (roster != null)
        {
            for (int i = 0; i < roster.Count; i++)
            {
                MatchParticipant participant = roster[i];
                if (participant == null || participant.Slot != clip.HighlightOwnerSlot)
                {
                    continue;
                }
                clip.FinalKills = participant.Kills;
                clip.FinalDeaths = participant.Deaths;
                clip.FinalAssists = participant.Assists;
                break;
            }
        }
        return clip;
    }

    public void Reset()
    {
        CombatVoiceEvents.LinePublished -= RecordSubtitle;
        foreach (KeyValuePair<WeaponCombatCtrl, Action<WeaponDefinitionSO>> pair in _shotHandlers)
        {
            if (pair.Key) pair.Key.ShotFired -= pair.Value;
        }
        _shotHandlers.Clear();
        foreach (KeyValuePair<WeaponCombatCtrl,
            Action<WeaponDefinitionSO, WeaponProjectileCtrl, Ray>> pair in _projectileHandlers)
        {
            if (pair.Key) pair.Key.ProjectileLaunched -= pair.Value;
        }
        _projectileHandlers.Clear();
        foreach (KeyValuePair<WeaponProjectileCtrl,
            Action<WeaponProjectileCtrl, Vector3>> pair in _projectileFinishHandlers)
        {
            if (pair.Key) pair.Key.FlightFinished -= pair.Value;
        }
        _projectileFinishHandlers.Clear();
        _frameBuffer.Clear();
        _eventBuffer.Clear();
        _candidateFrames.Clear();
        _candidateEvents.Clear();
        _candidatePeak = null;
        _candidateStart = 0d;
        _candidateEnd = 0d;
        _nextSampleTime = 0d;
    }

    private void RecordSubtitle(
        PlayerInfo speaker,
        string subtitle,
        float duration,
        float hearingDistance)
    {
        if (!_config.Enabled || !speaker || string.IsNullOrWhiteSpace(subtitle))
        {
            return;
        }
        MatchManager manager = MatchManager.Current ? MatchManager.Current : MatchManager.Instance;
        MatchParticipant participant = manager ? manager.GetParticipant(speaker) : null;
        MatchReplayEvent replayEvent = new MatchReplayEvent
        {
            Type = MatchReplayEventType.Subtitle,
            Time = _currentMatchTime,
            AttackerSlot = participant != null ? participant.Slot : -1,
            SpeakerName = speaker.PlayerName,
            SubtitleText = subtitle,
            SubtitleDuration = Mathf.Max(0.1f, duration),
            SubtitleHearingDistance = Mathf.Max(0f, hearingDistance)
        };
        _eventBuffer.Add(replayEvent);
        if (_candidatePeak != null && _currentMatchTime >= _candidateStart &&
            _currentMatchTime <= _candidateEnd)
        {
            _candidateEvents.Add(replayEvent);
        }
    }

    private List<MatchReplayEvent> BuildClipEvents(int highlightSlot)
    {
        List<MatchReplayEvent> events = new List<MatchReplayEvent>(_candidateEvents.Count);
        for (int i = 0; i < _candidateEvents.Count; i++)
        {
            MatchReplayEvent replayEvent = _candidateEvents[i];
            if (replayEvent.Type != MatchReplayEventType.Subtitle ||
                SubtitleWasAudibleToHighlight(replayEvent, highlightSlot))
            {
                events.Add(replayEvent);
            }
        }
        return events;
    }

    private bool SubtitleWasAudibleToHighlight(
        MatchReplayEvent replayEvent,
        int highlightSlot)
    {
        if (replayEvent.AttackerSlot == highlightSlot)
        {
            return true;
        }
        if (replayEvent.AttackerSlot < 0 || replayEvent.SubtitleHearingDistance <= 0f)
        {
            return false;
        }
        MatchReplayActorFrame speaker = FindActorNearTime(
            replayEvent.AttackerSlot,
            replayEvent.Time);
        MatchReplayActorFrame listener = FindActorNearTime(highlightSlot, replayEvent.Time);
        return speaker != null && listener != null && Vector3.Distance(
            speaker.Position,
            listener.Position) <= replayEvent.SubtitleHearingDistance;
    }

    private MatchReplayActorFrame FindActorNearTime(int slot, double time)
    {
        MatchReplayActorFrame closest = null;
        double bestDelta = double.PositiveInfinity;
        for (int i = 0; i < _candidateFrames.Count; i++)
        {
            double delta = Math.Abs(_candidateFrames[i].Time - time);
            if (delta >= bestDelta) continue;
            List<MatchReplayActorFrame> actors = _candidateFrames[i].Actors;
            for (int j = 0; actors != null && j < actors.Count; j++)
            {
                if (actors[j].Slot != slot) continue;
                closest = actors[j];
                bestDelta = delta;
                break;
            }
        }
        return closest;
    }

    private MatchReplayFrame CaptureFrame(
        double matchTime,
        IReadOnlyList<MatchParticipant> roster,
        MatchManager manager)
    {
        MatchReplayFrame frame = new MatchReplayFrame
        {
            Time = matchTime,
            RoundIndex = manager ? manager.RoundIndex : 0,
            MatchState = manager ? manager.State : MatchState.Idle,
            FriendlyScore = manager ? manager.GetFriendlyTeamScore() : 0,
            HostileScore = manager ? manager.GetHostileTeamScore() : 0,
            CompletedRoundCount = manager ? manager.CompletedRoundCount : 0,
            TotalRoundCount = manager ? manager.TotalRoundCount : 0,
            RoundTimeRemaining = manager ? manager.RoundTimeRemaining : 0f
        };
        TacticalSignalMgr signals = TacticalSignalMgr.Existing;
        if (signals && manager && manager.State != MatchState.RoundOver &&
            manager.State != MatchState.MatchOver)
        {
            for (int i = 0; i < signals.Messages.Count; i++)
            {
                MatchReplaySignalFrame signal = MatchReplaySignalFrame.Capture(signals.Messages[i], manager);
                if (signal != null)
                {
                    frame.Signals.Add(signal);
                }
            }
        }
        BombRules bombRules = manager ? manager.BombRuntime : null;
        BombEntity bomb = bombRules ? bombRules.Bomb : null;
        if (bomb)
        {
            MatchParticipant carrier = manager.GetParticipant(bomb.Carrier);
            MatchParticipant defuser = manager.GetParticipant(bombRules.ActiveDefuser);
            frame.Bomb = new MatchReplayBombFrame
            {
                Exists = true,
                State = bomb.State,
                Position = bomb.transform.position,
                Rotation = bomb.transform.rotation,
                Scale = bomb.transform.lossyScale,
                CarrierSlot = carrier != null ? carrier.Slot : -1,
                DefuserSlot = defuser != null ? defuser.Slot : -1
            };
        }
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || !participant.IsBound || !participant.Info)
            {
                continue;
            }

            GameObject actor = participant.Info.gameObject;
            PlayerViewEndpoint endpoint = actor.GetComponent<PlayerViewEndpoint>();
            Camera camera = endpoint ? endpoint.ViewCamera : null;
            PlayerCharacterModelCtrl models = actor.GetComponent<PlayerCharacterModelCtrl>();
            PlayerWeaponInventoryCtrl inventory = actor.GetComponent<PlayerWeaponInventoryCtrl>();
            PlayerAimCtrl aim = actor.GetComponent<PlayerAimCtrl>();
            PlayerActionCtrl actionCtrl = actor.GetComponent<PlayerActionCtrl>();
            PlayerAnimationCtrl animationCtrl = actor.GetComponent<PlayerAnimationCtrl>();
            PlayerMoveCtrl moveCtrl = actor.GetComponent<PlayerMoveCtrl>();
            WeaponCombatCtrl combat = actor.GetComponent<WeaponCombatCtrl>();
            WeaponActionCtrl weaponAction = actor.GetComponent<WeaponActionCtrl>();
            PlayerWeaponViewCtrl weaponView = actor.GetComponent<PlayerWeaponViewCtrl>();
            PlayerArmorCtrl armor = actor.GetComponent<PlayerArmorCtrl>();
            BombInteractCtrl bombInteract = actor.GetComponent<BombInteractCtrl>();
            Animator animator = models ? models.CurrentBodyAnimator : null;
            Animator firstPersonAnimator = models ? models.FirstPersonAnimator : null;
            Animator firstPersonWeaponAnimator = weaponView && weaponView.FirstPersonWeapon
                ? weaponView.FirstPersonWeapon.GetComponentInChildren<Animator>(true)
                : null;
            AnimatorStateInfo state = animator && animator.layerCount > 0
                ? animator.GetCurrentAnimatorStateInfo(0)
                : default;
            float maximumHealth = participant.Health
                ? Mathf.Max(0.0001f, participant.Health.MaxHealth)
                : 1f;
            Vector3 localVelocity = moveCtrl ? moveCtrl.LocalVelocity : Vector3.zero;
            float moveSpeed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            Vector2 move = Vector2.zero;
            if (moveCtrl && moveCtrl.MoveInput.sqrMagnitude > 0.01f && moveSpeed > 0.01f)
            {
                move = new Vector2(localVelocity.x, localVelocity.z).normalized;
            }
            if (moveCtrl && moveCtrl.IsVaulting)
            {
                move = Vector2.zero;
                moveSpeed = 0f;
            }
            MatchReplayActorFrame actorFrame = new MatchReplayActorFrame
            {
                Team = participant.Team,
                Slot = participant.Slot,
                PlayerName = participant.Info.PlayerName,
                ModelId = models ? models.CurrentModelId : participant.ConfiguredModelId,
                BodyResourceId = models ? models.GetCurrentBodyResourceId() : string.Empty,
                ArmsResourceId = models ? models.GetCurrentArmsResourceId() : string.Empty,
                WeaponResourceId = inventory ? inventory.CurrentWeaponResourceId : string.Empty,
                Position = actor.transform.position,
                Rotation = actor.transform.rotation,
                CameraPosition = camera ? camera.transform.position : actor.transform.position,
                CameraRotation = camera ? camera.transform.rotation : actor.transform.rotation,
                CameraFieldOfView = camera ? camera.fieldOfView : 60f,
                HealthNormalized = participant.Health
                    ? participant.Health.CurrentHealth / maximumHealth : 0f,
                AimProgress = aim ? aim.AimProgress : 0f,
                CrosshairSpreadDegrees = combat ? combat.CurrentSpreadDegrees : 0f,
                Move = move,
                MoveSpeed = moveSpeed,
                IsGrounded = !moveCtrl || moveCtrl.IsGrounded,
                VerticalSpeed = moveCtrl ? moveCtrl.VerticalSpeed : 0f,
                IsSprinting = moveCtrl && moveCtrl.IsSprinting,
                IsVaulting = moveCtrl && moveCtrl.IsVaulting,
                IsSliding = moveCtrl && moveCtrl.IsSliding,
                ThirdPersonUpperBodyPitch = animationCtrl
                    ? animationCtrl.PresentationUpperBodyPitch : 0f,
                MagazineAmmo = combat ? combat.MagazineAmmo : 0,
                ReserveAmmo = combat ? combat.ReserveAmmo : 0,
                AnimatorStateHash = state.fullPathHash,
                AnimatorNormalizedTime = state.normalizedTime,
                AnimatorLayerStateHashes = CaptureLayerHashes(animator),
                AnimatorLayerNormalizedTimes = CaptureLayerTimes(animator),
                FirstPersonLayerStateHashes = CaptureLayerHashes(firstPersonAnimator),
                FirstPersonLayerNormalizedTimes = CaptureLayerTimes(firstPersonAnimator),
                FirstPersonWeaponStateHash = GetStateHash(firstPersonWeaponAnimator),
                FirstPersonWeaponNormalizedTime = GetStateTime(firstPersonWeaponAnimator),
                WeaponActionType = weaponAction && weaponAction.CurrentAction != null
                    ? (int)weaponAction.CurrentAction.ActionType : -1,
                WeaponActionProgress = weaponAction ? weaponAction.Progress : 0f,
                ArmorNormalized = armor
                    ? armor.Armor / Mathf.Max(1f, armor.MaximumArmor) : 0f,
                HasHelmet = armor && armor.HasHelmet,
                IsBombSelected = inventory && inventory.IsBombSelected,
                IsBombPlanting = bombInteract &&
                    bombInteract.Interaction == BombInteractionType.Plant,
                IsMeleeActive = actionCtrl && actionCtrl.IsPunching,
                MeleeProgress = actionCtrl ? actionCtrl.PunchProgress : 0f,
                IsAlive = participant.IsAlive,
                IsThirdPerson = endpoint && endpoint.IsThirdPerson
            };
            CaptureBodyRootPose(actor.transform, animator, actorFrame);
            CaptureWeaponPoses(models, weaponView, camera, actorFrame);
            frame.Actors.Add(actorFrame);
            if (manager && participant.IsAlive)
            {
                if (manager.IsFriendlyToLocal(participant)) frame.FriendlyAlive++;
                else frame.HostileAlive++;
            }
        }
        return frame;
    }

    private void RecordRespawns(MatchReplayFrame previous, MatchReplayFrame current)
    {
        for (int i = 0; i < current.Actors.Count; i++)
        {
            MatchReplayActorFrame actor = current.Actors[i];
            MatchReplayActorFrame before = null;
            for (int j = 0; j < previous.Actors.Count; j++)
            {
                if (previous.Actors[j].Slot == actor.Slot)
                {
                    before = previous.Actors[j];
                    break;
                }
            }
            if (!MatchReplayLifeUtility.IsRespawnTransition(before, actor))
            {
                continue;
            }

            MatchReplayEvent replayEvent = new MatchReplayEvent
            {
                Type = MatchReplayEventType.Respawn,
                Time = current.Time,
                VictimSlot = actor.Slot
            };
            _eventBuffer.Add(replayEvent);
            if (_candidatePeak != null && current.Time >= _candidateStart &&
                current.Time <= _candidateEnd)
            {
                _candidateEvents.Add(replayEvent);
            }
        }
    }

    private void EnsureShotSubscriptions(IReadOnlyList<MatchParticipant> roster)
    {
        if (!_config.Enabled || roster == null) return;
        for (int i = 0; i < roster.Count; i++)
        {
            MatchParticipant participant = roster[i];
            if (participant == null || !participant.Info) continue;
            WeaponCombatCtrl combat = participant.Info.GetComponent<WeaponCombatCtrl>();
            if (!combat || _shotHandlers.ContainsKey(combat)) continue;
            int slot = participant.Slot;
            Action<WeaponDefinitionSO> handler = weapon => RecordShot(slot, combat);
            _shotHandlers.Add(combat, handler);
            combat.ShotFired += handler;
            Action<WeaponDefinitionSO, WeaponProjectileCtrl, Ray> projectileHandler =
                (weapon, projectile, shotRay) =>
                    RecordProjectile(slot, combat, weapon, projectile, shotRay);
            _projectileHandlers.Add(combat, projectileHandler);
            combat.ProjectileLaunched += projectileHandler;
        }
    }

    private void RecordProjectile(
        int slot,
        WeaponCombatCtrl combat,
        WeaponDefinitionSO weapon,
        WeaponProjectileCtrl projectile,
        Ray shotRay)
    {
        if (!_config.Enabled || !combat || !weapon || !projectile)
        {
            return;
        }

        PlayerWeaponInventoryCtrl inventory = combat.GetComponent<PlayerWeaponInventoryCtrl>();
        MatchReplayEvent replayEvent = new MatchReplayEvent
        {
            Type = MatchReplayEventType.Projectile,
            Time = _currentMatchTime,
            AttackerSlot = slot,
            WeaponResourceId = inventory ? inventory.CurrentWeaponResourceId : string.Empty,
            Origin = shotRay.origin,
            Direction = shotRay.direction,
            ProjectileSpeed = Mathf.Max(0.01f, weapon.Damage.ProjectileSpeed),
            ProjectileTravelDistance = Mathf.Max(0f, weapon.Damage.MaximumHitRange)
        };
        _eventBuffer.Add(replayEvent);
        if (_candidatePeak != null && _currentMatchTime >= _candidateStart &&
            _currentMatchTime <= _candidateEnd)
        {
            _candidateEvents.Add(replayEvent);
        }

        void ReceiveFlightFinished(WeaponProjectileCtrl finished, Vector3 endPoint)
        {
            float travelled = Vector3.Dot(endPoint - shotRay.origin, shotRay.direction);
            replayEvent.ProjectileTravelDistance = Mathf.Clamp(
                travelled, 0f, replayEvent.ProjectileTravelDistance);
            finished.FlightFinished -= ReceiveFlightFinished;
            _projectileFinishHandlers.Remove(finished);
        }

        projectile.FlightFinished += ReceiveFlightFinished;
        _projectileFinishHandlers.Add(projectile, ReceiveFlightFinished);
    }

    private void RecordShot(int slot, WeaponCombatCtrl combat)
    {
        if (!_config.Enabled || !combat) return;
        PlayerWeaponInventoryCtrl inventory = combat.GetComponent<PlayerWeaponInventoryCtrl>();
        PlayerWeaponViewCtrl view = combat.GetComponent<PlayerWeaponViewCtrl>();
        Transform muzzle = view ? view.MuzzlePoint : null;
        MatchReplayEvent replayEvent = new MatchReplayEvent
        {
            Type = MatchReplayEventType.Shot,
            Time = _currentMatchTime,
            AttackerSlot = slot,
            WeaponResourceId = inventory ? inventory.CurrentWeaponResourceId : string.Empty,
            Origin = muzzle ? muzzle.position : combat.transform.position + Vector3.up * 1.5f,
            Direction = muzzle ? muzzle.forward : combat.transform.forward
        };
        _eventBuffer.Add(replayEvent);
        if (_candidatePeak != null && _currentMatchTime >= _candidateStart &&
            _currentMatchTime <= _candidateEnd)
        {
            _candidateEvents.Add(replayEvent);
        }
    }

    private static int[] CaptureLayerHashes(Animator animator)
    {
        if (!animator) return Array.Empty<int>();
        int[] values = new int[animator.layerCount];
        for (int i = 0; i < values.Length; i++)
            values[i] = animator.GetCurrentAnimatorStateInfo(i).fullPathHash;
        return values;
    }

    private static string ResolveDamageWeaponResourceId(
        MatchParticipant attacker,
        string sourceId)
    {
        if (attacker == null || !attacker.Info) return string.Empty;
        if (!string.IsNullOrWhiteSpace(sourceId) &&
            sourceId.IndexOf("melee", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "weapon.melee-fist.data";
        }
        PlayerWeaponInventoryCtrl inventory =
            attacker.Info.GetComponent<PlayerWeaponInventoryCtrl>();
        return inventory ? inventory.CurrentWeaponResourceId : string.Empty;
    }

    private static void CaptureWeaponPoses(
        PlayerCharacterModelCtrl models,
        PlayerWeaponViewCtrl weaponView,
        Camera viewCamera,
        MatchReplayActorFrame frame)
    {
        if (!weaponView || frame == null) return;
        GameObject firstPersonWeapon = weaponView.FirstPersonWeapon;
        Transform firstPersonRoot = models ? models.FirstPersonVisualRoot : null;
        if (firstPersonRoot && viewCamera)
        {
            frame.HasFirstPersonRootCameraPose = true;
            frame.FirstPersonRootCameraLocalPosition =
                viewCamera.transform.InverseTransformPoint(firstPersonRoot.position);
            frame.FirstPersonRootCameraLocalRotation =
                Quaternion.Inverse(viewCamera.transform.rotation) * firstPersonRoot.rotation;
            frame.FirstPersonRootCameraLocalScale = DivideLossyScale(
                firstPersonRoot.lossyScale,
                viewCamera.transform.lossyScale);
        }
        if (firstPersonWeapon && viewCamera)
        {
            frame.HasFirstPersonWeaponCameraPose = true;
            frame.FirstPersonWeaponCameraLocalPosition =
                viewCamera.transform.InverseTransformPoint(firstPersonWeapon.transform.position);
            frame.FirstPersonWeaponCameraLocalRotation =
                Quaternion.Inverse(viewCamera.transform.rotation) *
                firstPersonWeapon.transform.rotation;
            frame.FirstPersonWeaponCameraLocalScale = DivideLossyScale(
                firstPersonWeapon.transform.lossyScale,
                viewCamera.transform.lossyScale);
        }
        PlayerAnimationView firstPersonView = firstPersonRoot
            ? firstPersonRoot.GetComponent<PlayerAnimationView>() : null;
        Transform firstPersonWeaponRoot = firstPersonView ? firstPersonView.WeaponRoot : null;
        PlayerKinemationViewCtrl kinemation = models
            ? models.GetComponent<PlayerKinemationViewCtrl>()
            : null;
        if (kinemation && kinemation.TryGetPresentationPose(
            out PlayerFirstPersonPresentationPose presentationPose))
        {
            frame.HasFirstPersonWeaponMountPose = true;
            frame.HasFirstPersonAnimatorPose = true;
            frame.FirstPersonAnimatorLocalPosition = presentationPose.AnimatorLocalPosition;
            frame.FirstPersonAnimatorLocalRotation = presentationPose.AnimatorLocalRotation;
            frame.FirstPersonAnimatorLocalScale = presentationPose.AnimatorLocalScale;
            frame.FirstPersonWeaponMountLocalPosition = presentationPose.WeaponRootLocalPosition;
            frame.FirstPersonWeaponMountLocalRotation = presentationPose.WeaponRootLocalRotation;
            frame.FirstPersonWeaponMountLocalScale = presentationPose.WeaponRootLocalScale;
            frame.FirstPersonWeaponHandLocalPosition = presentationPose.WeaponBoneLocalPosition;
            frame.FirstPersonWeaponHandLocalRotation = presentationPose.WeaponBoneLocalRotation;
            frame.FirstPersonWeaponHandLocalScale = presentationPose.WeaponBoneLocalScale;
            frame.FirstPersonWeaponIkRootLocalPosition = presentationPose.WeaponParentLocalPosition;
            frame.FirstPersonWeaponIkRootLocalRotation = presentationPose.WeaponParentLocalRotation;
            frame.FirstPersonWeaponIkRootLocalScale = presentationPose.WeaponParentLocalScale;
            frame.HasFirstPersonWeaponPose = true;
            frame.FirstPersonWeaponLocalPosition = presentationPose.WeaponModelLocalPosition;
            frame.FirstPersonWeaponLocalRotation = presentationPose.WeaponModelLocalRotation;
            frame.FirstPersonWeaponLocalScale = presentationPose.WeaponModelLocalScale;
            frame.FirstPersonProceduralBonePaths = CloneArray(
                presentationPose.ProceduralBonePaths);
            frame.FirstPersonProceduralBoneLocalPositions = CloneArray(
                presentationPose.ProceduralBoneLocalPositions);
            frame.FirstPersonProceduralBoneLocalRotations = CloneArray(
                presentationPose.ProceduralBoneLocalRotations);
            frame.FirstPersonProceduralBoneLocalScales = CloneArray(
                presentationPose.ProceduralBoneLocalScales);
        }
        else if (firstPersonWeaponRoot)
        {
            frame.HasFirstPersonWeaponMountPose = true;
            frame.FirstPersonWeaponMountLocalPosition = firstPersonWeaponRoot.localPosition;
            frame.FirstPersonWeaponMountLocalRotation = firstPersonWeaponRoot.localRotation;
            frame.FirstPersonWeaponMountLocalScale = firstPersonWeaponRoot.localScale;
            Transform hand = firstPersonWeaponRoot.parent;
            if (hand)
            {
                frame.FirstPersonWeaponHandLocalPosition = hand.localPosition;
                frame.FirstPersonWeaponHandLocalRotation = hand.localRotation;
                frame.FirstPersonWeaponHandLocalScale = hand.localScale;
                Transform ikRoot = hand.parent;
                if (ikRoot)
                {
                    frame.FirstPersonWeaponIkRootLocalPosition = ikRoot.localPosition;
                    frame.FirstPersonWeaponIkRootLocalRotation = ikRoot.localRotation;
                    frame.FirstPersonWeaponIkRootLocalScale = ikRoot.localScale;
                }
            }
        }
        if (!frame.HasFirstPersonWeaponPose && firstPersonWeapon && firstPersonWeaponRoot &&
            firstPersonWeapon.transform.IsChildOf(firstPersonWeaponRoot))
        {
            frame.HasFirstPersonWeaponPose = true;
            frame.FirstPersonWeaponLocalPosition =
                firstPersonWeaponRoot.InverseTransformPoint(firstPersonWeapon.transform.position);
            frame.FirstPersonWeaponLocalRotation =
                Quaternion.Inverse(firstPersonWeaponRoot.rotation) * firstPersonWeapon.transform.rotation;
            frame.FirstPersonWeaponLocalScale = DivideLossyScale(
                firstPersonWeapon.transform.lossyScale,
                firstPersonWeaponRoot.lossyScale);
        }

        GameObject thirdPersonWeapon = weaponView.ThirdPersonWeapon;
        Animator bodyAnimator = models ? models.CurrentBodyAnimator : null;
        Transform rightHand = bodyAnimator && bodyAnimator.isHuman
            ? bodyAnimator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (thirdPersonWeapon && rightHand)
        {
            frame.HasThirdPersonWeaponPose = true;
            frame.ThirdPersonWeaponHandLocalPosition =
                rightHand.InverseTransformPoint(thirdPersonWeapon.transform.position);
            frame.ThirdPersonWeaponHandLocalRotation =
                Quaternion.Inverse(rightHand.rotation) * thirdPersonWeapon.transform.rotation;
            frame.ThirdPersonWeaponHandLocalScale = DivideLossyScale(
                thirdPersonWeapon.transform.lossyScale,
                rightHand.lossyScale);
        }
    }

    private static T[] CloneArray<T>(T[] source)
    {
        if (source == null || source.Length == 0) return Array.Empty<T>();
        T[] copy = new T[source.Length];
        Array.Copy(source, copy, source.Length);
        return copy;
    }

    private static void CaptureBodyRootPose(
        Transform actorRoot,
        Animator bodyAnimator,
        MatchReplayActorFrame frame)
    {
        if (!actorRoot || !bodyAnimator || frame == null) return;
        Transform bodyRoot = bodyAnimator.transform;
        frame.HasBodyRootPose = true;
        frame.BodyRootLocalPosition = actorRoot.InverseTransformPoint(bodyRoot.position);
        frame.BodyRootLocalRotation = Quaternion.Inverse(actorRoot.rotation) * bodyRoot.rotation;
        frame.BodyRootLocalScale = DivideLossyScale(
            bodyRoot.lossyScale,
            actorRoot.lossyScale);
    }

    private static Vector3 DivideLossyScale(Vector3 child, Vector3 parent)
    {
        return new Vector3(
            child.x / Mathf.Max(0.0001f, Mathf.Abs(parent.x)),
            child.y / Mathf.Max(0.0001f, Mathf.Abs(parent.y)),
            child.z / Mathf.Max(0.0001f, Mathf.Abs(parent.z)));
    }

    private static float[] CaptureLayerTimes(Animator animator)
    {
        if (!animator) return Array.Empty<float>();
        float[] values = new float[animator.layerCount];
        for (int i = 0; i < values.Length; i++)
            values[i] = animator.GetCurrentAnimatorStateInfo(i).normalizedTime;
        return values;
    }

    private static int GetStateHash(Animator animator)
    {
        return animator && animator.layerCount > 0
            ? animator.GetCurrentAnimatorStateInfo(0).fullPathHash : 0;
    }

    private static float GetStateTime(Animator animator)
    {
        return animator && animator.layerCount > 0
            ? animator.GetCurrentAnimatorStateInfo(0).normalizedTime : 0f;
    }

    private void TrimBuffer(double currentTime)
    {
        double keepAfter = currentTime - Math.Max(
            _config.MaximumClipDuration,
            _config.PreRollDuration + 1f);
        while (_frameBuffer.Count > 0 && _frameBuffer[0].Time < keepAfter)
        {
            _frameBuffer.RemoveAt(0);
        }
        while (_eventBuffer.Count > 0 && _eventBuffer[0].Time < keepAfter)
        {
            _eventBuffer.RemoveAt(0);
        }
    }

    private static void CopyRange<T>(
        List<T> source,
        List<T> destination,
        double start,
        double end) where T : class
    {
        for (int i = 0; i < source.Count; i++)
        {
            double time = source[i] is MatchReplayFrame frame
                ? frame.Time
                : ((MatchReplayEvent)(object)source[i]).Time;
            if (time >= start && time <= end)
            {
                destination.Add(source[i]);
            }
        }
    }
}
