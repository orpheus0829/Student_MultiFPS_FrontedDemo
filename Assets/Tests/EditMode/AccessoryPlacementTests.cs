using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class AccessoryPlacementTests
    {
        private readonly List<UnityEngine.Object> _objects = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                if (_objects[i])
                {
                    UnityEngine.Object.DestroyImmediate(_objects[i]);
                }
            }
            _objects.Clear();
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void SuspendedPlacement_DerivesCordFromRotatedScaledPassThrough(int variation)
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            Vector3 position = new Vector3(0.03f, -0.09f, 0.02f);
            Vector3 angles = variation == 0 ? Vector3.zero : new Vector3(27f, -33f, variation * 45f);
            Vector3 scale = variation == 2 ? new Vector3(0.7f, 1.6f, 0.35f) : Vector3.one;
            Vector3 cordPoint = new Vector3(0.012f, 0.025f, -0.008f);
            Invoke(definition, "SetPlacement", position, angles, scale, cordPoint);

            Vector3 expectedEnd = position + Quaternion.Euler(angles) * Vector3.Scale(scale, cordPoint);
            object cord = Read<object>(definition, "Cord");
            Vector3 storedEnd = Read<Vector3>(definition, "RestDirection") * Read<float>(cord, "Length");

            AssertVector(storedEnd, expectedEnd);
            AssertVector(Read<Vector3>(definition, "ModelPosition"), position);
            AssertVector(Read<Vector3>(definition, "ModelEulerAngles"), angles);
            AssertVector(Read<Vector3>(definition, "ModelScale"), scale);
            AssertVector(Read<Vector3>(definition, "CordPoint"), cordPoint);
        }

        [Test]
        public void WearPlacement_PreservesCordSettingsWhileSavingDirectPose()
        {
            ScriptableObject definition = CreateDefinition("Wear");
            object cord = Read<object>(definition, "Cord");
            cord.GetType().GetProperty("Length").SetValue(cord, 0.19f);
            Vector3 originalDirection = Read<Vector3>(definition, "RestDirection");
            Vector3 position = new Vector3(0.2f, -0.3f, 0.4f);

            Invoke(definition, "SetPlacement", position, new Vector3(12f, 54f, 23f),
                new Vector3(0.6f, 0.8f, 1.2f), Vector3.one * 0.03f);

            Assert.That(Read<float>(cord, "Length"), Is.EqualTo(0.19f).Within(0.000001f));
            AssertVector(Read<Vector3>(definition, "RestDirection"), originalDirection);
            AssertVector(Read<Vector3>(definition, "ModelPosition"), position);
        }

        [TestCase(1, 1, true)]
        [TestCase(1, 2, false)]
        [TestCase(2, 1, false)]
        [TestCase(2, 2, true)]
        [TestCase(3, 1, true)]
        [TestCase(3, 2, true)]
        [TestCase(3, 3, false)]
        [TestCase(3, 0, false)]
        [TestCase(3, 4, false)]
        public void Supports_RequiresOneValidAllowedHostTarget(int allowedMask, int requestedTarget, bool expected)
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            Type targetsType = FindType("AccessoryTargets");
            SetField(definition, "_targets", Enum.ToObject(targetsType, allowedMask));

            bool actual = (bool)Invoke(definition, "Supports", Enum.ToObject(targetsType, requestedTarget));

            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void SharedMountSettings_KeepsFourIndependentPointsAndRejectsCombinedTarget()
        {
            ScriptableObject settings = CreateAsset("AccessoryMountSettingsSO");
            object character = Enum.Parse(FindType("AccessoryTargets"), "Character");
            object weapon = Enum.Parse(FindType("AccessoryTargets"), "Weapon");
            object suspended = Enum.Parse(FindType("AccessoryKind"), "Suspended");
            object wear = Enum.Parse(FindType("AccessoryKind"), "Wear");
            object[] points =
            {
                Invoke(settings, "GetPoint", character, suspended),
                Invoke(settings, "GetPoint", character, wear),
                Invoke(settings, "GetPoint", weapon, suspended),
                Invoke(settings, "GetPoint", weapon, wear)
            };

            Invoke(points[0], "SetPose", Vector3.one * 0.4f, Vector3.up * 35f);
            for (int i = 1; i < points.Length; i++)
            {
                Assert.That(points[i], Is.Not.SameAs(points[0]));
                AssertVector(Read<Vector3>(points[i], "Position"), Vector3.zero);
            }

            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(delegate
            {
                Invoke(settings, "GetPoint", Enum.Parse(FindType("AccessoryTargets"), "Both"), suspended);
            });
            Assert.That(exception.InnerException, Is.TypeOf<ArgumentOutOfRangeException>());
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MountFrame_TransformAndInverseRoundTripWithPositiveScale(bool nonuniform)
        {
            Vector3 position = new Vector3(-3f, 7f, 2f);
            Quaternion rotation = Quaternion.Euler(37f, 119f, -28f);
            Vector3 scale = nonuniform ? new Vector3(0.5f, 2.3f, 1.4f) : Vector3.one * 1.8f;
            object frame = Activator.CreateInstance(FindType("AccessoryMountFrame"), position, rotation, scale);
            Vector3 localPoint = new Vector3(0.37f, -0.21f, 0.86f);

            Vector3 worldPoint = (Vector3)Invoke(frame, "TransformPoint", localPoint);
            Vector3 restored = (Vector3)Invoke(frame, "InverseTransformPoint", worldPoint);

            AssertVector(worldPoint, position + rotation * Vector3.Scale(scale, localPoint));
            AssertVector(restored, localPoint);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void WeaponFrame_NormalizedPointFollowsHostTranslationRotationAndScale(int variation)
        {
            Transform root = CreateWeapon();
            root.position = new Vector3(4f, 2f, -6f);
            root.rotation = Quaternion.Euler(12f, 58f, -19f);
            root.localScale = variation == 0 ? Vector3.one :
                variation == 1 ? Vector3.one * 1.8f : new Vector3(2f, 3f, 4f);
            Transform muzzle = CreateObject("Muzzle", root).transform;
            muzzle.localPosition = WeaponCenter + Vector3.right * 1.2f;
            object binding = CreateWeaponBinding(root, muzzle);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Vector3 normalizedPoint = new Vector3(0.2f, -0.3f, 0.4f);
            Invoke(point, "SetPose", normalizedPoint, Vector3.zero);

            object frame = Invoke(binding, "GetFrame", point);
            Vector3 actual = (Vector3)Invoke(frame, "TransformPoint", normalizedPoint);
            Quaternion canonicalRotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Vector3 canonicalSize = new Vector3(WeaponSize.z, WeaponSize.y, WeaponSize.x);
            Vector3 expectedLocal = WeaponCenter + canonicalRotation * Vector3.Scale(canonicalSize, normalizedPoint);

            AssertVector(actual, root.TransformPoint(expectedLocal), 0.00002f);
            Pose pose = (Pose)Invoke(binding, "GetPose", point);
            AssertVector(pose.position, actual);
            Assert.That(Quaternion.Angle(pose.rotation, root.rotation * canonicalRotation), Is.LessThan(0.01f));
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void WeaponFrame_MuzzleSelectsForwardSign(float muzzleSign)
        {
            Transform root = CreateWeapon();
            root.rotation = Quaternion.Euler(-15f, 63f, 18f);
            Transform muzzle = CreateObject("Muzzle", root).transform;
            muzzle.localPosition = WeaponCenter + Vector3.right * muzzleSign * 1.2f;
            object binding = CreateWeaponBinding(root, muzzle);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            object frame = Invoke(binding, "GetFrame", point);

            Vector3 actualForward = Read<Quaternion>(frame, "Rotation") * Vector3.forward;

            Assert.That(Vector3.Angle(actualForward, root.rotation * Vector3.right * muzzleSign), Is.LessThan(0.01f));
        }

        [TestCase("AK", false)]
        [TestCase("AK", true)]
        [TestCase("PDW90", false)]
        [TestCase("PDW90", true)]
        [TestCase("M1911", false)]
        [TestCase("M1911", true)]
        [TestCase("Kar98k", false)]
        [TestCase("Kar98k", true)]
        public void RealWeaponFrame_AlignsWithBarrelAndSightDespiteImportedSkinnedBounds(string weaponName, bool scaledInflatedBounds)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Weapons/" + weaponName + ".prefab");
            Assert.That(prefab, Is.Not.Null, weaponName);
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(instance);
            Component weaponView = instance.GetComponent(FindType("WeaponView"));
            Assert.That(weaponView, Is.Not.Null, weaponName + " 缺少正式 WeaponView");
            Animator weaponAnimator = Read<Animator>(weaponView, "WeaponAnimator");
            Assert.That(weaponAnimator && weaponAnimator.isActiveAndEnabled && weaponAnimator.runtimeAnimatorController,
                Is.True, weaponName + " WeaponView 未配置可初始化的武器 Animator");
            MethodInfo initializeIdle = FindType("PlayerWeaponViewCtrl").GetMethod("InitializeWeaponIdle",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(initializeIdle, Is.Not.Null, "正式武器 Idle 初始化入口不存在");
            initializeIdle.Invoke(null, new object[] { weaponAnimator });
            UnityEngine.Object weaponData = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Weapons/Data/" + weaponName + ".asset");
            Assert.That(weaponData, Is.Not.Null, weaponName + " 缺少正式枪械数据");
            string muzzlePath = Read<string>(Read<object>(weaponData, "Ik"), "MuzzlePointPath");
            Assert.That(string.IsNullOrWhiteSpace(muzzlePath), Is.False, weaponName + " 未配置枪口路径");
            Transform root = instance.transform;
            root.SetPositionAndRotation(new Vector3(-3f, 1.5f, 7f), Quaternion.Euler(23f, 81f, -17f));
            root.localScale = scaledInflatedBounds ? new Vector3(1.7f, 0.8f, 1.3f) : Vector3.one;
            Transform muzzle = root.Find(muzzlePath);
            Assert.That(muzzle, Is.Not.Null, weaponName + " 缺少正式枪口节点");
            List<Vector3> actualVertices = CaptureBakedWeaponVertices(root);
            Assert.That(actualVertices.Count, Is.GreaterThan(0), weaponName + " 缺少可检查的真实枪械几何");
            Bounds actual = new Bounds(actualVertices[0], Vector3.zero);
            for (int i = 1; i < actualVertices.Count; i++)
            {
                actual.Encapsulate(actualVertices[i]);
            }
            Assert.That(actual.size.z, Is.GreaterThan(actual.size.x), weaponName + " 实际枪管未沿模型前向展开");
            Assert.That(actual.size.z, Is.GreaterThan(actual.size.y), weaponName + " 实际枪管长轴与角色向上轴混淆");
            if (scaledInflatedBounds)
            {
                SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].localBounds = new Bounds(new Vector3(5f, 2f, -3f), new Vector3(50f, 80f, 1f));
                }
            }
            object binding = CreateWeaponBinding(root, muzzle);
            object mount = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            object frame = Invoke(binding, "GetFrame", mount);
            Quaternion rotation = Read<Quaternion>(frame, "Rotation");

            Assert.That(Vector3.Angle(rotation * Vector3.forward, muzzle.forward), Is.LessThan(0.1f),
                weaponName + " 附着坐标的前向必须沿枪管，而非错误导入包围盒的长轴");
            Assert.That(Vector3.Angle(rotation * Vector3.up, muzzle.up), Is.LessThan(0.1f),
                weaponName + " 附着坐标的向上必须沿瞄具方向");
            Vector3 frameSize = Read<Vector3>(frame, "Scale");
            Assert.That(frameSize.z, Is.EqualTo(actual.size.z * root.localScale.z).Within(0.01f),
                weaponName + " 标准化枪长应取实际几何且只应用一次宿主缩放");
        }

        [TestCase("AK")]
        [TestCase("ASVal")]
        [TestCase("M1911")]
        [TestCase("Kar98k")]
        [TestCase("MPS5")]
        [TestCase("KXG12")]
        [TestCase("PDW90")]
        public void HiddenWeaponPreparation_UsesTheSameMountFrameAsVisibleIdle(string weaponName)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/" + weaponName + ".prefab");
            Assert.That(prefab, Is.Not.Null);
            GameObject visible = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(visible);
            GameObject staging = CreateObject("HiddenWeaponStaging");
            staging.SetActive(false);
            GameObject hidden = UnityEngine.Object.Instantiate(prefab, staging.transform);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", new Vector3(-0.3f, 0.27f, -0.1f), Vector3.up * 275f);
            MethodInfo initializeIdle = FindType("PlayerWeaponViewCtrl").GetMethod("InitializeWeaponIdle",
                BindingFlags.Static | BindingFlags.NonPublic);
            foreach (GameObject model in new[] { visible, hidden })
            {
                model.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                model.transform.localScale = Vector3.one;
                Component view = model.GetComponent(FindType("WeaponView"));
                initializeIdle.Invoke(null, new object[] { Read<Animator>(view, "WeaponAnimator") });
            }
            Pose expected = (Pose)Invoke(CreateWeaponBinding(visible.transform, null), "GetPose", point);
            object prepared = CreateWeaponBinding(hidden.transform, null);
            Pose beforeActivation = (Pose)Invoke(prepared, "GetPose", point);
            AssertVector(beforeActivation.position, expected.position);
            Assert.That(Quaternion.Angle(beforeActivation.rotation, expected.rotation), Is.LessThan(0.02f));
            staging.SetActive(true);
            Component hiddenView = hidden.GetComponent(FindType("WeaponView"));
            initializeIdle.Invoke(null, new object[] { Read<Animator>(hiddenView, "WeaponAnimator") });
            Pose visiblePose = (Pose)Invoke(CreateWeaponBinding(hidden.transform, null), "GetPose", point);
            AssertVector(visiblePose.position, beforeActivation.position);
            Assert.That(Quaternion.Angle(visiblePose.rotation, beforeActivation.rotation), Is.LessThan(0.02f));
        }

        [Test]
        public void WeaponBinding_IgnoresAttachmentRenderersAddedAfterInitialGeometryCapture()
        {
            Transform root = CreateWeapon();
            object binding = CreateWeaponBinding(root, null);
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", new Vector3(0.1f, 0.25f, -0.3f), Vector3.up * 15f);
            object originalFrame = Invoke(binding, "GetFrame", point);
            Pose originalPose = (Pose)Invoke(binding, "GetPose", point);

            CreateMeshObject("AddedAccessory", root, new Bounds(Vector3.one * 20f, Vector3.one * 10f));
            object repeatedFrame = Invoke(binding, "GetFrame", point);
            Pose repeatedPose = (Pose)Invoke(binding, "GetPose", point);

            AssertVector(Read<Vector3>(repeatedFrame, "Position"), Read<Vector3>(originalFrame, "Position"));
            AssertVector(Read<Vector3>(repeatedFrame, "Scale"), Read<Vector3>(originalFrame, "Scale"));
            AssertVector(repeatedPose.position, originalPose.position);
            Assert.That(Quaternion.Angle(repeatedPose.rotation, originalPose.rotation), Is.LessThan(0.01f));
        }

        [Test]
        public void WeaponBinding_RebuildExcludesHiddenAttachmentGeometryPendingDestruction()
        {
            Transform root = CreateWeapon();
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(point, "SetPose", new Vector3(0.1f, -0.2f, 0.3f), Vector3.zero);
            object original = Invoke(CreateWeaponBinding(root, null), "GetFrame", point);
            GameObject accessory = CreateObject("PreviousAccessory", root);
            accessory.AddComponent(FindType("AccessoryVisualCtrl"));
            CreateMeshObject("AccessoryGeometry", accessory.transform, new Bounds(Vector3.one * 30f, Vector3.one * 20f));
            accessory.SetActive(false);

            object rebuilt = Invoke(CreateWeaponBinding(root, null), "GetFrame", point);

            AssertVector(Read<Vector3>(rebuilt, "Position"), Read<Vector3>(original, "Position"));
            AssertVector(Read<Vector3>(rebuilt, "Scale"), Read<Vector3>(original, "Scale"));
            Assert.That(Quaternion.Angle(Read<Quaternion>(rebuilt, "Rotation"),
                Read<Quaternion>(original, "Rotation")), Is.LessThan(0.01f));
        }

        [TestCase("Anbi", HumanBodyBones.Head)]
        [TestCase("Anbi", HumanBodyBones.RightHand)]
        [TestCase("Belle", HumanBodyBones.Head)]
        [TestCase("Belle", HumanBodyBones.RightHand)]
        [TestCase("Ellen", HumanBodyBones.Head)]
        [TestCase("Ellen", HumanBodyBones.RightHand)]
        [TestCase("Miyabi", HumanBodyBones.Head)]
        [TestCase("Miyabi", HumanBodyBones.RightHand)]
        [TestCase("ZhuYuan", HumanBodyBones.Head)]
        [TestCase("ZhuYuan", HumanBodyBones.RightHand)]
        public void CharacterFrame_UsesAvatarReferenceAndFollowsSelectedBoneRotation(string model, HumanBodyBones selectedBone)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Prefabs/Characters/Models/" + model + ".prefab");
            Assert.That(prefab, Is.Not.Null, model);
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(instance);
            Animator animator = instance.GetComponentInChildren<Animator>(true);
            Assert.That(animator && animator.isHuman, Is.True, model);
            ApplyAvatarReference(animator);
            animator.transform.SetPositionAndRotation(new Vector3(2f, -1f, 3f), Quaternion.Euler(11f, 25f, 8f));
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Quaternion canonical = Quaternion.LookRotation(Vector3.Cross(right.position - left.position,
                head.position - hips.position), head.position - hips.position);
            if (selectedBone == HumanBodyBones.RightHand)
            {
                canonical = GetBodyHandAxes(animator, true);
            }
            Transform bone = animator.GetBoneTransform(selectedBone);
            Quaternion referenceBoneRotation = bone.rotation;
            Quaternion initialChange = Quaternion.AngleAxis(31f, animator.transform.up);
            bone.rotation = initialChange * bone.rotation;
            object binding = FindType("AccessoryMountBinding").GetMethod("CreateCharacter",
                BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { animator });
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            SetField(point, "_bone", selectedBone);
            Invoke(point, "SetPose", new Vector3(0.03f, 0.01f, -0.02f), Vector3.zero);
            object frame = Invoke(binding, "GetFrame", point);
            Quaternion expected = bone.rotation * Quaternion.Inverse(referenceBoneRotation) * canonical;

            Assert.That(Quaternion.Angle(Read<Quaternion>(frame, "Rotation"), expected), Is.LessThan(0.1f), model);
            Quaternion change = Quaternion.AngleAxis(-24f, animator.transform.forward);
            bone.rotation = change * bone.rotation;
            object moved = Invoke(binding, "GetFrame", point);
            Assert.That(Quaternion.Angle(Read<Quaternion>(moved, "Rotation"), change * expected),
                Is.LessThan(0.1f), model);
            AssertVector(Read<Vector3>(moved, "Position"), bone.position);
        }

        [TestCase(HumanBodyBones.LeftShoulder, "clavicle_l")]
        [TestCase(HumanBodyBones.LeftUpperArm, "upperarm_l")]
        [TestCase(HumanBodyBones.LeftLowerArm, "lowerarm_l")]
        [TestCase(HumanBodyBones.LeftHand, "hand_l")]
        [TestCase(HumanBodyBones.RightShoulder, "clavicle_r")]
        [TestCase(HumanBodyBones.RightUpperArm, "upperarm_r")]
        [TestCase(HumanBodyBones.RightLowerArm, "lowerarm_r")]
        [TestCase(HumanBodyBones.RightHand, "hand_r")]
        [TestCase(HumanBodyBones.LeftIndexDistal, "index_03_l")]
        [TestCase(HumanBodyBones.RightLittleProximal, "pinky_01_r")]
        public void FirstPersonFrame_FollowsSharedArmBoneAndIgnoresPoseAtBinding(HumanBodyBones selectedBone, string boneName)
        {
            Component models = CreatePlayerModels();
            Animator animator = Read<Animator>(models, "FirstPersonAnimator");
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)GetField(models, "_armsRenderer");
            Assert.That(animator && !animator.isHuman && skin && skin.sharedMesh, Is.True);
            ApplySkinReference(animator, skin);
            Transform bone = FindSkinBone(skin, boneName);
            Quaternion neutralBone = bone.rotation;
            Quaternion canonical = GetSkinArmAxes(skin, boneName);
            float expectedScale = Vector3.Distance(FindSkinBone(skin, "head").position,
                FindSkinBone(skin, "pelvis").position) / 0.65f;
            bone.rotation = Quaternion.Euler(17f, -43f, 28f) * bone.rotation;
            object binding = CreateFirstPersonBinding(animator, skin);
            object point = CreateMountPoint(selectedBone);

            Assert.That((bool)Invoke(binding, "SupportsPoint", point), Is.True);
            object frame = Invoke(binding, "GetFrame", point);
            Quaternion expected = bone.rotation * Quaternion.Inverse(neutralBone) * canonical;
            AssertVector(Read<Vector3>(frame, "Position"), bone.position);
            AssertVector(Read<Vector3>(frame, "Scale"), Vector3.one * expectedScale, 0.0001f);
            Assert.That(Quaternion.Angle(Read<Quaternion>(frame, "Rotation"), expected), Is.LessThan(0.1f));
            Quaternion change = Quaternion.Euler(-25f, 11f, 33f);
            bone.rotation = change * bone.rotation;

            frame = Invoke(binding, "GetFrame", point);

            Assert.That(Quaternion.Angle(Read<Quaternion>(frame, "Rotation"), change * expected), Is.LessThan(0.1f));
        }

        [TestCase("Anbi", "Assets/Resource/Characters/安比/FirstPerson/AnbyArmsRig.fbx")]
        [TestCase("Belle", "Assets/Resource/Characters/Belle/FirstPerson/BelleArmsRig.fbx")]
        [TestCase("Ellen", "Assets/Resource/Characters/Ellen/FirstPerson/EllenArmsRig.fbx")]
        [TestCase("Miyabi", "Assets/Resource/Characters/Miyabi/FirstPerson/MiyabiArmsRig.fbx")]
        [TestCase("ZhuYuan", "Assets/Resource/Characters/ZhuYuan/FirstPerson/ZhuYuanArmsRig.fbx")]
        public void FirstPersonAndBodyHandFrames_UseCommonBodyAxesAndCorrectSides(string model, string armsPath)
        {
            Component models = CreatePlayerModels();
            Animator armsAnimator = Read<Animator>(models, "FirstPersonAnimator");
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)GetField(models, "_armsRenderer");
            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(armsPath);
            Assert.That(source, Is.Not.Null, armsPath);
            SkinnedMeshRenderer sourceSkin = source.GetComponentInChildren<SkinnedMeshRenderer>(true);
            Assert.That(sourceSkin && sourceSkin.sharedMesh, Is.True, armsPath);
            Dictionary<string, Transform> targetBones = new Dictionary<string, Transform>();
            Transform[] hierarchy = armsAnimator.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < hierarchy.Length; i++)
            {
                targetBones[hierarchy[i].name] = hierarchy[i];
            }
            Transform[] sourceBones = sourceSkin.bones;
            Transform[] remappedBones = new Transform[sourceBones.Length];
            for (int i = 0; i < sourceBones.Length; i++)
            {
                Assert.That(sourceBones[i] && targetBones.ContainsKey(sourceBones[i].name), Is.True, armsPath);
                remappedBones[i] = targetBones[sourceBones[i].name];
            }
            skin.sharedMesh = sourceSkin.sharedMesh;
            skin.bones = remappedBones;
            ApplySkinReference(armsAnimator, skin);
            Transform arms = armsAnimator.transform;
            arms.rotation = Quaternion.Inverse(GetSkinBodyAxes(skin)) * arms.rotation;
            object firstPerson = CreateFirstPersonBinding(armsAnimator, skin);
            GameObject body = CreateAssetInstance("Assets/Prefabs/Characters/Models/" + model + ".prefab");
            Animator bodyAnimator = body.GetComponentInChildren<Animator>(true);
            Assert.That(bodyAnimator && bodyAnimator.isHuman, Is.True, model);
            ApplyAvatarReference(bodyAnimator);
            Vector3 up = bodyAnimator.GetBoneTransform(HumanBodyBones.Head).position -
                bodyAnimator.GetBoneTransform(HumanBodyBones.Hips).position;
            Vector3 across = bodyAnimator.GetBoneTransform(HumanBodyBones.RightUpperArm).position -
                bodyAnimator.GetBoneTransform(HumanBodyBones.LeftUpperArm).position;
            Quaternion bodyAxes = Quaternion.LookRotation(Vector3.Cross(across, up), up);
            body.transform.rotation = Quaternion.Inverse(bodyAxes) * body.transform.rotation;
            object thirdPerson = FindType("AccessoryMountBinding").GetMethod("CreateCharacter",
                BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { bodyAnimator });
            object left = CreateMountPoint(HumanBodyBones.LeftHand);
            object right = CreateMountPoint(HumanBodyBones.RightHand);
            Quaternion target = Quaternion.Euler(17f, 34f, -21f);
            AlignHand(FindSkinBone(skin, "hand_l"), GetSkinArmAxes(skin, "hand_l"), target);
            AlignHand(FindSkinBone(skin, "hand_r"), GetSkinArmAxes(skin, "hand_r"), target);
            AlignHand(bodyAnimator.GetBoneTransform(HumanBodyBones.LeftHand), GetBodyHandAxes(bodyAnimator, false), target);
            AlignHand(bodyAnimator.GetBoneTransform(HumanBodyBones.RightHand), GetBodyHandAxes(bodyAnimator, true), target);
            object firstLeft = Invoke(firstPerson, "GetFrame", left);
            object firstRight = Invoke(firstPerson, "GetFrame", right);
            object thirdLeft = Invoke(thirdPerson, "GetFrame", left);
            object thirdRight = Invoke(thirdPerson, "GetFrame", right);

            Assert.That(Quaternion.Angle(Read<Quaternion>(firstLeft, "Rotation"),
                Read<Quaternion>(thirdLeft, "Rotation")), Is.LessThan(0.1f), model + " 左手方向");
            Assert.That(Quaternion.Angle(Read<Quaternion>(firstRight, "Rotation"),
                Read<Quaternion>(thirdRight, "Rotation")), Is.LessThan(0.1f), model + " 右手方向");
            Assert.That(Quaternion.Angle(Read<Quaternion>(firstLeft, "Rotation"), target), Is.LessThan(0.1f));
            Assert.That(Quaternion.Angle(Read<Quaternion>(firstRight, "Rotation"), target), Is.LessThan(0.1f));
            Vector3 offset = new Vector3(0.02f, 0.01f, -0.03f);
            Invoke(left, "SetPose", offset, Vector3.zero);
            Pose firstPose = (Pose)Invoke(firstPerson, "GetPose", left);
            Pose thirdPose = (Pose)Invoke(thirdPerson, "GetPose", left);
            AssertVector((firstPose.position - Read<Vector3>(firstLeft, "Position")) / Read<Vector3>(firstLeft, "Scale").x,
                target * offset, 0.0001f);
            AssertVector((thirdPose.position - Read<Vector3>(thirdLeft, "Position")) / Read<Vector3>(thirdLeft, "Scale").x,
                target * offset, 0.0001f);
            Assert.That(Read<Vector3>(firstRight, "Position").x,
                Is.GreaterThan(Read<Vector3>(firstLeft, "Position").x), model + " 第一人称左右手");
            Assert.That(Read<Vector3>(thirdRight, "Position").x,
                Is.GreaterThan(Read<Vector3>(thirdLeft, "Position").x), model + " 身体左右手");
        }

        [TestCase(HumanBodyBones.Head)]
        [TestCase(HumanBodyBones.Neck)]
        [TestCase(HumanBodyBones.Hips)]
        [TestCase(HumanBodyBones.Spine)]
        [TestCase(HumanBodyBones.Chest)]
        [TestCase(HumanBodyBones.UpperChest)]
        [TestCase(HumanBodyBones.LeftUpperLeg)]
        [TestCase(HumanBodyBones.RightFoot)]
        [TestCase(HumanBodyBones.LastBone)]
        public void FirstPersonBinding_RejectsNonArmMountsEvenWhenSkeletonContainsThoseBones(HumanBodyBones bone)
        {
            Component models = CreatePlayerModels();
            object binding = CreateFirstPersonBinding(Read<Animator>(models, "FirstPersonAnimator"),
                (SkinnedMeshRenderer)GetField(models, "_armsRenderer"));
            object point = CreateMountPoint(bone);

            Assert.That((bool)Invoke(binding, "SupportsPoint", point), Is.False);
            TargetInvocationException exception = Assert.Throws<TargetInvocationException>(delegate
            {
                Invoke(binding, "GetFrame", point);
            });
            Assert.That(exception.InnerException, Is.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void FirstPersonBinding_DoesNotReplaceMissingArmBoneWithAnotherPart()
        {
            Component models = CreatePlayerModels();
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)GetField(models, "_armsRenderer");
            Transform[] bones = skin.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] && bones[i].name == "hand_l")
                {
                    bones[i] = null;
                }
            }
            skin.bones = bones;
            object binding = CreateFirstPersonBinding(Read<Animator>(models, "FirstPersonAnimator"), skin);

            Assert.That((bool)Invoke(binding, "SupportsPoint", CreateMountPoint(HumanBodyBones.LeftHand)), Is.False);
            Assert.That((bool)Invoke(binding, "SupportsPoint", CreateMountPoint(HumanBodyBones.RightHand)), Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void FirstPersonBinding_VisibilityFollowsActualArmRenderer(int hiddenState)
        {
            Component models = CreatePlayerModels();
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)GetField(models, "_armsRenderer");
            skin.enabled = true;
            skin.forceRenderingOff = false;
            skin.gameObject.SetActive(true);
            object binding = CreateFirstPersonBinding(Read<Animator>(models, "FirstPersonAnimator"), skin);
            Assert.That(Read<bool>(binding, "IsVisible"), Is.True);

            if (hiddenState == 0)
            {
                skin.enabled = false;
            }
            else if (hiddenState == 1)
            {
                skin.forceRenderingOff = true;
            }
            else
            {
                skin.gameObject.SetActive(false);
            }

            Assert.That(Read<bool>(binding, "IsVisible"), Is.False);
        }

        [Test]
        public void Binding_VisibilitySourceCanTrackBodyPolicyAndBeCleared()
        {
            Transform root = CreateWeapon();
            Renderer source = root.GetComponentInChildren<Renderer>();
            object binding = CreateWeaponBinding(root, null);
            Invoke(binding, "SetVisibilitySource", source);
            Assert.That(Read<bool>(binding, "IsVisible"), Is.True);
            source.forceRenderingOff = true;
            Assert.That(Read<bool>(binding, "IsVisible"), Is.False);
            Invoke(binding, "SetVisibilitySource", new object[] { null });
            Assert.That(Read<bool>(binding, "IsVisible"), Is.True);
        }

        [Test]
        public void SuspendedVisual_HidesWithHostAndRestoresPoseOnReappearance()
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            object settings = Read<object>(definition, "Cord");
            settings.GetType().GetProperty("Gravity").SetValue(settings, Vector3.zero);
            Transform host = CreateWeapon();
            object binding = CreateWeaponBinding(host, null);
            object mount = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Transform anchor = CreateObject("ExternalVisual").transform;
            Transform model = CreateObject("Model", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Transform socket = CreateObject("Socket", anchor).transform;
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Invoke(visual, "BindMount", binding, mount);
            host.position += Vector3.right * 0.04f;
            Invoke(visual, "TickSimulation", 1f / 60f);
            host.gameObject.SetActive(false);

            Invoke(visual, "TickSimulation", 1f / 60f);

            Assert.That(model.gameObject.activeSelf, Is.False);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.False);
            Assert.That(socket.gameObject.activeSelf, Is.False);
            host.position += Vector3.right * 0.5f;
            host.rotation = Quaternion.Euler(0f, 70f, 0f);
            host.gameObject.SetActive(true);
            Invoke(visual, "TickSimulation", 1f / 60f);

            float fixedLength = Read<float>(definition, "EffectiveCordExitLength");
            Vector3 expected = anchor.position + anchor.forward * fixedLength +
                anchor.rotation * Read<Vector3>(definition, "RestDirection") * (Read<float>(settings, "Length") - fixedLength);
            Assert.That(model.gameObject.activeSelf, Is.True);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.True);
            Assert.That(socket.gameObject.activeSelf, Is.True);
            AssertVector(socket.position, anchor.position);
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(model.TransformPoint(Read<Vector3>(definition, "CordPoint")), expected);
        }

        [Test]
        public void Display_HostDestructionClearsVisualAndDisposesResourceScope()
        {
            Transform host = CreateWeapon();
            object binding = CreateWeaponBinding(host, null);
            Component display = CreateObject("ExternalDisplay").AddComponent(FindType("AccessoryDisplayCtrl"));
            GameObject visual = CreateObject("LoadedVisual");
            GameObject managerObject = CreateObject("InactiveResourceOwner");
            managerObject.SetActive(false);
            Component manager = managerObject.AddComponent(FindType("ResourceMgr"));
            object resources = Activator.CreateInstance(FindType("ResourceScope"), new object[] { manager });
            SetField(display, "_binding", binding);
            SetField(display, "_visualRoot", visual);
            SetField(display, "_resources", resources);
            int version = (int)GetField(display, "_version");
            UnityEngine.Object.DestroyImmediate(host.gameObject);

            display.GetType().GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(display, null);

            Assert.That(Read<bool>(resources, "IsDisposed"), Is.True);
            Assert.That(GetField(display, "_resources"), Is.Null);
            Assert.That(GetField(display, "_binding"), Is.Null);
            Assert.That(GetField(display, "_visualRoot"), Is.Null);
            Assert.That((bool)visual, Is.False);
            Assert.That((int)GetField(display, "_version"), Is.EqualTo(version + 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SuspendedVisual_AttachesCordToPassThroughUnderTransformedParent(bool nonuniformParentScale)
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            Invoke(definition, "SetPlacement", new Vector3(0.015f, -0.08f, 0.01f),
                new Vector3(12f, 43f, -19f), new Vector3(0.7f, 1.1f, 0.8f), new Vector3(0.01f, 0.025f, -0.015f));
            Transform host = CreateObject("Host").transform;
            host.position = new Vector3(1.5f, 0.8f, -2f);
            host.rotation = Quaternion.Euler(15f, 48f, 23f);
            host.localScale = nonuniformParentScale ? new Vector3(2f, 0.6f, 1.3f) : Vector3.one;
            Transform anchor = CreateObject("Anchor", host).transform;
            anchor.localPosition = new Vector3(0.2f, 0.3f, -0.1f);
            anchor.localRotation = Quaternion.Euler(5f, -35f, 12f);
            Transform model = CreateObject("Model", host).transform;
            Component cord = CreateObject("Cord", host).AddComponent(FindType("TubePathRenderer"));
            Component visual = CreateObject("Visual", host).AddComponent(FindType("AccessoryVisualCtrl"));

            Invoke(visual, "Initialize", definition, model, anchor, cord);
            object settings = Read<object>(definition, "Cord");
            float fixedLength = Read<float>(definition, "EffectiveCordExitLength");
            Vector3 expectedEnd = anchor.position + anchor.forward * fixedLength +
                Read<Vector3>(settings, "Gravity").normalized * (Read<float>(settings, "Length") - fixedLength);
            Vector3 cordPoint = Read<Vector3>(definition, "CordPoint");
            AssertVector(model.TransformPoint(cordPoint), expectedEnd, 0.00002f);

            for (int i = 0; i < 30; i++)
            {
                host.position += new Vector3(0.001f, 0f, -0.0005f);
                Invoke(visual, "TickSimulation", 1f / 60f);
            }

            Vector3 actualEnd = model.TransformPoint(cordPoint);
            AssertVector(actualEnd, anchor.position + anchor.forward * fixedLength +
                Read<Vector3>(settings, "Gravity").normalized * (Read<float>(settings, "Length") - fixedLength), 0.00002f);
            AssertVector(GetCordPosition(cord, 0), anchor.position, 0.00002f);
            AssertVector(GetCordPosition(cord, Read<int>(cord, "PositionCount") - 1), actualEnd, 0.00002f);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.True);
        }

        [Test]
        public void SuspendedVisual_KeepsFixedSurfaceExitAndWorldGravityAfterHostRotation()
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            object settings = Read<object>(definition, "Cord");
            settings.GetType().GetProperty("Gravity").SetValue(settings, Vector3.left * 9.81f);
            Transform anchor = CreateObject("Anchor").transform;
            anchor.SetPositionAndRotation(new Vector3(1f, 2f, -3f), Quaternion.Euler(12f, 37f, 46f));
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Behaviour visual = (Behaviour)anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);

            for (int pose = 0; pose < 2; pose++)
            {
                float fixedLength = Read<float>(definition, "EffectiveCordExitLength");
                Vector3 exit = anchor.position + anchor.forward * fixedLength;
                Vector3 expectedEnd = exit + Vector3.left * (Read<float>(settings, "Length") - fixedLength);
                AssertVector(GetCordPosition(cord, 0), anchor.position);
                AssertVector(GetCordPosition(cord, 1), Vector3.Lerp(anchor.position, exit, 0.5f));
                AssertVector(GetCordPosition(cord, 2), exit);
                AssertVector(model.TransformPoint(Read<Vector3>(definition, "CordPoint")), expectedEnd);
                AssertVector(socket.position, anchor.position);
                Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
                Assert.That(socket.lossyScale.x, Is.EqualTo(Read<float>(definition, "SocketDiameter")).Within(0.000001f));
                anchor.rotation = Quaternion.Euler(-37f, 112f, -18f);
                Invoke(visual, "ResetPose");
            }

            visual.enabled = false;
            visual.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(visual, null);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.False);
            Assert.That(socket.gameObject.activeSelf, Is.False);
            visual.enabled = true;
            visual.GetType().GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(visual, null);
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.True);
            Assert.That(socket.gameObject.activeSelf, Is.True);
        }

        [Test]
        public void SuspendedVisual_ShortCordReservesFreeLengthAtGuideExit()
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            object settings = Read<object>(definition, "Cord");
            settings.GetType().GetProperty("Length").SetValue(settings, 0.005f);
            Transform anchor = CreateObject("Anchor").transform;
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Vector3 exit = Vector3.forward * 0.00175f;

            AssertVector(GetCordPosition(cord, 2), exit);
            AssertVector(model.position, exit + Vector3.down * 0.00325f);
            Assert.That(Read<float>(settings, "Length"), Is.EqualTo(0.005f).Within(0.000001f));
            Assert.That(socket.lossyScale.x, Is.LessThanOrEqualTo(0.00175f + 0.000001f));
            Invoke(visual, "TickSimulation", 0f);
            AssertVector(model.position, exit + Vector3.down * 0.00325f);
        }

        [Test]
        public void SuspendedVisual_PreviewEditsSocketScaleAndCordDirectionIndependently()
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            string originalData = EditorJsonUtility.ToJson(definition);
            Transform anchor = CreateObject("Anchor").transform;
            anchor.SetPositionAndRotation(new Vector3(-1f, 2f, 3f), Quaternion.Euler(12f, -37f, 26f));
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Vector3 scale = new Vector3(1.4f, 0.75f, 1.1f);
            Vector3 exitAngles = new Vector3(-25f, 55f, 0f);
            Invoke(visual, "ConfigureSocket", scale, exitAngles);
            Invoke(visual, "TickSimulation", 0f);

            Vector3 expectedDirection = anchor.rotation * Quaternion.Euler(exitAngles) * Vector3.forward;
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, expectedDirection), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(socket.lossyScale, scale * Read<float>(definition, "SocketDiameter"));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(originalData));

            Vector3 originalDirection = GetCordPosition(cord, 2) - anchor.position;
            Invoke(visual, "ConfigureSocket", scale * 0.75f, exitAngles);
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, originalDirection), Is.LessThan(0.05f));
            AssertVector(socket.lossyScale, scale * (Read<float>(definition, "SocketDiameter") * 0.75f));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(originalData));
        }

        [Test]
        public void SuspendedVisual_BoundMountOwnsSocketScaleAndIndependentCordDirection()
        {
            ScriptableObject definition = CreateDefinition("Suspended");
            string originalData = EditorJsonUtility.ToJson(definition);
            Transform host = CreateWeapon();
            object binding = CreateWeaponBinding(host, null);
            object mount = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            Invoke(mount, "SetPose", new Vector3(0.1f, 0.2f, -0.3f), new Vector3(15f, -25f, 30f));
            Vector3 scale = new Vector3(1.7f, 0.6f, 1.2f);
            Vector3 exitAngles = new Vector3(-35f, 40f, 20f);
            Invoke(mount, "SetSocketPose", scale, exitAngles);
            Transform anchor = CreateObject("ExternalVisual").transform;
            Transform model = CreateObject("Model", anchor).transform;
            Transform socket = CreateObject("Socket", anchor).transform;
            Component cord = anchor.gameObject.AddComponent(FindType("TubePathRenderer"));
            Component visual = anchor.gameObject.AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            Invoke(visual, "BindSocket", socket);
            Invoke(visual, "BindMount", binding, mount);
            Invoke(visual, "ConfigureSocket", Vector3.one * 7f, new Vector3(80f, -30f, 45f));

            Vector3 expectedDirection = anchor.rotation * Quaternion.Euler(exitAngles) * Vector3.forward;
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, expectedDirection), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(socket.lossyScale, scale * Read<float>(definition, "SocketDiameter"));
            AssertVector(Read<Vector3>(mount, "SocketScale"), scale);
            AssertVector(Read<Vector3>(mount, "CordExitEulerAngles"), exitAngles);

            Vector3 changedAngles = new Vector3(10f, -45f, 0f);
            Invoke(mount, "SetSocketPose", scale, changedAngles);
            host.rotation = Quaternion.Euler(22f, 57f, -13f);
            Invoke(visual, "TickSimulation", 0f);
            expectedDirection = anchor.rotation * Quaternion.Euler(changedAngles) * Vector3.forward;
            Assert.That(Vector3.Angle(GetCordPosition(cord, 2) - anchor.position, expectedDirection), Is.LessThan(0.05f));
            Assert.That(Quaternion.Angle(socket.rotation, anchor.rotation), Is.LessThan(0.02f));
            AssertVector(socket.lossyScale, scale * Read<float>(definition, "SocketDiameter"));
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(originalData));
        }

        [Test]
        public void WearVisual_FollowsHostPoseAndDisablesCord()
        {
            ScriptableObject definition = CreateDefinition("Wear");
            Vector3 position = new Vector3(0.01f, -0.02f, 0.005f);
            Vector3 angles = new Vector3(15f, 33f, -29f);
            Invoke(definition, "SetPlacement", position, angles, new Vector3(0.8f, 1.1f, 0.7f), Vector3.zero);
            Transform host = CreateObject("Host").transform;
            host.position = new Vector3(-1f, 2f, 3f);
            host.rotation = Quaternion.Euler(32f, -48f, 17f);
            host.localScale = new Vector3(1.3f, 0.8f, 1.7f);
            Transform model = CreateObject("Model", host).transform;
            Component cord = CreateObject("Cord", host).AddComponent(FindType("TubePathRenderer"));
            Component visual = CreateObject("Visual", host).AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, host, cord);
            Transform socket = CreateObject("Socket", host).transform;
            Invoke(visual, "BindSocket", socket);
            host.position += Vector3.forward * 0.2f;
            host.rotation *= Quaternion.Euler(0f, 20f, 0f);
            Invoke(visual, "TickSimulation", 1f / 60f);

            AssertVector(model.position, host.position + host.rotation * position);
            Assert.That(Quaternion.Angle(model.rotation, host.rotation * Quaternion.Euler(angles)), Is.LessThan(0.02f));
            Assert.That(Read<MeshRenderer>(cord, "MeshRenderer").enabled, Is.False);
            Assert.That(socket.gameObject.activeSelf, Is.False);
        }

        private static Vector3 GetCordPosition(Component cord, int index)
        {
            return (Vector3)Invoke(cord, "GetPosition", index);
        }

        private static Vector3 WeaponCenter
        {
            get
            {
                return new Vector3(0.7f, 0.2f, -0.1f);
            }
        }

        private static Vector3 WeaponSize
        {
            get
            {
                return new Vector3(2.4f, 0.65f, 0.35f);
            }
        }

        [TestCase("Wear", 0.5f)]
        [TestCase("Suspended", 2f)]
        public void MountScaleChangesModelAroundAttachmentWithoutChangingCordOrDefinition(string kind, float multiplier)
        {
            ScriptableObject definition = CreateDefinition(kind);
            Vector3 modelScale = new Vector3(0.8f, 1.3f, 0.9f);
            Vector3 offset = new Vector3(0.01f, -0.05f, 0.02f);
            Vector3 cordPoint = new Vector3(0.01f, 0.02f, 0.005f);
            Invoke(definition, "SetPlacement", offset, Vector3.zero, modelScale, cordPoint);
            string before = EditorJsonUtility.ToJson(definition);
            Transform anchor = CreateObject("Anchor").transform;
            anchor.position = new Vector3(3f, 2f, -1f);
            Transform model = CreateObject("Model").transform;
            Component cord = CreateObject("Cord").AddComponent(FindType("TubePathRenderer"));
            Component visual = CreateObject("Visual").AddComponent(FindType("AccessoryVisualCtrl"));
            Invoke(visual, "Initialize", definition, model, anchor, cord);
            object point = CreateMountPoint(HumanBodyBones.LeftHand);
            Assert.That(Read<float>(point, "AccessoryScale"), Is.EqualTo(1f));
            Invoke(point, "SetAccessoryScale", multiplier);
            Invoke(visual, "BindMount", null, point);
            AssertVector(model.localScale, modelScale * multiplier);
            if (kind == "Suspended")
            {
                Vector3 end = model.TransformPoint(cordPoint);
                AssertVector(end, GetCordPosition(cord, 23));
                Assert.That(Vector3.Distance(GetCordPosition(cord, 2), end),
                    Is.EqualTo(Read<float>(Read<object>(definition, "Cord"), "Length") -
                        Vector3.Distance(anchor.position, GetCordPosition(cord, 2))).Within(0.00001f));
            }
            else
            {
                AssertVector(model.position, anchor.position + offset * multiplier);
            }
            Assert.That(EditorJsonUtility.ToJson(definition), Is.EqualTo(before));
            Assert.That(Read<float>(Invoke(point, "Clone"), "AccessoryScale"), Is.EqualTo(multiplier));
        }

        private ScriptableObject CreateDefinition(string kind)
        {
            ScriptableObject definition = CreateAsset("AccessoryDefinitionSO");
            SetField(definition, "_kind", Enum.Parse(FindType("AccessoryKind"), kind));
            return definition;
        }

        private GameObject CreateAssetInstance(string path)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            _objects.Add(instance);
            return instance;
        }

        private Component CreatePlayerModels()
        {
            GameObject player = CreateAssetInstance("Assets/Prefabs/Characters/Player.prefab");
            Component models = player.GetComponent(FindType("PlayerCharacterModelCtrl"));
            Assert.That(models, Is.Not.Null);
            return models;
        }

        private static object CreateFirstPersonBinding(Animator animator, SkinnedMeshRenderer skin)
        {
            return FindType("AccessoryMountBinding").GetMethod("CreateFirstPerson", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { animator, skin });
        }

        private static object CreateMountPoint(HumanBodyBones bone)
        {
            object point = Activator.CreateInstance(FindType("AccessoryMountPoint"));
            SetField(point, "_bone", bone);
            return point;
        }

        private static Transform FindSkinBone(SkinnedMeshRenderer skin, string name)
        {
            Transform[] bones = skin.bones;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] && bones[i].name == name)
                {
                    return bones[i];
                }
            }
            Assert.Fail(skin.name + " 缺少共用骨骼 " + name);
            return null;
        }

        private static Quaternion GetSkinBodyAxes(SkinnedMeshRenderer skin)
        {
            Vector3 up = FindSkinBone(skin, "head").position - FindSkinBone(skin, "pelvis").position;
            Vector3 across = FindSkinBone(skin, "upperarm_r").position - FindSkinBone(skin, "upperarm_l").position;
            return Quaternion.LookRotation(Vector3.Cross(across, up), up);
        }

        private static Quaternion GetBodyHandAxes(Animator animator, bool right)
        {
            Transform hand = animator.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            Transform middle = animator.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
            Transform index = animator.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
            Transform pinky = animator.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
            Vector3 fingers = middle.position - hand.position;
            Vector3 dorsal = Vector3.Cross(index.position - pinky.position, fingers) * (right ? 1f : -1f);
            return Quaternion.LookRotation(fingers, dorsal);
        }

        private static Quaternion GetSkinArmAxes(SkinnedMeshRenderer skin, string boneName)
        {
            bool right = boneName.EndsWith("_r", StringComparison.Ordinal);
            string suffix = right ? "_r" : "_l";
            Vector3 fingers = FindSkinBone(skin, "middle_01" + suffix).position - FindSkinBone(skin, "hand" + suffix).position;
            Vector3 across = FindSkinBone(skin, "index_01" + suffix).position - FindSkinBone(skin, "pinky_01" + suffix).position;
            Vector3 dorsal = Vector3.Cross(across, fingers) * (right ? 1f : -1f);
            Transform bone = FindSkinBone(skin, boneName);
            Vector3 forward;
            if (boneName.StartsWith("clavicle_", StringComparison.Ordinal))
            {
                forward = FindSkinBone(skin, "upperarm" + suffix).position - bone.position;
            }
            else if (boneName.StartsWith("upperarm_", StringComparison.Ordinal))
            {
                forward = FindSkinBone(skin, "lowerarm" + suffix).position - bone.position;
            }
            else if (boneName.StartsWith("lowerarm_", StringComparison.Ordinal))
            {
                forward = FindSkinBone(skin, "hand" + suffix).position - bone.position;
            }
            else if (boneName == "index_03_l")
            {
                forward = bone.position - FindSkinBone(skin, "index_02_l").position;
            }
            else if (boneName == "pinky_01_r")
            {
                forward = FindSkinBone(skin, "pinky_02_r").position - bone.position;
            }
            else
            {
                forward = fingers;
            }
            return Quaternion.LookRotation(forward, dorsal);
        }

        private static void AlignHand(Transform hand, Quaternion anatomical, Quaternion target)
        {
            hand.rotation = target * Quaternion.Inverse(anatomical) * hand.rotation;
        }

        private static void ApplySkinReference(Animator animator, SkinnedMeshRenderer skin)
        {
            Transform[] bones = skin.bones;
            Matrix4x4[] bindposes = skin.sharedMesh.bindposes;
            Assert.That(bindposes.Length, Is.EqualTo(bones.Length));
            Dictionary<Transform, Matrix4x4> reference = new Dictionary<Transform, Matrix4x4>();
            Matrix4x4 meshToWorld = skin.transform.localToWorldMatrix;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i])
                {
                    reference[bones[i]] = meshToWorld * bindposes[i].inverse;
                }
            }
            Transform[] hierarchy = animator.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < hierarchy.Length; i++)
            {
                if (reference.TryGetValue(hierarchy[i], out Matrix4x4 pose))
                {
                    hierarchy[i].SetPositionAndRotation(pose.GetColumn(3), pose.rotation);
                }
            }
        }

        private static void ApplyAvatarReference(Animator animator)
        {
            Dictionary<string, SkeletonBone> reference = new Dictionary<string, SkeletonBone>();
            SkeletonBone[] skeleton = animator.avatar.humanDescription.skeleton;
            Assert.That(skeleton.Length, Is.GreaterThan(0));
            for (int i = 0; i < skeleton.Length; i++)
            {
                reference[skeleton[i].name] = skeleton[i];
            }
            Transform[] hierarchy = animator.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < hierarchy.Length; i++)
            {
                Transform bone = hierarchy[i];
                if (bone != animator.transform && reference.TryGetValue(bone.name, out SkeletonBone pose))
                {
                    bone.localPosition = pose.position;
                    bone.localRotation = pose.rotation;
                    bone.localScale = pose.scale;
                }
            }
        }

        private List<Vector3> CaptureBakedWeaponVertices(Transform root)
        {
            List<Vector3> vertices = new List<Vector3>();
            SkinnedMeshRenderer[] renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].sharedMesh)
                {
                    continue;
                }
                Mesh baked = new Mesh();
                _objects.Add(baked);
                renderers[i].BakeMesh(baked, false);
                Vector3[] rendererVertices = baked.vertices;
                for (int j = 0; j < rendererVertices.Length; j++)
                {
                    vertices.Add(root.InverseTransformPoint(renderers[i].transform.TransformPoint(rendererVertices[j])));
                }
            }
            return vertices;
        }

        private ScriptableObject CreateAsset(string typeName)
        {
            ScriptableObject asset = ScriptableObject.CreateInstance(FindType(typeName));
            _objects.Add(asset);
            return asset;
        }

        private Transform CreateWeapon()
        {
            Transform root = CreateObject("Weapon").transform;
            CreateMeshObject("Geometry", root, new Bounds(WeaponCenter, WeaponSize));
            return root;
        }

        private void CreateMeshObject(string name, Transform parent, Bounds bounds)
        {
            GameObject geometry = CreateObject(name, parent);
            Mesh mesh = new Mesh();
            _objects.Add(mesh);
            Vector3[] vertices = new Vector3[8];
            for (int corner = 0; corner < vertices.Length; corner++)
            {
                Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f,
                    (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                vertices[corner] = bounds.center + Vector3.Scale(bounds.extents, sign);
            }
            mesh.vertices = vertices;
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            geometry.AddComponent<MeshFilter>().sharedMesh = mesh;
            geometry.AddComponent<MeshRenderer>();
        }

        private GameObject CreateObject(string name, Transform parent = null)
        {
            GameObject gameObject = new GameObject(name);
            _objects.Add(gameObject);
            if (parent)
            {
                gameObject.transform.SetParent(parent, false);
            }
            return gameObject;
        }

        private static object CreateWeaponBinding(Transform root, Transform muzzle)
        {
            return FindType("AccessoryMountBinding").GetMethod("CreateWeapon", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, new object[] { root, muzzle });
        }

        private static void AssertVector(Vector3 actual, Vector3 expected, float tolerance = 0.00001f)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(tolerance),
                "Expected " + expected.ToString("F6") + ", actual " + actual.ToString("F6"));
        }

        private static T Read<T>(object target, string property)
        {
            return (T)target.GetType().GetProperty(property).GetValue(target);
        }

        private static object Invoke(object target, string method, params object[] arguments)
        {
            return target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public).Invoke(target, arguments);
        }

        private static void SetField(object target, string field, object value)
        {
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static object GetField(object target, string field)
        {
            return target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        private static Type FindType(string name)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name, false);
                if (type != null)
                {
                    return type;
                }
            }
            Assert.Fail("Missing type: " + name);
            return null;
        }
    }
}
