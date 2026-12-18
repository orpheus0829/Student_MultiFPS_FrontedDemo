using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

public sealed partial class LobbyLeisureAnimationDebugWindow
{
    public const string RuntimeThrowFolder = "Assets/Resource/Animations/Throwables";
    public const string RuntimeThrowDataPath = "Assets/SO/Weapons/Throwables/CloseAnimation.asset";
    public const string RuntimeThrowRigPath = "Assets/Prefabs/Characters/FirstPerson/ThrowableArms.prefab";
    public const string RuntimeFirstPersonClipPath = RuntimeThrowFolder + "/CloseFirstPerson.anim";
    public const string RuntimeThirdPersonClipPath = RuntimeThrowFolder + "/CloseUpperBody.anim";

    public void ExportThrowableConfiguration()
    {
        if (EditorApplication.isPlaying)
        {
            return;
        }
        LoadClips();
        bool wasGamePreview = _isGamePreview;
        bool wasPlaying = _playing;
        float previousTime = _time;
        EnsureRuntimeThrowFolder(RuntimeThrowFolder);
        EnsureRuntimeThrowFolder("Assets/Prefabs/Characters/FirstPerson");
        EnsureRuntimeThrowFolder("Assets/SO/Weapons/Throwables");
        StartGamePreview(_clips[1]);
        _playing = false;
        CleanupThrowablePreview();
        EvaluatePreviewPose(0f);
        Vector3 position = _gamePreviewCamera.transform.InverseTransformPoint(_armsAnimator.transform.position);
        Vector3 rotation = (Quaternion.Inverse(_gamePreviewCamera.transform.rotation) * _armsAnimator.transform.rotation).eulerAngles;
        AnimationClip firstPersonClip = BakeFirstPersonThrow();
        SaveThrowAsset(firstPersonClip, RuntimeFirstPersonClipPath);
        SaveThrowRig();
        AnimationClip thirdPersonClip = Instantiate(_clips[1]);
        thirdPersonClip.name = "CloseUpperBody";
        thirdPersonClip.events = Array.Empty<AnimationEvent>();
        foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(thirdPersonClip))
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(thirdPersonClip, binding);
            float endValue = curve.Evaluate(ClosePreviewDuration);
            for (int index = curve.length - 1; index >= 0; index--)
            {
                if (curve.keys[index].time >= ClosePreviewDuration)
                {
                    curve.RemoveKey(index);
                }
            }
            curve.AddKey(ClosePreviewDuration, endValue);
            AnimationUtility.SetEditorCurve(thirdPersonClip, binding, curve);
        }
        AnimationClipSettings clipSettings = AnimationUtility.GetAnimationClipSettings(thirdPersonClip);
        clipSettings.startTime = 0f;
        clipSettings.stopTime = ClosePreviewDuration;
        clipSettings.loopTime = false;
        AnimationUtility.SetAnimationClipSettings(thirdPersonClip, clipSettings);
        SaveThrowAsset(thirdPersonClip, RuntimeThirdPersonClipPath);
        ConfigureThrowLayer(AssetDatabase.LoadAssetAtPath<AnimationClip>(RuntimeThirdPersonClipPath));
        ThrowableAnimationSO data = AssetDatabase.LoadAssetAtPath<ThrowableAnimationSO>(RuntimeThrowDataPath);
        if (!data)
        {
            data = CreateInstance<ThrowableAnimationSO>();
            AssetDatabase.CreateAsset(data, RuntimeThrowDataPath);
        }
        SerializedObject serialized = new SerializedObject(data);
        serialized.FindProperty("_firstPersonRigResourceId").stringValue = "weapon.throwable.animation.arms";
        serialized.FindProperty("_firstPersonClipResourceId").stringValue = "weapon.throwable.animation.first_person";
        serialized.FindProperty("_armsPosition").vector3Value = position;
        serialized.FindProperty("_armsRotation").vector3Value = rotation;
        serialized.FindProperty("_duration").floatValue = ClosePreviewDuration;
        serialized.FindProperty("_releaseTime").floatValue = _releaseTime;
        serialized.FindProperty("_throwSpeed").floatValue = _previewThrowSpeed;
        serialized.FindProperty("_throwPitch").floatValue = _previewThrowPitch;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        for (int index = 0; index < ThrowablePrefabNames.Length; index++)
        {
            ThrowableWeaponDefinitionSO throwable = AssetDatabase.LoadAssetAtPath<ThrowableWeaponDefinitionSO>(
                "Assets/SO/Weapons/Throwables/" + ThrowablePrefabNames[index] + ".asset");
            if (!throwable)
            {
                continue;
            }
            serialized = new SerializedObject(throwable);
            ThrowableGripSettings grip = _gripSettings[index];
            serialized.FindProperty("_firstPersonGripPosition").vector3Value = grip.firstPersonPosition;
            serialized.FindProperty("_firstPersonGripRotation").vector3Value = grip.firstPersonRotation;
            serialized.FindProperty("_thirdPersonGripPosition").vector3Value = grip.thirdPersonPosition;
            serialized.FindProperty("_thirdPersonGripRotation").vector3Value = grip.thirdPersonRotation;
            serialized.FindProperty("_modelScale").floatValue = grip.scale;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        AssetDatabase.SaveAssets();
        if (wasGamePreview)
        {
            StartGamePreview(_clips[1]);
        }
        else
        {
            StartScenePreview(_clips[1]);
        }
        _time = previousTime;
        _playing = wasPlaying;
        SampleClip();
        Debug.Log("已导出当前 Close 手臂动画、镜头姿势、手掌附着与脱手配置。");
    }

    private AnimationClip BakeFirstPersonThrow()
    {
        Transform root = _armsAnimator.transform;
        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        List<EditorCurveBinding> bindings = new List<EditorCurveBinding>();
        List<AnimationCurve> curves = new List<AnimationCurve>();
        string[] properties = { "m_LocalPosition.x", "m_LocalPosition.y", "m_LocalPosition.z",
            "m_LocalRotation.x", "m_LocalRotation.y", "m_LocalRotation.z", "m_LocalRotation.w",
            "m_LocalScale.x", "m_LocalScale.y", "m_LocalScale.z" };
        for (int index = 1; index < transforms.Length; index++)
        {
            string path = AnimationUtility.CalculateTransformPath(transforms[index], root);
            foreach (string property in properties)
            {
                bindings.Add(EditorCurveBinding.FloatCurve(path, typeof(Transform), property));
                curves.Add(new AnimationCurve());
            }
        }
        int frames = Mathf.CeilToInt(ClosePreviewDuration * 120f);
        for (int frame = 0; frame <= frames; frame++)
        {
            float time = Mathf.Min(frame / 120f, ClosePreviewDuration);
            EvaluatePreviewPose(time);
            int curve = 0;
            for (int index = 1; index < transforms.Length; index++)
            {
                Transform bone = transforms[index];
                Vector3 p = bone.localPosition;
                Quaternion r = bone.localRotation;
                Vector3 s = bone.localScale;
                float[] values = { p.x, p.y, p.z, r.x, r.y, r.z, r.w, s.x, s.y, s.z };
                foreach (float value in values)
                {
                    curves[curve++].AddKey(new Keyframe(time, value));
                }
            }
        }
        AnimationClip clip = new AnimationClip { name = "CloseFirstPerson", frameRate = 120f };
        for (int index = 0; index < curves.Count; index++)
        {
            AnimationUtility.SetEditorCurve(clip, bindings[index], curves[index]);
        }
        clip.EnsureQuaternionContinuity();
        return clip;
    }

    private void SaveThrowRig()
    {
        EvaluatePreviewPose(0f);
        HashSet<string> allowedRenderers = new HashSet<string>();
        foreach (SkinnedMeshRenderer renderer in _originalArmsMeshes.Keys)
        {
            allowedRenderers.Add(AnimationUtility.CalculateTransformPath(renderer.transform, _armsAnimator.transform));
        }
        GameObject rig = Instantiate(_armsAnimator.gameObject);
        rig.name = "ThrowableArms";
        rig.transform.SetParent(null);
        rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
        {
            child.gameObject.hideFlags = HideFlags.None;
            child.gameObject.layer = 0;
            foreach (Component component in child.GetComponents<Component>())
            {
                component.hideFlags = HideFlags.None;
                if (!(component is Transform) && !(component is Renderer) &&
                    !(component is MeshFilter) && !(component is Animator))
                {
                    DestroyImmediate(component);
                }
            }
        }
        Animator animator = rig.GetComponent<Animator>();
        animator.avatar = null;
        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        foreach (Renderer renderer in rig.GetComponentsInChildren<Renderer>(true))
        {
            string rendererPath = AnimationUtility.CalculateTransformPath(renderer.transform, rig.transform);
            if (!allowedRenderers.Contains(rendererPath))
            {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter)
                {
                    DestroyImmediate(filter);
                }
                DestroyImmediate(renderer);
            }
        }
        foreach (SkinnedMeshRenderer renderer in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (!_originalArmsMeshes.ContainsValue(renderer.sharedMesh) &&
                renderer.sharedMesh && !AssetDatabase.Contains(renderer.sharedMesh))
            {
                Mesh mesh = Instantiate(renderer.sharedMesh);
                mesh.hideFlags = HideFlags.None;
                string path = RuntimeThrowFolder + "/" + renderer.name + "Left.asset";
                SaveThrowAsset(mesh, path);
                renderer.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            }
            renderer.enabled = _showLeftArm || _showRightArm;
            renderer.updateWhenOffscreen = true;
        }
        PrefabUtility.SaveAsPrefabAsset(rig, RuntimeThrowRigPath);
        DestroyImmediate(rig);
    }

    private static void ConfigureThrowLayer(AnimationClip clip)
    {
        string maskPath = RuntimeThrowFolder + "/UpperBody.mask";
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
        if (!mask)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, maskPath);
        }
        for (int index = 0; index < (int)AvatarMaskBodyPart.LastBodyPart; index++)
        {
            AvatarMaskBodyPart part = (AvatarMaskBodyPart)index;
            mask.SetHumanoidBodyPartActive(part, part == AvatarMaskBodyPart.Body ||
                part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm ||
                part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers);
        }
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
            "Assets/Resource/Animations/ThirdPerson/PlayerThirdPerson.controller");
        AnimatorControllerLayer layer = null;
        foreach (AnimatorControllerLayer candidate in controller.layers)
        {
            if (candidate.name == PlayerThrowableAnimationCtrl.LayerName)
            {
                layer = candidate;
                break;
            }
        }
        if (layer == null)
        {
            AnimatorStateMachine machine = new AnimatorStateMachine { name = PlayerThrowableAnimationCtrl.LayerName };
            AssetDatabase.AddObjectToAsset(machine, controller);
            layer = new AnimatorControllerLayer
            {
                name = PlayerThrowableAnimationCtrl.LayerName, stateMachine = machine,
                blendingMode = AnimatorLayerBlendingMode.Override, defaultWeight = 0f, avatarMask = mask
            };
            controller.AddLayer(layer);
        }
        AnimatorState state = null;
        foreach (ChildAnimatorState candidate in layer.stateMachine.states)
        {
            if (candidate.state.name == "Close")
            {
                state = candidate.state;
            }
        }
        if (!state)
        {
            state = layer.stateMachine.AddState("Close");
        }
        state.motion = clip;
        state.speed = 0f;
        layer.stateMachine.defaultState = state;
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(mask);
    }

    private static void SaveThrowAsset(UnityEngine.Object asset, string path)
    {
        asset.hideFlags = HideFlags.None;
        UnityEngine.Object existing = AssetDatabase.LoadMainAssetAtPath(path);
        if (existing)
        {
            EditorUtility.CopySerialized(asset, existing);
            EditorUtility.SetDirty(existing);
            DestroyImmediate(asset);
        }
        else
        {
            AssetDatabase.CreateAsset(asset, path);
        }
    }

    private static void EnsureRuntimeThrowFolder(string path)
    {
        Directory.CreateDirectory(path);
        AssetDatabase.Refresh();
    }
}



