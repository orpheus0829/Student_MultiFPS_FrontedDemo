using System.Collections.Generic;
using UnityEngine;

public enum PlayerViewType
{
    [InspectorName("第一人称")] FirstPerson = 0,
    [InspectorName("第三人称")] ThirdPerson = 1
}

[DisallowMultipleComponent]
public sealed class PlayerAnimationView : MonoBehaviour
{
    private static readonly int PunchTrigger = Animator.StringToHash("Punch");
    private const float MeleeStartNormalizedTime = 0f;
    private const float FirstPersonForwardThreshold = 0.1f;
    private const string UpperBodyWeaponLayerName = "UpperBodyWeapon";

    [Header("视角")]
    [SerializeField, InspectorName("表现视角")] private PlayerViewType _viewType;

    [Header("Animator")]
    [SerializeField, InspectorName("角色 Animator")] private Animator _characterAnimator;
    [SerializeField, InspectorName("当前武器 Animator")] private Animator _weaponAnimator;

    [Header("武器")]
    [SerializeField, InspectorName("武器挂点")] private Transform _weaponRoot;

    [Header("状态过渡")]
    [SerializeField, Min(0f), InspectorName("动作过渡时间")] private float _actionTransitionDuration = 0.05f;
    [SerializeField, Min(0f), InspectorName("换弹结束融合时间")]
    private float _reloadFinishTransitionDuration = 0.14f;
    [SerializeField, Min(0f), InspectorName("参数平滑时间")] private float _parameterDampTime = 0.08f;
    [SerializeField, InspectorName("角色待机状态名")] private string _characterIdleStateName = "Idle";
    [SerializeField, InspectorName("武器待机状态名")] private string _weaponIdleStateName = "Idle";
    [SerializeField, InspectorName("翻越状态名")] private string _vaultStateName = "Vault";
    [SerializeField, InspectorName("滑铲状态名")] private string _slideStateName = "Slide";
    [SerializeField, InspectorName("滑铲收尾状态名")] private string _slideEndStateName = "SlideEnd";

    private readonly AnimatorParameterCache _characterParameters = new AnimatorParameterCache();
    private readonly AnimatorParameterCache _weaponParameters = new AnimatorParameterCache();

    private RuntimeAnimatorController _cachedCharacterController;
    private RuntimeAnimatorController _cachedWeaponController;
    private int _tacSprintLayerIndex = -1;
    private int _triggerDisciplineLayerIndex = -1;
    private int _rightHandLayerIndex = -1;
    private int _upperBodyWeaponLayerIndex = -1;
    private float _upperBodyWeaponWeight;
    private bool _isUpperBodyWeaponActionActive;
    private bool _isFullBodyMotion;
    private bool _usesProceduralAutomaticFirePose;
    private bool _isInspectActionActive;
    private WeaponActionType _upperBodyActionType;
    private Vector3 _restLocalPosition;
    private AnimatorCullingMode _cullingModeBeforePunch;
    private float _animatorSpeedBeforePunch;
    private bool _hasPunchCullingOverride;
    private bool _hasPunchSpeedOverride;
    private bool _isBombCarryActive;
    private bool _isBombPlanting;
    private bool _restoreStandingPoseAfterPlant;

    private void Awake()
    {
        _restLocalPosition = transform.localPosition;
    }

    public PlayerViewType ViewType
    {
        get
        {
            return _viewType;
        }
    }

    public Animator CharacterAnimator
    {
        get
        {
            return _characterAnimator;
        }
    }

    public Animator WeaponAnimator
    {
        get
        {
            return _weaponAnimator;
        }
    }

    public Transform WeaponRoot
    {
        get
        {
            return _weaponRoot;
        }
    }

    /// <summary>
    /// 为回放、赛后舞台等纯表现替身绑定明确视角和 Animator。
    /// 替身不能依赖 GetComponentInChildren 的组件顺序猜测第一/第三人称。
    /// </summary>
    public void ConfigurePresentation(
        PlayerViewType viewType,
        Animator characterAnimator,
        Transform weaponRoot = null)
    {
        _viewType = viewType;
        _characterAnimator = characterAnimator;
        if (weaponRoot)
        {
            _weaponRoot = weaponRoot;
        }
        RefreshAnimatorBindings();
    }

    /// <summary>
    /// 为独立展示替身设置“玩法轨迹根”下的正式可视根姿态。
    /// 同时更新第三人称高度基准，避免后续 ApplyFrame 把模型拉回旧父节点的 Y。
    /// </summary>
    public void ConfigurePresentationRootLocalPose(
        Vector3 localPosition,
        Quaternion localRotation,
        Vector3 localScale)
    {
        transform.localPosition = localPosition;
        transform.localRotation = localRotation;
        transform.localScale = localScale;
        _restLocalPosition = localPosition;
    }

