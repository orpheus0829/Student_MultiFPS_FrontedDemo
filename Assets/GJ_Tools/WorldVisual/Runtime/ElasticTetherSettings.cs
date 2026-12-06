using System;
using UnityEngine;

[Serializable]
public sealed class ElasticTetherSettings
{
    [Header("绳索")]
    [SerializeField, Min(0.0001f), InspectorName("长度（米）")] private float _length = 0.07f;
    [SerializeField, Range(0.1f, 12f), InspectorName("弹性频率")] private float _springFrequency = 3.5f;
    [SerializeField, Range(0f, 2f), InspectorName("阻尼")] private float _dampingRatio = 0.45f;
    [SerializeField, InspectorName("重力")] private Vector3 _gravity = new Vector3(0f, -9.81f, 0f);

    [Header("活动范围")]
    [SerializeField, Range(0f, 85f), InspectorName("最大摆角")] private float _maxSwingAngle = 22f;
    [SerializeField, Range(0f, 0.5f), InspectorName("最大伸缩比例")] private float _maxStretchRatio = 0.12f;
    [SerializeField, Min(0.01f), InspectorName("瞬移复位距离")] private float _teleportDistance = 1.5f;

    public float Length
    {
        get
        {
            return Sanitize(_length, 0.0001f, 10f, 0.07f);
        }
        set
        {
            _length = value;
        }
    }

    public float SpringFrequency
    {
        get
        {
            return Sanitize(_springFrequency, 0.1f, 12f, 3.5f);
        }
        set
        {
            _springFrequency = value;
        }
    }

    public float DampingRatio
    {
        get
        {
            return Sanitize(_dampingRatio, 0f, 2f, 0.45f);
        }
        set
        {
            _dampingRatio = value;
        }
    }

    public Vector3 Gravity
    {
        get
        {
            if (!IsFinite(_gravity.x) || !IsFinite(_gravity.y) || !IsFinite(_gravity.z))
            {
                return new Vector3(0f, -9.81f, 0f);
            }

            return Vector3.ClampMagnitude(_gravity, 100f);
        }
        set
        {
            _gravity = value;
        }
    }

    public float MaxSwingAngle
    {
        get
        {
            return Sanitize(_maxSwingAngle, 0f, 85f, 22f);
        }
        set
        {
            _maxSwingAngle = value;
        }
    }

    public float MaxStretchRatio
    {
        get
        {
            return Sanitize(_maxStretchRatio, 0f, 0.5f, 0.12f);
        }
        set
        {
            _maxStretchRatio = value;
        }
    }

    public float TeleportDistance
    {
        get
        {
            return Sanitize(_teleportDistance, 0.01f, 100f, 1.5f);
        }
        set
        {
            _teleportDistance = value;
        }
    }

    private static float Sanitize(float value, float minimum, float maximum, float fallback)
    {
        if (!IsFinite(value))
        {
            return fallback;
        }

        return Mathf.Clamp(value, minimum, maximum);
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
