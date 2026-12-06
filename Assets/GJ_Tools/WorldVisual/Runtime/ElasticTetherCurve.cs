using System;
using UnityEngine;

public static class ElasticTetherCurve
{
    private const float DirectionEpsilon = 0.00000001f;

    public static void Fill(
        Vector3[] points,
        Vector3 origin,
        Vector3 exitDirection,
        float fixedLength,
        Vector3 end,
        Vector3 gravity,
        float freeLength)
    {
        if (points == null || points.Length < 4)
        {
            throw new ArgumentException("绳索曲线至少需要四个采样点。", nameof(points));
        }
        exitDirection = GetDirection(exitDirection, Vector3.forward);
        Vector3 exit = origin + exitDirection * Mathf.Max(0f, fixedLength);
        points[0] = origin;
        points[1] = Vector3.Lerp(origin, exit, 0.5f);
        points[2] = exit;
        int segmentCount = points.Length - 3;
        for (int i = 3; i < points.Length; i++)
        {
            float time = (i - 2) / (float)segmentCount;
            points[i] = Evaluate(exit, exitDirection, end, gravity, freeLength, time);
        }
    }

    public static Vector3 Evaluate(
        Vector3 exit,
        Vector3 exitDirection,
        Vector3 end,
        Vector3 gravity,
        float freeLength,
        float time)
    {
        time = Mathf.Clamp01(time);
        exitDirection = GetDirection(exitDirection, Vector3.forward);
        Vector3 offset = end - exit;
        float distance = offset.magnitude;
        freeLength = Mathf.Max(0f, freeLength);
        float handleLength = Mathf.Min(distance * 0.25f, freeLength * 0.15f);
        Vector3 controlStart = exit + exitDirection * handleLength;
        Vector3 controlEnd = end - GetDirection(offset, exitDirection) * handleLength;
        float remaining = 1f - time;
        Vector3 position = exit * (remaining * remaining * remaining) +
            controlStart * (3f * remaining * remaining * time) +
            controlEnd * (3f * remaining * time * time) + end * (time * time * time);
        float slack = Mathf.Max(0f, freeLength - distance);
        float sag = Mathf.Min(slack * 0.5f, Mathf.Min(freeLength * 0.1f, distance * 0.25f));
        Vector3 gravityDirection = GetDirection(gravity, Vector3.zero);
        return position + gravityDirection * (sag * 16f * time * time * remaining * remaining);
    }

    private static Vector3 GetDirection(Vector3 direction, Vector3 fallback)
    {
        if (direction.sqrMagnitude <= DirectionEpsilon)
        {
            return fallback;
        }
        return direction.normalized;
    }
}
