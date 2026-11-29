using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;

[ExecuteAlways]
public sealed class FirstPersonCameraEffectOrigin : MonoBehaviour
{
    private struct LayerPose
    {
        public Vector3 Position;
        public Vector3 Rotation;
    }

    [SerializeField] private Vector3 _localPosition;
    [SerializeField] private Quaternion _localRotation = Quaternion.identity;
    private readonly Dictionary<object, LayerPose> _layers =
        new Dictionary<object, LayerPose>();
    private PlayableDirector _director;

    public Vector3 LocalPosition
    {
        get
        {
            return _localPosition;
        }
    }

    public Quaternion LocalRotation
    {
        get
        {
            return _localRotation;
        }
    }

    public void CaptureCurrentPose()
    {
        _localPosition = transform.localPosition;
        _localRotation = transform.localRotation;
        ClearLayers();
    }

    public void BindDirector(PlayableDirector director)
    {
        if (_director)
        {
            _director.stopped -= OnDirectorStopped;
        }
        _director = director;
        if (_director)
        {
            _director.stopped += OnDirectorStopped;
        }
    }

    public void SetLayer(object owner, Vector3 position, Vector3 rotation)
    {
        _layers[owner] = new LayerPose
        {
            Position = position,
            Rotation = rotation
        };
        ApplyLayers();
    }

    public void RemoveLayer(object owner)
    {
        if (_layers.Remove(owner))
        {
            ApplyLayers();
        }
    }

    private void OnEnable()
    {
        BindDirector(GetComponentInParent<PlayableDirector>());
        ClearLayers();
    }

    private void Update()
    {
        if (_layers.Count == 0)
        {
            return;
        }
        if (!_director)
        {
            BindDirector(GetComponentInParent<PlayableDirector>());
        }
        if (_director && !_director.playableGraph.IsValid())
        {
            ClearLayers();
        }
    }

    private void OnDisable()
    {
        if (_director)
        {
            _director.stopped -= OnDirectorStopped;
        }
        _director = null;
        ClearLayers();
    }

    private void OnDirectorStopped(PlayableDirector director)
    {
        ClearLayers();
    }

    private void ClearLayers()
    {
        _layers.Clear();
        ApplyLayers();
    }

    private void ApplyLayers()
    {
        Vector3 position = Vector3.zero;
        Vector3 rotation = Vector3.zero;
        foreach (LayerPose layer in _layers.Values)
        {
            position += layer.Position;
            rotation += layer.Rotation;
        }
        transform.localPosition = _localPosition + position;
        transform.localRotation = _localRotation * Quaternion.Euler(rotation);
    }
}