    public void StartPunch(float playbackSpeed = 1f)
    {
        EnsureAnimatorBindings();
        if (_characterAnimator && _characterAnimator.isActiveAndEnabled &&
            _characterAnimator.gameObject.activeInHierarchy &&
            _characterAnimator.runtimeAnimatorController &&
            HasTriggerParameter(_characterAnimator, PunchTrigger))
        {
            if (!_hasPunchCullingOverride)
            {
                _cullingModeBeforePunch = _characterAnimator.cullingMode;
                _hasPunchCullingOverride = true;
            }
            _characterAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!_hasPunchSpeedOverride)
            {
                _animatorSpeedBeforePunch = _characterAnimator.speed;
                _hasPunchSpeedOverride = true;
            }
            _characterAnimator.speed = Mathf.Max(0.1f, playbackSpeed);
            _characterAnimator.ResetTrigger(PunchTrigger);
            _characterAnimator.SetTrigger(PunchTrigger);

            // 近战层独立接管双臂/上半身。直接从该层播放挥砍，避免当前基础层
            // 正处于换枪、疾跑或跳跃过渡时 AnyState Trigger 被延迟消费，造成
            // “枪隐藏了但手臂仍停在原姿势”的半成品表现。
            int meleeLayer = _characterAnimator.GetLayerIndex("MeleeUpperBody");
            if (meleeLayer >= 0)
            {
                _characterAnimator.SetLayerWeight(meleeLayer, 1f);
                int stateHash = Animator.StringToHash("MeleeUpperBody.MeleeSlash");
                if (_characterAnimator.HasState(meleeLayer, stateHash))
                {
                    _characterAnimator.Play(stateHash, meleeLayer, MeleeStartNormalizedTime);
                    _characterAnimator.Update(0f);
                }
            }
        }
    }

    public void FinishPunch()
    {
        if (!_characterAnimator || !_characterAnimator.isActiveAndEnabled ||
            !_characterAnimator.gameObject.activeInHierarchy ||
            !_characterAnimator.runtimeAnimatorController)
        {
            return;
        }

        int meleeLayer = _characterAnimator.GetLayerIndex("MeleeUpperBody");
        if (meleeLayer >= 0)
        {
            int emptyHash = Animator.StringToHash("MeleeUpperBody.Empty");
            if (_characterAnimator.HasState(meleeLayer, emptyHash))
            {
                _characterAnimator.Play(emptyHash, meleeLayer, 0f);
            }
            _characterAnimator.SetLayerWeight(meleeLayer, 0f);
        }

        if (_hasPunchSpeedOverride)
        {
            _characterAnimator.speed = _animatorSpeedBeforePunch;
            _hasPunchSpeedOverride = false;
        }
        if (_hasPunchCullingOverride)
        {
            _characterAnimator.cullingMode = _cullingModeBeforePunch;
            _hasPunchCullingOverride = false;
        }
    }

    private static bool HasTriggerParameter(Animator animator, int parameterHash)
    {
        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].nameHash == parameterHash &&
                parameters[i].type == AnimatorControllerParameterType.Trigger)
            {
                return true;
            }
        }
        return false;
    }

    public void SetProceduralAutomaticFirePose(bool enabled)
    {
        _usesProceduralAutomaticFirePose = enabled;
    }

    public void SetBombCarryPresentation(bool carrying, bool planting)
    {
        bool wasPlanting = _isBombPlanting;
        _isBombCarryActive = carrying;
        _isBombPlanting = carrying && planting;
        ApplyBombPresentationParameters();
        if (wasPlanting && !_isBombPlanting)
        {
            RestoreStandingPoseAfterPlant();
        }
    }

    private void RestoreStandingPoseAfterPlant()
    {
        if (_viewType != PlayerViewType.ThirdPerson || !_characterAnimator)
        {
            return;
        }

        // Animator 的状态机可能已经报告 Idle，但 Humanoid 骨骼仍保留上一帧的蹲姿。
        // 因此取消或完成下包时不能只检查状态名，必须立即重新采样站立姿势，
        // 并在下一次正常动画帧后再兜底一次。
        _characterAnimator.Play(PlayerAnimatorContract.Idle, 0, 0f);
        _characterAnimator.Update(0f);
        _restoreStandingPoseAfterPlant = true;
    }

    private void OnEnable()
    {
        RefreshAnimatorBindings();
    }

    public void ApplyFrame(PlayerAnimationFrame frame)
    {
        EnsureAnimatorBindings();

        Vector2 move = frame.Move;
        float speed = frame.Speed;
        bool isGrounded = frame.IsGrounded;
        float verticalSpeed = frame.VerticalSpeed;
        bool isSprinting = frame.IsSprinting;
        bool isVaulting = frame.IsVaulting;
        bool isSliding = frame.IsSliding;

        // 检视期间仍允许角色移动，但冲刺姿势必须等检视完整结束后再覆盖。
        if (_isInspectActionActive)
        {
            isSprinting = false;
        }

        if (_viewType == PlayerViewType.FirstPerson)
        {
            bool hasForwardMove = !isVaulting && move.y > FirstPersonForwardThreshold;
            move = hasForwardMove
                ? new Vector2(0f, move.y)
                : Vector2.zero;
            speed = hasForwardMove ? speed : 0f;
            isSprinting = !isVaulting && isSprinting;
            isGrounded = isVaulting || frame.IsGrounded;
            verticalSpeed = isVaulting ? 0f : frame.VerticalSpeed;
            isVaulting = false;
            isSliding = false;
        }

        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.MoveX,
            move.x);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.MoveY,
            move.y);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Speed,
            speed);
        ApplyKinemationGait(move, isSprinting);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Grounded,
            isGrounded);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.VerticalSpeed,
            verticalSpeed);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sprinting,
            isSprinting);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.AimProgress,
            frame.AimProgress);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vaulting,
            isVaulting);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sliding,
            isSliding);
        ApplyBombPresentationParameters();
        RestoreStandingPoseAfterPlantFrame();

        ApplyFloat(
            _weaponAnimator,
            _weaponParameters,
            PlayerAnimatorContract.AimProgress,
            frame.AimProgress);
        _isFullBodyMotion = _viewType == PlayerViewType.ThirdPerson &&
            (isVaulting || !isGrounded);
        UpdateUpperBodyWeaponLayer();
        RestoreThirdPersonVisualHeight();
    }

    private void RestoreStandingPoseAfterPlantFrame()
    {
        if (!_restoreStandingPoseAfterPlant || _viewType != PlayerViewType.ThirdPerson ||
            !_characterAnimator)
        {
            return;
        }

        _restoreStandingPoseAfterPlant = false;
        if (_isBombPlanting)
        {
            return;
        }

        _characterAnimator.Play(PlayerAnimatorContract.Idle, 0, 0f);
        _characterAnimator.Update(0f);
    }

    public void SetWeaponAnimator(Animator weaponAnimator)
    {
        _weaponAnimator = weaponAnimator;
        RefreshAnimatorBindings();
    }

    public void SetCharacterAnimator(Animator characterAnimator)
    {
        if (_characterAnimator == characterAnimator || !characterAnimator)
        {
            return;
        }

        RuntimeAnimatorController controller = _characterAnimator
            ? _characterAnimator.runtimeAnimatorController
            : null;
        _characterAnimator = characterAnimator;
        characterAnimator.runtimeAnimatorController = controller;
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _isFullBodyMotion = false;
        _isBombCarryActive = false;
        _isBombPlanting = false;
        _restoreStandingPoseAfterPlant = false;
        RefreshAnimatorBindings();
        PlayStateImmediately(_characterAnimator, _characterIdleStateName);
        if (_characterAnimator.isActiveAndEnabled)
        {
            _characterAnimator.Update(0f);
        }
    }

    public void SetCharacterAnimatorController(RuntimeAnimatorController controller)
    {
        if (!_characterAnimator || _characterAnimator.runtimeAnimatorController == controller)
        {
            return;
        }

        _characterAnimator.runtimeAnimatorController = controller;
        RefreshAnimatorBindings();
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _isFullBodyMotion = false;
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
        PlayStateImmediately(_characterAnimator, _characterIdleStateName);
        if (_characterAnimator.isActiveAndEnabled)
        {
            _characterAnimator.Update(0f);
        }
    }

    /// <summary>
    /// 非开火武器动作结束或新枪挂接完成后，为程序握持恢复一个干净的待机基准。
    /// 动作层的运行时权重必须与 Animator 同时清零，否则下一帧会把旧动作姿势写回。
    /// </summary>
    public void RestoreNeutralGripPose()
    {
        if (_viewType != PlayerViewType.ThirdPerson || !_characterAnimator)
        {
            return;
        }

        EnsureAnimatorBindings();
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _characterAnimator.Rebind();
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
        PlayStateImmediately(_characterAnimator, _characterIdleStateName);
        _characterAnimator.Update(0f);
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
    }

    public void StartVault()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ApplyTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vault);
        PlayState(_characterAnimator, _vaultStateName);
    }

    public void FinishVault()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vault);
        PlayState(_characterAnimator, _characterIdleStateName);
    }

    public void StartSlide()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ApplyTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Slide);
        PlayState(_characterAnimator, _slideStateName);
    }

    public void FinishSlide()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Slide);
        PlayState(_characterAnimator, _slideEndStateName);
    }

    public void StartWeaponAction(
        WeaponActionDefinition action,
        bool startedWhileAiming)
    {
        if (action == null)
        {
            return;
        }

        _isInspectActionActive = action.ActionType == WeaponActionType.Inspect;

        EnsureAnimatorBindings();
        if (_viewType == PlayerViewType.FirstPerson)
        {
            if (_characterAnimator)
            {
                _characterAnimator.speed = action.FirstPersonPlaybackSpeed;
            }
            if (_weaponAnimator)
            {
                _weaponAnimator.speed = action.WeaponPlaybackSpeed;
            }
        }
        int actionValue = (int)action.ActionType;
        if (_viewType == PlayerViewType.FirstPerson &&
            (action.ActionType == WeaponActionType.Equip ||
             action.ActionType == WeaponActionType.Holster))
        {
            // 第一人称切枪统一由手臂根节点升降，避免资源包的通用步枪动作扭动手腕。
            return;
        }

        if (_viewType == PlayerViewType.FirstPerson &&
            _usesProceduralAutomaticFirePose &&
            action.ActionType == WeaponActionType.Fire)
        {
            // 第一人称枪械已经由 KINEMATION 的 RecoilAnimation 驱动整套手臂与
            // 枪骨后坐。自动射击时若每发再把手臂 Animator 强切到 Fire，并在
            // 约 0.07~0.10 秒后切回 Idle，两套姿势会争抢右手和枪骨；下一发又在
            // 上一发尚未稳定时重启，最终表现为右手与整枪抽搐。枪械 Animator
            // 仍播放 Fire，以保留枪机、套筒等机械零件动作。
            string weaponStateName = action.GetFirstPersonStateName(startedWhileAiming);
            PlayState(_weaponAnimator, weaponStateName);
            return;
        }

        if (_viewType == PlayerViewType.ThirdPerson &&
            action.ActionType == WeaponActionType.Fire)
        {
            // 第三人称枪根挂在右手腕下。全自动每发向人物与枪 Animator 重发
            // Fire，会让右手、后握把和整把枪作为一个整体反复进入/退出状态，
            // 在运动模糊下表现为后握把抽搐残影。第三人称射击只保留枪口焰、
            // 弹道和相机反馈，持枪骨架与枪模型维持同一待机姿势。
            _isUpperBodyWeaponActionActive = false;
            _upperBodyActionType = WeaponActionType.Fire;
            SuppressUpperBodyWeaponLayer();
            return;
        }

        ApplyWeaponActionSignal(
            PlayerAnimatorContract.WeaponActionStarted,
            actionValue);

        string stateName = _viewType == PlayerViewType.FirstPerson
            ? action.GetFirstPersonStateName(startedWhileAiming)
            : action.GetThirdPersonStateName(startedWhileAiming);
        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            string fallbackState = GetThirdPersonFallbackState(action.ActionType);
            bool hasActionState = PlayStateOnLayer(
                _characterAnimator,
                _upperBodyWeaponLayerIndex,
                stateName);
            if (!hasActionState)
            {
                hasActionState = PlayStateOnLayer(
                    _characterAnimator,
                    _upperBodyWeaponLayerIndex,
                    fallbackState);
            }
            _isUpperBodyWeaponActionActive = hasActionState;
            _upperBodyActionType = action.ActionType;
            PlayState(_weaponAnimator, stateName);
            return;
        }
        PlayState(_characterAnimator, stateName);
        PlayState(_weaponAnimator, stateName);
    }

    public void CompleteWeaponAction(WeaponActionType actionType)
    {
        if (actionType == WeaponActionType.Inspect)
        {
            _isInspectActionActive = false;
        }
        EnsureAnimatorBindings();
        RestoreWeaponActionPlaybackSpeed();
        if (_viewType == PlayerViewType.ThirdPerson &&
            actionType == WeaponActionType.Fire)
        {
            _isUpperBodyWeaponActionActive = false;
            SuppressUpperBodyWeaponLayer();
            return;
        }
        if (_viewType == PlayerViewType.FirstPerson &&
            _usesProceduralAutomaticFirePose &&
            actionType == WeaponActionType.Fire)
        {
            // 手臂始终留在连续的待机基准上，只收尾枪械内部零件动画。
            PlayState(_weaponAnimator, _weaponIdleStateName, _actionTransitionDuration);
            return;
        }
        ApplyWeaponActionSignal(
            PlayerAnimatorContract.WeaponActionCompleted,
            (int)actionType);
        float transitionDuration = IsReloadAction(actionType)
            ? _reloadFinishTransitionDuration
            : _actionTransitionDuration;
        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            _isUpperBodyWeaponActionActive = false;
            PlayState(_weaponAnimator, _weaponIdleStateName, transitionDuration);
            return;
        }
        PlayState(_characterAnimator, _characterIdleStateName, transitionDuration);
        PlayState(_weaponAnimator, _weaponIdleStateName, transitionDuration);
    }

    public void SkipWeaponActionToProgress(
        WeaponActionDefinition action,
        bool startedWhileAiming,
        float normalizedProgress)
    {
        if (action == null)
        {
            return;
        }

        EnsureAnimatorBindings();
        normalizedProgress = Mathf.Clamp01(normalizedProgress);
        string stateName = _viewType == PlayerViewType.FirstPerson
            ? action.GetFirstPersonStateName(startedWhileAiming)
            : action.GetThirdPersonStateName(startedWhileAiming);

        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            if (!PlayStateAtProgress(
                _characterAnimator,
                _upperBodyWeaponLayerIndex,
                stateName,
                normalizedProgress))
            {
                PlayStateAtProgress(
                    _characterAnimator,
                    _upperBodyWeaponLayerIndex,
                    GetThirdPersonFallbackState(action.ActionType),
                    normalizedProgress);
            }
        }
        else
        {
            PlayStateAtProgress(_characterAnimator, stateName, normalizedProgress);
        }

        PlayStateAtProgress(_weaponAnimator, stateName, normalizedProgress);
    }

    public void CancelWeaponAction(WeaponActionType actionType)
    {
        if (actionType == WeaponActionType.Inspect)
        {
            _isInspectActionActive = false;
        }
        EnsureAnimatorBindings();
        RestoreWeaponActionPlaybackSpeed();
        if (_viewType == PlayerViewType.ThirdPerson &&
            actionType == WeaponActionType.Fire)
        {
            _isUpperBodyWeaponActionActive = false;
            SuppressUpperBodyWeaponLayer();
            return;
        }
        if (_viewType == PlayerViewType.FirstPerson &&
            _usesProceduralAutomaticFirePose &&
            actionType == WeaponActionType.Fire)
        {
            PlayState(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        if (actionType == WeaponActionType.Inspect || IsReloadAction(actionType))
        {
            ResetTrigger(
                _characterAnimator,
                _characterParameters,
                PlayerAnimatorContract.WeaponActionStarted);
            ResetTrigger(
                _weaponAnimator,
                _weaponParameters,
                PlayerAnimatorContract.WeaponActionStarted);
        }
        ApplyWeaponActionSignal(
            PlayerAnimatorContract.WeaponActionCancelled,
            (int)actionType);
        if (_viewType == PlayerViewType.ThirdPerson && _upperBodyWeaponLayerIndex >= 0)
        {
            _isUpperBodyWeaponActionActive = false;
            if (actionType == WeaponActionType.Inspect || IsPerRoundAction(actionType))
            {
                _upperBodyWeaponWeight = 0f;
                SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
                PlayStateImmediately(_weaponAnimator, _weaponIdleStateName);
                return;
            }

            PlayState(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        if (actionType == WeaponActionType.Inspect)
        {
            // 检视位于 Reload 层；仅重播 Base Layer 的 Idle 不会停止检视。
            PlayStateImmediatelyOnActionLayer(
                _characterAnimator,
                WeaponActionStateContract.Inspect,
                "Empty");
            PlayStateImmediately(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        if (IsReloadAction(actionType))
        {
            // 任意换弹被开火打断时先清掉 Reload 层，下一帧的 Fire 才能完整
            // 接管双手；否则基础层虽然已经开火，换弹层仍会继续压住手臂。
            PlayStateImmediatelyOnActionLayer(
                _characterAnimator,
                WeaponActionStateContract.GetStateName(actionType),
                "Empty");
            PlayStateImmediately(_weaponAnimator, _weaponIdleStateName);
            return;
        }
        PlayState(_characterAnimator, _characterIdleStateName);
        PlayState(_weaponAnimator, _weaponIdleStateName);
    }

    public void ResetPresentation()
    {
        _isInspectActionActive = false;
        _isUpperBodyWeaponActionActive = false;
        _upperBodyWeaponWeight = 0f;
        _upperBodyActionType = WeaponActionType.None;
        _isFullBodyMotion = false;
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
        if (_viewType == PlayerViewType.ThirdPerson)
        {
            transform.localPosition = _restLocalPosition;
        }
        EnsureAnimatorBindings();
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sprinting,
            false);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vaulting,
            false);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Sliding,
            false);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.AimProgress,
            0f);
        ApplyFloat(
            _weaponAnimator,
            _weaponParameters,
            PlayerAnimatorContract.AimProgress,
            0f);
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Vault);
        ResetTrigger(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Slide);
        ApplyBombPresentationParameters();
    }

    private void ApplyBombPresentationParameters()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        EnsureAnimatorBindings();
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.BombCarry,
            _isBombCarryActive);
        ApplyBool(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.BombPlanting,
            _isBombPlanting);
    }

    public void RefreshAnimatorBindings()
    {
        _cachedCharacterController = _characterAnimator
            ? _characterAnimator.runtimeAnimatorController
            : null;
        _cachedWeaponController = _weaponAnimator
            ? _weaponAnimator.runtimeAnimatorController
            : null;
        _characterParameters.Refresh(_characterAnimator);
        _weaponParameters.Refresh(_weaponAnimator);
        RefreshKinemationLayers();
        _upperBodyWeaponLayerIndex = GetLayerIndex(UpperBodyWeaponLayerName);
    }

    private void ApplyKinemationGait(Vector2 move, bool isSprinting)
    {
        if (_viewType != PlayerViewType.FirstPerson || !_characterAnimator)
        {
            return;
        }

        float gait = isSprinting ? 2f : Mathf.Clamp01(move.magnitude);
        ApplyFloat(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.Gait,
            gait);

        SetLayerWeight(_tacSprintLayerIndex, 0f);
        SetLayerWeight(
            _triggerDisciplineLayerIndex,
            ReadFloat(PlayerAnimatorContract.TacSprintWeight));
        SetLayerWeight(
            _rightHandLayerIndex,
            ReadFloat(PlayerAnimatorContract.RightHandWeight));
    }

    private void RefreshKinemationLayers()
    {
        _tacSprintLayerIndex = GetLayerIndex(PlayerAnimatorContract.TacSprintLayerName);
        _triggerDisciplineLayerIndex = GetLayerIndex(
            PlayerAnimatorContract.TriggerDisciplineLayerName);
        _rightHandLayerIndex = GetLayerIndex(PlayerAnimatorContract.RightHandLayerName);
    }

    private int GetLayerIndex(string layerName)
    {
        if (!_characterAnimator || !_characterAnimator.runtimeAnimatorController)
        {
            return -1;
        }

        return _characterAnimator.GetLayerIndex(layerName);
    }

    private float ReadFloat(int parameterHash)
    {
        if (!_characterParameters.HasFloat(parameterHash))
        {
            return 0f;
        }

        return _characterAnimator.GetFloat(parameterHash);
    }

    private void SetLayerWeight(int layerIndex, float weight)
    {
        if (!_characterAnimator || layerIndex < 0)
        {
            return;
        }

        _characterAnimator.SetLayerWeight(layerIndex, Mathf.Clamp01(weight));
    }

    private void ApplyWeaponActionSignal(int triggerHash, int actionValue)
    {
        ApplyInt(
            _characterAnimator,
            _characterParameters,
            PlayerAnimatorContract.WeaponAction,
            actionValue);
        ApplyTrigger(_characterAnimator, _characterParameters, triggerHash);
        ApplyInt(
            _weaponAnimator,
            _weaponParameters,
            PlayerAnimatorContract.WeaponAction,
            actionValue);
        ApplyTrigger(_weaponAnimator, _weaponParameters, triggerHash);
    }

    private void RestoreWeaponActionPlaybackSpeed()
    {
        if (_viewType != PlayerViewType.FirstPerson)
        {
            return;
        }
        if (_characterAnimator)
        {
            _characterAnimator.speed = 1f;
        }
        if (_weaponAnimator)
        {
            _weaponAnimator.speed = 1f;
        }
    }

    private void EnsureAnimatorBindings()
    {
        RuntimeAnimatorController characterController = _characterAnimator
            ? _characterAnimator.runtimeAnimatorController
            : null;
        RuntimeAnimatorController weaponController = _weaponAnimator
            ? _weaponAnimator.runtimeAnimatorController
            : null;
        if (characterController == _cachedCharacterController &&
            weaponController == _cachedWeaponController)
        {
            return;
        }

        RefreshAnimatorBindings();
    }

    private void PlayState(Animator animator, string stateName)
    {
        PlayState(animator, stateName, _actionTransitionDuration);
    }

    private void PlayStateImmediately(Animator animator, string stateName)
    {
        if (!animator || !animator.runtimeAnimatorController ||
            string.IsNullOrWhiteSpace(stateName))
        {
            return;
        }

        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            int stateHash = Animator.StringToHash(stateName);
            int fullPathHash = Animator.StringToHash(
                animator.GetLayerName(layer) + "." + stateName);
            if (!animator.HasState(layer, fullPathHash) &&
                !animator.HasState(layer, stateHash))
            {
                continue;
            }

            int targetHash = animator.HasState(layer, fullPathHash)
                ? fullPathHash
                : stateHash;
            animator.Play(targetHash, layer, 0f);
            return;
        }
    }

    private void PlayStateImmediatelyOnActionLayer(
        Animator animator,
        string actionStateName,
        string emptyStateName)
    {
        if (!animator || !animator.runtimeAnimatorController)
        {
            return;
        }

        int actionHash = Animator.StringToHash(actionStateName);
        int emptyHash = Animator.StringToHash(emptyStateName);
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            int actionFullPathHash = Animator.StringToHash(
                animator.GetLayerName(layer) + "." + actionStateName);
            int fullPathHash = Animator.StringToHash(
                animator.GetLayerName(layer) + "." + emptyStateName);
            if ((!animator.HasState(layer, actionHash) &&
                 !animator.HasState(layer, actionFullPathHash)) ||
                (!animator.HasState(layer, emptyHash) &&
                 !animator.HasState(layer, fullPathHash)))
            {
                continue;
            }

            animator.Play(
                animator.HasState(layer, fullPathHash) ? fullPathHash : emptyHash,
                layer,
                0f);
            return;
        }
    }

    private void PlayState(Animator animator, string stateName, float transitionDuration)
    {
        if (!animator ||
            !animator.runtimeAnimatorController ||
            animator.layerCount <= 0 ||
            string.IsNullOrWhiteSpace(stateName))
        {
            return;
        }

        int stateHash = Animator.StringToHash(stateName);
        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            string layerName = animator.GetLayerName(layer);
            int fullPathHash = Animator.StringToHash(layerName + "." + stateName);
            if (!animator.HasState(layer, stateHash) &&
                !animator.HasState(layer, fullPathHash))
            {
                continue;
            }

            animator.CrossFadeInFixedTime(
                fullPathHash,
                transitionDuration,
                layer,
                0f);
            return;
        }
    }

    private bool PlayStateOnLayer(Animator animator, int layerIndex, string stateName)
    {
        if (!animator || !animator.runtimeAnimatorController || layerIndex < 0 ||
            layerIndex >= animator.layerCount || string.IsNullOrWhiteSpace(stateName))
        {
            return false;
        }

        int stateHash = Animator.StringToHash(stateName);
        int fullPathHash = Animator.StringToHash(
            animator.GetLayerName(layerIndex) + "." + stateName);
        if (!animator.HasState(layerIndex, stateHash) &&
            !animator.HasState(layerIndex, fullPathHash))
        {
            return false;
        }

        animator.CrossFadeInFixedTime(fullPathHash, _actionTransitionDuration, layerIndex, 0f);
        return true;
    }

    private static bool PlayStateAtProgress(
        Animator animator,
        string stateName,
        float normalizedProgress)
    {
        if (!animator || !animator.runtimeAnimatorController ||
            string.IsNullOrWhiteSpace(stateName))
        {
            return false;
        }

        for (int layer = 0; layer < animator.layerCount; layer++)
        {
            if (PlayStateAtProgress(animator, layer, stateName, normalizedProgress))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PlayStateAtProgress(
        Animator animator,
        int layerIndex,
        string stateName,
        float normalizedProgress)
    {
        if (!animator || !animator.runtimeAnimatorController || layerIndex < 0 ||
            layerIndex >= animator.layerCount || string.IsNullOrWhiteSpace(stateName))
        {
            return false;
        }

        int stateHash = Animator.StringToHash(stateName);
        int fullPathHash = Animator.StringToHash(
            animator.GetLayerName(layerIndex) + "." + stateName);
        if (!animator.HasState(layerIndex, stateHash) &&
            !animator.HasState(layerIndex, fullPathHash))
        {
            return false;
        }

        animator.Play(
            animator.HasState(layerIndex, fullPathHash) ? fullPathHash : stateHash,
            layerIndex,
            normalizedProgress);
        return true;
    }

    private void UpdateUpperBodyWeaponLayer()
    {
        if (_viewType != PlayerViewType.ThirdPerson || _upperBodyWeaponLayerIndex < 0)
        {
            return;
        }

        if (_isFullBodyMotion)
        {
            SuppressUpperBodyWeaponLayer();
            return;
        }

        float targetWeight = _isUpperBodyWeaponActionActive ? 1f : 0f;
        float duration = _isUpperBodyWeaponActionActive
            ? _actionTransitionDuration
            : IsReloadAction(_upperBodyActionType)
                ? _reloadFinishTransitionDuration
                : _actionTransitionDuration;
        _upperBodyWeaponWeight = Mathf.MoveTowards(
            _upperBodyWeaponWeight,
            targetWeight,
            Time.deltaTime / Mathf.Max(0.01f, duration));
        SetLayerWeight(_upperBodyWeaponLayerIndex, _upperBodyWeaponWeight);
    }

    private void SuppressUpperBodyWeaponLayer()
    {
        _upperBodyWeaponWeight = 0f;
        SetLayerWeight(_upperBodyWeaponLayerIndex, 0f);
    }

    private static string GetThirdPersonFallbackState(WeaponActionType actionType)
    {
        return IsReloadAction(actionType)
            ? WeaponActionStateContract.Reload
            : WeaponActionStateContract.GetStateName(actionType);
    }

    private void RestoreThirdPersonVisualHeight()
    {
        if (_viewType != PlayerViewType.ThirdPerson)
        {
            return;
        }

        // 滑铲的人形动画已经把髋部和四肢压到贴地姿势，CharacterController
        // 也会保持底面不动地缩短碰撞体。这里不能再把整个模型根节点固定下沉，
        // 否则不同身高的角色都会在动画低点被二次压进地面。
        Vector3 position = transform.localPosition;
        position.y = _restLocalPosition.y;
        transform.localPosition = position;
    }

    private static bool IsReloadAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.Reload ||
            actionType == WeaponActionType.EmptyReload ||
            actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private static bool IsPerRoundAction(WeaponActionType actionType)
    {
        return actionType == WeaponActionType.PerRoundStart ||
            actionType == WeaponActionType.PerRoundInsert ||
            actionType == WeaponActionType.PerRoundEnd;
    }

    private void ApplyFloat(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash,
        float value)
    {
        if (!animator ||
            !animator.runtimeAnimatorController ||
            !parameters.HasFloat(parameterHash))
        {
            return;
        }

        animator.SetFloat(parameterHash, value, _parameterDampTime, Time.deltaTime);
    }

    private static void ApplyBool(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash,
        bool value)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasBool(parameterHash))
        {
            animator.SetBool(parameterHash, value);
        }
    }

    private static void ApplyInt(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash,
        int value)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasInt(parameterHash))
        {
            animator.SetInteger(parameterHash, value);
        }
    }

    private static void ApplyTrigger(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasTrigger(parameterHash))
        {
            animator.SetTrigger(parameterHash);
        }
    }

    private static void ResetTrigger(
        Animator animator,
        AnimatorParameterCache parameters,
        int parameterHash)
    {
        if (animator &&
            animator.runtimeAnimatorController &&
            parameters.HasTrigger(parameterHash))
        {
            animator.ResetTrigger(parameterHash);
        }
    }

    private sealed class AnimatorParameterCache
    {
        private readonly HashSet<int> _floats = new HashSet<int>();
        private readonly HashSet<int> _bools = new HashSet<int>();
        private readonly HashSet<int> _ints = new HashSet<int>();
        private readonly HashSet<int> _triggers = new HashSet<int>();

        public void Refresh(Animator animator)
        {
            _floats.Clear();
            _bools.Clear();
            _ints.Clear();
            _triggers.Clear();

            if (!animator || !animator.runtimeAnimatorController)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter parameter = parameters[i];
                switch (parameter.type)
                {
                    case AnimatorControllerParameterType.Float:
                        _floats.Add(parameter.nameHash);
                        break;
                    case AnimatorControllerParameterType.Bool:
                        _bools.Add(parameter.nameHash);
                        break;
                    case AnimatorControllerParameterType.Int:
                        _ints.Add(parameter.nameHash);
                        break;
                    case AnimatorControllerParameterType.Trigger:
                        _triggers.Add(parameter.nameHash);
                        break;
                }
            }
        }

        public bool HasFloat(int parameterHash)
        {
            return _floats.Contains(parameterHash);
        }

        public bool HasBool(int parameterHash)
        {
            return _bools.Contains(parameterHash);
        }

        public bool HasInt(int parameterHash)
        {
            return _ints.Contains(parameterHash);
        }

        public bool HasTrigger(int parameterHash)
        {
            return _triggers.Contains(parameterHash);
        }
    }
}
