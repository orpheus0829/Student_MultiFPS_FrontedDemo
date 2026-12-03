using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[DisallowMultipleComponent]
public sealed class MatchPostGameStage : MonoBehaviour
{
    private const string RifleIdleState = "Rifle_Idle_GunDown";
    private const string Kar98kResourceId = "weapon.kar98k.data";
    private const string ReplayMeleeWeaponId = "weapon.melee-fist.data";
    private const string ReplayMeleeBladeId = "weapon.melee-fist.blade";

    [Header("胜利队伍展示")]
    [SerializeField, InspectorName("胜利展示根节点")] private GameObject _victoryRoot;
    [SerializeField, InspectorName("胜利展示镜头")] private Camera _victoryCamera;
    [SerializeField, InspectorName("胜利展示运镜 Rig")] private TimelineCamRig _victoryCameraRig;
    [SerializeField, InspectorName("胜利展示 Timeline")] private PlayableDirector _victoryDirector;
    [SerializeField, InspectorName("五人弧形站位")] private Transform[] _victorySlots = Array.Empty<Transform>();
    [SerializeField, InspectorName("胜利展示角色根节点")] private Transform _victoryActorRoot;

    [Header("全场最佳登场")]
    [SerializeField, InspectorName("最佳登场根节点")] private GameObject _highlightIntroRoot;
    [SerializeField, InspectorName("最佳登场镜头")] private Camera _highlightIntroCamera;
    [SerializeField, InspectorName("最佳登场运镜 Rig")] private TimelineCamRig _highlightIntroCameraRig;
    [SerializeField, InspectorName("最佳登场 Timeline")] private PlayableDirector _highlightIntroDirector;
    [SerializeField, InspectorName("最佳角色站位")] private Transform _highlightHeroAnchor;
    [SerializeField, InspectorName("最佳登场角色根节点")] private Transform _highlightActorRoot;
    [SerializeField, InspectorName("角色个人 Pose 目录")] private CharacterPostGamePoseCatalogSO _poseCatalog;

    [Header("历史回放")]
    [SerializeField, InspectorName("历史回放根节点")] private GameObject _replayRoot;
    [SerializeField, InspectorName("回放镜头")] private Camera _replayCamera;
    [SerializeField, InspectorName("回放枪声音源")] private AudioSource _replayShotAudioSource;
    [SerializeField, InspectorName("回放角色根节点")] private Transform _replayActorRoot;
    [SerializeField, InspectorName("回放C4表现")] private MatchReplayBombView _replayBombView;
    [SerializeField, InspectorName("最终结算清屏相机")] private Camera _resultCamera;
    [SerializeField, InspectorName("赛后资源预热缓存")] private Transform _prewarmRoot;

    [Header("正式 UI 层级")]
    [SerializeField, InspectorName("赛后 UI")] private MatchPostGameUI _ui;
    [SerializeField, ResourceId(typeof(GameObject)), InspectorName("玩家名牌资源 ID")]
    private string _nameplateResourceId = "ui.match.post_game.nameplate";
    [SerializeField, ResourceId(typeof(UnityEngine.Object)), InspectorName("大厅场景资源 ID")]
    private string _lobbySceneResourceId = "scene.lobby";
    [SerializeField, ResourceId(typeof(MatchReplayPortraitCatalogSO)), InspectorName("回放头像目录资源 ID")]
    private string _replayPortraitCatalogResourceId = "ui.match.replay.portrait_catalog";

    [Header("阶段时长")]
    [SerializeField, Range(0.01f, 1f), InspectorName("终局慢动作倍率")] private float _endSlowMotionScale = 0.12f;
    [SerializeField, Min(0f), InspectorName("胜败字幕前慢动作时长")] private float _endSlowMotionLead = 1f;
    [SerializeField, Min(0.01f), InspectorName("胜败字幕入场时长")] private float _endTitleEnterDuration = 0.22f;
    [SerializeField, Min(0.01f), InspectorName("胜败字幕缓移时长")] private float _endTitleDriftDuration = 2f;
    [SerializeField, Min(0.01f), InspectorName("胜败字幕退场时长")] private float _endTitleExitDuration = 0.18f;
    [SerializeField, Min(0.01f), InspectorName("快速黑屏时间")] private float _fastFadeDuration = 0.2f;
    [SerializeField, Min(0.01f), InspectorName("快速睁眼时间")] private float _fastRevealDuration = 0.3f;

    private readonly List<GameObject> _spawnedVisuals = new List<GameObject>();
    private ResourceScope _visualResources;
    private ResourceScope _prewarmResources;
    private bool _stopping;
    private readonly Dictionary<int, GameObject> _replayVisuals =
        new Dictionary<int, GameObject>();
    private readonly Dictionary<int, Transform> _replayTrajectoryRoots =
        new Dictionary<int, Transform>();
    private readonly Dictionary<int, Animator> _replayBodyAnimators =
        new Dictionary<int, Animator>();
    private readonly Dictionary<int, PlayerAnimationView> _replayAnimationViews =
        new Dictionary<int, PlayerAnimationView>();
    private readonly Dictionary<int, ReplayUpperBodyBones> _replayUpperBodyBones =
        new Dictionary<int, ReplayUpperBodyBones>();
    private readonly Dictionary<int, float> _pendingReplayUpperBodyPitch =
        new Dictionary<int, float>();
    private readonly Dictionary<string, ReplayFirstPersonWeaponVisual>
        _replayFirstPersonWeapons =
            new Dictionary<string, ReplayFirstPersonWeaponVisual>(StringComparer.Ordinal);
    private readonly Dictionary<int, GameObject> _replayThirdPersonWeapons =
        new Dictionary<int, GameObject>();
    private readonly Dictionary<int, ReplayMeleeVisual> _replayMeleeVisuals =
        new Dictionary<int, ReplayMeleeVisual>();
    private readonly Dictionary<string, ReplayShotAudio> _replayShotAudio =
        new Dictionary<string, ReplayShotAudio>(StringComparer.Ordinal);
    private readonly Dictionary<string, ReplayShotVisual> _replayShotVisuals =
        new Dictionary<string, ReplayShotVisual>(StringComparer.Ordinal);
    private readonly Dictionary<string, GameObject> _replayTracerPrefabs =
        new Dictionary<string, GameObject>(StringComparer.Ordinal);
    private readonly HashSet<int> _replayDeadSlots = new HashSet<int>();
    private readonly List<GameObject> _victoryPresentationActors = new List<GameObject>();
    private readonly Dictionary<string, GameObject> _prewarmedInstances =
        new Dictionary<string, GameObject>(StringComparer.Ordinal);
    private MatchManager _match;
    private Coroutine _sequence;
    private bool _slowMotionActive;
    private float _previousTimeScale;
    private float _previousFixedDeltaTime;
    private bool _returning;
    private GameplayModalSession _resultModal;
    private MatchHudPresentationGate _hudGate;
    private ScoreboardUI _scoreboard;
    private GameObject _replayFirstPersonRig;
    private PlayerCombatHudUI _replayCombatHud;
    private PlayerCrosshairUI _replayCrosshair;
    private CombatFeedbackCtrl _replayCombatFeedback;
    private PlayerAliveCountUI _replayAliveCount;
    private CombatVoiceSubtitleUI _replaySubtitle;
    private SignalViewUI _replaySignals;
    private GameplayChatUI _replayChat;
    private Animator _replayFirstPersonAnimator;
    private Animator _replayFirstPersonWeaponAnimator;
    private Transform _replayFirstPersonWeaponMount;
    private Transform _replayFirstPersonWeaponHand;
    private Transform _replayFirstPersonWeaponIkRoot;
    private Transform _replayFirstPersonWeaponModel;
    private bool _replayFirstPersonWeaponUsesCameraPose;
    private Pdw90ScopeView _replayScopeView;
    private string _activeReplayFirstPersonWeaponId = string.Empty;
    private WeaponDefinitionSO _replayMeleeWeapon;
    private bool _replayHighlightMeleeActive;
    private Transform _replayFirstPersonAnimatorTransform;
    private PlayerAnimationView _replayFirstPersonView;
    private Transform[] _replayFirstPersonProceduralBones = Array.Empty<Transform>();
    private MatchReplayActorFrame _pendingFirstPersonBoneFrame;
    private MatchReplayActorFrame _pendingFirstPersonBoneNextFrame;
    private float _pendingFirstPersonBoneBlend;
    private int _replayHighlightSlot = -1;
    private string _prewarmSignature = string.Empty;
    private Coroutine _prewarmRoutine;
    private RoomTeammateStatusUI _teammateStatus;
    private bool _teammateStatusWasEnabled;
    private readonly List<CameraState> _cameraStates = new List<CameraState>();
    private readonly PlayerPresentationVisibilityScope _liveVisibility =
        new PlayerPresentationVisibilityScope();
    private bool _postMatchPresentationActive;
    private int _visualGeneration;

    private sealed class CameraState
    {
        public Camera Camera;
        public bool CameraEnabled;
        public AudioListener Listener;
        public bool ListenerEnabled;
    }

    private sealed class ReplayUpperBodyBones
    {
        public Transform AnimatorRoot;
        public Transform Spine;
        public Transform Chest;
        public Transform UpperChest;
    }

    private sealed class ReplayFirstPersonWeaponVisual
    {
        public Transform Model;
        public Animator WeaponAnimator;
        public RuntimeAnimatorController CharacterController;
        public Pdw90ScopeView ScopeView;
    }

    private sealed class ReplayMeleeVisual
    {
        public GameObject FirstPersonBlade;
        public GameObject ThirdPersonBlade;
        public bool WasActive;
    }

    private sealed class ReplayShotAudio
    {
        public readonly List<AudioClip> Clips = new List<AudioClip>();
        public Vector2 PitchRange;
        public Vector2 VolumeRange;
    }

    private sealed class ReplayShotVisual
    {
        public string MuzzleFlashResourceId;
        public string MuzzleSmokeResourceId;
        public GameObject TracerPrefab;
        public float ProjectileSpeed;
        public float MaximumDistance;
    }

    private void OnEnable()
    {
        _stopping = false;
        _visualResources = new ResourceScope(ResourceMgr.instance);
        BindMatch();
        ConfigurePresentationCameraCulling(_victoryCamera);
        ConfigurePresentationCameraCulling(_highlightIntroCamera);
        BindCameraTrackRuntime(_victoryDirector, _victoryCameraRig);
        BindCameraTrackRuntime(_highlightIntroDirector, _highlightIntroCameraRig);
        SetStageVisible(false, false, false);
        if (_ui && _ui.ReturnButton)
        {
            _ui.ReturnButton.onClick.AddListener(ReturnToLobby);
        }
    }

    private void OnDisable()
    {
        _stopping = true;
        StopAllCoroutines();
        _sequence = null;
        _prewarmRoutine = null;
        _prewarmSignature = string.Empty;
        _returning = false;
        if (_victoryDirector) _victoryDirector.Stop();
        if (_highlightIntroDirector) _highlightIntroDirector.Stop();
        _resultModal?.Release();
        _resultModal = null;
        EndSlowMotion();
        if (_match) _match.SetPostMatchTransitionMovement(false);
        _ui?.SetMatchEndVisible(false);
        if (_replayBombView) _replayBombView.Hide();
        if (_match)
        {
            _match.MatchFinished -= HandleMatchFinished;
        }
        if (_ui && _ui.ReturnButton)
        {
            _ui.ReturnButton.onClick.RemoveListener(ReturnToLobby);
        }
        CleanupVisuals();
        if (_hudGate) _hudGate.SetPostMatchMode(false);
        if (_scoreboard) _scoreboard.SetPostMatchCinematic(false);
        if (_scoreboard) _scoreboard.SetPostMatchVisible(false);
        if (_replayCombatHud) _replayCombatHud.EndReplayOverride();
        if (_replayCrosshair) _replayCrosshair.EndReplayOverride();
        if (_replayAliveCount) _replayAliveCount.EndReplayOverride();
        if (_scoreboard) _scoreboard.EndReplayOverride();
        if (_replaySubtitle)
        {
            _replaySubtitle.EndReplayOverride();
            _replaySubtitle.SetPostMatchSuppressed(false);
        }
        _replaySubtitle = null;
        if (_teammateStatus)
        {
            _teammateStatus.enabled = _teammateStatusWasEnabled;
        }
        _teammateStatus = null;
        RestoreGameplayCameras();
        _postMatchPresentationActive = false;
        RestoreLiveParticipantVisuals();
        ReleasePrewarmedResources();
    }

    private void Update()
    {
        if (!_match)
        {
            BindMatch();
        }
        if (_postMatchPresentationActive)
        {
            SuppressLiveParticipantVisuals();
        }
        if (_match && _sequence == null)
        {
            string signature = BuildPrewarmSignature();
            if (!string.Equals(signature, _prewarmSignature, StringComparison.Ordinal))
            {
                _prewarmSignature = signature;
                if (_prewarmRoutine != null) StopCoroutine(_prewarmRoutine);
                _prewarmRoutine = StartCoroutine(RefreshPrewarmCache());
            }
        }
    }

    private void LateUpdate()
    {
        if (_pendingFirstPersonBoneFrame != null)
        {
            ApplyReplayFirstPersonProceduralBones(
                _pendingFirstPersonBoneFrame,
                _pendingFirstPersonBoneNextFrame,
                _pendingFirstPersonBoneBlend);
        }
        foreach (KeyValuePair<int, float> pair in _pendingReplayUpperBodyPitch)
        {
            if (!_replayUpperBodyBones.TryGetValue(
                pair.Key,
                out ReplayUpperBodyBones bones) || bones == null)
            {
                continue;
            }
            PlayerAnimationCtrl.ApplyPresentationUpperBodyPitch(
                bones.AnimatorRoot,
                bones.Spine,
                bones.Chest,
                bones.UpperChest,
                pair.Value);
        }
    }

    private void BindMatch()
    {
        _match = MatchManager.Current ? MatchManager.Current : MatchManager.Instance;
        if (_match)
        {
            _match.MatchFinished -= HandleMatchFinished;
            _match.MatchFinished += HandleMatchFinished;
        }
    }

