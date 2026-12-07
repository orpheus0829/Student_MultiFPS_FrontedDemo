#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class CharacterAccessoryPlayModeTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string MedallionId = "character.accessory.medallion.data";
        private const string BowId = "character.accessory.bow.data";
        private const string SocketId = "character.accessory.socket.prefab";
        private readonly List<ScriptableObject> _clones = new List<ScriptableObject>();
        private Scene _scene;
        private GameObject _root;
        private GameObject _actor;
        private object _manager;
        private Task _previousInitialization;
        private TaskCompletionSource<bool> _initializationGate;

        [SetUp]
        public void SetUp()
        {
            _scene = SceneManager.CreateScene("CharacterAccessory_" + Guid.NewGuid().ToString("N"));
            _root = new GameObject("挂件表现测试");
            _root.SetActive(false);
            SceneManager.MoveGameObjectToScene(_root, _scene);
            _manager = RuntimeType("ResourceMgr").GetProperty("instance",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.FlattenHierarchy).GetValue(null);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            ReleaseInitializationGate();
            if (_root)
            {
                UnityEngine.Object.DestroyImmediate(_root);
            }
            foreach (ScriptableObject clone in _clones)
            {
                if (clone)
                {
                    UnityEngine.Object.DestroyImmediate(clone);
                }
            }
            _clones.Clear();
            if (_scene.IsValid() && _scene.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(_scene);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator LoadedHandAccessoryFollowsBodyAndFirstPersonVisibilityIndependently()
        {
            Component model = CreateActor("Player", "PlayerCharacterModelCtrl");
            Animator body = Property<Animator>(model, "CurrentBodyAnimator");
            Animator arms = Property<Animator>(model, "FirstPersonAnimator");
            int gameplayColliderCount = _actor.GetComponentsInChildren<Collider>(true).Length;
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(model, "GetCurrentArmsRenderer");
            Renderer bodyRenderer = null;
            foreach (Renderer renderer in (Renderer[])Call(model, "GetCurrentBodyRenderers"))
            {
                if (renderer && renderer.enabled && renderer.gameObject.activeInHierarchy)
                {
                    bodyRenderer = renderer;
                    break;
                }
            }
            Assert.That(bodyRenderer, Is.Not.Null);
            int baseline = AccessoryReferenceCount();
            Component bodyDisplay = CreateDisplay("身体装扮");
            Component armsDisplay = CreateDisplay("手臂装扮");
            Task<bool> bodyLoad = (Task<bool>)bodyDisplay.GetType().GetMethod("ShowOnCharacterAsync",
                new[] { typeof(string), typeof(Animator), typeof(Renderer) })
                .Invoke(bodyDisplay, new object[] { MedallionId, body, bodyRenderer });
            Task<bool> armsLoad = (Task<bool>)Call(armsDisplay, "ShowOnFirstPersonAsync", MedallionId, arms, skin);
            yield return WaitForTask(bodyLoad, "身体挂件加载");
            yield return WaitForTask(armsLoad, "第一人称挂件加载");
            Assert.That(bodyLoad.Result && armsLoad.Result, Is.True);
            object point = CreateClonedPoint(HumanBodyBones.LeftHand);
            BindPoint(bodyDisplay, point);
            BindPoint(armsDisplay, point);
            yield return null;
            yield return null;
            Assert.That(_actor.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(gameplayColliderCount),
                "挂件不得给玩家、身体或手臂增加游戏碰撞组件。");
            object bodyPhysics = Field(GetVisual(bodyDisplay), "_physics");
            object armsPhysics = Field(GetVisual(armsDisplay), "_physics");
            Assert.That(bodyPhysics, Is.Not.Null);
            Assert.That(armsPhysics, Is.Not.Null);
            Rigidbody bodyPhysicsBody = Property<Rigidbody>(bodyPhysics, "Body");
            Rigidbody armsPhysicsBody = Property<Rigidbody>(armsPhysics, "Body");
            Assert.That(bodyPhysicsBody.gameObject.scene.GetPhysicsScene(), Is.Not.EqualTo(Physics.defaultPhysicsScene));
            Assert.That(armsPhysicsBody.gameObject.scene.GetPhysicsScene(), Is.Not.EqualTo(bodyPhysicsBody.gameObject.scene.GetPhysicsScene()));
            Assert.That(Property<int>(bodyPhysics, "ObstacleCount"), Is.GreaterThan(6));
            AssertVisible(bodyDisplay, true);
            AssertVisible(armsDisplay, true);
            GameObject bodySocket = GetLoadedSocketInstance(bodyDisplay);
            GameObject armsSocket = GetLoadedSocketInstance(armsDisplay);
            Assert.That(bodySocket, Is.Not.SameAs(armsSocket));
            Assert.That(GetVisualRoot(bodyDisplay).layer, Is.EqualTo(bodyRenderer.gameObject.layer));
            Assert.That(GetVisualRoot(armsDisplay).layer, Is.EqualTo(skin.gameObject.layer));
            Assert.That(Field(GetVisual(bodyDisplay), "_definition"),
                Is.SameAs(Field(GetVisual(armsDisplay), "_definition")), "两种表现必须读取同一数据盒。");
            _actor.transform.position += new Vector3(0.3f, 0.1f, -0.2f);
            yield return null;
            yield return null;
            AssertAnchorMatchesBinding(bodyDisplay, point);
            AssertAnchorMatchesBinding(armsDisplay, point);

            Transform[] firstPersonBones = (Transform[])Field(Field(armsDisplay, "_binding"), "_bones");
            AccessoryLateBoneTestDriver lateDriver = _actor.AddComponent<AccessoryLateBoneTestDriver>();
            lateDriver.Configure(body.GetBoneTransform(HumanBodyBones.LeftHand),
                firstPersonBones[(int)HumanBodyBones.LeftHand]);
            yield return new WaitForEndOfFrame();
            Assert.That(lateDriver.AppliedFrame, Is.EqualTo(Time.frameCount),
                "必须在改动骨骼的同一帧末尾验证挂件，不能等待下一帧追上。");
            Assert.That(lateDriver.BodyDisplacement, Is.GreaterThan(0.1f));
            Assert.That(lateDriver.ArmsDisplacement, Is.GreaterThan(0.1f));
            AssertAnchorMatchesBinding(bodyDisplay, point);
            AssertAnchorMatchesBinding(armsDisplay, point);

            bodyRenderer.forceRenderingOff = true;
            yield return null;
            yield return null;
            AssertVisible(bodyDisplay, false);
            AssertVisible(armsDisplay, true);
            bodyRenderer.forceRenderingOff = false;
            yield return null;
            yield return null;
            AssertVisible(bodyDisplay, true);
            AssertVisible(armsDisplay, true);

            skin.forceRenderingOff = true;
            yield return null;
            yield return null;
            AssertVisible(armsDisplay, false);
            AssertVisible(bodyDisplay, true);
            skin.forceRenderingOff = false;
            skin.enabled = false;
            yield return null;
            yield return null;
            AssertVisible(armsDisplay, false);
            skin.enabled = true;
            yield return null;
            yield return null;
            AssertVisible(armsDisplay, true);
            AssertVisible(bodyDisplay, true);

            Call(armsDisplay, "SetVisible", false);
            AssertVisible(armsDisplay, false);
            AssertVisible(bodyDisplay, true);
            Call(armsDisplay, "SetVisible", true);
            yield return null;
            yield return null;
            AssertVisible(armsDisplay, true);

            Call(bodyDisplay, "Clear");
            Call(armsDisplay, "Clear");
            yield return null;
            yield return null;
            Assert.That(!bodySocket && !armsSocket, Is.True, "清空显示必须销毁两份独立的底座实例。");
            Assert.That(Field(bodyDisplay, "_resources"), Is.Null);
            Assert.That(Field(armsDisplay, "_resources"), Is.Null);
            Assert.That(Field(bodyDisplay, "_visualRoot"), Is.Null);
            Assert.That(Field(armsDisplay, "_visualRoot"), Is.Null);
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
            AssertNoSocketInstances();
        }

        [UnityTest]
        public IEnumerator LoadedHeadAccessoryStaysOnBodyAndIsSuppressedOnFirstPersonArms()
        {
            Component model = CreateActor("Player", "PlayerCharacterModelCtrl");
            Animator body = Property<Animator>(model, "CurrentBodyAnimator");
            Animator arms = Property<Animator>(model, "FirstPersonAnimator");
            SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(model, "GetCurrentArmsRenderer");
            Component bodyDisplay = CreateDisplay("头部身体装扮");
            Component armsDisplay = CreateDisplay("头部第一人称装扮");
            Task<bool> bodyLoad = (Task<bool>)bodyDisplay.GetType().GetMethod("ShowOnCharacterAsync",
                new[] { typeof(string), typeof(Animator) }).Invoke(bodyDisplay, new object[] { MedallionId, body });
            Task<bool> armsLoad = (Task<bool>)Call(armsDisplay, "ShowOnFirstPersonAsync", MedallionId, arms, skin);
            yield return WaitForTask(bodyLoad, "头部身体挂件加载");
            yield return WaitForTask(armsLoad, "头部第一人称挂件加载");
            Assert.That(bodyLoad.Result && armsLoad.Result, Is.True);
            object point = CreateClonedPoint(HumanBodyBones.Head);
            BindPoint(bodyDisplay, point);
            BindPoint(armsDisplay, point);
            yield return null;
            yield return null;
            AssertVisible(bodyDisplay, true);
            AssertVisible(armsDisplay, false);
            GetLoadedSocketInstance(bodyDisplay);
            GetLoadedSocketInstance(armsDisplay);
            Assert.That((bool)Call(Field(armsDisplay, "_binding"), "SupportsPoint", point), Is.False);
            Assert.That((bool)Call(Field(bodyDisplay, "_binding"), "SupportsPoint", point), Is.True);
            AssertAnchorMatchesBinding(bodyDisplay, point);
        }

        [UnityTest]
        public IEnumerator CharacterSwitchAndSupersededLoadsKeepOneAccessoryAndClearAllLeases()
        {
            Component model = CreateActor("Player", "PlayerCharacterModelCtrl");
            Component controller = CreateCharacterController();
            int baseline = AccessoryReferenceCount();
            Task<bool> show = (Task<bool>)Call(controller, "ShowAsync", MedallionId);
            yield return WaitForTask(show, "角色装扮加载");
            Assert.That(show.Result, Is.True);
            yield return null;
            Task<bool> switchModel = (Task<bool>)Call(model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(switchModel, "战斗角色切换");
            Assert.That(switchModel.Result, Is.True);
            Animator body = Property<Animator>(model, "CurrentBodyAnimator");
            yield return WaitForRebind(controller, body);
            Assert.That(Property<string>(controller, "DefinitionResourceId"), Is.EqualTo(MedallionId));
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length,
                Is.EqualTo(2), "换角色后只能保留当前身体与手臂两份表现。");
            Call(controller, "Clear");
            yield return null;
            yield return null;
            AssertNoVisuals(controller);
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));

            HoldInitialization();
            Task<bool> abandoned = (Task<bool>)Call(controller, "ShowAsync", BowId);
            Assert.That(abandoned.IsCompleted, Is.False);
            Call(controller, "Clear");
            ReleaseInitializationGate();
            yield return WaitForTask(abandoned, "清空后的延迟加载收尾");
            Assert.That(abandoned.Result, Is.False);
            yield return null;
            yield return null;
            AssertNoVisuals(controller);
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));

            HoldInitialization();
            Task<bool> superseded = (Task<bool>)Call(controller, "ShowAsync", BowId);
            Task<bool> latest = (Task<bool>)Call(controller, "ShowAsync", MedallionId);
            ReleaseInitializationGate();
            yield return WaitForTask(superseded, "旧挂件加载收尾");
            yield return WaitForTask(latest, "最新挂件加载");
            Assert.That(superseded.Result, Is.False);
            Assert.That(latest.Result, Is.True);
            yield return null;
            yield return null;
            Assert.That(Property<string>(controller, "DefinitionResourceId"), Is.EqualTo(MedallionId));
            foreach (string displayField in new[] { "_bodyDisplay", "_armsDisplay" })
            {
                Component display = (Component)Field(controller, displayField);
                if (!display)
                {
                    continue;
                }
                Component visual = GetVisual(display);
                Assert.That(Property<string>(Field(visual, "_definition"), "AccessoryId"), Is.EqualTo("medallion"));
                object binding = Field(display, "_binding");
                bool expectedVisible = Property<bool>(binding, "IsVisible") &&
                    (bool)Call(binding, "SupportsPoint", Field(visual, "_mount"));
                AssertVisible(display, expectedVisible);
                if (Property<object>(Field(visual, "_definition"), "Kind").ToString() == "Suspended")
                {
                    GetLoadedSocketInstance(display);
                }
            }
            Call(controller, "Clear");
            yield return null;
            yield return null;
            AssertNoVisuals(controller);
            Assert.That(AccessoryReferenceCount(), Is.EqualTo(baseline));
        }

        [UnityTest]
        public IEnumerator LobbyAccessoryRebindsAcrossLoadedAndAuthoredCharacterModels()
        {
            Component model = CreateActor("LobbyPlayer", "LobbyCharacterModelCtrl");
            Animator authoredBody = Property<Animator>(model, "CurrentBodyAnimator");
            Assert.That(authoredBody, Is.Not.Null);
            Component controller = CreateCharacterController();
            Task<bool> show = (Task<bool>)Call(controller, "ShowAsync", MedallionId);
            yield return WaitForTask(show, "大厅装扮加载");
            Assert.That(show.Result, Is.True);
            yield return WaitForRebind(controller, authoredBody);
            Assert.That(Field(controller, "_armsDisplay"), Is.Null);
            Task loadedSwitch = (Task)Call(model, "SwitchModelAsync", "character.belle");
            yield return WaitForTask(loadedSwitch, "大厅切换到加载角色");
            Animator loadedBody = Property<Animator>(model, "CurrentBodyAnimator");
            Assert.That(loadedBody, Is.Not.SameAs(authoredBody));
            yield return WaitForRebind(controller, loadedBody);
            AssertVisible((Component)Field(controller, "_bodyDisplay"), true);
            Task authoredSwitch = (Task)Call(model, "SwitchModelAsync", "character.anbi");
            yield return WaitForTask(authoredSwitch, "大厅切回原始角色");
            Assert.That(Property<Animator>(model, "CurrentBodyAnimator"), Is.SameAs(authoredBody));
            yield return WaitForRebind(controller, authoredBody);
            AssertVisible((Component)Field(controller, "_bodyDisplay"), true);
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.EqualTo(1));
            Assert.That(Property<string>(controller, "DefinitionResourceId"), Is.EqualTo(MedallionId));
        }

        private Component CreateActor(string prefabName, string modelTypeName)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Characters/" + prefabName + ".prefab");
            Assert.That(prefab, Is.Not.Null);
            _actor = UnityEngine.Object.Instantiate(prefab, _root.transform);
            _actor.transform.position = new Vector3(3200f, 300f, 3200f);
            foreach (Behaviour behaviour in _actor.GetComponentsInChildren<Behaviour>(true))
            {
                if (!(behaviour is Animator) && behaviour.GetType().Name != modelTypeName)
                {
                    behaviour.enabled = false;
                }
            }
            _root.SetActive(true);
            foreach (Renderer renderer in _actor.GetComponentsInChildren<Renderer>(true))
            {
                renderer.forceRenderingOff = false;
            }
            Component model = _actor.GetComponent(RuntimeType(modelTypeName));
            Assert.That(model, Is.Not.Null);
            if (modelTypeName == "PlayerCharacterModelCtrl")
            {
                Assert.That(Property<bool>(model, "IsBodyReady"), Is.True);
                SkinnedMeshRenderer skin = (SkinnedMeshRenderer)Call(model, "GetCurrentArmsRenderer");
                skin.enabled = true;
                skin.gameObject.SetActive(true);
            }
            return model;
        }

        private Component CreateDisplay(string displayName)
        {
            GameObject root = new GameObject(displayName);
            root.transform.SetParent(_actor.transform, false);
            return root.AddComponent(RuntimeType("AccessoryDisplayCtrl"));
        }

        private Component CreateCharacterController()
        {
            Component controller = _actor.GetComponent(RuntimeType("CharacterAccessoryCtrl"));
            if (!controller)
            {
                controller = _actor.AddComponent(RuntimeType("CharacterAccessoryCtrl"));
            }
            Call(controller, "Clear");
            ((Behaviour)controller).enabled = true;
            return controller;
        }

        private object CreateClonedPoint(HumanBodyBones bone)
        {
            ScriptableObject source = AssetDatabase.LoadAssetAtPath<ScriptableObject>("Assets/SO/Accessories/SharedMountSettings.asset");
            Assert.That(source, Is.Not.Null);
            ScriptableObject clone = UnityEngine.Object.Instantiate(source);
            _clones.Add(clone);
            object target = Enum.Parse(RuntimeType("AccessoryTargets"), "Character");
            object kind = Enum.Parse(RuntimeType("AccessoryKind"), "Suspended");
            object point = Call(clone, "GetPoint", target, kind);
            SetField(point, "_bone", bone);
            SetField(point, "_position", Vector3.zero);
            SetField(point, "_eulerAngles", Vector3.zero);
            return point;
        }

        private static void BindPoint(Component display, object point)
        {
            Call(GetVisual(display), "BindMount", Field(display, "_binding"), point);
        }

        private static void AssertVisible(Component display, bool expected)
        {
            Component visual = GetVisual(display);
            Transform model = (Transform)Field(visual, "_model");
            Assert.That(model.gameObject.activeInHierarchy, Is.EqualTo(expected));
            bool visible = false;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                visible |= renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff;
            }
            Assert.That(visible, Is.EqualTo(expected));
            Transform socket = (Transform)Field(visual, "_socket");
            Component cord = (Component)Field(visual, "_cord");
            bool suspended = Property<object>(Field(visual, "_definition"), "Kind").ToString() == "Suspended";
            if (!suspended)
            {
                Assert.That(!socket, Is.True, "固定佩戴类不应实例化底座。");
                Assert.That(Property<MeshRenderer>(cord, "MeshRenderer").enabled, Is.False);
                return;
            }
            Assert.That(socket, Is.Not.Null, "穿绳挂件必须加载正式底座资源。");
            Assert.That(socket.gameObject.activeInHierarchy, Is.EqualTo(expected));
            Assert.That(Property<MeshRenderer>(cord, "MeshRenderer").enabled, Is.EqualTo(expected));
            bool socketVisible = false;
            foreach (Renderer renderer in socket.GetComponentsInChildren<Renderer>(true))
            {
                socketVisible |= renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff;
            }
            Assert.That(socketVisible, Is.EqualTo(expected), "底座必须与挂件和绳子同步显隐。");
            foreach (Transform node in socket.GetComponentsInChildren<Transform>(true))
            {
                Assert.That(node.gameObject.layer, Is.EqualTo(GetVisualRoot(display).layer));
            }
        }

        private GameObject GetLoadedSocketInstance(Component display)
        {
            Transform socket = (Transform)Field(GetVisual(display), "_socket");
            Assert.That(socket, Is.Not.Null);
            Assert.That(socket.parent, Is.EqualTo(GetVisualRoot(display).transform));
            IDictionary instances = (IDictionary)Field(_manager, "_instances");
            foreach (DictionaryEntry entry in instances)
            {
                if ((string)entry.Value == SocketId && entry.Key is GameObject instance && instance &&
                    instance.transform.IsChildOf(socket))
                {
                    Assert.That(instance.GetComponentsInChildren<MeshFilter>(true).Length, Is.GreaterThan(0));
                    Assert.That(instance.GetComponentsInChildren<Collider>(true).Length, Is.Zero);
                    return instance;
                }
            }
            Assert.Fail("底座必须通过 ResourceMgr 按稳定资源 ID 加载并登记实例所有权。");
            return null;
        }

        private void AssertNoSocketInstances()
        {
            IDictionary instances = (IDictionary)Field(_manager, "_instances");
            foreach (DictionaryEntry entry in instances)
            {
                if ((string)entry.Value == SocketId && entry.Key is GameObject instance && instance)
                {
                    Assert.That(instance.transform.IsChildOf(_actor.transform), Is.False,
                        "清空挂件或仅使用固定佩戴类时不能遗留本角色的底座实例。");
                }
            }
        }

        private static void AssertAnchorMatchesBinding(Component display, object point)
        {
            Pose expected = (Pose)Call(Field(display, "_binding"), "GetPose", point);
            Assert.That(Vector3.Distance(GetVisualRoot(display).transform.position, expected.position), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(GetVisualRoot(display).transform.rotation, expected.rotation), Is.LessThan(0.05f));
        }

        private void AssertNoVisuals(Component controller)
        {
            Assert.That(Property<string>(controller, "DefinitionResourceId"), Is.Empty);
            Assert.That(_actor.GetComponentsInChildren(RuntimeType("AccessoryVisualCtrl"), true).Length, Is.Zero);
            AssertNoSocketInstances();
            foreach (string field in new[] { "_bodyDisplay", "_armsDisplay" })
            {
                Component display = (Component)Field(controller, field);
                if (display)
                {
                    Assert.That(Field(display, "_resources"), Is.Null);
                    Assert.That(Field(display, "_visualRoot"), Is.Null);
                }
            }
        }

        private void HoldInitialization()
        {
            FieldInfo field = _manager.GetType().GetField("_initializationTask", Private);
            _previousInitialization = (Task)field.GetValue(_manager);
            _initializationGate = new TaskCompletionSource<bool>();
            field.SetValue(_manager, _initializationGate.Task);
        }

        private void ReleaseInitializationGate()
        {
            if (_initializationGate == null)
            {
                return;
            }
            _manager.GetType().GetField("_initializationTask", Private).SetValue(_manager, _previousInitialization);
            TaskCompletionSource<bool> gate = _initializationGate;
            _initializationGate = null;
            gate.TrySetResult(true);
        }

        private int AccessoryReferenceCount()
        {
            IDictionary records = (IDictionary)Field(_manager, "_resources");
            int total = 0;
            foreach (DictionaryEntry record in records)
            {
                string resourceId = Property<string>(record.Key, "ResourceId");
                if (resourceId.StartsWith("character.accessory.", StringComparison.Ordinal))
                {
                    total += (int)record.Value.GetType().GetField("ReferenceCount").GetValue(record.Value);
                }
            }
            return total;
        }

        private static IEnumerator WaitForRebind(Component controller, Animator expected)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < deadline)
            {
                Component display = (Component)Field(controller, "_bodyDisplay");
                GameObject root = display ? (GameObject)Field(display, "_visualRoot") : null;
                object binding = display ? Field(display, "_binding") : null;
                if (root && binding != null && (Animator)Field(binding, "_animator") == expected)
                {
                    yield return null;
                    yield return null;
                    yield break;
                }
                yield return null;
            }
            Assert.Fail("角色模型改变后，挂件没有绑定到当前身体。");
        }

        private static IEnumerator WaitForTask(Task task, string context)
        {
            float deadline = Time.realtimeSinceStartup + 30f;
            while (!task.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
            Assert.That(task.IsCompletedSuccessfully, Is.True, context + "：" + task.Exception);
        }

        private static Component GetVisual(Component display)
        {
            GameObject root = GetVisualRoot(display);
            Component visual = root.GetComponent(RuntimeType("AccessoryVisualCtrl"));
            Assert.That(visual, Is.Not.Null);
            return visual;
        }

        private static GameObject GetVisualRoot(Component display)
        {
            GameObject root = (GameObject)Field(display, "_visualRoot");
            Assert.That(root, Is.Not.Null);
            return root;
        }

        private static object Field(object owner, string name)
        {
            FieldInfo field = owner.GetType().GetField(name, Private);
            Assert.That(field, Is.Not.Null, owner.GetType().Name + "." + name);
            return field.GetValue(owner);
        }

        private static void SetField(object owner, string name, object value)
        {
            owner.GetType().GetField(name, Private).SetValue(owner, value);
        }

        private static T Property<T>(object owner, string name)
        {
            return (T)owner.GetType().GetProperty(name).GetValue(owner);
        }

        private static object Call(object owner, string name, params object[] arguments)
        {
            return owner.GetType().GetMethod(name).Invoke(owner, arguments);
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }

    [DefaultExecutionOrder(350)]
    public sealed class AccessoryLateBoneTestDriver : MonoBehaviour
    {
        private Transform _body;
        private Transform _arms;
        private bool _pending;

        public int AppliedFrame { get; private set; } = -1;
        public float BodyDisplacement { get; private set; }
        public float ArmsDisplacement { get; private set; }

        private void LateUpdate()
        {
            if (!_pending || !_body || !_arms)
            {
                return;
            }
            Vector3 bodyBefore = _body.position;
            Vector3 armsBefore = _arms.position;
            _body.position += new Vector3(0.12f, 0.03f, -0.05f);
            _body.rotation = Quaternion.AngleAxis(12f, Vector3.up) * _body.rotation;
            _arms.position += new Vector3(-0.09f, 0.02f, 0.07f);
            _arms.rotation = Quaternion.AngleAxis(-15f, Vector3.right) * _arms.rotation;
            BodyDisplacement = Vector3.Distance(bodyBefore, _body.position);
            ArmsDisplacement = Vector3.Distance(armsBefore, _arms.position);
            AppliedFrame = Time.frameCount;
            _pending = false;
            enabled = false;
        }

        public void Configure(Transform body, Transform arms)
        {
            _body = body;
            _arms = arms;
            _pending = true;
        }
    }
}
#endif
