using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum RangeTargetMoveAxis
{
    [InspectorName("固定不动")] Stationary = 0,
    [InspectorName("左右")] LocalRight = 1,
    [InspectorName("前后")] LocalForward = 2
}

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterHealth))]
[RequireComponent(typeof(PlayerInfo))]
public sealed class RangeTargetCtrl : MonoBehaviour
{
    private sealed class IgnoredActor
    {
        public CharacterController Controller;
        public Collider[] Colliders;
    }

    [Header("移动")]
    [SerializeField] private RangeTargetMoveAxis _moveAxis = RangeTargetMoveAxis.Stationary;
    [SerializeField, Min(0f), InspectorName("单侧移动距离")] private float _moveDistance = 2f;
    [SerializeField, Min(0f), InspectorName("移动速度")] private float _moveSpeed = 1.5f;
    [SerializeField, InspectorName("自动往返游荡")] private bool _autoWander = true;
    [SerializeField, InspectorName("碰到障碍自动返回")] private bool _reverseOnObstacle = true;
    [SerializeField, Min(0.01f), InspectorName("障碍检测余量")] private float _obstaclePadding = 0.2f;
    [SerializeField, InspectorName("障碍层")] private LayerMask _obstacleMask = ~0;

    [Header("倒下与复活")]
    [SerializeField, Range(1f, 180f), InspectorName("后倒角度")] private float _fallAngle = 90f;
    [SerializeField, Min(0.01f), InspectorName("倒下时间")] private float _fallDuration = 0.35f;
    [SerializeField, Min(0f), InspectorName("死亡停留时间")] private float _deathDuration = 2f;
    [SerializeField, Min(0.01f), InspectorName("回正时间")] private float _standUpDuration = 0.8f;
    [SerializeField, InspectorName("底边转轴（可选）")] private Transform _bottomPivot;

    private CharacterHealth _health;
    private Vector3 _originPosition;
    private Quaternion _originRotation;
    private Vector3 _localAxis;
    private float _wanderDirection = 1f;
    private bool _dead;
    private Coroutine _deathRoutine;
    private BoxCollider _movementBounds;
    private Collider[] _targetColliders;
    private readonly List<IgnoredActor> _ignoredActors = new List<IgnoredActor>();
    private bool _restoreActorCollisions;

    public string DisplayName
    {
        get
        {
            PlayerInfo info = GetComponent<PlayerInfo>();
            return info ? info.PlayerName : name;
        }
        set
        {
            string targetName = string.IsNullOrWhiteSpace(value) ? "训练标靶" : value.Trim();
            PlayerInfo info = GetComponent<PlayerInfo>();
            if (info) info.SetPlayerName(targetName);
            gameObject.name = targetName;
        }
    }
    public float MaximumHealth { get { return _health ? _health.MaxHealth : 100f; } }
    public Vector3 PlacementOriginPosition { get { return _originPosition; } }
    public RangeTargetMoveAxis MoveAxis { get { return _moveAxis; } }
    public float MoveDistance { get { return _moveDistance; } }
    public float MoveSpeed { get { return _moveSpeed; } }
    public bool AutoWander { get { return _autoWander; } }
    public bool ReverseOnObstacle { get { return _reverseOnObstacle; } }
    public float FallAngle { get { return _fallAngle; } }
    public float FallDuration { get { return _fallDuration; } }
    public float DeathDuration { get { return _deathDuration; } }
    public float StandUpDuration { get { return _standUpDuration; } }

    public void ApplyConfiguration(
        string displayName,
        float maximumHealth,
        RangeTargetMoveAxis moveAxis,
        float moveDistance,
        float moveSpeed,
        bool autoWander,
        bool reverseOnObstacle,
        float fallAngle,
        float fallDuration,
        float deathDuration,
        float standUpDuration)
    {
        DisplayName = displayName;
        if (!_health) _health = GetComponent<CharacterHealth>();
        _health.SetMaximumHealth(maximumHealth);
        _health.SetRecoveryEnabled(false);
        _moveAxis = moveAxis;
        _moveDistance = Mathf.Max(0f, moveDistance);
        _moveSpeed = Mathf.Max(0f, moveSpeed);
        _autoWander = autoWander;
        _reverseOnObstacle = reverseOnObstacle;
        _fallAngle = Mathf.Clamp(fallAngle, 1f, 180f);
        _fallDuration = Mathf.Max(0.01f, fallDuration);
        _deathDuration = Mathf.Max(0f, deathDuration);
        _standUpDuration = Mathf.Max(0.01f, standUpDuration);
        _originPosition = transform.position;
        _originRotation = transform.rotation;
        _localAxis = ResolveMoveAxis();
    }

