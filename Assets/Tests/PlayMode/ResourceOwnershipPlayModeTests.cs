using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class ResourceOwnershipPlayModeTests
    {
        private const string SpriteId = "weapon.ak.silhouette";

        [UnityTest]
        public IEnumerator MovingPooledInstanceToLocalPhysicsSceneKeepsItsLease()
        {
            Type type = RuntimeType("ObjectPool");
            object pool = type.GetProperty("instance", BindingFlags.Public | BindingFlags.Static |
                BindingFlags.FlattenHierarchy).GetValue(null);
            MethodInfo spawn = type.GetMethod("Spawn", new[] { typeof(GameObject) });
            MethodInfo idleCount = type.GetMethod("GetIdleCount", new[] { typeof(GameObject) });
            MethodInfo clear = type.GetMethod("ClearPool", new[] { typeof(GameObject) });
            GameObject prefab = new GameObject("PoolSceneMigrationTest");
            Scene destination = SceneManager.CreateScene("PoolPhysics" + Guid.NewGuid().ToString("N"),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            GameObject first = null;
            GameObject second = null;
            try
            {
                first = (GameObject)spawn.Invoke(pool, new object[] { prefab });
                SceneManager.MoveGameObjectToScene(first, destination);
                Assert.That(first.activeInHierarchy, Is.True);
                Assert.That((int)idleCount.Invoke(pool, new object[] { prefab }), Is.Zero);
                yield return null;
                Assert.That(first.scene, Is.EqualTo(destination));
                Assert.That(first.activeInHierarchy, Is.True);
                second = (GameObject)spawn.Invoke(pool, new object[] { prefab });
                Assert.That(second, Is.Not.SameAs(first));
                first.SetActive(false);
                Assert.That((int)idleCount.Invoke(pool, new object[] { prefab }), Is.EqualTo(1));
                GameObject reused = (GameObject)spawn.Invoke(pool, new object[] { prefab });
                Assert.That(reused, Is.SameAs(first));
                Assert.That(reused.activeInHierarchy, Is.True);
                Assert.That((int)idleCount.Invoke(pool, new object[] { prefab }), Is.Zero);
                yield return null;
                Assert.That(reused.activeInHierarchy, Is.True);
            }
            finally
            {
                if (first) UnityEngine.Object.Destroy(first);
                if (second) UnityEngine.Object.Destroy(second);
                clear.Invoke(pool, new object[] { prefab });
                UnityEngine.Object.Destroy(prefab);
                if (destination.IsValid() && destination.isLoaded)
                    SceneManager.UnloadSceneAsync(destination);
            }
        }

        [UnityTest]
        public IEnumerator IndependentScopesReleaseOnlyTheirOwnReferences()
        {
            object manager = GetManager();
            int baseline = ReferenceCount(manager, SpriteId);
            IDisposable first = CreateScope(manager);
            IDisposable second = CreateScope(manager);
            try
            {
                Task<Sprite> a = LoadSprite(first);
                Task<Sprite> b = LoadSprite(second);
                while (!a.IsCompleted || !b.IsCompleted) yield return null;
                Assert.That(a.Result, Is.Not.Null);
                Assert.That(b.Result, Is.SameAs(a.Result));
                Assert.That(ReferenceCount(manager, SpriteId), Is.EqualTo(baseline + 2));
                first.Dispose();
                first.Dispose();
                Assert.That(ReferenceCount(manager, SpriteId), Is.EqualTo(baseline + 1));
                second.Dispose();
                Assert.That(ReferenceCount(manager, SpriteId), Is.EqualTo(baseline));
            }
            finally
            {
                first.Dispose();
                second.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator DisposedScopeReleasesLoadThatFinishesLater()
        {
            object manager = GetManager();
            int baseline = ReferenceCount(manager, SpriteId);
            FieldInfo initialization = manager.GetType().GetField("_initializationTask", BindingFlags.Instance | BindingFlags.NonPublic);
            Task original = (Task)initialization.GetValue(manager);
            if (original != null)
            {
                while (!original.IsCompleted) yield return null;
            }
            TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>();
            IDisposable scope = CreateScope(manager);
            try
            {
                initialization.SetValue(manager, gate.Task);
                Task<Sprite> load = LoadSprite(scope);
                Assert.That(load.IsCompleted, Is.False);
                scope.Dispose();
                initialization.SetValue(manager, original);
                gate.SetResult(true);
                while (!load.IsCompleted) yield return null;
                Assert.That(load.Result, Is.Null);
                Assert.That(ReferenceCount(manager, SpriteId), Is.EqualTo(baseline));
            }
            finally
            {
                initialization.SetValue(manager, original);
                scope.Dispose();
                gate.TrySetResult(true);
            }
        }

        [UnityTest]
        public IEnumerator ScopeReleasesHandleWhenParentAlreadyDestroyedInstance()
        {
            object manager = GetManager();
            IDictionary instances = (IDictionary)manager.GetType().GetField("_instances", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            IDisposable scope = CreateScope(manager);
            GameObject parent = new GameObject("资源所有权测试父物体");
            try
            {
                Task<GameObject> load = (Task<GameObject>)scope.GetType().GetMethod("InstantiateAsync").Invoke(scope,
                    new object[] { "ui.scene_loading.prefab", parent.transform });
                while (!load.IsCompleted) yield return null;
                GameObject instance = load.Result;
                Assert.That(instance, Is.Not.Null);
                Assert.That(instances.Contains(instance), Is.True);
                UnityEngine.Object.Destroy(parent);
                yield return null;
                scope.Dispose();
                Assert.That(instances.Contains(instance), Is.False, "父物体销毁后仍须移除实例句柄");
            }
            finally
            {
                scope.Dispose();
                if (parent) UnityEngine.Object.Destroy(parent);
            }
        }

        [UnityTest]
        public IEnumerator DisposedScopeReleasesInstanceThatFinishesLater()
        {
            object manager = GetManager();
            const string prefabId = "ui.scene_loading.prefab";
            int baseline = ReferenceCount(manager, prefabId, typeof(GameObject));
            FieldInfo initialization = manager.GetType().GetField(
                "_initializationTask", BindingFlags.Instance | BindingFlags.NonPublic);
            Task original = (Task)initialization.GetValue(manager);
            if (original != null)
            {
                while (!original.IsCompleted) yield return null;
            }
            TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>();
            IDisposable scope = CreateScope(manager);
            try
            {
                initialization.SetValue(manager, gate.Task);
                Task<GameObject> load = (Task<GameObject>)scope.GetType().GetMethod("InstantiateAsync").Invoke(
                    scope, new object[] { prefabId, null });
                Assert.That(load.IsCompleted, Is.False);
                scope.Dispose();
                initialization.SetValue(manager, original);
                gate.SetResult(true);
                while (!load.IsCompleted) yield return null;
                Assert.That(load.IsCompletedSuccessfully, Is.True);
                Assert.That(load.Result, Is.Null);
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline));
            }
            finally
            {
                initialization.SetValue(manager, original);
                scope.Dispose();
                gate.TrySetResult(true);
            }
        }

        [UnityTest]
        public IEnumerator DestroyedParentPreventsPendingInstanceCreation()
        {
            object manager = GetManager();
            const string prefabId = "ui.scene_loading.prefab";
            int baseline = ReferenceCount(manager, prefabId, typeof(GameObject));
            FieldInfo initialization = manager.GetType().GetField(
                "_initializationTask", BindingFlags.Instance | BindingFlags.NonPublic);
            Task original = (Task)initialization.GetValue(manager);
            if (original != null)
            {
                while (!original.IsCompleted) yield return null;
            }
            TaskCompletionSource<bool> gate = new TaskCompletionSource<bool>();
            IDisposable scope = CreateScope(manager);
            GameObject parent = new GameObject("加载期间销毁的资源父物体");
            try
            {
                initialization.SetValue(manager, gate.Task);
                Task<GameObject> load = (Task<GameObject>)scope.GetType().GetMethod("InstantiateAsync").Invoke(
                    scope, new object[] { prefabId, parent.transform });
                Assert.That(load.IsCompleted, Is.False);
                UnityEngine.Object.Destroy(parent);
                yield return null;
                initialization.SetValue(manager, original);
                gate.SetResult(true);
                while (!load.IsCompleted) yield return null;
                Assert.That(load.IsCompletedSuccessfully, Is.True);
                Assert.That(load.Result, Is.Null);
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline));
            }
            finally
            {
                initialization.SetValue(manager, original);
                scope.Dispose();
                gate.TrySetResult(true);
                if (parent) UnityEngine.Object.Destroy(parent);
            }
        }

        [UnityTest]
        public IEnumerator SceneUnloadAndScopeDisposalReleaseInstanceOnlyOnce()
        {
            object manager = GetManager();
            const string prefabId = "ui.scene_loading.prefab";
            int baseline = ReferenceCount(manager, prefabId, typeof(GameObject));
            IDictionary instances = (IDictionary)manager.GetType().GetField(
                "_instances", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            IDisposable scope = CreateScope(manager);
            Scene scene = SceneManager.CreateScene("资源所有权场景" + Guid.NewGuid().ToString("N"));
            GameObject parent = new GameObject("资源场景父物体");
            SceneManager.MoveGameObjectToScene(parent, scene);
            try
            {
                Task<GameObject> load = (Task<GameObject>)scope.GetType().GetMethod("InstantiateAsync").Invoke(
                    scope, new object[] { prefabId, parent.transform });
                while (!load.IsCompleted) yield return null;
                Assert.That(load.IsCompletedSuccessfully, Is.True);
                GameObject instance = load.Result;
                Assert.That(instance, Is.Not.Null);
                Assert.That(instance.scene, Is.EqualTo(scene));
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline + 1));
                yield return SceneManager.UnloadSceneAsync(scene);
                Assert.That(instance == null, Is.True);
                Assert.That(instances.Contains(instance), Is.False,
                    "卸载场景后须主动回收已销毁实例，不能依赖调用方稍后释放。");
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline));
                scope.Dispose();
                scope.Dispose();
                Assert.That(instances.Contains(instance), Is.False);
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline));
            }
            finally
            {
                scope.Dispose();
                if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            }
        }

        [UnityTest]
        public IEnumerator DestroyedParentAutomaticallyReleasesInstanceInLoadedScene()
        {
            object manager = GetManager();
            const string prefabId = "ui.scene_loading.prefab";
            int baseline = ReferenceCount(manager, prefabId, typeof(GameObject));
            IDictionary instances = (IDictionary)manager.GetType().GetField(
                "_instances", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            GameObject parent = new GameObject("自动回收实例的父物体");
            GameObject instance = null;
            try
            {
                Task<GameObject> load = (Task<GameObject>)manager.GetType().GetMethod("InstantiateAsync",
                    new[] { typeof(string), typeof(Transform), typeof(bool) }).Invoke(
                    manager, new object[] { prefabId, parent.transform, false });
                while (!load.IsCompleted) yield return null;
                Assert.That(load.IsCompletedSuccessfully, Is.True);
                instance = load.Result;
                Assert.That(instance, Is.Not.Null);
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline + 1));
                Scene scene = instance.scene;
                UnityEngine.Object.Destroy(parent);
                float deadline = Time.realtimeSinceStartup + 5f;
                while (instances.Contains(instance) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(scene.isLoaded, Is.True);
                Assert.That(instance == null, Is.True);
                Assert.That(instances.Contains(instance), Is.False,
                    "同场景父物体销毁后也须回收实例资源引用。");
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline));
                Assert.That(manager.GetType().GetMethod("ReleaseInstance").Invoke(manager, new object[] { instance }),
                    Is.False, "自动回收后再次释放不能重复扣除引用。");
                Assert.That(ReferenceCount(manager, prefabId, typeof(GameObject)), Is.EqualTo(baseline));
            }
            finally
            {
                if (!ReferenceEquals(instance, null))
                    manager.GetType().GetMethod("ReleaseInstance").Invoke(manager, new object[] { instance });
                if (parent) UnityEngine.Object.Destroy(parent);
            }
        }

        private static object GetManager()
        {
            return RuntimeType("ResourceMgr").GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
        }

        private static IDisposable CreateScope(object manager)
        {
            return (IDisposable)Activator.CreateInstance(RuntimeType("ResourceScope"), manager);
        }

        private static Task<Sprite> LoadSprite(IDisposable scope)
        {
            return (Task<Sprite>)scope.GetType().GetMethod("LoadAsync").MakeGenericMethod(typeof(Sprite)).Invoke(scope, new object[] { SpriteId });
        }

        private static int ReferenceCount(object manager, string id)
        {
            return ReferenceCount(manager, id, typeof(Sprite));
        }

        private static int ReferenceCount(object manager, string id, Type resourceType)
        {
            IDictionary records = (IDictionary)manager.GetType().GetField("_resources", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            foreach (DictionaryEntry pair in records)
            {
                if ((string)pair.Key.GetType().GetProperty("ResourceId").GetValue(pair.Key) == id &&
                    (Type)pair.Key.GetType().GetProperty("ResourceType").GetValue(pair.Key) == resourceType)
                {
                    return (int)pair.Value.GetType().GetField("ReferenceCount").GetValue(pair.Value);
                }
            }
            return 0;
        }

        private static Type RuntimeType(string name)
        {
            Type type = Type.GetType(name + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, name);
            return type;
        }
    }
}
