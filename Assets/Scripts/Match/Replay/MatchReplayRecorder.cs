using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class MatchReplayRecorder
{
    private readonly MatchHighlightConfig _config;
    private readonly MatchReplayInstructionStream _instructions = new MatchReplayInstructionStream();
    private readonly List<MatchReplayBootstrap> _bootstraps = new List<MatchReplayBootstrap>();
    private GameplaySimulationContext _simulation;
    private MatchManager _manager;
    private MatchHighlightPeak _candidatePeak;
    private double _roundStartedAt;
    private double _lastTime;
    private long _sequence;
    private int _firstFrame;
    private bool _recording;
    private GameplaySimulationPhysicsDriver _physicsDriver;

    public MatchReplayRecorder(MatchHighlightConfig config)
    {
        _config = config ?? new MatchHighlightConfig(null);
    }

    public void Tick(double matchTime, IReadOnlyList<MatchParticipant> roster, MatchManager manager)
    {
        _lastTime = matchTime;
        _manager = manager;
    }

    public void BeginRound(MatchManager manager)
    {
        if (!_config.Enabled || !manager || manager.Config == null ||
            !manager.Config.Mode || manager.Roster.Count == 0)
        {
            return;
        }

        StopSubscriptions();
        _manager = manager;
        _lastTime = manager.MatchTimelineTime;
        _roundStartedAt = _lastTime;
        if (_bootstraps.Count == 0)
        {
            _firstFrame = Time.frameCount;
        }
        PlayerInfo firstActor = null;
        for (int i = 0; i < manager.Roster.Count; i++)
        {
            MatchParticipant participant = manager.Roster[i];
            if (participant != null && participant.Info && participant.Health)
            {
                firstActor = participant.Info;
                break;
            }
        }
        if (!firstActor)
        {
            return;
        }
        Scene scene = firstActor.gameObject.scene;
        uint seed = unchecked((uint)(manager.RoundIndex + 1) * 2654435761u);
        _simulation = new GameplaySimulationContext(scene, false, seed);
        _simulation.Mode = manager.Config.Mode.Kind;
        _simulation.IsPlayable = manager.State == MatchState.InRound;
        GameplaySimulation.Register(_simulation);
        _simulation.RegisterObject(GameplayMatchLifecycle.SimulationObjectId,
            manager.SimulationLifecycle.gameObject);
        if (!_physicsDriver)
        {
            GameObject driver = new GameObject("对局模拟物理时钟");
            SceneManager.MoveGameObjectToScene(driver, scene);
            _physicsDriver = driver.AddComponent<GameplaySimulationPhysicsDriver>();
        }
        _simulation.RegisterObject("service.physics", _physicsDriver.gameObject);
        GameplayMatchLifecycleState lifecycle = manager.CaptureLifecycleState();
        manager.SimulationLifecycle.RestoreState(lifecycle);
        MatchReplayBootstrap bootstrap = new MatchReplayBootstrap
        {
            Stamp = CreateTimestamp(),
            Clock = CaptureClock(),
            SceneName = scene.name,
            Mode = manager.Config.Mode.Kind,
            RandomState = seed,
            PresentationRandomState = _simulation.PresentationRandomState,
            MatchState = manager.State,
            FriendlyScore = lifecycle.FriendlyScore,
            HostileScore = lifecycle.HostileScore,
            FriendlyTeam = manager.LocalTeam,
            CompletedRoundCount = manager.CompletedRoundCount,
            TotalRoundCount = manager.TotalRoundCount,
            RoundTimeRemaining = manager.RoundTimeRemaining,
            RuleTimeRemaining = lifecycle.RuleTimeRemaining,
            HasTimeLimit = lifecycle.HasTimeLimit
        };
        for (int i = 0; i < manager.Roster.Count; i++)
        {
            MatchParticipant participant = manager.Roster[i];
            if (participant == null || !participant.Info || !participant.Health)
            {
                continue;
            }
            _simulation.RegisterActor(participant.Slot, participant.Info.gameObject, participant.Team);
            bootstrap.Actors.Add(CaptureActor(participant));
        }
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            CaptureWorld(roots[i].transform, bootstrap);
        }
        bootstrap.Bomb = MatchReplayBombBootstrap.Capture(manager.BombRuntime, _simulation);
        bootstrap.SpawnSequences = _simulation.CaptureSpawnSequences();
        _bootstraps.Add(bootstrap);
        _instructions.AddBootstrap(bootstrap.Stamp, _bootstraps.Count - 1, CaptureClock());
        _simulation.StepRecorded += HandleStep;
        _simulation.OperationRecorded += HandleOperation;
        _simulation.AsyncContinuationRecorded += HandleAsyncContinuation;
        _recording = true;
    }

    public void SelectPeak(MatchHighlightPeak peak)
    {
        if (_config.Enabled && peak != null)
        {
            _candidatePeak = peak;
        }
    }

    public void SuspendRound()
    {
        _recording = false;
        StopSubscriptions();
    }

    public void RecordLifecycle(GameplayMatchLifecycleState state)
    {
        if (!_recording || !_manager || state == null)
        {
            return;
        }
        _instructions.AddLifecycle(CreateTimestamp(), state, CaptureClock());
    }

    public MatchReplayClip BuildClip(MatchConfig matchConfig, IReadOnlyList<MatchParticipant> roster)
    {
        MatchReplayClip clip = CreateClip(matchConfig, roster);
        if (clip == null)
        {
            return null;
        }
        _recording = false;
        if (_physicsDriver)
        {
            UnityEngine.Object.Destroy(_physicsDriver.gameObject);
            _physicsDriver = null;
        }
        return clip;
    }

    public MatchReplayClip CreatePreviewClip(MatchConfig matchConfig, IReadOnlyList<MatchParticipant> roster)
    {
        if (_candidatePeak == null || _lastTime < _candidatePeak.PeakTime + _config.PostRollDuration)
        {
            return null;
        }
        return CreateClip(matchConfig, roster);
    }

    private MatchReplayClip CreateClip(MatchConfig matchConfig, IReadOnlyList<MatchParticipant> roster)
    {
        if (!_config.Enabled || _candidatePeak == null || _bootstraps.Count == 0 ||
            _instructions.Count < 2)
        {
            return null;
        }
        double start = Math.Max(0d, Math.Min(
            _candidatePeak.PeakTime - _config.PreRollDuration,
            _candidatePeak.FirstEventTime));
        double end = Math.Min(_lastTime, _candidatePeak.PeakTime + _config.PostRollDuration);
        start = Math.Max(start, end - _config.MaximumClipDuration);
        MatchReplayBootstrap origin = _bootstraps[0];
        for (int i = 0; i < _bootstraps.Count; i++)
        {
            if (_bootstraps[i].Stamp.MatchTime <= _candidatePeak.PeakTime)
            {
                origin = _bootstraps[i];
            }
        }
        start = Math.Max(start, origin.Stamp.MatchTime);
        if (end <= start)
        {
            return null;
        }
        MatchReplayClip clip = new MatchReplayClip
        {
            ModeId = matchConfig != null && matchConfig.Mode ? matchConfig.Mode.ModeId : string.Empty,
            MapId = matchConfig != null && matchConfig.Map ? matchConfig.Map.MapId : string.Empty,
            HighlightSlot = _candidatePeak.ActorSlot,
            HighlightOwnerSlot = _candidatePeak.ParticipantSlot,
            HighlightPlayerName = _candidatePeak.PlayerName,
            StartTime = start,
            PeakTime = _candidatePeak.PeakTime,
            EndTime = end,
            Bootstraps = new List<MatchReplayBootstrap>(_bootstraps),
            Instructions = _instructions.CreateSnapshot()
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
        StopSubscriptions();
        if (_physicsDriver)
        {
            UnityEngine.Object.Destroy(_physicsDriver.gameObject);
            _physicsDriver = null;
        }
        _instructions.Clear();
        _bootstraps.Clear();
        _candidatePeak = null;
        _manager = null;
        _sequence = 0;
        _recording = false;
    }

    private void StopSubscriptions()
    {
        if (_simulation == null)
        {
            return;
        }
        _simulation.StepRecorded -= HandleStep;
        _simulation.OperationRecorded -= HandleOperation;
        _simulation.AsyncContinuationRecorded -= HandleAsyncContinuation;
        GameplaySimulation.Unregister(_simulation);
        _simulation = null;
    }

    private void HandleStep(GameplaySimulationStep step)
    {
        if (!_recording || !_manager || _manager.State == MatchState.MatchOver)
        {
            return;
        }
        _instructions.AddStep(CreateTimestamp(), step);
    }

    private void HandleOperation(GameObject source, GameplayOperation operation)
    {
        if (!_recording || !_manager || !source || _manager.State == MatchState.MatchOver)
        {
            return;
        }
        PlayerInfo info = source.GetComponentInParent<PlayerInfo>();
        MatchParticipant participant = info ? _manager.GetParticipant(info) : null;
        if (participant == null)
        {
            return;
        }
        _instructions.AddOperation(CreateTimestamp(), participant.Slot, operation, CaptureClock());
    }

    private void HandleAsyncContinuation(string id)
    {
        if (!_recording || !_manager || _manager.State == MatchState.MatchOver)
        {
            return;
        }
        _instructions.AddContinuation(CreateTimestamp(), id, CaptureClock());
    }

    private MatchReplayTimestamp CreateTimestamp()
    {
        double time = _manager ? _manager.MatchTimelineTime : _lastTime;
        return new MatchReplayTimestamp
        {
            MatchTime = time,
            RoundIndex = _manager ? _manager.RoundIndex : 0,
            RoundTime = Math.Max(0d, time - _roundStartedAt),
            Tick = Time.frameCount - _firstFrame,
            Sequence = _sequence++
        };
    }

    private static GameplaySimulationStep CaptureClock()
    {
        return new GameplaySimulationStep
        {
            FrameCount = Time.frameCount,
            DeltaTime = Time.deltaTime,
            UnscaledDeltaTime = Time.unscaledDeltaTime,
            TimeScale = Time.timeScale,
            Time = Time.timeAsDouble,
            UnscaledTime = Time.unscaledTimeAsDouble
        };
    }

    private static MatchReplayActorBootstrap CaptureActor(MatchParticipant participant)
    {
        GameObject actor = participant.Info.gameObject;
        actor.TryGetComponent(out PlayerCharacterModelCtrl model);
        actor.TryGetComponent(out PlayerWeaponInventoryCtrl inventory);
        actor.TryGetComponent(out WeaponCombatCtrl combat);
        actor.TryGetComponent(out PlayerArmorCtrl armor);
        actor.TryGetComponent(out PlayerSpawnProtectionCtrl protection);
        actor.TryGetComponent(out CombatVoiceCtrl voice);
        actor.TryGetComponent(out PlayerMoveCtrl move);
        actor.TryGetComponent(out PlayerAimCtrl aim);
        actor.TryGetComponent(out WeaponActionCtrl action);
        actor.TryGetComponent(out PlayerAnimationCtrl animation);
        actor.TryGetComponent(out PlayerKinemationViewCtrl kinemation);
        actor.TryGetComponent(out WeaponAccessoryCtrl accessories);
        actor.TryGetComponent(out PlayerGloveSkinCtrl gloves);
        FirstPersonCameraCtrl camera = actor.GetComponentInChildren<FirstPersonCameraCtrl>(true);
        return new MatchReplayActorBootstrap
        {
            Slot = participant.Slot,
            Team = participant.Team,
            Score = participant.Score,
            Kills = participant.Kills,
            PrefabResourceId = participant.IsAI ? "character.ai_player.prefab" : "character.player.prefab",
            PlayerName = participant.Info.PlayerName,
            ModelId = model ? model.CurrentModelId : participant.ConfiguredModelId,
            Accessories = accessories ? accessories.CaptureEquipment() : new AccountAccessoryData(),
            GloveSkinResourceId = gloves ? gloves.SkinResourceId : GloveSkinDefinitionSO.DefaultResourceId,
            Position = actor.transform.position,
            Rotation = actor.transform.rotation,
            CameraRotation = camera ? camera.transform.rotation : actor.transform.rotation,
            Camera = camera ? camera.CaptureSimulationState() : null,
            CameraMotion = camera && camera.TryGetComponent(out FirstPersonCameraMotionCtrl cameraMotion)
                ? cameraMotion.CaptureSimulationState() : null,
            PrimaryWeaponResourceId = inventory ? inventory.GetWeaponResourceId(0) : string.Empty,
            SidearmWeaponResourceId = inventory ? inventory.GetWeaponResourceId(1) : string.Empty,
            CurrentWeaponIndex = inventory ? inventory.CurrentWeaponIndex : 0,
            Health = participant.Health.CurrentHealth,
            MaxHealth = participant.Health.MaxHealth,
            HealthState = participant.Health.CaptureSimulationState(),
            Armor = armor ? armor.Armor : 0f,
            HasHelmet = armor && armor.HasHelmet,
            MagazineAmmo = combat ? combat.MagazineAmmo : 0,
            ReserveAmmo = combat ? combat.ReserveAmmo : 0,
            IsAlive = !participant.Health.IsDead,
            IsThirdPerson = camera && camera.IsThirdPerson,
            MovementLocked = move && move.IsExternallyLocked,
            InitialInputs = PlayerOperationRouter.GetOrAdd(actor).CaptureInitialInputs().ToArray(),
            Move = move ? move.CaptureSimulationState() : null,
            Aim = aim ? aim.CaptureSimulationState() : null,
            Combat = combat ? combat.CaptureSimulationState() : null,
            Action = action ? action.CaptureSimulationState() : null,
            Animation = animation ? animation.CaptureSimulationState() : null,
            Kinemation = kinemation ? kinemation.CaptureSimulationState() : null,
            Protection = protection ? protection.CaptureSimulationState() : null,
            Voice = voice ? voice.CaptureSimulationState() : null
        };
    }

    private void CaptureWorld(Transform target, MatchReplayBootstrap bootstrap)
    {
        if (GameplaySimulation.IsExcludedWorldObject(target.gameObject))
        {
            return;
        }
        bootstrap.WorldObjects.Add(new MatchReplayWorldBootstrap
        {
            ObjectId = _simulation.GetObjectId(target.gameObject),
            SourcePath = MatchReplayWorldPath.Create(target),
            LocalPosition = target.localPosition,
            LocalRotation = target.localRotation,
            LocalScale = target.localScale,
            ActiveSelf = target.gameObject.activeSelf
        });
        DoorRotationInteraction door = target.GetComponent<DoorRotationInteraction>();
        if (door)
        {
            bootstrap.WorldObjects[bootstrap.WorldObjects.Count - 1].HasDoor = true;
            bootstrap.WorldObjects[bootstrap.WorldObjects.Count - 1].Door = door.CaptureSimulationState();
        }
        MatchReplayWorldBootstrap state = bootstrap.WorldObjects[bootstrap.WorldObjects.Count - 1];
        CharacterHealth health = target.GetComponent<CharacterHealth>();
        if (health)
        {
            state.HasHealth = true;
            state.HealthState = health.CaptureSimulationState();
            state.Health = health.CurrentHealth;
            state.MaxHealth = health.MaxHealth;
            state.IsAlive = !health.IsDead;
        }
        RangeTargetCtrl rangeTarget = target.GetComponent<RangeTargetCtrl>();
        if (rangeTarget)
        {
            state.HasRangeTarget = true;
            state.RangeTarget = rangeTarget.CaptureSimulationState(_simulation);
        }
        for (int i = 0; i < target.childCount; i++)
        {
            CaptureWorld(target.GetChild(i), bootstrap);
        }
    }
}