    public void SetMovementBounds(BoxCollider movementBounds)
    {
        _movementBounds = movementBounds;
    }

    private void Awake()
    {
        _health = GetComponent<CharacterHealth>();
        _health.SetRecoveryEnabled(false);
        PlayerInfo info = GetComponent<PlayerInfo>();
        if (info && info.PlayerName == "玩家") info.SetPlayerName("靶场靶子");
        _originPosition = transform.position;
        _originRotation = transform.rotation;
        _localAxis = ResolveMoveAxis();
        EnsureHitboxes();
        _targetColliders = GetComponentsInChildren<Collider>(true);
    }

    private void OnEnable()
    {
        if (_health) _health.Died += HandleDied;
    }

    private void OnDisable()
    {
        if (_health) _health.Died -= HandleDied;
        RestoreAllActorCollisions();
    }

    private void Update()
    {
        if (_restoreActorCollisions) RestoreClearedActorCollisions();
        if (!_autoWander || _dead || _moveAxis == RangeTargetMoveAxis.Stationary ||
            _moveDistance <= 0f || _moveSpeed <= 0f) return;
        float offset = Vector3.Dot(transform.position - _originPosition, _localAxis);
        if (offset >= _moveDistance) _wanderDirection = -1f;
        else if (offset <= -_moveDistance) _wanderDirection = 1f;
        Vector3 step = _localAxis * (_wanderDirection * _moveSpeed * Time.deltaTime);
        if (_reverseOnObstacle && MovementWouldHitObstacle(step))
        {
            _wanderDirection *= -1f;
            return;
        }
        transform.position += step;
    }

    private void HandleDied()
    {
        if (_dead) return;
        _dead = true;
        IgnoreActorCollisions();
        if (_deathRoutine != null) StopCoroutine(_deathRoutine);
        _deathRoutine = StartCoroutine(DeathSequence());
    }

    private IEnumerator DeathSequence()
    {
        Vector3 standingPosition = transform.position;
        Quaternion standingRotation = transform.rotation;
        Vector3 pivot = ResolveBottomPivot();
        Quaternion startRotation = standingRotation;
        Quaternion targetRotation = Quaternion.AngleAxis(-_fallAngle, transform.right) * startRotation;
        yield return RotateAroundPivot(pivot, startRotation, targetRotation, _fallDuration);
        if (_deathDuration > 0f) yield return new WaitForSeconds(_deathDuration);
        startRotation = transform.rotation;
        yield return RotateAroundPivot(pivot, startRotation, standingRotation, _standUpDuration);
        transform.SetPositionAndRotation(standingPosition, standingRotation);
        _health.ResetHealth();
        _dead = false;
        _restoreActorCollisions = true;
        RestoreClearedActorCollisions();
        _deathRoutine = null;
    }

    private void IgnoreActorCollisions()
    {
        RestoreAllActorCollisions();
        if (_targetColliders == null || _targetColliders.Length == 0)
            _targetColliders = GetComponentsInChildren<Collider>(true);

        IReadOnlyList<CharacterHealth> actors = CharacterHealth.Actors;
        for (int i = 0; i < actors.Count; i++)
        {
            CharacterHealth actor = actors[i];
            if (!actor || actor == _health) continue;
            CharacterController controller = actor.GetComponent<CharacterController>();
            if (!controller) continue;
            Collider[] colliders = actor.GetComponentsInChildren<Collider>(true);
            SetActorCollisionIgnored(colliders, true);
            _ignoredActors.Add(new IgnoredActor
            {
                Controller = controller,
                Colliders = colliders
            });
        }
    }

