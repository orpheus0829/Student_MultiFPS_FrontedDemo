using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class AccessoryMountBinding
{
    private readonly Transform _root;
    private readonly Animator _animator;
    private readonly bool _isCharacter;
    private readonly bool _isFirstPerson;
    private readonly SkinnedMeshRenderer _firstPersonSkin;
    private readonly float _characterScale;
    private readonly Transform[] _bones;
    private readonly Dictionary<Transform, Quaternion> _boneCorrections;
    private readonly Vector3 _weaponCenter;
    private readonly Vector3 _weaponSize;
    private readonly Quaternion _weaponRotation;
    private Renderer _visibilitySource;
    private bool _hasVisibilitySource;

    public Transform Root { get { return _root; } }

    public void AddCollisionShapes(PhysicsTether tether)
    {
        if (!IsValid || tether == null)
        {
            return;
        }
        if (!_isCharacter)
        {
            foreach (Renderer renderer in _root.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.GetComponentInParent<AccessoryVisualCtrl>(true) &&
                    (renderer is MeshRenderer || renderer is SkinnedMeshRenderer))
                {
                    tether.AddMesh(renderer);
                }
            }
            return;
        }
        AddCapsule(tether, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.033f);
        AddCapsule(tether, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.026f);
        AddCapsule(tether, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal, 0.024f);
        AddCapsule(tether, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.033f);
        AddCapsule(tether, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.026f);
        AddCapsule(tether, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal, 0.024f);
        if (_isFirstPerson)
        {
            return;
        }
        AddCapsule(tether, HumanBodyBones.Hips, HumanBodyBones.Spine, 0.105f);
        AddCapsule(tether, HumanBodyBones.Spine, HumanBodyBones.Chest, 0.105f);
        AddCapsule(tether, HumanBodyBones.Chest, HumanBodyBones.UpperChest, 0.095f);
        AddCapsule(tether, HumanBodyBones.Neck, HumanBodyBones.Head, 0.062f);
        AddCapsule(tether, HumanBodyBones.Head, HumanBodyBones.Head, 0.075f);
        AddCapsule(tether, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.065f);
        AddCapsule(tether, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.042f);
        AddCapsule(tether, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.065f);
        AddCapsule(tether, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.042f);
    }

    private void AddCapsule(PhysicsTether tether, HumanBodyBones start, HumanBodyBones end, float radius)
    {
        Transform first = _bones[(int)start];
        Transform second = _bones[(int)end];
        if (first)
        {
            tether.AddCapsule(first, second ? second : first, radius * _characterScale);
        }
    }

    public bool IsValid
    {
        get
        {
            return _root && (!_isCharacter || _animator) &&
                (!_isFirstPerson || _firstPersonSkin && _firstPersonSkin.sharedMesh);
        }
    }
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

    private AccessoryMountBinding(Animator animator)
    {
        _animator = animator;
        _isCharacter = true;
        _root = animator.transform;
        _bones = new Transform[(int)HumanBodyBones.LastBone];
        for (int i = 0; i < _bones.Length; i++)
        {
            _bones[i] = animator.GetBoneTransform((HumanBodyBones)i);
        }
        Dictionary<string, SkeletonBone> skeleton = new Dictionary<string, SkeletonBone>();
        SkeletonBone[] description = animator.avatar.humanDescription.skeleton ?? Array.Empty<SkeletonBone>();
        for (int i = 0; i < description.Length; i++)
        {
            if (!string.IsNullOrEmpty(description[i].name))
            {
                skeleton[description[i].name] = description[i];
            }
        }
        Dictionary<Transform, ReferencePose> reference = new Dictionary<Transform, ReferencePose>();
        reference[_root] = new ReferencePose(Matrix4x4.identity, Quaternion.identity);
        Vector3 hips = GetReferencePosition(HumanBodyBones.Hips, skeleton, reference, Vector3.zero);
        Vector3 head = GetReferencePosition(HumanBodyBones.Head, skeleton, reference, Vector3.up * 0.65f);
        Vector3 left = GetReferencePosition(HumanBodyBones.LeftUpperArm, skeleton, reference, Vector3.left * 0.2f);
        Vector3 right = GetReferencePosition(HumanBodyBones.RightUpperArm, skeleton, reference, Vector3.right * 0.2f);
        Vector3 up = head - hips;
        Vector3 forward = Vector3.Cross((right - left).normalized, up.normalized);
        Quaternion canonical = forward.sqrMagnitude > 0.00001f
            ? Quaternion.LookRotation(forward, up) : Quaternion.identity;
        _characterScale = Mathf.Max(0.1f, _root.TransformVector(up).magnitude / 0.65f);
        _boneCorrections = new Dictionary<Transform, Quaternion>();
        _boneCorrections[_root] = canonical;
        ReferencePose[] poses = new ReferencePose[_bones.Length];
        Vector3[] positions = new Vector3[_bones.Length];
        for (int i = 0; i < _bones.Length; i++)
        {
            if (_bones[i])
            {
                poses[i] = GetReferencePose(_bones[i], skeleton, reference);
                positions[i] = poses[i].Matrix.MultiplyPoint3x4(Vector3.zero);
            }
        }
        for (int i = 0; i < _bones.Length; i++)
        {
            if (_bones[i])
            {
                Quaternion frame = TryGetArmReferenceRotation((HumanBodyBones)i, positions, out Quaternion anatomical)
                    ? anatomical : canonical;
                _boneCorrections[_bones[i]] = Quaternion.Inverse(poses[i].Rotation) * frame;
            }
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

    private AccessoryMountBinding(Animator animator, SkinnedMeshRenderer skin)
    {
        _animator = animator;
        _root = animator.transform;
        _isCharacter = true;
        _isFirstPerson = true;
        _firstPersonSkin = skin;
        SetVisibilitySource(skin);
        _bones = new Transform[(int)HumanBodyBones.LastBone];
        _boneCorrections = new Dictionary<Transform, Quaternion>();
        Transform[] skinBones = skin.bones;
        Matrix4x4[] bindposes = skin.sharedMesh.bindposes;
        Dictionary<string, Transform> bonesByName = new Dictionary<string, Transform>();
        Dictionary<string, Matrix4x4> reference = new Dictionary<string, Matrix4x4>();
        for (int i = 0; i < skinBones.Length; i++)
        {
            if (skinBones[i] && skinBones[i].IsChildOf(_root))
            {
                bonesByName[skinBones[i].name] = skinBones[i];
                reference[skinBones[i].name] = bindposes[i].inverse;
            }
        }
        if (!reference.TryGetValue("pelvis", out Matrix4x4 hips) ||
            !reference.TryGetValue("head", out Matrix4x4 head) ||
            !reference.TryGetValue("upperarm_l", out Matrix4x4 left) ||
            !reference.TryGetValue("upperarm_r", out Matrix4x4 right))
        {
            throw new ArgumentException("第一人称手臂网格缺少共用骨架的身体参考绑姿。", nameof(skin));
        }
        Vector3 up = head.GetColumn(3) - hips.GetColumn(3);
        Vector3 across = right.GetColumn(3) - left.GetColumn(3);
        Vector3 forward = Vector3.Cross(across.normalized, up.normalized);
        if (up.sqrMagnitude <= 0f || forward.sqrMagnitude < 0.000001f)
        {
            throw new ArgumentException("第一人称手臂网格的参考绑姿无法确定身体方向。", nameof(skin));
        }
        _characterScale = Mathf.Max(0.1f, skin.transform.TransformVector(up).magnitude / 0.65f);
        Vector3[] positions = new Vector3[_bones.Length];
        Quaternion[] rotations = new Quaternion[_bones.Length];
        for (int i = 0; i < _bones.Length; i++)
        {
            string boneName = GetFirstPersonBoneName((HumanBodyBones)i);
            if (!string.IsNullOrEmpty(boneName) && bonesByName.TryGetValue(boneName, out Transform bone))
            {
                _bones[i] = bone;
                positions[i] = reference[boneName].GetColumn(3);
                rotations[i] = reference[boneName].rotation;
            }
        }
        for (int i = 0; i < _bones.Length; i++)
        {
            if (_bones[i] && TryGetArmReferenceRotation((HumanBodyBones)i, positions, out Quaternion anatomical))
            {
                _boneCorrections[_bones[i]] = Quaternion.Inverse(rotations[i]) * anatomical;
            }
            else
            {
                _bones[i] = null;
            }
        }
    }

    public static AccessoryMountBinding CreateCharacter(Animator animator)
    {
        if (!animator || !animator.isHuman)
        {
            throw new ArgumentException("角色附着位置需要有效的 Humanoid Animator。", nameof(animator));
        }
        return new AccessoryMountBinding(animator);
    }

    public static AccessoryMountBinding CreateWeapon(Transform root, Transform muzzle = null)
    {
        if (!root)
        {
            throw new ArgumentNullException(nameof(root));
        }
        return new AccessoryMountBinding(root, muzzle);
    }

    public static AccessoryMountBinding CreateFirstPerson(Animator animator, SkinnedMeshRenderer skin)
    {
        if (!animator)
        {
            throw new ArgumentNullException(nameof(animator));
        }
        if (!skin || !skin.sharedMesh || skin.bones.Length != skin.sharedMesh.bindposes.Length)
        {
            throw new ArgumentException("第一人称附着位置需要完整的手臂网格与参考绑姿。", nameof(skin));
        }
        return new AccessoryMountBinding(animator, skin);
    }

    public bool SupportsPoint(AccessoryMountPoint point)
    {
        if (!IsValid || point == null)
        {
            return false;
        }
        if (!_isFirstPerson)
        {
            return true;
        }
        int index = (int)point.Bone;
        return index >= 0 && index < _bones.Length && _bones[index];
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
            throw new InvalidOperationException("附着对象已失效，或当前表现骨架不支持该共用位置。");
        }
        if (_animator)
        {
            Transform bone = FindBone(point.Bone);
            Quaternion correction = _boneCorrections[bone];
            Quaternion rotation = bone.rotation * correction;
            return new AccessoryMountFrame(bone.position, rotation, Vector3.one * _characterScale);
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

    private Transform FindBone(HumanBodyBones id)
    {
        int index = (int)id;
        if (index >= 0 && index < _bones.Length && _bones[index])
        {
            return _bones[index];
        }
        if (_bones[(int)HumanBodyBones.Chest])
        {
            return _bones[(int)HumanBodyBones.Chest];
        }
        Transform hips = _bones[(int)HumanBodyBones.Hips];
        return hips ? hips : _root;
    }

    private static string GetFirstPersonBoneName(HumanBodyBones bone)
    {
        switch (bone)
        {
            case HumanBodyBones.LeftShoulder: return "clavicle_l";
            case HumanBodyBones.LeftUpperArm: return "upperarm_l";
            case HumanBodyBones.LeftLowerArm: return "lowerarm_l";
            case HumanBodyBones.LeftHand: return "hand_l";
            case HumanBodyBones.RightShoulder: return "clavicle_r";
            case HumanBodyBones.RightUpperArm: return "upperarm_r";
            case HumanBodyBones.RightLowerArm: return "lowerarm_r";
            case HumanBodyBones.RightHand: return "hand_r";
            case HumanBodyBones.LeftThumbProximal: return "thumb_01_l";
            case HumanBodyBones.LeftThumbIntermediate: return "thumb_02_l";
            case HumanBodyBones.LeftThumbDistal: return "thumb_03_l";
            case HumanBodyBones.LeftIndexProximal: return "index_01_l";
            case HumanBodyBones.LeftIndexIntermediate: return "index_02_l";
            case HumanBodyBones.LeftIndexDistal: return "index_03_l";
            case HumanBodyBones.LeftMiddleProximal: return "middle_01_l";
            case HumanBodyBones.LeftMiddleIntermediate: return "middle_02_l";
            case HumanBodyBones.LeftMiddleDistal: return "middle_03_l";
            case HumanBodyBones.LeftRingProximal: return "ring_01_l";
            case HumanBodyBones.LeftRingIntermediate: return "ring_02_l";
            case HumanBodyBones.LeftRingDistal: return "ring_03_l";
            case HumanBodyBones.LeftLittleProximal: return "pinky_01_l";
            case HumanBodyBones.LeftLittleIntermediate: return "pinky_02_l";
            case HumanBodyBones.LeftLittleDistal: return "pinky_03_l";
            case HumanBodyBones.RightThumbProximal: return "thumb_01_r";
            case HumanBodyBones.RightThumbIntermediate: return "thumb_02_r";
            case HumanBodyBones.RightThumbDistal: return "thumb_03_r";
            case HumanBodyBones.RightIndexProximal: return "index_01_r";
            case HumanBodyBones.RightIndexIntermediate: return "index_02_r";
            case HumanBodyBones.RightIndexDistal: return "index_03_r";
            case HumanBodyBones.RightMiddleProximal: return "middle_01_r";
            case HumanBodyBones.RightMiddleIntermediate: return "middle_02_r";
            case HumanBodyBones.RightMiddleDistal: return "middle_03_r";
            case HumanBodyBones.RightRingProximal: return "ring_01_r";
            case HumanBodyBones.RightRingIntermediate: return "ring_02_r";
            case HumanBodyBones.RightRingDistal: return "ring_03_r";
            case HumanBodyBones.RightLittleProximal: return "pinky_01_r";
            case HumanBodyBones.RightLittleIntermediate: return "pinky_02_r";
            case HumanBodyBones.RightLittleDistal: return "pinky_03_r";
            default: return string.Empty;
        }
    }

    private bool TryGetArmReferenceRotation(HumanBodyBones bone, Vector3[] positions, out Quaternion rotation)
    {
        rotation = Quaternion.identity;
        if (!TryGetArmSide(bone, out bool right))
        {
            return false;
        }
        HumanBodyBones hand = right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand;
        HumanBodyBones middle = right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal;
        HumanBodyBones index = right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal;
        HumanBodyBones pinky = right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal;
        if (!_bones[(int)hand] || !_bones[(int)middle] || !_bones[(int)index] || !_bones[(int)pinky])
        {
            return false;
        }
        Vector3 handForward = (positions[(int)middle] - positions[(int)hand]).normalized;
        Vector3 across = (positions[(int)index] - positions[(int)pinky]).normalized;
        Vector3 palm = Vector3.Cross(across, handForward) * (right ? 1f : -1f);
        Vector3 forward;
        HumanBodyBones next;
        switch (bone)
        {
            case HumanBodyBones.LeftShoulder: next = HumanBodyBones.LeftUpperArm; break;
            case HumanBodyBones.RightShoulder: next = HumanBodyBones.RightUpperArm; break;
            case HumanBodyBones.LeftUpperArm: next = HumanBodyBones.LeftLowerArm; break;
            case HumanBodyBones.RightUpperArm: next = HumanBodyBones.RightLowerArm; break;
            case HumanBodyBones.LeftLowerArm: next = HumanBodyBones.LeftHand; break;
            case HumanBodyBones.RightLowerArm: next = HumanBodyBones.RightHand; break;
            case HumanBodyBones.LeftHand: next = HumanBodyBones.LeftMiddleProximal; break;
            case HumanBodyBones.RightHand: next = HumanBodyBones.RightMiddleProximal; break;
            default:
                int fingerStart = right ? (int)HumanBodyBones.RightThumbProximal : (int)HumanBodyBones.LeftThumbProximal;
                int segment = ((int)bone - fingerStart) % 3;
                int previous = segment == 2 ? (int)bone - 1 : (int)bone;
                int distal = segment == 2 ? (int)bone : (int)bone + 1;
                if (!_bones[previous] || !_bones[distal])
                {
                    return false;
                }
                forward = (positions[distal] - positions[previous]).normalized;
                return TryCreateArmRotation(forward, palm, out rotation);
        }
        if (!_bones[(int)next])
        {
            return false;
        }
        forward = (positions[(int)next] - positions[(int)bone]).normalized;
        return TryCreateArmRotation(forward, palm, out rotation);
    }

    private static bool TryCreateArmRotation(Vector3 forward, Vector3 palm, out Quaternion rotation)
    {
        Vector3 up = Vector3.ProjectOnPlane(palm, forward);
        if (forward.sqrMagnitude < 0.5f || up.sqrMagnitude < 0.000001f)
        {
            rotation = Quaternion.identity;
            return false;
        }
        rotation = Quaternion.LookRotation(forward, up);
        return true;
    }

    private static bool TryGetArmSide(HumanBodyBones bone, out bool right)
    {
        switch (bone)
        {
            case HumanBodyBones.LeftShoulder:
            case HumanBodyBones.LeftUpperArm:
            case HumanBodyBones.LeftLowerArm:
            case HumanBodyBones.LeftHand:
                right = false;
                return true;
            case HumanBodyBones.RightShoulder:
            case HumanBodyBones.RightUpperArm:
            case HumanBodyBones.RightLowerArm:
            case HumanBodyBones.RightHand:
                right = true;
                return true;
            default:
                int id = (int)bone;
                right = id >= (int)HumanBodyBones.RightThumbProximal && id <= (int)HumanBodyBones.RightLittleDistal;
                return right || id >= (int)HumanBodyBones.LeftThumbProximal && id <= (int)HumanBodyBones.LeftLittleDistal;
        }
    }

    private Vector3 GetReferencePosition(
        HumanBodyBones id,
        Dictionary<string, SkeletonBone> skeleton,
        Dictionary<Transform, ReferencePose> reference,
        Vector3 fallback)
    {
        Transform bone = _bones[(int)id];
        return bone ? GetReferencePose(bone, skeleton, reference).Matrix.MultiplyPoint3x4(Vector3.zero) : fallback;
    }

    private ReferencePose GetReferencePose(
        Transform bone,
        Dictionary<string, SkeletonBone> skeleton,
        Dictionary<Transform, ReferencePose> reference)
    {
        if (reference.TryGetValue(bone, out ReferencePose cached))
        {
            return cached;
        }
        ReferencePose parent = bone.parent
            ? GetReferencePose(bone.parent, skeleton, reference)
            : new ReferencePose(Matrix4x4.identity, Quaternion.identity);
        Vector3 position = bone.localPosition;
        Quaternion rotation = bone.localRotation;
        Vector3 scale = bone.localScale;
        if (skeleton.TryGetValue(bone.name, out SkeletonBone configured))
        {
            position = configured.position;
            rotation = configured.rotation;
            scale = configured.scale;
        }
        ReferencePose pose = new ReferencePose(parent.Matrix * Matrix4x4.TRS(position, rotation, scale),
            parent.Rotation * rotation);
        reference[bone] = pose;
        return pose;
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

    private readonly struct ReferencePose
    {
        public Matrix4x4 Matrix { get; }
        public Quaternion Rotation { get; }

        public ReferencePose(Matrix4x4 matrix, Quaternion rotation)
        {
            Matrix = matrix;
            Rotation = rotation;
        }
    }

}
