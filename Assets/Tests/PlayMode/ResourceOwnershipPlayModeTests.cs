using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GunDemo.Tests
{
    public sealed class ResourceOwnershipPlayModeTests
    {
        private const string SpriteId = "weapon.ak.silhouette";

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
            IDictionary records = (IDictionary)manager.GetType().GetField("_resources", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
            foreach (DictionaryEntry pair in records)
            {
                if ((string)pair.Key.GetType().GetProperty("ResourceId").GetValue(pair.Key) == id &&
                    (Type)pair.Key.GetType().GetProperty("ResourceType").GetValue(pair.Key) == typeof(Sprite))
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