    private void RestoreClearedActorCollisions()
    {
        for (int i = _ignoredActors.Count - 1; i >= 0; i--)
        {
            IgnoredActor actor = _ignoredActors[i];
            if (actor.Controller && IntersectsTarget(actor.Controller.bounds)) continue;
            SetActorCollisionIgnored(actor.Colliders, false);
            _ignoredActors.RemoveAt(i);
        }
        _restoreActorCollisions = _ignoredActors.Count > 0;
    }

    private void RestoreAllActorCollisions()
    {
        for (int i = 0; i < _ignoredActors.Count; i++)
            SetActorCollisionIgnored(_ignoredActors[i].Colliders, false);
        _ignoredActors.Clear();
        _restoreActorCollisions = false;
    }

    private bool IntersectsTarget(Bounds bounds)
    {
        if (_targetColliders == null) return false;
        for (int i = 0; i < _targetColliders.Length; i++)
        {
            Collider targetCollider = _targetColliders[i];
            if (targetCollider && targetCollider.enabled &&
                targetCollider.bounds.Intersects(bounds))
                return true;
        }
        return false;
    }

    private void SetActorCollisionIgnored(Collider[] actorColliders, bool ignored)
    {
        if (_targetColliders == null || actorColliders == null) return;
        for (int targetIndex = 0; targetIndex < _targetColliders.Length; targetIndex++)
        {
            Collider targetCollider = _targetColliders[targetIndex];
            if (!targetCollider) continue;
            for (int actorIndex = 0; actorIndex < actorColliders.Length; actorIndex++)
            {
                Collider actorCollider = actorColliders[actorIndex];
                if (actorCollider)
                    Physics.IgnoreCollision(targetCollider, actorCollider, ignored);
            }
        }
    }

