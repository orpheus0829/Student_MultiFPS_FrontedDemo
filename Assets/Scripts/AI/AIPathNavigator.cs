using UnityEngine;
using UnityEngine.AI;

public sealed class AIPathNavigator
{
    private const float CornerReachedDistance = 0.65f;
    private readonly NavMeshPath _path = new NavMeshPath();
    private int _cornerIndex;
    private Vector3 _lastOrigin;
    private Vector3 _lastDestination;
    private float _nextCalculationTime;

    public bool HasPath
    {
        get
        {
            return _path.status != NavMeshPathStatus.PathInvalid &&
                _path.corners != null && _path.corners.Length > 1;
        }
    }

    public bool Calculate(Vector3 origin, Vector3 destination)
    {
        if (Time.time < _nextCalculationTime &&
            Vector3.Distance(origin, _lastOrigin) < 1f &&
            Vector3.Distance(destination, _lastDestination) < 1.5f)
        {
            return HasPath;
        }
        _nextCalculationTime = Time.time + 0.2f;
        _lastOrigin = origin;
        _lastDestination = destination;
        _path.ClearCorners();
        _cornerIndex = 1;
        if (!NavMesh.SamplePosition(origin, out NavMeshHit start, 3f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(destination, out NavMeshHit end, 6f, NavMesh.AllAreas))
        {
            return false;
        }

        return NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, _path) &&
            _path.status != NavMeshPathStatus.PathInvalid && _path.corners.Length > 1;
    }

    public Vector3 GetDirection(Vector3 position)
    {
        if (!HasPath)
        {
            return Vector3.zero;
        }

        while (_cornerIndex < _path.corners.Length - 1 &&
            Vector3.Distance(position, _path.corners[_cornerIndex]) <= CornerReachedDistance)
        {
            _cornerIndex++;
        }

        Vector3 direction = _path.corners[_cornerIndex] - position;
        direction.y = 0f;
        return direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.zero;
    }

    public bool HasArrived(Vector3 position, float stoppingDistance)
    {
        if (!HasPath)
        {
            return true;
        }

        Vector3 destination = _path.corners[_path.corners.Length - 1];
        destination.y = position.y;
        return Vector3.Distance(position, destination) <= stoppingDistance;
    }

    public bool PassesNear(Vector3 position, float radius)
    {
        if (!HasPath || _path.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        position.y = 0f;
        float radiusSquared = radius * radius;
        for (int i = _cornerIndex; i < _path.corners.Length; i++)
        {
            Vector3 start = _path.corners[i - 1];
            Vector3 end = _path.corners[i];
            start.y = 0f;
            end.y = 0f;
            Vector3 segment = end - start;
            float lengthSquared = segment.sqrMagnitude;
            float fraction = lengthSquared > 0.001f
                ? Mathf.Clamp01(Vector3.Dot(position - start, segment) / lengthSquared)
                : 0f;
            if ((position - (start + segment * fraction)).sqrMagnitude <= radiusSquared)
            {
                return true;
            }
        }

        return false;
    }
}
