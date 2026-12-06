using UnityEngine;

public sealed class ElasticTetherSolver
{
    private const double SimulationStep = 1d / 240d;
    private const float MaximumDeltaTime = 0.1f;
    private const float DirectionEpsilon = 0.0000001f;

    private ElasticTetherSettings _settings;
    private Vector3 _position;
    private Vector3 _velocity;
    private Vector3 _sampledPosition;
    private Vector3 _previousAnchor;
    private Vector3 _previousRestDirection;
    private double _accumulatedTime;
    private bool _isInitialized;
    private bool _isUnfolding;

    public Vector3 Position
    {
        get
        {
            return _sampledPosition;
        }
    }

    public Vector3 Direction
    {
        get
        {
            return GetDirection(_sampledPosition - _previousAnchor, _previousRestDirection);
        }
    }

    public Vector3 Velocity
    {
        get
        {
            return _velocity;
        }
    }

    public bool IsInitialized
    {
        get
        {
            return _isInitialized;
        }
    }

    public ElasticTetherSolver(ElasticTetherSettings settings)
    {
        _settings = settings ?? new ElasticTetherSettings();
    }

    public void SetSettings(ElasticTetherSettings settings)
    {
        _settings = settings ?? new ElasticTetherSettings();
        if (_isInitialized)
        {
            Reset(_previousAnchor, _previousRestDirection);
        }
    }

    public void Reset(Vector3 anchor, Vector3 restDirection)
    {
        _previousAnchor = IsFinite(anchor) ? anchor : Vector3.zero;
        _previousRestDirection = GetDirection(restDirection, Vector3.down);
        _position = _previousAnchor + _previousRestDirection * _settings.Length;
        _sampledPosition = _position;
        _velocity = Vector3.zero;
        _accumulatedTime = 0d;
        _isInitialized = true;
        _isUnfolding = false;
    }

    public void ResetCollapsed(Vector3 anchor, Vector3 restDirection)
    {
        Reset(anchor, restDirection);
        _position = _previousAnchor;
        _sampledPosition = _position;
        _isUnfolding = true;
    }

    public void Step(Vector3 anchor, Vector3 restDirection, float deltaTime)
    {
        if (!IsFinite(anchor))
        {
            return;
        }

        restDirection = GetDirection(restDirection, Vector3.down);
        if (_isInitialized && _isUnfolding && deltaTime == 0f)
        {
            return;
        }
        if (!_isInitialized || !IsFinite(deltaTime) || deltaTime <= 0f)
        {
            Reset(anchor, restDirection);
            return;
        }

        float teleportDistance = _settings.TeleportDistance;
        if ((anchor - _previousAnchor).sqrMagnitude > teleportDistance * teleportDistance)
        {
            Reset(anchor, restDirection);
            return;
        }

        deltaTime = Mathf.Min(deltaTime, MaximumDeltaTime);
        Vector3 anchorVelocity = (anchor - _previousAnchor) / deltaTime;
        double previousAccumulatedTime = _accumulatedTime;
        _accumulatedTime += deltaTime;
        double elapsedTime = SimulationStep - previousAccumulatedTime;

        while (_accumulatedTime + 0.000000001d >= SimulationStep)
        {
            float fraction = Mathf.Clamp01((float)(elapsedTime / deltaTime));
            Vector3 stepAnchor = Vector3.LerpUnclamped(_previousAnchor, anchor, fraction);
            Vector3 stepDirection = Vector3.Slerp(_previousRestDirection, restDirection, fraction);
            Simulate(stepAnchor, stepDirection, anchorVelocity, (float)SimulationStep);
            _accumulatedTime -= SimulationStep;
            elapsedTime += SimulationStep;
        }

        _accumulatedTime = System.Math.Max(0d, _accumulatedTime);
        _sampledPosition = _position + _velocity * (float)_accumulatedTime;
        Vector3 sampleVelocity = _velocity;
        Constrain(ref _sampledPosition, ref sampleVelocity, anchor, restDirection, anchorVelocity);
        _previousAnchor = anchor;
        _previousRestDirection = restDirection;
    }

    private void Simulate(Vector3 anchor, Vector3 restDirection, Vector3 anchorVelocity, float deltaTime)
    {
        float angularFrequency = 2f * Mathf.PI * _settings.SpringFrequency;
        Vector3 targetPosition = anchor + restDirection * _settings.Length;
        Vector3 acceleration = (targetPosition - _position) * (angularFrequency * angularFrequency)
            - (_velocity - anchorVelocity) * (2f * _settings.DampingRatio * angularFrequency)
            + _settings.Gravity;
        _velocity += acceleration * deltaTime;
        _position += _velocity * deltaTime;
        Constrain(ref _position, ref _velocity, anchor, restDirection, anchorVelocity);

        if (!IsFinite(_position) || !IsFinite(_velocity))
        {
            _position = targetPosition;
            _velocity = anchorVelocity;
        }
        if (_isUnfolding && Vector3.Distance(_position, anchor) >= _settings.Length * (1f - _settings.MaxStretchRatio))
        {
            _isUnfolding = false;
        }
    }

    private void Constrain(
        ref Vector3 position,
        ref Vector3 velocity,
        Vector3 anchor,
        Vector3 restDirection,
        Vector3 anchorVelocity)
    {
        Vector3 offset = position - anchor;
        float distance = offset.magnitude;
        Vector3 direction = GetDirection(offset, restDirection);
        Vector3 relativeVelocity = velocity - anchorVelocity;
        float angle = _settings.MaxSwingAngle * Mathf.Deg2Rad;
        float cosine = Mathf.Cos(angle);
        float directionCosine = Vector3.Dot(direction, restDirection);

        if (directionCosine < cosine)
        {
            Vector3 tangent = Vector3.ProjectOnPlane(direction, restDirection);
            if (tangent.sqrMagnitude <= DirectionEpsilon)
            {
                Vector3 alternateAxis = Mathf.Abs(restDirection.y) < 0.9f ? Vector3.up : Vector3.right;
                tangent = Vector3.Cross(restDirection, alternateAxis);
            }

            tangent.Normalize();
            direction = restDirection * cosine + tangent * Mathf.Sin(angle);
            if (angle <= DirectionEpsilon)
            {
                relativeVelocity = Vector3.Project(relativeVelocity, restDirection);
            }
            else
            {
                Vector3 outward = tangent * cosine - restDirection * Mathf.Sin(angle);
                float outwardSpeed = Vector3.Dot(relativeVelocity, outward);
                if (outwardSpeed > 0f)
                {
                    relativeVelocity -= outward * outwardSpeed;
                }
            }
        }

        float minimumLength = _isUnfolding ? 0f : _settings.Length * (1f - _settings.MaxStretchRatio);
        float maximumLength = _settings.Length * (1f + _settings.MaxStretchRatio);
        float radialSpeed = Vector3.Dot(relativeVelocity, direction);
        if (distance > maximumLength)
        {
            distance = maximumLength;
            if (radialSpeed > 0f)
            {
                relativeVelocity -= direction * radialSpeed;
            }
        }
        else if (distance < minimumLength)
        {
            distance = minimumLength;
            if (radialSpeed < 0f)
            {
                relativeVelocity -= direction * radialSpeed;
            }
        }

        position = anchor + direction * distance;
        velocity = relativeVelocity + anchorVelocity;
    }

    private static Vector3 GetDirection(Vector3 direction, Vector3 fallback)
    {
        if (!IsFinite(direction) || direction.sqrMagnitude <= DirectionEpsilon)
        {
            return fallback;
        }

        return direction.normalized;
    }

    private static bool IsFinite(Vector3 value)
    {
        return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