    private IEnumerator RotateAroundPivot(
        Vector3 pivot,
        Quaternion startRotation,
        Quaternion targetRotation,
        float duration)
    {
        Vector3 startOffset = transform.position - pivot;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            Quaternion rotation = Quaternion.Slerp(startRotation, targetRotation, t);
            Quaternion delta = rotation * Quaternion.Inverse(startRotation);
            transform.SetPositionAndRotation(pivot + delta * startOffset, rotation);
            yield return null;
        }
    }

    private Vector3 ResolveBottomPivot()
    {
        if (_bottomPivot) return _bottomPivot.position;
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        if (colliders.Length == 0) return transform.position;
        Bounds bounds = colliders[0].bounds;
        for (int i = 1; i < colliders.Length; i++) bounds.Encapsulate(colliders[i].bounds);
        return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    private Vector3 ResolveMoveAxis()
    {
        switch (_moveAxis)
        {
            case RangeTargetMoveAxis.LocalRight:
                return transform.right;
            case RangeTargetMoveAxis.LocalForward:
                return transform.forward;
            default:
                return Vector3.zero;
        }
    }

    private bool MovementWouldHitObstacle(Vector3 step)
    {
        if (step.sqrMagnitude <= 0.000001f) return false;
        Bounds targetBounds = CalculateBounds();
        if (_movementBounds && WouldLeaveMovementBounds(targetBounds, step)) return true;

        Vector3 direction = step.normalized;
        float leadingExtent = Mathf.Abs(direction.x) * targetBounds.extents.x +
            Mathf.Abs(direction.y) * targetBounds.extents.y +
            Mathf.Abs(direction.z) * targetBounds.extents.z;
        RaycastHit[] hits = Physics.RaycastAll(targetBounds.center, direction,
            leadingExtent + step.magnitude + _obstaclePadding, _obstacleMask,
            QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTransform = hits[i].collider.transform;
            if (hitTransform == transform || hitTransform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    private bool WouldLeaveMovementBounds(Bounds targetBounds, Vector3 step)
    {
        Transform boundsTransform = _movementBounds.transform;
        Vector3 halfSize = _movementBounds.size * 0.5f;
        Vector3 scale = boundsTransform.lossyScale;
        float paddingX = _obstaclePadding / Mathf.Max(0.0001f, Mathf.Abs(scale.x));
        float paddingZ = _obstaclePadding / Mathf.Max(0.0001f, Mathf.Abs(scale.z));
        float allowedMinX = _movementBounds.center.x - Mathf.Max(0f, halfSize.x - paddingX);
        float allowedMaxX = _movementBounds.center.x + Mathf.Max(0f, halfSize.x - paddingX);
        float allowedMinZ = _movementBounds.center.z - Mathf.Max(0f, halfSize.z - paddingZ);
        float allowedMaxZ = _movementBounds.center.z + Mathf.Max(0f, halfSize.z - paddingZ);

        Vector3 min = targetBounds.min + step;
        Vector3 max = targetBounds.max + step;
        for (int x = 0; x <= 1; x++)
        {
            for (int y = 0; y <= 1; y++)
            {
                for (int z = 0; z <= 1; z++)
                {
                    Vector3 worldCorner = new Vector3(
                        x == 0 ? min.x : max.x,
                        y == 0 ? min.y : max.y,
                        z == 0 ? min.z : max.z);
                    Vector3 localCorner = boundsTransform.InverseTransformPoint(worldCorner);
                    if (localCorner.x < allowedMinX || localCorner.x > allowedMaxX ||
                        localCorner.z < allowedMinZ || localCorner.z > allowedMaxZ)
                        return true;
                }
            }
        }
        return false;
    }

    private Bounds CalculateBounds()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        if (colliders.Length == 0) return new Bounds(transform.position, Vector3.zero);
        Bounds bounds = colliders[0].bounds;
        for (int i = 1; i < colliders.Length; i++) bounds.Encapsulate(colliders[i].bounds);
        return bounds;
    }

    private void EnsureHitboxes()
    {
        Collider[] colliders = GetComponentsInChildren<Collider>(true);
        if (colliders.Length == 0)
        {
            BoxCollider box = gameObject.AddComponent<BoxCollider>();
            box.size = Vector3.one;
            colliders = new Collider[] { box };
        }

        BoxCollider highestBox = null;
        float highestPoint = float.NegativeInfinity;
        for (int i = 0; i < colliders.Length; i++)
        {
            if (!(colliders[i] is BoxCollider box)) continue;
            float centerHeight = transform.InverseTransformPoint(
                box.transform.TransformPoint(box.center)).y;
            if (centerHeight <= highestPoint) continue;
            highestPoint = centerHeight;
            highestBox = box;
        }

        for (int i = 0; i < colliders.Length; i++)
        {
            Collider collider = colliders[i];
            GameObject owner = collider.gameObject;
            if (owner.GetComponents<Collider>().Length > 1 && collider is BoxCollider sourceBox)
            {
                bool isHeadProxy = sourceBox == highestBox;
                owner = new GameObject(isHeadProxy ? "头部命中区" : "身体命中区");
                owner.layer = sourceBox.gameObject.layer;
                owner.transform.SetParent(sourceBox.transform, false);
                BoxCollider proxy = owner.AddComponent<BoxCollider>();
                proxy.center = sourceBox.center;
                proxy.size = sourceBox.size;
                proxy.isTrigger = sourceBox.isTrigger;
                proxy.sharedMaterial = sourceBox.sharedMaterial;
                sourceBox.enabled = false;
            }
            BodyHitbox hitbox = owner.GetComponent<BodyHitbox>();
            if (!hitbox) hitbox = owner.AddComponent<BodyHitbox>();
            bool isHead = collider == highestBox;
            hitbox.Configure(
                _health,
                isHead ? BodyPart.Head : BodyPart.UpperBody,
                isHead ? 1.5f : 1f,
                isHead ? 2f : 1f);
        }
    }

    private void OnValidate()
    {
        _moveDistance = Mathf.Max(0f, _moveDistance);
        _moveSpeed = Mathf.Max(0f, _moveSpeed);
        _obstaclePadding = Mathf.Max(0.01f, _obstaclePadding);
        _fallDuration = Mathf.Max(0.01f, _fallDuration);
        _deathDuration = Mathf.Max(0f, _deathDuration);
        _standUpDuration = Mathf.Max(0.01f, _standUpDuration);
    }
}
