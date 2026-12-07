using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class AccessoryMountBinding
{
    private readonly Transform _root;
    private readonly Vector3 _weaponCenter;
    private readonly Vector3 _weaponSize;
    private readonly Quaternion _weaponRotation;
    private Renderer _visibilitySource;
    private bool _hasVisibilitySource;

    public Transform Root { get { return _root; } }
    public bool IsValid { get { return _root; } }
    public bool IsVisible
    {
        get
        {
            return IsValid && _root.gameObject.activeInHierarchy &&
                (!_hasVisibilitySource || _visibilitySource && _visibilitySource.enabled &&
                    _visibilitySource.gameObject.activeInHierarchy && !_visibilitySource.forceRenderingOff);
        }
    }
    public int Layer
    {
        get
        {
            if (_visibilitySource)
            {
                return _visibilitySource.gameObject.layer;
            }
            return _root ? _root.gameObject.layer : 0;
        }
    }

    private AccessoryMountBinding(Transform root, Transform muzzle)
    {
        _root = root;
        List<Vector3> geometry = CaptureWeaponGeometry(root);
        Bounds bounds = CalculateBounds(geometry, Quaternion.identity);
        Vector3 forward = GetLongestAxis(bounds.size);
        if (muzzle)
        {
            Vector3 toMuzzle = root.InverseTransformPoint(muzzle.position) - bounds.center;
            if (Vector3.Dot(forward, toMuzzle) < 0f)
            {
                forward = -forward;
            }
        }
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, forward);
        if (up.sqrMagnitude < 0.01f)
        {
            up = Vector3.ProjectOnPlane(Vector3.forward, forward);
        }
        _weaponRotation = Quaternion.LookRotation(forward, up.normalized);
        Bounds canonical = CalculateBounds(geometry, Quaternion.Inverse(_weaponRotation));
        _weaponCenter = _weaponRotation * canonical.center;
        _weaponSize = canonical.size;
    }

    public static AccessoryMountBinding CreateWeapon(Transform root, Transform muzzle = null)
    {
        if (!root)
        {
            throw new ArgumentNullException(nameof(root));
        }
        return new AccessoryMountBinding(root, muzzle);
    }

    public bool SupportsPoint(AccessoryMountPoint point)
    {
        return IsValid && point != null && point.IsValid;
    }

    public void SetVisibilitySource(Renderer renderer)
    {
        _visibilitySource = renderer;
        _hasVisibilitySource = renderer;
    }

    public AccessoryMountFrame GetFrame(AccessoryMountPoint point)
    {
        if (!SupportsPoint(point))
        {
            throw new InvalidOperationException("武器附着对象或挂点已失效。");
        }
        return new AccessoryMountFrame(_root.TransformPoint(_weaponCenter),
            _root.rotation * _weaponRotation,
            new Vector3(
                _weaponSize.x * _root.TransformVector(_weaponRotation * Vector3.right).magnitude,
                _weaponSize.y * _root.TransformVector(_weaponRotation * Vector3.up).magnitude,
                _weaponSize.z * _root.TransformVector(_weaponRotation * Vector3.forward).magnitude));
    }

    public Pose GetPose(AccessoryMountPoint point)
    {
        AccessoryMountFrame frame = GetFrame(point);
        return new Pose(frame.TransformPoint(point.Position), frame.Rotation * Quaternion.Euler(point.EulerAngles));
    }

    public void AddCollisionShapes(PhysicsTether tether)
    {
        if (!IsValid || tether == null)
        {
            return;
        }
        foreach (Renderer renderer in _root.GetComponentsInChildren<Renderer>(true))
        {
            if (!renderer.GetComponentInParent<AccessoryVisualCtrl>(true) &&
                (renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
            {
                tether.AddMesh(renderer);
            }
        }
    }

    private static List<Vector3> CaptureWeaponGeometry(Transform root)
    {
        List<Vector3> geometry = new List<Vector3>();
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
            {
                continue;
            }
            if (renderer.GetComponentInParent<AccessoryVisualCtrl>(true))
            {
                continue;
            }
            if (!TryGetGeometryBounds(renderer, out Bounds local))
            {
                continue;
            }
            Matrix4x4 toRoot = root.worldToLocalMatrix * renderer.localToWorldMatrix;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                geometry.Add(toRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, sign)));
            }
        }
        return geometry;
    }

    private static bool TryGetGeometryBounds(Renderer renderer, out Bounds bounds)
    {
        bounds = default;
        if (renderer is SkinnedMeshRenderer skinned)
        {
            if (!skinned.sharedMesh)
            {
                return false;
            }
            Mesh baked = new Mesh();
            baked.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                skinned.BakeMesh(baked, false);
                if (baked.vertexCount == 0)
                {
                    return false;
                }
                baked.RecalculateBounds();
                bounds = baked.bounds;
                return true;
            }
            finally
            {
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(baked);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(baked);
                }
            }
        }
        MeshFilter filter = renderer.GetComponent<MeshFilter>();
        if (!filter || !filter.sharedMesh)
        {
            return false;
        }
        bounds = filter.sharedMesh.bounds;
        return true;
    }

    private static Bounds CalculateBounds(List<Vector3> geometry, Quaternion canonicalRotation)
    {
        Bounds bounds = geometry.Count > 0
            ? new Bounds(canonicalRotation * geometry[0], Vector3.zero)
            : new Bounds(Vector3.zero, Vector3.one * 0.01f);
        for (int i = 1; i < geometry.Count; i++)
        {
            bounds.Encapsulate(canonicalRotation * geometry[i]);
        }
        Vector3 size = bounds.size;
        bounds.size = new Vector3(Mathf.Max(0.001f, size.x), Mathf.Max(0.001f, size.y), Mathf.Max(0.001f, size.z));
        return bounds;
    }

    private static Vector3 GetLongestAxis(Vector3 size)
    {
        if (size.x >= size.y && size.x >= size.z)
        {
            return Vector3.right;
        }
        return size.y >= size.z ? Vector3.up : Vector3.forward;
    }

}