    private string BuildPrewarmSignature()
    {
        if (!_match || _match.Roster == null) return string.Empty;
        System.Text.StringBuilder builder = new System.Text.StringBuilder();
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            MatchParticipant participant = _match.Roster[i];
            if (participant == null || !participant.Info) continue;
            PlayerCharacterModelCtrl models =
                participant.Info.GetComponent<PlayerCharacterModelCtrl>();
            PlayerWeaponInventoryCtrl inventory =
                participant.Info.GetComponent<PlayerWeaponInventoryCtrl>();
            builder.Append(participant.Slot).Append('|')
                .Append(models ? models.GetCurrentBodyResourceId() : string.Empty).Append('|')
                .Append(models ? models.GetCurrentArmsResourceId() : string.Empty).Append('|')
                .Append(inventory ? inventory.CurrentWeaponResourceId : string.Empty).Append(';');
        }
        return builder.ToString();
    }

    private IEnumerator RefreshPrewarmCache()
    {
        ReleasePrewarmedResources();
        if (!_match || !_prewarmRoot) yield break;
        _prewarmResources = new ResourceScope(ResourceMgr.instance);
        _prewarmRoot.gameObject.SetActive(false);
        int layer = LayerMask.NameToLayer("PostGamePresentation");
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            MatchParticipant participant = _match.Roster[i];
            if (participant == null || !participant.Info) continue;
            PlayerCharacterModelCtrl models =
                participant.Info.GetComponent<PlayerCharacterModelCtrl>();
            PlayerWeaponInventoryCtrl inventory =
                participant.Info.GetComponent<PlayerWeaponInventoryCtrl>();
            if (models)
            {
                yield return PrewarmPrefab(models.GetCurrentBodyResourceId(), layer);
            }
            string weaponId = inventory ? inventory.CurrentWeaponResourceId : string.Empty;
            if (string.IsNullOrWhiteSpace(weaponId) ||
                weaponId == PlayerWeaponInventoryCtrl.BombSlotResourceId)
            {
                continue;
            }
            Task<WeaponDefinitionSO> load =
                _prewarmResources.LoadAsync<WeaponDefinitionSO>(weaponId);
            while (!load.IsCompleted) yield return null;
            if (load.IsCompletedSuccessfully && load.Result)
            {
                WeaponDefinitionSO weapon = load.Result;
                yield return PrewarmPrefab(weapon.Resources.FirstPersonPrefabResourceId, layer);
                yield return PrewarmPrefab(weapon.Resources.WorldModelPrefabResourceId, layer);
                _prewarmResources.Release<WeaponDefinitionSO>(weaponId);
            }
        }
        _prewarmRoutine = null;
    }

    private IEnumerator PrewarmPrefab(string resourceId, int layer)
    {
        if (string.IsNullOrWhiteSpace(resourceId) ||
            _prewarmedInstances.ContainsKey(resourceId)) yield break;
        Task<GameObject> task = _prewarmResources.InstantiateAsync(resourceId, _prewarmRoot);
        while (!task.IsCompleted) yield return null;
        if (!task.IsCompletedSuccessfully || !task.Result) yield break;
        GameObject instance = task.Result;
        instance.name = "预热_" + resourceId;
        if (layer >= 0) SetLayerRecursively(instance.transform, layer);
        instance.SetActive(false);
        _prewarmedInstances[resourceId] = instance;
    }

    private void ReleasePrewarmedResources()
    {
        _prewarmResources?.Dispose();
        _prewarmedInstances.Clear();
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        if (!root) return;
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
            SetLayerRecursively(root.GetChild(i), layer);
    }

    private void HandleMatchFinished(int winningTeam)
    {
        if (_sequence != null)
        {
            StopCoroutine(_sequence);
        }
        EndSlowMotion();
        _sequence = StartCoroutine(RunSequence(winningTeam));
    }

    private IEnumerator RunSequence(int winningTeam)
    {
        if (_ui)
        {
            _ui.SetResultVisible(false);
            _ui.SetReplayHud(false);
            _ui.SetReplayHeader(false);
            _ui.SetHighlightTitle(string.Empty, false);
            _ui.BlackAlpha = 0f;
            _ui.WhiteAlpha = 0f;
            _ui.SetMatchEndVisible(false);
        }
        CaptureGameplayCameras();
        _match?.SetPostMatchTransitionMovement(true);
        BeginSlowMotion();
        try
        {
            _ui?.SetMatchEndVisible(true);
            yield return new WaitForSecondsRealtime(_endSlowMotionLead);
            MatchParticipant local = _match ? _match.LocalParticipant : null;
            float titleStartX = _ui ? _ui.MatchEndTextStartX : 1350f;
            _ui?.SetMatchEndTextPosition(titleStartX);
            _ui?.ShowMatchEndText(local != null && local.Team == winningTeam);
            yield return MoveMatchEndText(titleStartX, 80f, _endTitleEnterDuration);
            yield return MoveMatchEndText(80f, -80f, _endTitleDriftDuration);
            yield return MoveMatchEndText(-80f, -310f, _endTitleExitDuration, true);
            _hudGate = FindFirstObjectByType<MatchHudPresentationGate>(
                FindObjectsInactive.Include);
            if (_hudGate) _hudGate.SetPostMatchMode(true);
            _replaySubtitle = FindFirstObjectByType<CombatVoiceSubtitleUI>(
                FindObjectsInactive.Include);
            _replaySubtitle?.SetPostMatchSuppressed(true);
            _teammateStatus = FindFirstObjectByType<RoomTeammateStatusUI>(
                FindObjectsInactive.Include);
            if (_teammateStatus)
            {
                _teammateStatusWasEnabled = _teammateStatus.enabled;
                _teammateStatus.enabled = false;
            }
            _scoreboard = FindFirstObjectByType<ScoreboardUI>(FindObjectsInactive.Include);
            if (_scoreboard)
            {
                _scoreboard.SetPostMatchVisible(false);
                _scoreboard.SetPostMatchCinematic(true);
            }
            yield return FadeBlack(1f, _fastFadeDuration);
        }
        finally
        {
            _ui?.SetMatchEndVisible(false);
            EndSlowMotion();
            _match?.SetPostMatchTransitionMovement(false);
        }
        _postMatchPresentationActive = true;
        _match?.SuspendLiveGameplayForPostMatch();
        _match?.PublishPostMatchReplay();
        HideLiveParticipantVisuals();
        CleanupVisuals();
        SetStageVisible(true, false, false);
        yield return SpawnVictoryTeam(winningTeam);
        ActivateExclusiveCamera(_victoryCamera);
        PlayDirector(_victoryDirector);
        yield return FadeBlack(0f, _fastRevealDuration);
        yield return WaitForDirector(_victoryDirector, 5f);

        MatchReplayClip clip = _match ? _match.BestReplayClip : null;
        if (clip != null && clip.IsValid)
        {
            yield return FadeBlack(1f, _fastFadeDuration);
            CleanupVisuals();
            SetStageVisible(false, true, false);
            SpawnHighlightHero(clip.HighlightOwnerSlot);
            ActivateExclusiveCamera(_highlightIntroCamera);
            PlayDirector(_highlightIntroDirector);
            yield return FadeBlack(0f, _fastRevealDuration);
            yield return ShowHighlightTitle(clip.HighlightPlayerName, _highlightIntroDirector, 6f);

            yield return FadeBlack(1f, _fastFadeDuration);
            SetStageVisible(false, false, true);
            ActivateExclusiveCamera(_replayCamera);
            yield return PlayReplay(clip);
        }

        yield return FadeBlack(1f, _fastFadeDuration);
        SetStageVisible(false, false, false);
        if (_resultCamera)
        {
            _resultCamera.gameObject.SetActive(true);
            ActivateExclusiveCamera(_resultCamera);
        }
        CleanupVisuals();
        _ui?.SetReplayHud(false);
        LocalPlayerLocator.TryGet(out GameObject resultPlayer);
        GameplayEventSystemUtility.Ensure();
        _resultModal = new GameplayModalSession(this, resultPlayer);
        _resultModal.Acquire();
        _ui?.SetResultVisible(true);
        ShowFinalScoreboard();
        yield return FadeBlack(0f, _fastRevealDuration);
        _sequence = null;
    }

    private IEnumerator MoveMatchEndText(
        float from,
        float to,
        float duration,
        bool fadeOut = false)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);
            _ui?.SetMatchEndTextPosition(Mathf.Lerp(from, to, progress));
            if (fadeOut)
            {
                _ui?.SetMatchEndTextAlpha(1f - progress);
            }
            yield return null;
        }
    }

    private void BeginSlowMotion()
    {
        if (_slowMotionActive)
        {
            return;
        }

        _previousTimeScale = Time.timeScale;
        _previousFixedDeltaTime = Time.fixedDeltaTime;
        Time.timeScale = _endSlowMotionScale;
        Time.fixedDeltaTime = _previousFixedDeltaTime * _endSlowMotionScale;
        _slowMotionActive = true;
    }

    private void EndSlowMotion()
    {
        if (!_slowMotionActive)
        {
            return;
        }

        Time.timeScale = _previousTimeScale;
        Time.fixedDeltaTime = _previousFixedDeltaTime;
        _slowMotionActive = false;
    }

    private IEnumerator SpawnVictoryTeam(int winningTeam)
    {
        if (!_match || _victorySlots == null || _victorySlots.Length == 0)
        {
            yield break;
        }

        List<MatchParticipant> winners = GetWinners(winningTeam);
        Shuffle(winners);
        int count = Mathf.Min(winners.Count, _victorySlots.Length);
        List<Transform> centeredSlots = GetCenteredVictorySlots(count);
        List<Task> loadTasks = new List<Task>();
        for (int i = 0; i < count; i++)
        {
            GameObject clone = SpawnPresentationClone(
                winners[i],
                centeredSlots[i],
                _victoryActorRoot,
                _victoryCamera,
                true);
            if (clone)
            {
                _victoryPresentationActors.Add(clone);
                loadTasks.Add(ConfigureVictoryWeaponAsync(winners[i], clone));
            }
        }
        Task allLoads = Task.WhenAll(loadTasks);
        while (!allLoads.IsCompleted)
        {
            yield return null;
        }
        if (allLoads.IsFaulted)
        {
            Debug.LogException(allLoads.Exception, this);
        }
        BindVictoryActorTracks();
        BindCameraTrackRuntime(_victoryDirector, _victoryCameraRig);
    }

    private void SpawnHighlightHero(int slot)
    {
        MatchParticipant participant = FindParticipant(slot);
        if (participant != null)
        {
            PlayerCharacterModelCtrl models = participant.Info
                ? participant.Info.GetComponent<PlayerCharacterModelCtrl>()
                : null;
            string modelId = models ? models.CurrentModelId : participant.ConfiguredModelId;
            PlayableAsset personalPose = _poseCatalog ? _poseCatalog.Find(modelId) : null;
            if (_highlightIntroDirector && personalPose)
            {
                _highlightIntroDirector.playableAsset = personalPose;
                BindLegacyCameraAnimationTrackRuntime(
                    _highlightIntroDirector,
                    _highlightIntroCamera ? _highlightIntroCamera.transform.parent : null);
            }
            GameObject clone = SpawnPresentationClone(
                participant,
                _highlightHeroAnchor,
                _highlightActorRoot,
                _highlightIntroCamera,
                false,
                true);
            BindNamedActorTrack(_highlightIntroDirector, "最佳角色动作轨道", clone);
            BindCameraTrackRuntime(_highlightIntroDirector, _highlightIntroCameraRig);
        }
    }

    private GameObject SpawnPresentationClone(
        MatchParticipant participant,
        Transform anchor,
        Transform parent,
        Camera labelCamera,
        bool forceRifleIdle,
        bool createNameplate = true)
    {
        if (participant == null || !participant.Info || !anchor)
        {
            return null;
        }
        GameObject placementRoot = new GameObject(
            participant.Info.PlayerName + "_站位根");
        placementRoot.transform.SetParent(parent, false);
        placementRoot.transform.SetPositionAndRotation(anchor.position, anchor.rotation);
        GameObject animationRoot = new GameObject("角色动画容器");
        animationRoot.transform.SetParent(placementRoot.transform, false);
        PlayerPresentationRig rig = PlayerPresentationFacade.CreateThirdPersonRig(
            participant.Info,
            animationRoot.transform,
            participant.Info.PlayerName + "_赛后展示模型");
        if (rig == null || !rig.Root)
        {
            Destroy(placementRoot);
            return null;
        }
        GameObject clone = placementRoot;
        rig.Root.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        rig.Root.transform.localScale = Vector3.one;
        int presentationLayer = LayerMask.NameToLayer("PostGamePresentation");
        if (presentationLayer >= 0)
        {
            SetLayerRecursively(clone.transform, presentationLayer);
        }
        Animator animator = rig.Animator;
        if (animator)
        {
            animator.enabled = true;
            animator.speed = 1f;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.Rebind();
            animator.Update(0f);
            if (forceRifleIdle)
            {
                int stateHash = Animator.StringToHash(RifleIdleState);
                if (animator.HasState(0, stateHash))
                {
                    animator.Play(stateHash, 0, UnityEngine.Random.value);
                }
            }
        }
        _spawnedVisuals.Add(clone);
        if (createNameplate)
        {
            _ = SpawnNameplate(
                participant,
                clone.transform,
                labelCamera,
                _visualGeneration);
        }
        return clone;
    }

    private void HideLiveParticipantVisuals()
    {
        RestoreLiveParticipantVisuals();
        _postMatchPresentationActive = true;
        SuppressLiveParticipantVisuals();
    }

    private void SuppressLiveParticipantVisuals()
    {
        if (!_match) return;
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            MatchParticipant participant = _match.Roster[i];
            if (participant == null || !participant.Info) continue;
            _liveVisibility.Suppress(participant.Info);
        }
    }

    private void RestoreLiveParticipantVisuals()
    {
        _liveVisibility.Restore();
    }

    private async Task ConfigureVictoryWeaponAsync(
        MatchParticipant participant,
        GameObject clone)
    {
        ResourceScope resources = _visualResources;
        int generation = _visualGeneration;
        string weaponId = await ResolveVictoryWeaponAsync(resources);
        if (!this || generation != _visualGeneration || !clone ||
            resources.IsDisposed || string.IsNullOrWhiteSpace(weaponId)) return;
        Animator animator = clone.GetComponentInChildren<Animator>(true);
        Transform weaponMount = PlayerPresentationFacade.CreateThirdPersonWeaponMount(
            participant.Info,
            animator,
            "赛后第三人称武器挂点");
        if (!weaponMount) return;

        WeaponDefinitionSO weapon = await resources.LoadAsync<WeaponDefinitionSO>(weaponId);
        if (!weapon || !this || generation != _visualGeneration || !weaponMount) return;
        string modelId = weapon.Resources.WorldModelPrefabResourceId;
        WeaponIkData pose = weapon.Ik;
        if (string.IsNullOrWhiteSpace(modelId))
        {
            resources.Release<WeaponDefinitionSO>(weaponId);
            return;
        }
        GameObject model = await resources.InstantiateAsync(modelId, weaponMount);
        resources.Release<WeaponDefinitionSO>(weaponId);
        if (!model) return;
        model.name = "赛后随机长枪_" + model.name;
        model.transform.localPosition = pose.UseThirdPersonGrip
            ? pose.ThirdPersonGripPosition : pose.WeaponPositionOffset;
        model.transform.localRotation = pose.UseThirdPersonGrip
            ? pose.ThirdPersonGripRotation : pose.WeaponRotationOffset;
        model.transform.localScale = pose.UseThirdPersonGrip
            ? pose.ThirdPersonGripScale : Vector3.one;
        bool isKar98k = string.Equals(
            weaponId, Kar98kResourceId, StringComparison.Ordinal);
        if (isKar98k)
        {
            WeaponBoneVisibilityCtrl[] visibilityControls =
                model.GetComponentsInChildren<WeaponBoneVisibilityCtrl>(true);
            for (int i = 0; i < visibilityControls.Length; i++)
            {
                visibilityControls[i].HideConfiguredBonesNow();
            }
        }
        PlayerPresentationFacade.PrepareExternalVisual(model);
        PlayerPresentationFacade.SetRenderersVisible(model, true);
        if (isKar98k)
        {
            HideVictoryKar98kLooseAmmo(model);
        }
        int presentationLayer = LayerMask.NameToLayer("PostGamePresentation");
        if (presentationLayer >= 0)
        {
            SetLayerRecursively(model.transform, presentationLayer);
        }
        _spawnedVisuals.Add(model);
        int stateHash = Animator.StringToHash(RifleIdleState);
        if (animator && animator.HasState(0, stateHash))
        {
            animator.Play(stateHash, 0, UnityEngine.Random.value);
            animator.Update(0f);
        }
    }

    private static void HideVictoryKar98kLooseAmmo(GameObject model)
    {
        Animator[] weaponAnimators = model.GetComponentsInChildren<Animator>(true);
        for (int i = 0; i < weaponAnimators.Length; i++)
        {
            weaponAnimators[i].enabled = false;
        }
        Transform[] children = model.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < children.Length; i++)
        {
            Transform child = children[i];
            if (child == model.transform ||
                !child.name.StartsWith("Cartridge", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            child.gameObject.SetActive(false);
        }
    }

    private async Task<string> ResolveVictoryWeaponAsync(ResourceScope resources)
    {
        WeaponCatalogSO catalog = await resources.LoadAsync<WeaponCatalogSO>("weapon.catalog");
        if (!catalog) return PlayerLoadoutProfile.DefaultPrimaryResourceId;

        List<string> candidates = new List<string>();
        for (int i = 0; i < catalog.WeaponResourceIds.Count; i++)
        {
            string id = catalog.WeaponResourceIds[i];
            WeaponDefinitionSO data = await resources.LoadAsync<WeaponDefinitionSO>(id);
            bool longGun = data && IsVictoryLongGun(data.Basic.Category);
            if (data) resources.Release<WeaponDefinitionSO>(id);
            if (longGun) candidates.Add(id);
        }
        resources.Release<WeaponCatalogSO>("weapon.catalog");
        return candidates.Count > 0
            ? candidates[UnityEngine.Random.Range(0, candidates.Count)]
            : PlayerLoadoutProfile.DefaultPrimaryResourceId;
    }

    private static bool IsVictoryLongGun(WeaponCategory category)
    {
        return category != WeaponCategory.SubmachineGun &&
            category != WeaponCategory.Pistol &&
            category != WeaponCategory.Revolver &&
            category != WeaponCategory.Melee;
    }

    private async Task SpawnNameplate(
        MatchParticipant participant,
        Transform actor,
        Camera labelCamera,
        int generation)
    {
        ResourceScope resources = _visualResources;
        GameObject nameplate = await resources.InstantiateAsync(
            _nameplateResourceId,
            actor);
        if (!this || !nameplate)
        {
            return;
        }
        if (generation != _visualGeneration || !actor)
        {
            if (!resources.ReleaseInstance(nameplate)) Destroy(nameplate);
            return;
        }
        nameplate.transform.localPosition = new Vector3(0f, 2.15f, 0f);
        nameplate.transform.localRotation = Quaternion.identity;
        MatchPostGameNameplate plate = nameplate.GetComponent<MatchPostGameNameplate>();
        if (plate)
        {
            plate.Bind(
                participant.Info ? participant.Info.PlayerName : participant.ConfiguredName,
                _match && _match.IsFriendlyToLocal(participant),
                labelCamera);
        }
        _spawnedVisuals.Add(nameplate);
    }

    private IEnumerator PlayReplay(MatchReplayClip clip)
    {
        CleanupVisuals();
        yield return BuildReplayVisuals(clip);
        yield return PreloadReplayShotAudio(clip);
        yield return LoadReplayPlayerCard(clip);
        yield return LoadReplaySignals(clip);
        InitializeReplayDeadActors(clip.Frames[0]);
        ActivateExclusiveCamera(_replayCamera);
        if (_scoreboard) _scoreboard.SetPostMatchVisible(false);
        if (_hudGate) _hudGate.SetPostMatchMode(false);
        PlayerRequiredEnvironmentCtrl localEnvironment =
            FindFirstObjectByType<PlayerRequiredEnvironmentCtrl>(FindObjectsInactive.Include);
        _replayCombatHud = localEnvironment
            ? localEnvironment.GetComponentInChildren<PlayerCombatHudUI>(true) : null;
        _replayCrosshair = localEnvironment
            ? localEnvironment.GetComponentInChildren<PlayerCrosshairUI>(true) : null;
        _replayCombatFeedback = localEnvironment
            ? localEnvironment.GetComponentInChildren<CombatFeedbackCtrl>(true) : null;
        _replayAliveCount = localEnvironment
            ? localEnvironment.GetComponentInChildren<PlayerAliveCountUI>(true) : null;
        if (!_replaySubtitle)
        {
            _replaySubtitle = FindFirstObjectByType<CombatVoiceSubtitleUI>(
                FindObjectsInactive.Include);
        }
        _replaySubtitle?.BeginReplayOverride();
        _replayChat = localEnvironment
            ? localEnvironment.GetComponentInChildren<GameplayChatUI>(true) : null;
        _replayChat?.BeginReplayOverride();
        MatchReplayFrame firstFrame = clip.Frames[0];
        MatchReplayActorFrame firstViewer = FindActor(firstFrame, clip.HighlightSlot);
        for (int i = 0; firstFrame.Signals != null && i < firstFrame.Signals.Count; i++)
        {
            MatchReplaySignalFrame signal = firstFrame.Signals[i];
            if (signal.CreatedAt < clip.StartTime && signal.CanObserve(firstViewer, firstFrame.RoundIndex))
            {
                _replayChat?.ShowReplaySignalNotice(signal.Notice, signal.CreatedAt);
            }
        }
        _replayCombatHud?.BeginReplayOverride();
        _replayCrosshair?.BeginReplayOverride();
        _replayAliveCount?.BeginReplayOverride();
        _scoreboard?.BeginReplayOverride();
        _ui?.SetReplayHud(false);
        _ui?.SetReplayHeader(true);
        if (_ui)
        {
            _ui.WhiteAlpha = 1f;
            _ui.BlackAlpha = 0f;
        }

        float elapsed = 0f;
        float duration = Mathf.Min(
            MatchHighlightConfig.FixedReplayDuration,
            Mathf.Max(0f, clip.Duration));
        int frameIndex = 0;
        int lastFrameIndex = -1;
        int eventIndex = 0;
        while (elapsed < duration)
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            double replayTime = Math.Min(clip.StartTime + elapsed, clip.EndTime);
            while (frameIndex + 1 < clip.Frames.Count &&
                clip.Frames[frameIndex + 1].Time <= replayTime)
            {
                frameIndex++;
            }
            MatchReplayFrame current = clip.Frames[frameIndex];
            MatchReplayFrame next = clip.Frames[Mathf.Min(frameIndex + 1, clip.Frames.Count - 1)];
            float blend = next.Time > current.Time
                ? Mathf.Clamp01((float)((replayTime - current.Time) / (next.Time - current.Time)))
                : 0f;
            MatchReplayActorFrame currentActor = FindActor(current, clip.HighlightSlot);
            MatchReplayActorFrame nextActor = FindActor(next, clip.HighlightSlot) ?? currentActor;
            if (frameIndex != lastFrameIndex)
            {
                RestoreReplayRespawnedActors(current);
                lastFrameIndex = frameIndex;
            }
            ApplyReplayActorFrames(current, next, blend);
            ApplyReplayBomb(current, next, blend, clip.HighlightSlot);
            while (eventIndex < clip.Events.Count && clip.Events[eventIndex].Time <= replayTime)
            {
                MatchReplayEvent replayEvent = clip.Events[eventIndex++];
                if (replayEvent.Type == MatchReplayEventType.Shot)
                {
                    PlayReplayShotSound(replayEvent);
                    PlayReplayShot(replayEvent);
                }
                if (replayEvent.Type == MatchReplayEventType.Projectile)
                {
                    StartCoroutine(PlayReplayProjectile(replayEvent));
                }
                if (replayEvent.Type == MatchReplayEventType.Damage)
                {
                    StartCoroutine(PlayReplayImpact(replayEvent));
                    if (replayEvent.WasKill) TriggerReplayDeath(replayEvent);
                    MatchReplayActorFrame attacker = FindActor(current, replayEvent.AttackerSlot);
                    MatchReplayActorFrame victimActor = FindActor(current, replayEvent.VictimSlot);
                    if (_replayCombatFeedback)
                    {
                        _replayCombatFeedback.PlayReplayDamage(
                            attacker != null ? attacker.PlayerName : string.Empty,
                            victimActor != null ? victimActor.PlayerName : "敌人",
                            replayEvent.WeaponSpriteToken,
                            replayEvent.WasHeadshot,
                            replayEvent.WasKill,
                            replayEvent.AttackerSlot == clip.HighlightSlot,
                            ResolveReplayNameRelation(replayEvent.AttackerSlot, clip),
                            ResolveReplayNameRelation(replayEvent.VictimSlot, clip));
                    }
                }
                if (replayEvent.Type == MatchReplayEventType.Respawn)
                {
                    RestoreReplayActor(replayEvent.VictimSlot);
                }
                if (replayEvent.Type == MatchReplayEventType.Subtitle)
                {
                    MatchParticipant listener = _match
                        ? _match.GetParticipantBySlot(clip.HighlightSlot) : null;
                    MatchParticipant speaker = _match
                        ? _match.GetParticipantBySlot(replayEvent.AttackerSlot) : null;
                    if (_match && _match.AreFriendlyParticipants(listener, speaker))
                    {
                        _replaySubtitle?.ShowReplay(
                            replayEvent.SpeakerName,
                            replayEvent.SubtitleText,
                            replayEvent.AttackerSlot == clip.HighlightSlot,
                            replayEvent.SubtitleDuration);
                    }
                }
                if (replayEvent.Type == MatchReplayEventType.Signal && replayEvent.Signal != null &&
                    replayEvent.Signal.CanObserve(currentActor, current.RoundIndex))
                {
                    _replayChat?.ShowReplaySignalNotice(replayEvent.Signal.Notice, replayEvent.Time);
                }
            }
            if (currentActor != null && nextActor != null && _replayCamera)
            {
                float cameraBlend = MatchReplayPoseUtility.CanInterpolate(
                    currentActor,
                    nextActor,
                    next.Time - current.Time,
                    current.MatchState == next.MatchState)
                    ? blend
                    : 0f;
                _replayCamera.transform.SetPositionAndRotation(
                    Vector3.Lerp(
                        currentActor.CameraPosition,
                        nextActor.CameraPosition,
                        cameraBlend),
                    Quaternion.Slerp(
                        currentActor.CameraRotation,
                        nextActor.CameraRotation,
                        cameraBlend));
                _replayCamera.fieldOfView = Mathf.Lerp(
                    currentActor.CameraFieldOfView,
                    nextActor.CameraFieldOfView,
                    cameraBlend);
                _ui?.UpdateReplayHud(currentActor, current, clip.HighlightPlayerName);
                _replayCombatHud?.ApplyReplaySnapshot(currentActor);
                _replayCrosshair?.ApplyReplaySnapshot(currentActor, _replayCamera);
                _replayAliveCount?.ApplyReplaySnapshot(
                    current.FriendlyAlive,
                    current.HostileAlive);
                _scoreboard?.ApplyReplaySnapshot(current);
                bool highlightDead = !currentActor.IsAlive ||
                    _replayDeadSlots.Contains(clip.HighlightSlot);
                bool showFirstPerson = !highlightDead && !currentActor.IsThirdPerson &&
                    !_replayHighlightMeleeActive && !currentActor.IsBombSelected;
                if (_replayFirstPersonRig)
                {
                    _replayFirstPersonRig.SetActive(showFirstPerson);
                }
                if (_replayFirstPersonWeaponUsesCameraPose &&
                    _replayFirstPersonWeaponModel)
                {
                    _replayFirstPersonWeaponModel.gameObject.SetActive(
                        showFirstPerson);
                }
                _replayScopeView?.SetReplayState(
                    currentActor.AimProgress,
                    showFirstPerson);
                if (_replayVisuals.TryGetValue(
                    clip.HighlightSlot,
                    out GameObject highlightBody) && highlightBody)
                {
                    highlightBody.SetActive(highlightDead || currentActor.IsThirdPerson);
                }
            }
            _replaySignals?.ApplyReplaySnapshot(current, next, blend, replayTime,
                clip.HighlightSlot, _replayCamera);
            _replayChat?.ApplyReplayTime(replayTime);
            if (_ui && _ui.WhiteAlpha > 0f)
            {
                _ui.WhiteAlpha = Mathf.MoveTowards(
                    _ui.WhiteAlpha,
                    0f,
                    Time.unscaledDeltaTime / 0.65f);
            }
            yield return null;
        }
        _replayCombatHud?.EndReplayOverride();
        _replayCrosshair?.EndReplayOverride();
        _replayAliveCount?.EndReplayOverride();
        _scoreboard?.EndReplayOverride();
        _replayChat?.EndReplayOverride();
        _replayChat = null;
        if (_replaySignals) _replaySignals.gameObject.SetActive(false);
        _replayCombatHud = null;
        _replayCrosshair = null;
        _replayAliveCount = null;
        _replayCombatFeedback = null;
        if (_replaySubtitle)
        {
            _replaySubtitle.EndReplayOverride();
            _replaySubtitle.SetPostMatchSuppressed(true);
        }
        if (_hudGate) _hudGate.SetPostMatchMode(true);
        _ui?.SetReplayHeader(false);
    }

    private IEnumerator LoadReplaySignals(MatchReplayClip clip)
    {
        bool hasSignals = false;
        for (int i = 0; i < clip.Frames.Count; i++)
        {
            if (clip.Frames[i].Signals != null && clip.Frames[i].Signals.Count > 0)
            {
                hasSignals = true;
                break;
            }
        }
        if (!hasSignals)
        {
            yield break;
        }
        Task<GameObject> load = _visualResources.InstantiateAsync(SignalViewUI.ResourceId, _replayRoot.transform);
        while (!load.IsCompleted)
        {
            yield return null;
        }
        if (load.IsFaulted || !load.Result)
        {
            Debug.LogWarning("回放信号界面加载失败：" + load.Exception);
            yield break;
        }
        _spawnedVisuals.Add(load.Result);
        _replaySignals = load.Result.GetComponent<SignalViewUI>();
        if (!_replaySignals)
        {
            yield break;
        }
        Task configure = _replaySignals.ConfigureReplayAsync(clip);
        while (!configure.IsCompleted)
        {
            yield return null;
        }
        if (configure.IsFaulted)
        {
            Debug.LogWarning("回放信号资源预加载失败：" + configure.Exception);
        }
    }

    private KillFeedNameRelation ResolveReplayNameRelation(
        int slot,
        MatchReplayClip clip)
    {
        MatchParticipant local = _match ? _match.LocalParticipant : null;
        MatchParticipant actor = _match ? _match.GetParticipantBySlot(slot) : null;
        if (local == null || actor == null)
        {
            return KillFeedNameRelation.Neutral;
        }

        bool ownedHighlight = clip != null &&
            clip.HighlightOwnerSlot == local.Slot &&
            slot == clip.HighlightSlot;
        if (actor == local || ownedHighlight)
        {
            return KillFeedNameRelation.Self;
        }

        return _match.AreFriendlyParticipants(local, actor)
            ? KillFeedNameRelation.Friendly
            : KillFeedNameRelation.Hostile;
    }

    private IEnumerator LoadReplayPlayerCard(MatchReplayClip clip)
    {
        MatchParticipant owner = FindParticipant(clip.HighlightOwnerSlot);
        PlayerCharacterModelCtrl ownerModels = owner != null && owner.Info
            ? owner.Info.GetComponent<PlayerCharacterModelCtrl>() : null;
        string modelId = ownerModels ? ownerModels.CurrentModelId
            : owner != null ? owner.ConfiguredModelId : string.Empty;
        string fallback = modelId == "character.miyabi" ? "雅" : "?";
        _ui?.SetReplayPlayerCard(
            clip.HighlightPlayerName,
            clip.FinalKills,
            clip.FinalDeaths,
            clip.FinalAssists,
            null,
            fallback);

        Task<MatchReplayPortraitCatalogSO> catalogTask = _visualResources
            .LoadAsync<MatchReplayPortraitCatalogSO>(_replayPortraitCatalogResourceId);
        while (!catalogTask.IsCompleted)
        {
            yield return null;
        }
        if (catalogTask.IsFaulted || !catalogTask.Result)
        {
            yield break;
        }
        string portraitId = catalogTask.Result.FindResourceId(modelId);
        _visualResources.Release<MatchReplayPortraitCatalogSO>(
            _replayPortraitCatalogResourceId);
        if (string.IsNullOrWhiteSpace(portraitId))
        {
            yield break;
        }
        Task<Sprite> portraitTask = _visualResources.LoadAsync<Sprite>(portraitId);
        while (!portraitTask.IsCompleted)
        {
            yield return null;
        }
        if (portraitTask.IsFaulted || !portraitTask.Result)
        {
            yield break;
        }
        _ui?.SetReplayPlayerCard(
            clip.HighlightPlayerName,
            clip.FinalKills,
            clip.FinalDeaths,
            clip.FinalAssists,
            portraitTask.Result,
            fallback);
    }

    private IEnumerator BuildReplayVisuals(MatchReplayClip clip)
    {
        _replayVisuals.Clear();
        _replayTrajectoryRoots.Clear();
        _replayBodyAnimators.Clear();
        _replayAnimationViews.Clear();
        _replayThirdPersonWeapons.Clear();
        _replayMeleeVisuals.Clear();
        _replayMeleeWeapon = null;
        _replayHighlightMeleeActive = false;
        _replayDeadSlots.Clear();
        if (clip == null || clip.Frames == null || clip.Frames.Count == 0)
        {
            yield break;
        }
        MatchReplayFrame frame = clip.Frames[0];
        _replayHighlightSlot = clip.HighlightSlot;
        for (int i = 0; i < frame.Actors.Count; i++)
        {
            MatchReplayActorFrame actorFrame = frame.Actors[i];
            GameObject trajectoryObject = new GameObject(
                (actorFrame.PlayerName ?? "回放玩家") + "_历史轨迹根");
            trajectoryObject.transform.SetParent(_replayActorRoot, false);
            trajectoryObject.transform.SetPositionAndRotation(
                actorFrame.Position,
                actorFrame.Rotation);
            _spawnedVisuals.Add(trajectoryObject);
            _replayTrajectoryRoots[actorFrame.Slot] = trajectoryObject.transform;
            GameObject visual = null;
            bool loadedFromResource = false;
            MatchParticipant participant = FindParticipant(actorFrame.Slot);
            PlayerPresentationRig runtimeRig = participant != null && participant.Info
                ? PlayerPresentationFacade.CreateThirdPersonRig(
                    participant.Info,
                    trajectoryObject.transform,
                    (actorFrame.PlayerName ?? "回放玩家") + "_历史替身")
                : null;
            if (runtimeRig != null && runtimeRig.Root)
            {
                visual = runtimeRig.Root;
                _spawnedVisuals.Add(visual);
                if (runtimeRig.Animator)
                {
                    _replayBodyAnimators[actorFrame.Slot] = runtimeRig.Animator;
                }
                if (runtimeRig.AnimationView)
                {
                    _replayAnimationViews[actorFrame.Slot] = runtimeRig.AnimationView;
                }
            }
            if (!visual && !string.IsNullOrWhiteSpace(actorFrame.BodyResourceId))
            {
                Task<GameObject> load = _visualResources.InstantiateAsync(
                    actorFrame.BodyResourceId,
                    trajectoryObject.transform);
                while (!load.IsCompleted) yield return null;
                if (load.IsCompletedSuccessfully)
                {
                    visual = load.Result;
                    loadedFromResource = visual;
                }
            }
            if (!visual)
            {
                visual = SpawnPresentationClone(
                    participant,
                    trajectoryObject.transform,
                    trajectoryObject.transform,
                    null,
                    false,
                    false);
            }
            if (!visual)
            {
                continue;
            }
            if (loadedFromResource)
                PlayerPresentationFacade.PrepareExternalVisual(visual);
            visual.name = (actorFrame.PlayerName ?? "回放玩家") + "_历史替身";
            Vector3 bodyLocalPosition = actorFrame.HasBodyRootPose
                ? actorFrame.BodyRootLocalPosition : Vector3.zero;
            Quaternion bodyLocalRotation = actorFrame.HasBodyRootPose
                ? actorFrame.BodyRootLocalRotation : Quaternion.identity;
            Vector3 bodyLocalScale = actorFrame.HasBodyRootPose
                ? actorFrame.BodyRootLocalScale : Vector3.one;
            visual.transform.localPosition = bodyLocalPosition;
            visual.transform.localRotation = bodyLocalRotation;
            visual.transform.localScale = bodyLocalScale;
            if (loadedFromResource) _spawnedVisuals.Add(visual);
            _replayVisuals[actorFrame.Slot] = visual;
            Animator bodyAnimator = visual.GetComponentInChildren<Animator>(true);
            if (bodyAnimator && !_replayBodyAnimators.ContainsKey(actorFrame.Slot))
                _replayBodyAnimators[actorFrame.Slot] = bodyAnimator;
            if (bodyAnimator && bodyAnimator.isHuman)
            {
                _replayUpperBodyBones[actorFrame.Slot] = new ReplayUpperBodyBones
                {
                    AnimatorRoot = bodyAnimator.transform,
                    Spine = bodyAnimator.GetBoneTransform(HumanBodyBones.Spine),
                    Chest = bodyAnimator.GetBoneTransform(HumanBodyBones.Chest),
                    UpperChest = bodyAnimator.GetBoneTransform(HumanBodyBones.UpperChest)
                };
            }
            if (bodyAnimator && !_replayAnimationViews.ContainsKey(actorFrame.Slot))
            {
                PlayerAnimationView animationView =
                    PlayerPresentationFacade.EnsureAnimationView(
                        visual,
                        PlayerViewType.ThirdPerson,
                        bodyAnimator,
                        true);
                if (animationView)
                    _replayAnimationViews[actorFrame.Slot] = animationView;
            }
            if (_replayAnimationViews.TryGetValue(
                actorFrame.Slot,
                out PlayerAnimationView replayView) && replayView)
            {
                replayView.ConfigurePresentationRootLocalPose(
                    bodyLocalPosition,
                    bodyLocalRotation,
                    bodyLocalScale);
            }
            yield return ConfigureReplayThirdPersonWeapon(actorFrame, participant, visual);
            if (actorFrame.Slot == clip.HighlightSlot &&
                ReplayNeedsFirstPersonRig(clip, actorFrame.Slot))
            {
                yield return BuildReplayFirstPersonRig(clip, actorFrame, participant);
            }
        }
        yield return BuildReplayMeleeVisuals(clip);
    }

    private IEnumerator BuildReplayMeleeVisuals(MatchReplayClip clip)
    {
        HashSet<int> meleeSlots = new HashSet<int>();
        for (int frameIndex = 0; clip != null && clip.Frames != null &&
            frameIndex < clip.Frames.Count; frameIndex++)
        {
            List<MatchReplayActorFrame> actors = clip.Frames[frameIndex].Actors;
            for (int actorIndex = 0; actors != null && actorIndex < actors.Count; actorIndex++)
            {
                if (actors[actorIndex].IsMeleeActive)
                    meleeSlots.Add(actors[actorIndex].Slot);
            }
        }
        if (meleeSlots.Count == 0)
        {
            yield break;
        }

        Task<WeaponDefinitionSO> dataTask =
            _visualResources.LoadAsync<WeaponDefinitionSO>(ReplayMeleeWeaponId);
        while (!dataTask.IsCompleted) yield return null;
        if (!dataTask.IsCompletedSuccessfully || !dataTask.Result ||
            dataTask.Result.Melee == null)
        {
            yield break;
        }
        _replayMeleeWeapon = dataTask.Result;

        foreach (int slot in meleeSlots)
        {
            ReplayMeleeVisual meleeVisual = new ReplayMeleeVisual();
            if (_replayBodyAnimators.TryGetValue(slot, out Animator bodyAnimator) &&
                bodyAnimator && bodyAnimator.isHuman)
            {
                Transform leftHand = bodyAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
                if (leftHand)
                {
                    Task<GameObject> thirdTask = _visualResources.InstantiateAsync(
                        ReplayMeleeBladeId,
                        leftHand);
                    while (!thirdTask.IsCompleted) yield return null;
                    if (thirdTask.IsCompletedSuccessfully && thirdTask.Result)
                    {
                        meleeVisual.ThirdPersonBlade = thirdTask.Result;
                        PrepareReplayMeleeBlade(
                            meleeVisual.ThirdPersonBlade,
                            leftHand.gameObject.layer);
                        PlayerAnimationCtrl.ConfigureThirdPersonMeleeBlade(
                            meleeVisual.ThirdPersonBlade.transform,
                            _replayMeleeWeapon.Melee);
                    }
                }
            }

            if (slot == clip.HighlightSlot && _replayCamera)
            {
                Task<GameObject> firstTask = _visualResources.InstantiateAsync(
                    ReplayMeleeBladeId,
                    _replayCamera.transform);
                while (!firstTask.IsCompleted) yield return null;
                if (firstTask.IsCompletedSuccessfully && firstTask.Result)
                {
                    meleeVisual.FirstPersonBlade = firstTask.Result;
                    int firstPersonLayer = _replayFirstPersonWeaponModel
                        ? _replayFirstPersonWeaponModel.gameObject.layer
                        : 8;
                    PrepareReplayMeleeBlade(
                        meleeVisual.FirstPersonBlade,
                        firstPersonLayer);
                    PlayerAnimationCtrl.ApplyFirstPersonMeleePose(
                        meleeVisual.FirstPersonBlade.transform,
                        _replayMeleeWeapon.Melee,
                        0f);
                }
            }
            _replayMeleeVisuals[slot] = meleeVisual;
        }
    }

    private void PrepareReplayMeleeBlade(GameObject blade, int layer)
    {
        if (!blade) return;
        blade.name = "全场最佳历史近战刀";
        PlayerPresentationFacade.PrepareExternalVisual(blade);
        SetLayerRecursively(blade.transform, layer);
        blade.SetActive(false);
        _spawnedVisuals.Add(blade);
    }

    private static bool ReplayNeedsFirstPersonRig(MatchReplayClip clip, int slot)
    {
        if (clip == null || clip.Frames == null)
        {
            return false;
        }
        for (int i = 0; i < clip.Frames.Count; i++)
        {
            MatchReplayActorFrame actor = FindActor(clip.Frames[i], slot);
            if (actor != null && !actor.IsThirdPerson)
            {
                return true;
            }
        }
        return false;
    }

    private IEnumerator BuildReplayFirstPersonRig(
        MatchReplayClip clip,
        MatchReplayActorFrame actorFrame,
        MatchParticipant participant)
    {
        if (!_replayCamera)
        {
            yield break;
        }
        Transform sourceRoot = null;
        Camera sourceCamera = null;
        PlayerCharacterModelCtrl sourceModels = null;
        PlayerWeaponViewCtrl sourceWeaponView = null;
        PlayerAnimationView sourceView = null;
        if (participant != null && participant.Info)
        {
            sourceModels = participant.Info.GetComponent<PlayerCharacterModelCtrl>();
            sourceWeaponView = participant.Info.GetComponent<PlayerWeaponViewCtrl>();
            PlayerViewEndpoint endpoint = participant.Info.GetComponent<PlayerViewEndpoint>();
            sourceRoot = sourceModels ? sourceModels.FirstPersonVisualRoot : null;
            sourceCamera = endpoint ? endpoint.ViewCamera : null;
            sourceView = sourceRoot ? sourceRoot.GetComponent<PlayerAnimationView>() : null;
        }
        if (!sourceRoot || !sourceView)
        {
            yield break;
        }

        string characterAnimatorPath = PlayerPresentationFacade.CalculatePath(
            sourceView.CharacterAnimator ? sourceView.CharacterAnimator.transform : null,
            sourceRoot);
        string weaponRootPath = PlayerPresentationFacade.CalculatePath(
            sourceView.WeaponRoot,
            sourceRoot);
        string currentWeaponPath = PlayerPresentationFacade.CalculatePath(
            sourceWeaponView && sourceWeaponView.FirstPersonWeapon
                ? sourceWeaponView.FirstPersonWeapon.transform : null,
            sourceRoot);
        PlayerPresentationRig presentationRig = PlayerPresentationFacade.CreateFirstPersonRig(
            participant.Info,
            _replayCamera.transform,
            "全场最佳第一人称手臂与枪械");
        _replayFirstPersonRig = presentationRig != null ? presentationRig.Root : null;
        if (!_replayFirstPersonRig)
        {
            yield break;
        }
        if (!string.IsNullOrEmpty(currentWeaponPath))
        {
            Transform clonedCurrentWeapon = _replayFirstPersonRig.transform.Find(currentWeaponPath);
            if (clonedCurrentWeapon)
            {
                clonedCurrentWeapon.gameObject.SetActive(false);
                Destroy(clonedCurrentWeapon.gameObject);
            }
        }
        _replayFirstPersonAnimator = presentationRig.Animator
            ? presentationRig.Animator
            : FindRelativeComponent<Animator>(
                _replayFirstPersonRig.transform,
                characterAnimatorPath);
        _replayFirstPersonView = presentationRig.AnimationView;
        _replayFirstPersonAnimatorTransform = _replayFirstPersonAnimator
            ? _replayFirstPersonAnimator.transform
            : null;
        CacheReplayFirstPersonProceduralBones(actorFrame);
        _replayFirstPersonWeaponAnimator = null;
        _replayFirstPersonWeaponMount = weaponRootPath == "."
            ? _replayFirstPersonRig.transform
            : _replayFirstPersonRig.transform.Find(weaponRootPath);
        _replayFirstPersonWeaponHand = _replayFirstPersonWeaponMount
            ? _replayFirstPersonWeaponMount.parent : null;
        _replayFirstPersonWeaponIkRoot = _replayFirstPersonWeaponHand
            ? _replayFirstPersonWeaponHand.parent : null;
        _replayFirstPersonRig.name = "全场最佳第一人称手臂与枪械";
        _replayFirstPersonRig.transform.localPosition =
            actorFrame.HasFirstPersonRootCameraPose
                ? actorFrame.FirstPersonRootCameraLocalPosition
                : sourceRoot && sourceCamera
                    ? sourceCamera.transform.InverseTransformPoint(sourceRoot.position)
                    : Vector3.zero;
        _replayFirstPersonRig.transform.localRotation =
            actorFrame.HasFirstPersonRootCameraPose
                ? actorFrame.FirstPersonRootCameraLocalRotation
                : sourceRoot && sourceCamera
                    ? Quaternion.Inverse(sourceCamera.transform.rotation) * sourceRoot.rotation
                    : Quaternion.identity;
        _replayFirstPersonRig.transform.localScale =
            actorFrame.HasFirstPersonRootCameraPose
                ? actorFrame.FirstPersonRootCameraLocalScale
                : Vector3.one;
        _spawnedVisuals.Add(_replayFirstPersonRig);
        Dictionary<string, MatchReplayActorFrame> weaponFrames =
            new Dictionary<string, MatchReplayActorFrame>(StringComparer.Ordinal);
        for (int i = 0; clip != null && clip.Frames != null && i < clip.Frames.Count; i++)
        {
            MatchReplayActorFrame recorded = FindActor(clip.Frames[i], actorFrame.Slot);
            if (recorded == null || string.IsNullOrWhiteSpace(recorded.WeaponResourceId) ||
                weaponFrames.ContainsKey(recorded.WeaponResourceId))
            {
                continue;
            }
            weaponFrames.Add(recorded.WeaponResourceId, recorded);
        }
        foreach (KeyValuePair<string, MatchReplayActorFrame> pair in weaponFrames)
        {
            yield return BuildReplayFirstPersonWeaponVisual(
                pair.Value,
                _replayFirstPersonRig.transform,
                weaponRootPath);
        }
        SelectReplayFirstPersonWeapon(actorFrame.WeaponResourceId);
    }

    private IEnumerator BuildReplayFirstPersonWeaponVisual(
        MatchReplayActorFrame frame,
        Transform rigRoot,
        string weaponRootPath)
    {
        if (frame == null || !rigRoot || string.IsNullOrWhiteSpace(frame.WeaponResourceId) ||
            _replayFirstPersonWeapons.ContainsKey(frame.WeaponResourceId))
        {
            yield break;
        }
        Transform weaponRoot = weaponRootPath == "."
            ? rigRoot : rigRoot.Find(weaponRootPath);
        if (!weaponRoot) yield break;

        ResourceScope resources = _visualResources;
        Task<WeaponDefinitionSO> dataTask =
            resources.LoadAsync<WeaponDefinitionSO>(frame.WeaponResourceId);
        while (!dataTask.IsCompleted) yield return null;
        if (!dataTask.IsCompletedSuccessfully || !dataTask.Result) yield break;
        WeaponDefinitionSO weapon = dataTask.Result;
        string prefabId = weapon.Resources.FirstPersonPrefabResourceId;
        string controllerId = weapon.Animation.CharacterAnimatorControllerResourceId;
        Vector3 aimPoint = weapon.Ik.AimPointLocalPosition;
        resources.Release<WeaponDefinitionSO>(frame.WeaponResourceId);
        if (string.IsNullOrWhiteSpace(prefabId)) yield break;

        Task<GameObject> modelTask = resources.InstantiateAsync(prefabId, weaponRoot);
        Task<RuntimeAnimatorController> controllerTask = string.IsNullOrWhiteSpace(controllerId)
            ? null
            : resources.LoadAsync<RuntimeAnimatorController>(controllerId);
        while (!modelTask.IsCompleted || (controllerTask != null && !controllerTask.IsCompleted))
        {
            yield return null;
        }
        if (!modelTask.IsCompletedSuccessfully || !modelTask.Result)
        {
            if (controllerTask != null && controllerTask.IsCompletedSuccessfully &&
                controllerTask.Result)
            {
                resources.Release<RuntimeAnimatorController>(controllerId);
            }
            yield break;
        }

        GameObject model = modelTask.Result;
        model.name = "全场最佳历史第一人称枪械_" + frame.WeaponResourceId;
        PlayerPresentationFacade.PrepareExternalVisual(model);
        PlayerPresentationFacade.SetRenderersVisible(model, true);
        model.transform.SetParent(_replayCamera.transform, false);
        model.transform.localPosition = frame.HasFirstPersonWeaponCameraPose
            ? frame.FirstPersonWeaponCameraLocalPosition : Vector3.zero;
        model.transform.localRotation = frame.HasFirstPersonWeaponCameraPose
            ? frame.FirstPersonWeaponCameraLocalRotation : Quaternion.identity;
        model.transform.localScale = frame.HasFirstPersonWeaponCameraPose
            ? frame.FirstPersonWeaponCameraLocalScale : Vector3.one;

        RuntimeAnimatorController controller = controllerTask != null &&
            controllerTask.IsCompletedSuccessfully ? controllerTask.Result : null;
        Pdw90ScopeView scope = model.GetComponent<Pdw90ScopeView>();
        if (scope) scope.InitializeReplay(_replayCamera, aimPoint);
        _replayFirstPersonWeapons.Add(
            frame.WeaponResourceId,
            new ReplayFirstPersonWeaponVisual
            {
                Model = model.transform,
                WeaponAnimator = model.GetComponentInChildren<Animator>(true),
                CharacterController = controller,
                ScopeView = scope
            });
        model.SetActive(false);
        _spawnedVisuals.Add(model);
    }

    private void SelectReplayFirstPersonWeapon(string weaponResourceId)
    {
        if (string.Equals(
            _activeReplayFirstPersonWeaponId,
            weaponResourceId,
            StringComparison.Ordinal) && _replayFirstPersonWeaponModel)
        {
            return;
        }
        if (_replayFirstPersonWeaponModel)
        {
            _replayFirstPersonWeaponModel.gameObject.SetActive(false);
        }
        _replayScopeView?.SetReplayState(0f, false);
        _replayFirstPersonWeaponModel = null;
        _replayFirstPersonWeaponAnimator = null;
        _replayFirstPersonWeaponUsesCameraPose = false;
        _replayScopeView = null;
        _activeReplayFirstPersonWeaponId = string.Empty;
        if (string.IsNullOrWhiteSpace(weaponResourceId) ||
            !_replayFirstPersonWeapons.TryGetValue(
                weaponResourceId,
                out ReplayFirstPersonWeaponVisual visual) || visual == null || !visual.Model)
        {
            return;
        }

        _activeReplayFirstPersonWeaponId = weaponResourceId;
        _replayFirstPersonWeaponModel = visual.Model;
        _replayFirstPersonWeaponAnimator = visual.WeaponAnimator;
        _replayScopeView = visual.ScopeView;
        _replayFirstPersonWeaponUsesCameraPose = true;
        if (_replayFirstPersonAnimator && visual.CharacterController &&
            _replayFirstPersonAnimator.runtimeAnimatorController != visual.CharacterController)
        {
            _replayFirstPersonAnimator.runtimeAnimatorController = visual.CharacterController;
            _replayFirstPersonAnimator.Rebind();
            _replayFirstPersonAnimator.Update(0f);
        }
        _replayFirstPersonWeaponModel.gameObject.SetActive(true);
    }

    private IEnumerator ConfigureReplayFirstPersonOptic(MatchReplayActorFrame actorFrame)
    {
        _replayScopeView = _replayFirstPersonWeaponModel
            ? _replayFirstPersonWeaponModel.GetComponent<Pdw90ScopeView>()
            : null;
        if (!_replayScopeView || actorFrame == null ||
            string.IsNullOrWhiteSpace(actorFrame.WeaponResourceId))
        {
            yield break;
        }

        Task<WeaponDefinitionSO> dataTask = _visualResources.LoadAsync<WeaponDefinitionSO>(
            actorFrame.WeaponResourceId);
        while (!dataTask.IsCompleted) yield return null;
        if (!dataTask.IsCompletedSuccessfully || !dataTask.Result) yield break;
        WeaponDefinitionSO weapon = dataTask.Result;
        _replayScopeView.InitializeReplay(
            _replayCamera,
            weapon.Ik.AimPointLocalPosition);
        _visualResources.Release<WeaponDefinitionSO>(actorFrame.WeaponResourceId);
    }

    private void ConfigureReplayFirstPersonWeaponCameraPose(
        MatchReplayActorFrame actorFrame)
    {
        _replayFirstPersonWeaponUsesCameraPose = false;
        if (actorFrame == null || !_replayCamera || !_replayFirstPersonWeaponModel ||
            !actorFrame.HasFirstPersonWeaponCameraPose)
        {
            return;
        }
        _replayFirstPersonWeaponModel.SetParent(_replayCamera.transform, false);
        _replayFirstPersonWeaponModel.localPosition =
            actorFrame.FirstPersonWeaponCameraLocalPosition;
        _replayFirstPersonWeaponModel.localRotation =
            actorFrame.FirstPersonWeaponCameraLocalRotation;
        _replayFirstPersonWeaponModel.localScale =
            actorFrame.FirstPersonWeaponCameraLocalScale;
        if (!_spawnedVisuals.Contains(_replayFirstPersonWeaponModel.gameObject))
        {
            _spawnedVisuals.Add(_replayFirstPersonWeaponModel.gameObject);
        }
        _replayFirstPersonWeaponUsesCameraPose = true;
    }

    private IEnumerator ConfigureReplayThirdPersonWeapon(
        MatchReplayActorFrame frame,
        MatchParticipant participant,
        GameObject actor)
    {
        if (frame == null || !actor || !frame.HasThirdPersonWeaponPose ||
            string.IsNullOrWhiteSpace(frame.WeaponResourceId)) yield break;
        PlayerWeaponInventoryCtrl inventory = participant != null && participant.Info
            ? participant.Info.GetComponent<PlayerWeaponInventoryCtrl>() : null;
        if (inventory && string.Equals(
            inventory.CurrentWeaponResourceId,
            frame.WeaponResourceId,
            StringComparison.Ordinal))
        {
            GameObject cloned = CloneCurrentThirdPersonWeapon(
                participant,
                actor,
                "回放枪械");
            if (cloned)
            {
                cloned.transform.localPosition = frame.ThirdPersonWeaponHandLocalPosition;
                cloned.transform.localRotation = frame.ThirdPersonWeaponHandLocalRotation;
                cloned.transform.localScale = frame.ThirdPersonWeaponHandLocalScale;
                _replayThirdPersonWeapons[frame.Slot] = cloned;
            }
            yield break;
        }
        Animator animator = actor.GetComponentInChildren<Animator>(true);
        Transform hand = animator && animator.isHuman
            ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (!hand) yield break;
        Task<WeaponDefinitionSO> dataTask = _visualResources.LoadAsync<WeaponDefinitionSO>(
            frame.WeaponResourceId);
        while (!dataTask.IsCompleted) yield return null;
        if (!dataTask.IsCompletedSuccessfully || !dataTask.Result) yield break;
        WeaponDefinitionSO weapon = dataTask.Result;
        string prefabId = weapon.Resources.WorldModelPrefabResourceId;
        _visualResources.Release<WeaponDefinitionSO>(frame.WeaponResourceId);
        if (string.IsNullOrWhiteSpace(prefabId)) yield break;
        Task<GameObject> modelTask = _visualResources.InstantiateAsync(prefabId, hand);
        while (!modelTask.IsCompleted) yield return null;
        if (!modelTask.IsCompletedSuccessfully || !modelTask.Result) yield break;
        GameObject model = modelTask.Result;
        model.name = "回放枪械_" + model.name;
        model.transform.localPosition = frame.ThirdPersonWeaponHandLocalPosition;
        model.transform.localRotation = frame.ThirdPersonWeaponHandLocalRotation;
        model.transform.localScale = frame.ThirdPersonWeaponHandLocalScale;
        PlayerPresentationFacade.PrepareExternalVisual(model);
        PlayerPresentationFacade.SetRenderersVisible(model, true);
        _replayThirdPersonWeapons[frame.Slot] = model;
        _spawnedVisuals.Add(model);
    }

    private IEnumerator ConfigureReplayFirstPersonWeapon(
        MatchReplayActorFrame frame,
        Transform rigRoot,
        string weaponRootPath)
    {
        if (frame == null || !rigRoot || !frame.HasFirstPersonWeaponPose ||
            string.IsNullOrWhiteSpace(frame.WeaponResourceId)) yield break;
        Transform weaponRoot = weaponRootPath == "."
            ? rigRoot : rigRoot.Find(weaponRootPath);
        if (!weaponRoot) yield break;
        Task<WeaponDefinitionSO> dataTask = _visualResources.LoadAsync<WeaponDefinitionSO>(
            frame.WeaponResourceId);
        while (!dataTask.IsCompleted) yield return null;
        if (!dataTask.IsCompletedSuccessfully || !dataTask.Result) yield break;
        WeaponDefinitionSO weapon = dataTask.Result;
        string prefabId = weapon.Resources.FirstPersonPrefabResourceId;
        _visualResources.Release<WeaponDefinitionSO>(frame.WeaponResourceId);
        if (string.IsNullOrWhiteSpace(prefabId)) yield break;
        Task<GameObject> modelTask = _visualResources.InstantiateAsync(prefabId, weaponRoot);
        while (!modelTask.IsCompleted) yield return null;
        if (!modelTask.IsCompletedSuccessfully || !modelTask.Result) yield break;
        GameObject model = modelTask.Result;
        model.name = "全场最佳历史第一人称枪械";
        model.transform.localPosition = frame.FirstPersonWeaponLocalPosition;
        model.transform.localRotation = frame.FirstPersonWeaponLocalRotation;
        model.transform.localScale = frame.FirstPersonWeaponLocalScale;
        PlayerPresentationFacade.PrepareExternalVisual(model);
        PlayerPresentationFacade.SetRenderersVisible(model, true);
        _replayFirstPersonWeaponAnimator = model.GetComponentInChildren<Animator>(true);
        _replayFirstPersonWeaponModel = model.transform;
        _spawnedVisuals.Add(model);
    }

    private static T FindRelativeComponent<T>(Transform root, string path)
        where T : Component
    {
        if (!root || string.IsNullOrEmpty(path)) return null;
        Transform target = path == "." ? root : root.Find(path);
        return target ? target.GetComponent<T>() : null;
    }

    private void ApplyReplayBomb(
        MatchReplayFrame current,
        MatchReplayFrame next,
        float blend,
        int highlightSlot)
    {
        if (!_replayBombView)
        {
            return;
        }

        MatchReplayBombFrame bomb = current.Bomb;
        MatchReplayActorFrame carrier = bomb != null && bomb.CarrierSlot >= 0
            ? FindActor(current, bomb.CarrierSlot) : null;
        bool selected = carrier != null && carrier.IsBombSelected;
        bool firstPerson = selected && bomb.CarrierSlot == highlightSlot &&
            !carrier.IsThirdPerson;
        Animator defuserAnimator = null;
        Transform defuserRoot = null;
        if (bomb != null && bomb.DefuserSlot >= 0)
        {
            _replayBodyAnimators.TryGetValue(bomb.DefuserSlot, out defuserAnimator);
            if (_replayVisuals.TryGetValue(
                bomb.DefuserSlot, out GameObject defuserVisual) && defuserVisual)
            {
                defuserRoot = defuserVisual.transform;
            }
            MatchReplayActorFrame defuser = FindActor(current, bomb.DefuserSlot);
            if (bomb.DefuserSlot == highlightSlot && defuser != null &&
                !defuser.IsThirdPerson && _replayFirstPersonAnimator &&
                _replayFirstPersonRig)
            {
                defuserAnimator = _replayFirstPersonAnimator;
                defuserRoot = _replayFirstPersonRig.transform;
            }
        }
        _replayBombView.Apply(
            bomb, next.Bomb, blend, selected, firstPerson,
            defuserAnimator, defuserRoot);
    }

    private void ApplyReplayActorFrames(
        MatchReplayFrame current,
        MatchReplayFrame next,
        float blend)
    {
        _pendingReplayUpperBodyPitch.Clear();
        _replayHighlightMeleeActive = false;
        for (int i = 0; i < current.Actors.Count; i++)
        {
            MatchReplayActorFrame currentActor = current.Actors[i];
            if (!_replayVisuals.TryGetValue(currentActor.Slot, out GameObject visual) || !visual)
            {
                continue;
            }
            MatchReplayActorFrame nextActor = FindActor(next, currentActor.Slot) ?? currentActor;
            float poseBlend = MatchReplayPoseUtility.CanInterpolate(
                currentActor,
                nextActor,
                next.Time - current.Time,
                current.MatchState == next.MatchState)
                ? blend
                : 0f;
            Transform trajectoryRoot = _replayTrajectoryRoots.TryGetValue(
                currentActor.Slot,
                out Transform recordedTrajectoryRoot)
                ? recordedTrajectoryRoot
                : visual.transform;
            trajectoryRoot.SetPositionAndRotation(
                Vector3.Lerp(currentActor.Position, nextActor.Position, poseBlend),
                Quaternion.Slerp(currentActor.Rotation, nextActor.Rotation, poseBlend));
            visual.SetActive(true);
            if (_replayThirdPersonWeapons.TryGetValue(
                currentActor.Slot, out GameObject thirdPersonWeapon) && thirdPersonWeapon)
            {
                thirdPersonWeapon.SetActive(!currentActor.IsBombSelected);
            }
            if (_replayDeadSlots.Contains(currentActor.Slot)) continue;
            Animator animator = _replayBodyAnimators.TryGetValue(
                currentActor.Slot,
                out Animator recordedAnimator)
                ? recordedAnimator
                : visual.GetComponentInChildren<Animator>(true);
            PlayerAnimationFrame animationFrame = new PlayerAnimationFrame(
                Vector2.Lerp(currentActor.Move, nextActor.Move, blend),
                Mathf.Lerp(currentActor.MoveSpeed, nextActor.MoveSpeed, blend),
                currentActor.IsGrounded,
                Mathf.Lerp(currentActor.VerticalSpeed, nextActor.VerticalSpeed, blend),
                currentActor.IsSprinting,
                Mathf.Lerp(currentActor.AimProgress, nextActor.AimProgress, blend),
                currentActor.IsVaulting,
                currentActor.IsSliding);
            if (_replayAnimationViews.TryGetValue(
                currentActor.Slot,
                out PlayerAnimationView animationView) && animationView)
            {
                animationView.SetBombCarryPresentation(
                    currentActor.IsBombSelected,
                    currentActor.IsBombPlanting);
                animationView.ApplyFrame(animationFrame);
            }
            ApplyAnimatorLayersInterpolated(
                animator,
                currentActor.AnimatorLayerStateHashes,
                currentActor.AnimatorLayerNormalizedTimes,
                nextActor.AnimatorLayerStateHashes,
                nextActor.AnimatorLayerNormalizedTimes,
                blend);
            _pendingReplayUpperBodyPitch[currentActor.Slot] = Mathf.LerpAngle(
                currentActor.ThirdPersonUpperBodyPitch,
                nextActor.ThirdPersonUpperBodyPitch,
                poseBlend);
            ApplyReplayMeleePresentation(currentActor, nextActor, poseBlend);
            if (currentActor.Slot == _replayHighlightSlot && _replayFirstPersonRig)
            {
                SelectReplayFirstPersonWeapon(currentActor.WeaponResourceId);
                bool sameFirstPersonWeapon = string.Equals(
                    currentActor.WeaponResourceId,
                    nextActor.WeaponResourceId,
                    StringComparison.Ordinal);
                MatchReplayActorFrame nextWeaponActor = sameFirstPersonWeapon
                    ? nextActor
                    : currentActor;
                float weaponBlend = sameFirstPersonWeapon ? blend : 0f;
                if (currentActor.HasFirstPersonRootCameraPose)
                {
                    Vector3 nextRootPosition = nextActor.HasFirstPersonRootCameraPose
                        ? nextActor.FirstPersonRootCameraLocalPosition
                        : currentActor.FirstPersonRootCameraLocalPosition;
                    Quaternion nextRootRotation = nextActor.HasFirstPersonRootCameraPose
                        ? nextActor.FirstPersonRootCameraLocalRotation
                        : currentActor.FirstPersonRootCameraLocalRotation;
                    Vector3 nextRootScale = nextActor.HasFirstPersonRootCameraPose
                        ? nextActor.FirstPersonRootCameraLocalScale
                        : currentActor.FirstPersonRootCameraLocalScale;
                    _replayFirstPersonRig.transform.localPosition = Vector3.Lerp(
                        currentActor.FirstPersonRootCameraLocalPosition,
                        nextRootPosition,
                        blend);
                    _replayFirstPersonRig.transform.localRotation = Quaternion.Slerp(
                        currentActor.FirstPersonRootCameraLocalRotation,
                        nextRootRotation,
                        blend);
                    _replayFirstPersonRig.transform.localScale = Vector3.Lerp(
                        currentActor.FirstPersonRootCameraLocalScale,
                        nextRootScale,
                        blend);
                }
                if (_replayFirstPersonAnimator &&
                    _replayFirstPersonAnimator.gameObject.activeInHierarchy)
                {
                    _replayFirstPersonView?.ApplyFrame(animationFrame);
                    ApplyAnimatorLayersInterpolated(
                        _replayFirstPersonAnimator,
                        currentActor.FirstPersonLayerStateHashes,
                        currentActor.FirstPersonLayerNormalizedTimes,
                        nextWeaponActor.FirstPersonLayerStateHashes,
                        nextWeaponActor.FirstPersonLayerNormalizedTimes,
                        weaponBlend);
                }
                if (_replayFirstPersonWeaponAnimator &&
                    _replayFirstPersonWeaponAnimator.gameObject.activeInHierarchy)
                    ApplyAnimatorStateInterpolated(
                        _replayFirstPersonWeaponAnimator,
                        currentActor.FirstPersonWeaponStateHash,
                        currentActor.FirstPersonWeaponNormalizedTime,
                        nextWeaponActor.FirstPersonWeaponStateHash,
                        nextWeaponActor.FirstPersonWeaponNormalizedTime,
                        weaponBlend);
                if (_replayFirstPersonWeaponMount &&
                    currentActor.HasFirstPersonWeaponMountPose)
                {
                    if (_replayFirstPersonAnimatorTransform &&
                        currentActor.HasFirstPersonAnimatorPose)
                    {
                        ApplyInterpolatedLocalPose(
                            _replayFirstPersonAnimatorTransform,
                            currentActor.FirstPersonAnimatorLocalPosition,
                            currentActor.FirstPersonAnimatorLocalRotation,
                            currentActor.FirstPersonAnimatorLocalScale,
                            nextWeaponActor.HasFirstPersonAnimatorPose
                                ? nextWeaponActor.FirstPersonAnimatorLocalPosition
                                : currentActor.FirstPersonAnimatorLocalPosition,
                            nextWeaponActor.HasFirstPersonAnimatorPose
                                ? nextWeaponActor.FirstPersonAnimatorLocalRotation
                                : currentActor.FirstPersonAnimatorLocalRotation,
                            nextWeaponActor.HasFirstPersonAnimatorPose
                                ? nextWeaponActor.FirstPersonAnimatorLocalScale
                                : currentActor.FirstPersonAnimatorLocalScale,
                            weaponBlend);
                    }
                    ApplyInterpolatedLocalPose(
                        _replayFirstPersonWeaponMount,
                        currentActor.FirstPersonWeaponMountLocalPosition,
                        currentActor.FirstPersonWeaponMountLocalRotation,
                        currentActor.FirstPersonWeaponMountLocalScale,
                        nextWeaponActor.HasFirstPersonWeaponMountPose
                            ? nextWeaponActor.FirstPersonWeaponMountLocalPosition
                            : currentActor.FirstPersonWeaponMountLocalPosition,
                        nextWeaponActor.HasFirstPersonWeaponMountPose
                            ? nextWeaponActor.FirstPersonWeaponMountLocalRotation
                            : currentActor.FirstPersonWeaponMountLocalRotation,
                        nextWeaponActor.HasFirstPersonWeaponMountPose
                            ? nextWeaponActor.FirstPersonWeaponMountLocalScale
                            : currentActor.FirstPersonWeaponMountLocalScale,
                        weaponBlend);
                    if (!_replayFirstPersonWeaponUsesCameraPose &&
                        _replayFirstPersonWeaponModel &&
                        currentActor.HasFirstPersonWeaponPose)
                    {
                        ApplyInterpolatedLocalPose(
                            _replayFirstPersonWeaponModel,
                            currentActor.FirstPersonWeaponLocalPosition,
                            currentActor.FirstPersonWeaponLocalRotation,
                            currentActor.FirstPersonWeaponLocalScale,
                            nextWeaponActor.HasFirstPersonWeaponPose
                                ? nextWeaponActor.FirstPersonWeaponLocalPosition
                                : currentActor.FirstPersonWeaponLocalPosition,
                            nextWeaponActor.HasFirstPersonWeaponPose
                                ? nextWeaponActor.FirstPersonWeaponLocalRotation
                                : currentActor.FirstPersonWeaponLocalRotation,
                            nextWeaponActor.HasFirstPersonWeaponPose
                                ? nextWeaponActor.FirstPersonWeaponLocalScale
                                : currentActor.FirstPersonWeaponLocalScale,
                            weaponBlend);
                    }
                    if (_replayFirstPersonWeaponHand)
                    {
                        ApplyInterpolatedLocalPose(
                            _replayFirstPersonWeaponHand,
                            currentActor.FirstPersonWeaponHandLocalPosition,
                            currentActor.FirstPersonWeaponHandLocalRotation,
                            currentActor.FirstPersonWeaponHandLocalScale,
                            nextWeaponActor.HasFirstPersonWeaponMountPose
                                ? nextWeaponActor.FirstPersonWeaponHandLocalPosition
                                : currentActor.FirstPersonWeaponHandLocalPosition,
                            nextWeaponActor.HasFirstPersonWeaponMountPose
                                ? nextWeaponActor.FirstPersonWeaponHandLocalRotation
                                : currentActor.FirstPersonWeaponHandLocalRotation,
                            nextWeaponActor.HasFirstPersonWeaponMountPose
                                ? nextWeaponActor.FirstPersonWeaponHandLocalScale
                                : currentActor.FirstPersonWeaponHandLocalScale,
                            weaponBlend);
                    }
                    if (_replayFirstPersonWeaponIkRoot)
                    {
                        ApplyInterpolatedLocalPose(
                            _replayFirstPersonWeaponIkRoot,
                            currentActor.FirstPersonWeaponIkRootLocalPosition,
                            currentActor.FirstPersonWeaponIkRootLocalRotation,
                            currentActor.FirstPersonWeaponIkRootLocalScale,
                            nextWeaponActor.HasFirstPersonWeaponMountPose
                                ? nextWeaponActor.FirstPersonWeaponIkRootLocalPosition
                                : currentActor.FirstPersonWeaponIkRootLocalPosition,
                            nextWeaponActor.HasFirstPersonWeaponMountPose
                                ? nextWeaponActor.FirstPersonWeaponIkRootLocalRotation
                                : currentActor.FirstPersonWeaponIkRootLocalRotation,
                            nextWeaponActor.HasFirstPersonWeaponMountPose
                                ? nextWeaponActor.FirstPersonWeaponIkRootLocalScale
                                : currentActor.FirstPersonWeaponIkRootLocalScale,
                            weaponBlend);
                    }
                }
                if (_replayFirstPersonWeaponUsesCameraPose &&
                    _replayFirstPersonWeaponModel &&
                    currentActor.HasFirstPersonWeaponCameraPose)
                {
                    Vector3 nextPosition = nextWeaponActor.HasFirstPersonWeaponCameraPose
                        ? nextWeaponActor.FirstPersonWeaponCameraLocalPosition
                        : currentActor.FirstPersonWeaponCameraLocalPosition;
                    Quaternion nextRotation = nextWeaponActor.HasFirstPersonWeaponCameraPose
                        ? nextWeaponActor.FirstPersonWeaponCameraLocalRotation
                        : currentActor.FirstPersonWeaponCameraLocalRotation;
                    Vector3 nextScale = nextWeaponActor.HasFirstPersonWeaponCameraPose
                        ? nextWeaponActor.FirstPersonWeaponCameraLocalScale
                        : currentActor.FirstPersonWeaponCameraLocalScale;
                    ApplyInterpolatedLocalPose(
                        _replayFirstPersonWeaponModel,
                        currentActor.FirstPersonWeaponCameraLocalPosition,
                        currentActor.FirstPersonWeaponCameraLocalRotation,
                        currentActor.FirstPersonWeaponCameraLocalScale,
                        nextPosition,
                        nextRotation,
                        nextScale,
                        weaponBlend);
                }
                _pendingFirstPersonBoneFrame = currentActor;
                _pendingFirstPersonBoneNextFrame = nextWeaponActor;
                _pendingFirstPersonBoneBlend = sameFirstPersonWeapon ? poseBlend : 0f;
            }
        }
    }

    private void ApplyReplayMeleePresentation(
        MatchReplayActorFrame current,
        MatchReplayActorFrame next,
        float blend)
    {
        if (current == null || !_replayMeleeVisuals.TryGetValue(
            current.Slot,
            out ReplayMeleeVisual visual) || visual == null)
        {
            return;
        }

        bool active = current.IsAlive && !_replayDeadSlots.Contains(current.Slot) &&
            current.IsMeleeActive;
        float progress = current.MeleeProgress;
        if (active && next != null && next.IsMeleeActive && next.IsAlive)
        {
            progress = Mathf.Lerp(current.MeleeProgress, next.MeleeProgress, blend);
        }
        progress = Mathf.Clamp01(progress);

        if (active && !visual.WasActive && _replayAnimationViews.TryGetValue(
            current.Slot,
            out PlayerAnimationView animationView) && animationView)
        {
            float speed = _replayMeleeWeapon && _replayMeleeWeapon.Melee != null
                ? _replayMeleeWeapon.Melee.ThirdPersonAnimationSpeed
                : 1f;
            animationView.StartPunch(speed);
        }
        else if (!active && visual.WasActive && _replayAnimationViews.TryGetValue(
            current.Slot,
            out PlayerAnimationView finishedView) && finishedView)
        {
            finishedView.FinishPunch();
        }

        bool highlight = current.Slot == _replayHighlightSlot;
        bool firstPersonMelee = active && highlight && !current.IsThirdPerson;
        bool thirdPersonMelee = active && (!highlight || current.IsThirdPerson);
        if (visual.FirstPersonBlade)
        {
            visual.FirstPersonBlade.SetActive(firstPersonMelee);
            if (firstPersonMelee && _replayMeleeWeapon &&
                _replayMeleeWeapon.Melee != null)
            {
                PlayerAnimationCtrl.ApplyFirstPersonMeleePose(
                    visual.FirstPersonBlade.transform,
                    _replayMeleeWeapon.Melee,
                    progress * _replayMeleeWeapon.Melee.ActionDuration);
            }
        }
        if (visual.ThirdPersonBlade)
        {
            bool delayElapsed = !_replayMeleeWeapon || _replayMeleeWeapon.Melee == null ||
                progress * _replayMeleeWeapon.Melee.ActionDuration >=
                _replayMeleeWeapon.Melee.ThirdPersonWeaponShowDelay;
            visual.ThirdPersonBlade.SetActive(thirdPersonMelee && delayElapsed);
        }
        if (_replayThirdPersonWeapons.TryGetValue(
            current.Slot,
            out GameObject thirdPersonWeapon) && thirdPersonWeapon)
        {
            thirdPersonWeapon.SetActive(!active);
        }
        if (highlight)
        {
            _replayHighlightMeleeActive = active;
        }
        visual.WasActive = active;
    }

    private void HideReplayMeleePresentation(int slot)
    {
        if (!_replayMeleeVisuals.TryGetValue(slot, out ReplayMeleeVisual visual) ||
            visual == null)
        {
            return;
        }
        if (visual.FirstPersonBlade) visual.FirstPersonBlade.SetActive(false);
        if (visual.ThirdPersonBlade) visual.ThirdPersonBlade.SetActive(false);
        visual.WasActive = false;
        if (slot == _replayHighlightSlot) _replayHighlightMeleeActive = false;
    }

    private void CacheReplayFirstPersonProceduralBones(MatchReplayActorFrame frame)
    {
        _replayFirstPersonProceduralBones = Array.Empty<Transform>();
        if (!_replayFirstPersonAnimatorTransform || frame == null ||
            frame.FirstPersonProceduralBonePaths == null)
        {
            return;
        }

        string[] paths = frame.FirstPersonProceduralBonePaths;
        _replayFirstPersonProceduralBones = new Transform[paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            _replayFirstPersonProceduralBones[i] = string.IsNullOrEmpty(paths[i])
                ? _replayFirstPersonAnimatorTransform
                : _replayFirstPersonAnimatorTransform.Find(paths[i]);
        }
    }

    private void ApplyReplayFirstPersonProceduralBones(
        MatchReplayActorFrame current,
        MatchReplayActorFrame next,
        float blend)
    {
        if ((_replayFirstPersonProceduralBones == null ||
            _replayFirstPersonProceduralBones.Length == 0) &&
            current != null && current.FirstPersonProceduralBonePaths != null &&
            current.FirstPersonProceduralBonePaths.Length > 0)
        {
            CacheReplayFirstPersonProceduralBones(current);
        }
        if (current == null || _replayFirstPersonProceduralBones == null ||
            current.FirstPersonProceduralBoneLocalPositions == null ||
            current.FirstPersonProceduralBoneLocalRotations == null ||
            current.FirstPersonProceduralBoneLocalScales == null)
        {
            return;
        }

        int count = Mathf.Min(
            _replayFirstPersonProceduralBones.Length,
            Mathf.Min(
                current.FirstPersonProceduralBoneLocalPositions.Length,
                Mathf.Min(
                    current.FirstPersonProceduralBoneLocalRotations.Length,
                    current.FirstPersonProceduralBoneLocalScales.Length)));
        bool nextCompatible = HasCompatibleProceduralBones(current, next, count);
        for (int i = 0; i < count; i++)
        {
            Transform bone = _replayFirstPersonProceduralBones[i];
            if (!bone) continue;
            Vector3 nextPosition = nextCompatible
                ? next.FirstPersonProceduralBoneLocalPositions[i]
                : current.FirstPersonProceduralBoneLocalPositions[i];
            Quaternion nextRotation = nextCompatible
                ? next.FirstPersonProceduralBoneLocalRotations[i]
                : current.FirstPersonProceduralBoneLocalRotations[i];
            Vector3 nextScale = nextCompatible
                ? next.FirstPersonProceduralBoneLocalScales[i]
                : current.FirstPersonProceduralBoneLocalScales[i];
            ApplyInterpolatedLocalPose(
                bone,
                current.FirstPersonProceduralBoneLocalPositions[i],
                current.FirstPersonProceduralBoneLocalRotations[i],
                current.FirstPersonProceduralBoneLocalScales[i],
                nextPosition,
                nextRotation,
                nextScale,
                blend);
        }
    }

    private static bool HasCompatibleProceduralBones(
        MatchReplayActorFrame current,
        MatchReplayActorFrame next,
        int count)
    {
        if (next == null || next.FirstPersonProceduralBonePaths == null ||
            next.FirstPersonProceduralBoneLocalPositions == null ||
            next.FirstPersonProceduralBoneLocalRotations == null ||
            next.FirstPersonProceduralBoneLocalScales == null ||
            next.FirstPersonProceduralBonePaths.Length < count ||
            next.FirstPersonProceduralBoneLocalPositions.Length < count ||
            next.FirstPersonProceduralBoneLocalRotations.Length < count ||
            next.FirstPersonProceduralBoneLocalScales.Length < count)
        {
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            if (!string.Equals(
                current.FirstPersonProceduralBonePaths[i],
                next.FirstPersonProceduralBonePaths[i],
                StringComparison.Ordinal))
            {
                return false;
            }
        }
        return true;
    }

    private static void ApplyAnimatorLayersInterpolated(
        Animator animator,
        int[] currentHashes,
        float[] currentTimes,
        int[] nextHashes,
        float[] nextTimes,
        float blend)
    {
        if (!animator || currentHashes == null || currentTimes == null) return;
        int count = Mathf.Min(
            animator.layerCount,
            Mathf.Min(currentHashes.Length, currentTimes.Length));
        for (int layer = 0; layer < count; layer++)
        {
            int currentHash = currentHashes[layer];
            float currentTime = currentTimes[layer];
            int nextHash = nextHashes != null && layer < nextHashes.Length
                ? nextHashes[layer]
                : currentHash;
            float nextTime = nextTimes != null && layer < nextTimes.Length
                ? nextTimes[layer]
                : currentTime;
            int hash = currentHash == nextHash || blend < 0.5f
                ? currentHash
                : nextHash;
            float time = currentHash == nextHash
                ? Mathf.LerpUnclamped(currentTime, nextTime, blend)
                : blend < 0.5f ? currentTime : nextTime;
            ApplyAnimatorState(animator, hash, time, layer, false);
        }
        animator.Update(0f);
    }

    private static void ApplyInterpolatedLocalPose(
        Transform target,
        Vector3 currentPosition,
        Quaternion currentRotation,
        Vector3 currentScale,
        Vector3 nextPosition,
        Quaternion nextRotation,
        Vector3 nextScale,
        float blend)
    {
        if (!target) return;
        target.localPosition = Vector3.Lerp(currentPosition, nextPosition, blend);
        target.localRotation = Quaternion.Slerp(currentRotation, nextRotation, blend);
        target.localScale = Vector3.Lerp(currentScale, nextScale, blend);
    }

    private static void ApplyAnimatorStateInterpolated(
        Animator animator,
        int currentHash,
        float currentTime,
        int nextHash,
        float nextTime,
        float blend)
    {
        int hash = currentHash == nextHash || blend < 0.5f
            ? currentHash
            : nextHash;
        float time = currentHash == nextHash
            ? Mathf.LerpUnclamped(currentTime, nextTime, blend)
            : blend < 0.5f ? currentTime : nextTime;
        ApplyAnimatorState(animator, hash, time);
    }

    private static void ApplyAnimatorState(
        Animator animator,
        int hash,
        float normalizedTime,
        int layer = 0,
        bool update = true)
    {
        if (!animator || hash == 0 || layer >= animator.layerCount ||
            !animator.HasState(layer, hash)) return;
        animator.Play(hash, layer, normalizedTime);
        if (update) animator.Update(0f);
    }

    private GameObject CloneCurrentThirdPersonWeapon(
        MatchParticipant participant,
        GameObject actor,
        string namePrefix)
    {
        if (participant == null || !participant.Info || !actor) return null;
        GameObject model = PlayerPresentationFacade.CloneCurrentThirdPersonWeapon(
            participant.Info,
            actor,
            namePrefix);
        if (!model) return null;
        _spawnedVisuals.Add(model);
        return model;
    }

    private void InitializeReplayDeadActors(MatchReplayFrame firstFrame)
    {
        if (firstFrame == null || firstFrame.Actors == null) return;
        for (int i = 0; i < firstFrame.Actors.Count; i++)
        {
            MatchReplayActorFrame actor = firstFrame.Actors[i];
            if (actor != null && !actor.IsAlive)
                ActivateReplayRagdoll(actor.Slot, false, Vector3.zero, Vector3.zero, 0f);
        }
    }

    private void TriggerReplayDeath(MatchReplayEvent replayEvent)
    {
        ActivateReplayRagdoll(
            replayEvent.VictimSlot,
            true,
            replayEvent.HitPoint,
            replayEvent.HitDirection,
            replayEvent.Damage);
    }

    private void RestoreReplayRespawnedActors(MatchReplayFrame frame)
    {
        for (int i = 0; frame.Actors != null && i < frame.Actors.Count; i++)
        {
            MatchReplayActorFrame actor = frame.Actors[i];
            if (actor != null && actor.IsAlive && _replayDeadSlots.Contains(actor.Slot))
            {
                RestoreReplayActor(actor.Slot);
            }
        }
    }

    private void RestoreReplayActor(int slot)
    {
        if (!_replayDeadSlots.Remove(slot) ||
            !_replayVisuals.TryGetValue(slot, out GameObject visual) || !visual)
        {
            return;
        }

        PlayerRagdollCtrl ragdoll = visual.GetComponent<PlayerRagdollCtrl>();
        if (ragdoll)
        {
            ragdoll.StandUp();
        }
        if (_replayBodyAnimators.TryGetValue(slot, out Animator animator) && animator)
        {
            animator.enabled = true;
            animator.Rebind();
            animator.Update(0f);
        }
    }

    private void ActivateReplayRagdoll(
        int victimSlot,
        bool applyImpulse,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float damage)
    {
        if (victimSlot == _replayHighlightSlot)
        {
            if (_replayFirstPersonRig) _replayFirstPersonRig.SetActive(false);
            if (_replayFirstPersonWeaponModel)
                _replayFirstPersonWeaponModel.gameObject.SetActive(false);
            _replayScopeView?.SetReplayState(0f, false);
        }
        HideReplayMeleePresentation(victimSlot);
        if (!_replayVisuals.TryGetValue(victimSlot, out GameObject visual) ||
            !visual || !_replayDeadSlots.Add(victimSlot)) return;
        Animator animator = visual.GetComponentInChildren<Animator>(true);
        if (!animator || !animator.isHuman)
        {
            _replayDeadSlots.Remove(victimSlot);
            return;
        }
        PlayerRagdollCtrl ragdoll = visual.GetComponent<PlayerRagdollCtrl>();
        if (!ragdoll)
        {
            bool wasActive = visual.activeSelf;
            visual.SetActive(false);
            ragdoll = visual.AddComponent<PlayerRagdollCtrl>();
            ragdoll.ConfigureBodyAnimatorBeforeActivation(animator);
            visual.SetActive(wasActive);
        }
        if (applyImpulse) ragdoll.Fall(hitPoint, hitDirection, damage);
        else ragdoll.FallWithoutImpulse();
    }

    private IEnumerator PreloadReplayShotAudio(MatchReplayClip clip)
    {
        if (clip == null || clip.Events == null)
        {
            yield break;
        }

        ResourceScope resources = _visualResources;
        for (int eventIndex = 0; eventIndex < clip.Events.Count; eventIndex++)
        {
            MatchReplayEvent replayEvent = clip.Events[eventIndex];
            string weaponId = replayEvent.WeaponResourceId;
            if (replayEvent.Type != MatchReplayEventType.Shot ||
                string.IsNullOrWhiteSpace(weaponId) ||
                _replayShotAudio.ContainsKey(weaponId))
            {
                continue;
            }

            ReplayShotAudio shotAudio = new ReplayShotAudio();
            _replayShotAudio.Add(weaponId, shotAudio);
            Task<WeaponDefinitionSO> weaponTask =
                resources.LoadAsync<WeaponDefinitionSO>(weaponId);
            while (!weaponTask.IsCompleted) yield return null;
            if (!weaponTask.IsCompletedSuccessfully || !weaponTask.Result)
            {
                continue;
            }

            WeaponDefinitionSO weapon = weaponTask.Result;
            ReplayShotVisual shotVisual = new ReplayShotVisual
            {
                MuzzleFlashResourceId = weapon.Effects.MuzzleFlashResourceId,
                MuzzleSmokeResourceId = weapon.Effects.MuzzleSmokeResourceId,
                ProjectileSpeed = Mathf.Max(0.01f, weapon.Damage.ProjectileSpeed),
                MaximumDistance = Mathf.Max(0f, weapon.Damage.MaximumHitRange)
            };
            _replayShotVisuals.Add(weaponId, shotVisual);
            string tracerId = weapon.Effects.TracerResourceId;
            if (!string.IsNullOrWhiteSpace(tracerId))
            {
                if (!_replayTracerPrefabs.TryGetValue(tracerId, out GameObject tracerPrefab))
                {
                    Task<GameObject> tracerTask = resources.LoadAsync<GameObject>(tracerId);
                    while (!tracerTask.IsCompleted) yield return null;
                    tracerPrefab = tracerTask.IsCompletedSuccessfully
                        ? tracerTask.Result : null;
                    _replayTracerPrefabs.Add(tracerId, tracerPrefab);
                }
                shotVisual.TracerPrefab = tracerPrefab;
            }

            WeaponAudioData audio = weapon.Audio;
            shotAudio.PitchRange = audio.FirePitchRange;
            shotAudio.VolumeRange = audio.FireVolumeRange;
            IReadOnlyList<string> soundIds = audio.FireSoundResourceIds;
            for (int soundIndex = 0; soundIds != null &&
                soundIndex < soundIds.Count; soundIndex++)
            {
                string soundId = soundIds[soundIndex];
                if (string.IsNullOrWhiteSpace(soundId)) continue;
                Task<AudioClip> clipTask = resources.LoadAsync<AudioClip>(soundId);
                while (!clipTask.IsCompleted) yield return null;
                if (!clipTask.IsCompletedSuccessfully || !clipTask.Result) continue;
                shotAudio.Clips.Add(clipTask.Result);
            }
            resources.Release<WeaponDefinitionSO>(weaponId);
        }
    }

    private void PlayReplayShotSound(MatchReplayEvent replayEvent)
    {
        if (!_replayShotAudioSource || replayEvent == null ||
            !_replayShotAudio.TryGetValue(
                replayEvent.WeaponResourceId ?? string.Empty,
                out ReplayShotAudio shotAudio) || shotAudio.Clips.Count == 0)
        {
            return;
        }

        _replayShotAudioSource.pitch = UnityEngine.Random.Range(
            shotAudio.PitchRange.x, shotAudio.PitchRange.y);
        float volume = UnityEngine.Random.Range(
            shotAudio.VolumeRange.x, shotAudio.VolumeRange.y);
        AudioClip clip = shotAudio.Clips[
            UnityEngine.Random.Range(0, shotAudio.Clips.Count)];
        AudioMgr.instance.PlayOneShot(
            _replayShotAudioSource, clip, GJAudioBus.CombatSfx, volume);
    }

    private void PlayReplayShot(MatchReplayEvent replayEvent)
    {
        if (replayEvent == null || !_replayShotVisuals.TryGetValue(
            replayEvent.WeaponResourceId ?? string.Empty, out ReplayShotVisual visual))
        {
            return;
        }

        StartCoroutine(SpawnTimedReplayEffect(
            visual.MuzzleFlashResourceId,
            replayEvent.Origin,
            replayEvent.Direction,
            1f));
        StartCoroutine(SpawnTimedReplayEffect(
            visual.MuzzleSmokeResourceId,
            replayEvent.Origin,
            replayEvent.Direction,
            1.5f));
    }

    private IEnumerator PlayReplayProjectile(MatchReplayEvent replayEvent)
    {
        if (replayEvent == null || !_replayRoot ||
            !_replayShotVisuals.TryGetValue(
                replayEvent.WeaponResourceId ?? string.Empty,
                out ReplayShotVisual visual) || !visual.TracerPrefab)
        {
            yield break;
        }

        Vector3 direction = replayEvent.Direction.sqrMagnitude > 0.0001f
            ? replayEvent.Direction.normalized : Vector3.forward;
        int generation = _visualGeneration;
        GameObject effect = Instantiate(
            visual.TracerPrefab,
            replayEvent.Origin,
            Quaternion.LookRotation(direction, Vector3.up),
            _replayRoot.transform);
        if (!effect.TryGetComponent(out WeaponProjectileCtrl tracer))
        {
            Destroy(effect);
            yield break;
        }

        _spawnedVisuals.Add(effect);
        float speed = replayEvent.ProjectileSpeed > 0f
            ? replayEvent.ProjectileSpeed : visual.ProjectileSpeed;
        float distance = Mathf.Clamp(
            replayEvent.ProjectileTravelDistance, 0f, visual.MaximumDistance);
        float travelled = 0f;
        while (travelled < distance && generation == _visualGeneration && effect)
        {
            yield return null;
            if (generation != _visualGeneration || !effect) yield break;
            travelled = Mathf.Min(
                distance,
                travelled + speed * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            effect.transform.position = replayEvent.Origin + direction * travelled;
            tracer.ShowReplayTravel(travelled);
        }
        if (generation != _visualGeneration || !effect) yield break;

        tracer.FinishReplayTravel();
        float fadeDuration = tracer.ReplayTracerFadeDuration;
        if (fadeDuration > 0f)
        {
            yield return new WaitForSecondsRealtime(fadeDuration);
        }
        _spawnedVisuals.Remove(effect);
        if (effect) Destroy(effect);
    }

    private IEnumerator PlayReplayImpact(MatchReplayEvent replayEvent)
    {
        if (replayEvent.HasHitPoint)
        {
            yield return SpawnTimedReplayEffect(
                BloodMistVisual.ResourceId,
                replayEvent.HitPoint,
                -replayEvent.HitDirection,
                1f);
            yield break;
        }
        if (string.IsNullOrWhiteSpace(replayEvent.WeaponResourceId)) yield break;
        Task<WeaponDefinitionSO> load = _visualResources.LoadAsync<WeaponDefinitionSO>(
            replayEvent.WeaponResourceId);
        while (!load.IsCompleted) yield return null;
        if (!load.IsCompletedSuccessfully || !load.Result) yield break;
        WeaponDefinitionSO weapon = load.Result;
        yield return SpawnTimedReplayEffect(
            weapon.Effects.ImpactEffectResourceId,
            replayEvent.HitPoint,
            replayEvent.HitDirection.sqrMagnitude > 0.001f
                ? -replayEvent.HitDirection : Vector3.up,
            2f);
        _visualResources.Release<WeaponDefinitionSO>(replayEvent.WeaponResourceId);
    }

    private IEnumerator SpawnTimedReplayEffect(
        string resourceId,
        Vector3 origin,
        Vector3 direction,
        float lifetime)
    {
        if (string.IsNullOrWhiteSpace(resourceId)) yield break;
        int generation = _visualGeneration;
        Task<GameObject> task = _visualResources.InstantiateAsync(resourceId, _replayRoot.transform);
        while (!task.IsCompleted) yield return null;
        if (!task.IsCompletedSuccessfully || !task.Result) yield break;
        GameObject effect = task.Result;
        if (!this || generation != _visualGeneration)
        {
            ResourceScope resources = _visualResources;
            if (resources == null || !resources.ReleaseInstance(effect)) Destroy(effect);
            yield break;
        }
        effect.transform.SetPositionAndRotation(
            origin,
            Quaternion.LookRotation(direction.sqrMagnitude > 0.001f ? direction : Vector3.forward));
        _spawnedVisuals.Add(effect);
        if (effect.TryGetComponent(out BloodMistVisual bloodMist))
        {
            bloodMist.Play(origin);
        }
        ParticleSystem[] particles = effect.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particles.Length; i++)
        {
            particles[i].Play(true);
        }
        yield return new WaitForSecondsRealtime(lifetime);
        _spawnedVisuals.Remove(effect);
        if (effect)
        {
            ResourceScope resources = _visualResources;
            if (resources == null || !resources.ReleaseInstance(effect)) Destroy(effect);
        }
    }

    private IEnumerator ShowHighlightTitle(
        string playerName,
        PlayableDirector director,
        float fallbackDuration)
    {
        float duration = GetPlayableDuration(director, fallbackDuration);
        float elapsed = director && director.playableAsset
            ? (float)director.time : 0f;
        if (!_ui)
        {
            while (elapsed < duration)
            {
                yield return null;
                elapsed = director && director.playableAsset
                    ? (float)director.time : elapsed + Time.unscaledDeltaTime;
            }
            yield break;
        }
        _ui.SetHighlightTitle(playerName, true);
        float enterDuration = Mathf.Min(0.35f, duration * 0.25f);
        float exitDuration = Mathf.Min(1f, Mathf.Max(0f, duration - enterDuration));
        float exitStartsAt = Mathf.Max(enterDuration, duration - exitDuration);
        while (elapsed < duration)
        {
            if (elapsed < enterDuration)
            {
                float enterProgress = enterDuration > 0f ? elapsed / enterDuration : 1f;
                _ui.SetHighlightTitlePosition(enterProgress);
            }
            else if (elapsed >= exitStartsAt)
            {
                float exitProgress = exitDuration > 0f
                    ? (elapsed - exitStartsAt) / exitDuration
                    : 1f;
                _ui.SetHighlightTitleExitPosition(exitProgress);
            }
            else
            {
                _ui.SetHighlightTitlePosition(1f);
            }
            yield return null;
            elapsed = director && director.playableAsset
                ? (float)director.time : elapsed + Time.unscaledDeltaTime;
        }
        _ui.SetHighlightTitle(playerName, false);
    }

    private IEnumerator FadeBlack(float target, float duration)
    {
        if (!_ui)
        {
            yield return new WaitForSecondsRealtime(duration);
            yield break;
        }
        float start = _ui.BlackAlpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            _ui.BlackAlpha = Mathf.Lerp(start, target, elapsed / duration);
            yield return null;
        }
        _ui.BlackAlpha = target;
    }

    private IEnumerator WaitForDirector(PlayableDirector director, float fallback)
    {
        float duration = GetDirectorDuration(director, fallback);
        if (duration > 0f)
        {
            yield return new WaitForSecondsRealtime(duration);
        }
    }

    private void ReturnToLobby()
    {
        if (!_returning)
        {
            StartCoroutine(ReturnToLobbyRoutine());
        }
    }

    private IEnumerator ReturnToLobbyRoutine()
    {
        _returning = true;
        Task historySave = _match ? _match.MatchHistorySaveTask : null;
        while (historySave != null && !historySave.IsCompleted)
        {
            yield return null;
        }
        if (!SceneTransitionService.LoadScene(_lobbySceneResourceId))
        {
            _returning = false;
            Debug.LogWarning("返回大厅未能启动场景加载，可再次点击重试。", this);
        }
        yield break;
    }

    private List<MatchParticipant> GetWinners(int winningTeam)
    {
        List<MatchParticipant> winners = new List<MatchParticipant>();
        bool solo = _match.Config != null && _match.Config.Mode &&
            _match.Config.Mode.Kind == ModeKind.Solo;
        if (solo)
        {
            MatchParticipant winner = null;
            for (int i = 0; i < _match.Roster.Count; i++)
            {
                MatchParticipant candidate = _match.Roster[i];
                if (winner == null || candidate.Score > winner.Score ||
                    candidate.Score == winner.Score && candidate.Kills > winner.Kills)
                {
                    winner = candidate;
                }
            }
            if (winner != null)
            {
                winners.Add(winner);
            }
            return winners;
        }

        for (int i = 0; i < _match.Roster.Count; i++)
        {
            if (_match.Roster[i].Team == winningTeam)
            {
                winners.Add(_match.Roster[i]);
            }
        }
        return winners;
    }

    private MatchParticipant FindParticipant(int slot)
    {
        if (!_match)
        {
            return null;
        }
        for (int i = 0; i < _match.Roster.Count; i++)
        {
            if (_match.Roster[i].Slot == slot)
            {
                return _match.Roster[i];
            }
        }
        return null;
    }

    private static MatchReplayActorFrame FindActor(MatchReplayFrame frame, int slot)
    {
        if (frame == null || frame.Actors == null)
        {
            return null;
        }
        for (int i = 0; i < frame.Actors.Count; i++)
        {
            if (frame.Actors[i].Slot == slot)
            {
                return frame.Actors[i];
            }
        }
        return null;
    }

    private void SetStageVisible(bool victory, bool intro, bool replay)
    {
        if (_victoryRoot) _victoryRoot.SetActive(victory);
        if (_highlightIntroRoot) _highlightIntroRoot.SetActive(intro);
        if (_replayRoot) _replayRoot.SetActive(replay);
        else if (_replayActorRoot) _replayActorRoot.gameObject.SetActive(replay);
        if (_victoryCamera) _victoryCamera.enabled = false;
        if (_highlightIntroCamera) _highlightIntroCamera.enabled = false;
        if (_replayCamera) _replayCamera.enabled = false;
        if (_resultCamera)
        {
            _resultCamera.enabled = false;
            if (!victory && !intro && !replay) _resultCamera.gameObject.SetActive(false);
        }
    }

    private void ActivateExclusiveCamera(Camera camera)
    {
        Camera[] cameras = FindObjectsByType<Camera>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            cameras[i].enabled = cameras[i] == camera;
            AudioListener listener = cameras[i].GetComponent<AudioListener>();
            if (listener)
            {
                listener.enabled = cameras[i] == camera;
            }
        }
    }

    private void CaptureGameplayCameras()
    {
        _cameraStates.Clear();
        Camera[] cameras = FindObjectsByType<Camera>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera current = cameras[i];
            if (!current || current == _victoryCamera ||
                current == _highlightIntroCamera || current == _replayCamera ||
                current == _resultCamera)
            {
                continue;
            }
            AudioListener listener = current.GetComponent<AudioListener>();
            _cameraStates.Add(new CameraState
            {
                Camera = current,
                CameraEnabled = current.enabled,
                Listener = listener,
                ListenerEnabled = listener && listener.enabled
            });
        }
    }

    private void RestoreGameplayCameras()
    {
        for (int i = 0; i < _cameraStates.Count; i++)
        {
            CameraState state = _cameraStates[i];
            if (state.Camera) state.Camera.enabled = state.CameraEnabled;
            if (state.Listener) state.Listener.enabled = state.ListenerEnabled;
        }
        _cameraStates.Clear();
    }

    private void ShowFinalScoreboard()
    {
        ScoreboardUI scoreboard = _scoreboard ? _scoreboard :
            FindFirstObjectByType<ScoreboardUI>(FindObjectsInactive.Include);
        if (scoreboard)
        {
            scoreboard.SetPostMatchCinematic(true);
            scoreboard.SetPostMatchParent(_ui ? _ui.ResultRoot : null);
            scoreboard.SetPostMatchVisible(true);
        }
    }

    private static void PlayDirector(PlayableDirector director)
    {
        if (!director || !director.playableAsset)
        {
            return;
        }
        director.time = 0d;
        director.Play();
    }

    private void BindVictoryActorTracks()
    {
        for (int i = 0; i < _victoryPresentationActors.Count; i++)
        {
            BindNamedActorTrack(
                _victoryDirector,
                "胜利角色" + (i + 1) + "动作轨道",
                _victoryPresentationActors[i]);
        }
    }

    private static void BindNamedActorTrack(
        PlayableDirector director,
        string trackName,
        GameObject actor)
    {
        if (!director || !director.playableAsset || !actor)
        {
            return;
        }
        Animator animator = actor.GetComponentInChildren<Animator>(true);
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is AnimationTrack track && track.name == trackName)
            {
                director.SetGenericBinding(track, animator ? animator : actor);
                return;
            }
        }
    }

    private static void BindLegacyCameraAnimationTrackRuntime(
        PlayableDirector director,
        Transform target)
    {
        if (!director || !director.playableAsset || !target) return;
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is AnimationTrack track &&
                track.name.IndexOf("镜头", StringComparison.Ordinal) >= 0)
            {
                director.SetGenericBinding(track, target);
                return;
            }
        }
    }

    private static void BindCameraTrackRuntime(
        PlayableDirector director,
        TimelineCamRig rig)
    {
        if (!director || !director.playableAsset || !rig)
        {
            return;
        }
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            if (output.sourceObject is CameraTimelineTrack track)
            {
                director.SetGenericBinding(track, rig);
            }
        }
    }

    private static void ConfigurePresentationCameraCulling(Camera camera)
    {
        if (!camera)
        {
            return;
        }
        int thirdPersonLayer = LayerMask.NameToLayer("ThirdPersonBody");
        int firstPersonLayer = LayerMask.NameToLayer("FirstPersonArms");
        if (thirdPersonLayer >= 0)
        {
            camera.cullingMask &= ~(1 << thirdPersonLayer);
        }
        if (firstPersonLayer >= 0)
        {
            camera.cullingMask &= ~(1 << firstPersonLayer);
        }
    }

    private static float GetDirectorDuration(PlayableDirector director, float fallback)
    {
        return Mathf.Max(Mathf.Max(0f, fallback), GetPlayableDuration(director, 0f));
    }

    private static float GetPlayableDuration(PlayableDirector director, float fallback)
    {
        if (director && director.playableAsset)
        {
            double duration = director.playableAsset is TimelineAsset timeline
                ? timeline.duration : director.duration;
            if (!double.IsNaN(duration) && !double.IsInfinity(duration) &&
                duration > 0.05d)
            {
                return (float)duration;
            }
        }
        return Mathf.Max(0f, fallback);
    }

    private static void Shuffle(List<MatchParticipant> participants)
    {
        for (int i = participants.Count - 1; i > 0; i--)
        {
            int swap = UnityEngine.Random.Range(0, i + 1);
            MatchParticipant value = participants[i];
            participants[i] = participants[swap];
            participants[swap] = value;
        }
    }

    private List<Transform> GetCenteredVictorySlots(int requestedCount)
    {
        List<Transform> valid = new List<Transform>();
        for (int i = 0; i < _victorySlots.Length; i++)
        {
            if (_victorySlots[i]) valid.Add(_victorySlots[i]);
        }
        valid.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
        int count = Mathf.Clamp(requestedCount, 0, valid.Count);
        if (count == 0 || count == valid.Count) return valid;

        float centerX = (valid[0].localPosition.x +
            valid[valid.Count - 1].localPosition.x) * 0.5f;
        List<Transform> left = valid.FindAll(slot => slot.localPosition.x < centerX);
        List<Transform> right = valid.FindAll(slot => slot.localPosition.x > centerX);
        left.Sort((a, b) => b.localPosition.x.CompareTo(a.localPosition.x));
        right.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
        Transform center = valid[0];
        for (int i = 1; i < valid.Count; i++)
        {
            if (Mathf.Abs(valid[i].localPosition.x - centerX) <
                Mathf.Abs(center.localPosition.x - centerX))
            {
                center = valid[i];
            }
        }

        List<Transform> selected = new List<Transform>(count);
        if ((count & 1) != 0) selected.Add(center);
        int pair = 0;
        while (selected.Count < count && (pair < left.Count || pair < right.Count))
        {
            if (pair < left.Count && selected.Count < count) selected.Add(left[pair]);
            if (pair < right.Count && selected.Count < count) selected.Add(right[pair]);
            pair++;
        }
        for (int i = 0; i < valid.Count && selected.Count < count; i++)
        {
            if (!selected.Contains(valid[i])) selected.Add(valid[i]);
        }
        selected.Sort((a, b) => a.localPosition.x.CompareTo(b.localPosition.x));
        return selected;
    }

    private void CleanupVisuals()
    {
        _visualGeneration++;
        _replayChat?.EndReplayOverride();
        _replayChat = null;
        if (_replaySignals) _replaySignals.gameObject.SetActive(false);
        _replaySignals = null;
        if (_replayBombView) _replayBombView.Hide();
        if (_replayShotAudioSource)
        {
            _replayShotAudioSource.Stop();
            if (AudioMgr.Existing)
                AudioMgr.Existing.UnregisterSource(_replayShotAudioSource);
        }
        for (int i = _spawnedVisuals.Count - 1; i >= 0; i--)
        {
            GameObject visual = _spawnedVisuals[i];
            if (!visual)
            {
                continue;
            }
            ResourceScope resourceManager = _visualResources;
            if (resourceManager == null || !resourceManager.ReleaseInstance(visual))
            {
                Destroy(visual);
            }
        }
        _spawnedVisuals.Clear();
        _replayVisuals.Clear();
        _replayTrajectoryRoots.Clear();
        _replayBodyAnimators.Clear();
        _replayAnimationViews.Clear();
        _replayThirdPersonWeapons.Clear();
        _replayMeleeVisuals.Clear();
        _replayShotAudio.Clear();
        _replayShotVisuals.Clear();
        _replayTracerPrefabs.Clear();
        _replayMeleeWeapon = null;
        _replayHighlightMeleeActive = false;
        _replayUpperBodyBones.Clear();
        _pendingReplayUpperBodyPitch.Clear();
        _victoryPresentationActors.Clear();
        _replayFirstPersonRig = null;
        _replayFirstPersonWeapons.Clear();
        _activeReplayFirstPersonWeaponId = string.Empty;
        _replayFirstPersonWeaponModel = null;
        _replayFirstPersonWeaponUsesCameraPose = false;
        _replayScopeView = null;
        _replayFirstPersonAnimatorTransform = null;
        _replayFirstPersonView = null;
        _replayFirstPersonProceduralBones = Array.Empty<Transform>();
        _pendingFirstPersonBoneFrame = null;
        _pendingFirstPersonBoneNextFrame = null;
        _pendingFirstPersonBoneBlend = 0f;
        _visualResources?.Dispose();
        if (!_stopping)
        {
            _visualResources = new ResourceScope(ResourceMgr.instance);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.75f, 1f, 0.8f);
        if (_victorySlots != null)
        {
            for (int i = 0; i < _victorySlots.Length; i++)
            {
                if (!_victorySlots[i]) continue;
                Gizmos.DrawWireSphere(_victorySlots[i].position, 0.25f);
                Gizmos.DrawRay(_victorySlots[i].position, _victorySlots[i].forward);
            }
        }
        Gizmos.color = new Color(1f, 0.78f, 0.12f, 0.9f);
        if (_highlightHeroAnchor)
        {
            Gizmos.DrawWireCube(_highlightHeroAnchor.position, new Vector3(0.5f, 1.8f, 0.5f));
            Gizmos.DrawRay(_highlightHeroAnchor.position, _highlightHeroAnchor.forward);
        }
    }
}
