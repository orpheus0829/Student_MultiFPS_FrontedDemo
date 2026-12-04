using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class MatchReplayWorldIdentityTests
    {
        private Scene _source;
        private Scene _replay;
        private object _context;

        [SetUp]
        public void SetUp()
        {
            _source = EditorSceneManager.NewPreviewScene();
            _replay = EditorSceneManager.NewPreviewScene();
            _context = Activator.CreateInstance(RuntimeType("GameplaySimulationContext"), _replay, true, 456u);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_replay);
            EditorSceneManager.ClosePreviewScene(_source);
        }

        [Test]
        public void ReplayResolution_UsesLongestExplicitAncestorWithoutGuessingWorldRoots()
        {
            GameObject root = CreateObject("ExplicitRoot", _replay);
            GameObject child = CreateObject("Child", _replay, root.transform);
            Register("world/3", root);
            Assert.That(Resolve("world/33/0"), Is.Null);
            Assert.That(Resolve("world/30/0"), Is.Null);

            Register("world/33", root);
            Assert.That(Resolve("world/33/0|Transform"), Is.SameAs(child));

            CreateObject("Sibling", _replay, root.transform);
            GameObject fallbackBranch = CreateObject("FallbackBranch", _replay, root.transform);
            CreateObject("FallbackZero", _replay, fallbackBranch.transform);
            CreateObject("FallbackOne", _replay, fallbackBranch.transform);
            GameObject detached = CreateObject("DetachedRecordedBranch", _replay);
            GameObject leaf = CreateObject("Leaf", _replay, detached.transform);
            Register("world/33/2", detached);
            Assert.That(Resolve("world/33/2/0"), Is.SameAs(leaf));
            Assert.That(Resolve("world/33/2/1"), Is.Null);
            Assert.That(Resolve("world/33/2/invalid"), Is.Null);
            Assert.That(Resolve("world/33/2/-1"), Is.Null);
            Assert.That(Resolve("world/330/0"), Is.Null);
        }

        [Test]
        public void WorldPaths_EscapeNamesAndIgnoreExcludedDuplicateRootsAndChildren()
        {
            const string rootName = "世界/区:100%";
            const string childName = "门/:雪";
            GameObject firstRoot = CreateObject(rootName, _source);
            GameObject secondRoot = CreateObject(rootName, _source);
            GameObject firstChild = CreateObject(childName, _source, secondRoot.transform);
            GameObject secondChild = CreateObject(childName, _source, secondRoot.transform);
            string rootPath = PathOf(secondRoot);
            string childPath = PathOf(secondChild);
            Assert.That(rootPath, Is.Not.EqualTo(PathOf(firstRoot)));
            Assert.That(childPath, Is.Not.EqualTo(PathOf(firstChild)));
            Assert.That(rootPath, Does.Contain("%2F").And.Contain("%3A").And.Contain("%25"));
            Assert.That(rootPath.Split('/').Length, Is.EqualTo(1));
            Assert.That(childPath.Split('/').Length, Is.EqualTo(2));

            GameObject actor = CreateObject(rootName, _source);
            actor.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            actor.transform.SetSiblingIndex(0);
            GameObject bomb = CreateObject(rootName, _source);
            bomb.AddComponent<SphereCollider>();
            bomb.AddComponent<Rigidbody>();
            bomb.AddComponent(RuntimeType("BombEntity"));
            bomb.transform.SetSiblingIndex(0);
            GameObject excludedChild = CreateObject(childName, _source, secondRoot.transform);
            excludedChild.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            excludedChild.transform.SetSiblingIndex(0);
            Assert.That(PathOf(secondRoot), Is.EqualTo(rootPath));
            Assert.That(PathOf(secondChild), Is.EqualTo(childPath));
            Assert.That(PathOf(actor), Is.Empty);
            Assert.That(PathOf(bomb), Is.Empty);
            Assert.That(PathOf(excludedChild), Is.Empty);
        }

        [Test]
        public void CloneWorld_RestoresRecordedIdsAfterRootAndChildIndicesChange()
        {
            const string rootName = "World/Root:0";
            GameObject firstRoot = CreateObject(rootName, _source);
            GameObject secondRoot = CreateObject(rootName, _source);
            GameObject firstChild = CreateObject("Door/:0", _source, secondRoot.transform);
            GameObject secondChild = CreateObject("Door/:0", _source, secondRoot.transform);
            int recordedIndex = secondRoot.transform.GetSiblingIndex();
            string rootId = "world/" + recordedIndex;
            object bootstrap = Activator.CreateInstance(RuntimeType("MatchReplayBootstrap"));
            AddWorldState(bootstrap, firstRoot, "world/" + firstRoot.transform.GetSiblingIndex());
            AddWorldState(bootstrap, secondRoot, rootId);
            AddWorldState(bootstrap, firstChild, rootId + "/0");
            AddWorldState(bootstrap, secondChild, rootId + "/1");

            GameObject actor = CreateObject(rootName, _source);
            actor.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            actor.transform.SetSiblingIndex(0);
            GameObject excludedChild = CreateObject("Door/:0", _source, secondRoot.transform);
            excludedChild.AddComponent(RuntimeType("PlayerControlAuthorityCtrl"));
            excludedChild.transform.SetSiblingIndex(0);
            CreateObject("UnrecordedRoot", _source);
            CreateObject("UnrecordedChild", _source, secondRoot.transform);
            Assert.That(secondRoot.transform.GetSiblingIndex(), Is.Not.EqualTo(recordedIndex));

            GameObject staging = CreateObject("ReplayStaging", _replay);
            staging.SetActive(false);
            Type runnerType = RuntimeType("MatchInputReplayRunner");
            object runner = Activator.CreateInstance(runnerType);
            const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
            runnerType.GetField("_sourceScene", fields).SetValue(runner, _source);
            runnerType.GetField("_scene", fields).SetValue(runner, _replay);
            runnerType.GetField("_simulation", fields).SetValue(runner, _context);
            runnerType.GetField("_stagingRoot", fields).SetValue(runner, staging);
            runnerType.GetMethod("CloneWorld", fields).Invoke(runner, new[] { bootstrap });

            GameObject clone = Resolve(rootId);
            GameObject childClone = Resolve(rootId + "/1");
            Assert.That(clone, Is.Not.Null.And.Not.SameAs(secondRoot));
            Assert.That(childClone, Is.Not.Null.And.Not.SameAs(secondChild));
            Assert.That(clone.scene, Is.EqualTo(_replay));
            Assert.That(childClone.transform.parent, Is.SameAs(clone.transform));
            Assert.That(childClone.transform.GetSiblingIndex(), Is.EqualTo(1));
            Assert.That(clone.transform.childCount, Is.EqualTo(2));
            Assert.That(_replay.GetRootGameObjects().Length, Is.EqualTo(3));
        }

        private static GameObject CreateObject(string name, Scene scene, Transform parent = null)
        {
            GameObject instance = new GameObject(name);
            SceneManager.MoveGameObjectToScene(instance, scene);
            if (parent)
            {
                instance.transform.SetParent(parent, false);
            }
            return instance;
        }

        private static string PathOf(GameObject instance)
        {
            return (string)RuntimeType("MatchReplayWorldPath").GetMethod("Create")
                .Invoke(null, new object[] { instance.transform });
        }

        private static void AddWorldState(object bootstrap, GameObject instance, string objectId)
        {
            object state = Activator.CreateInstance(RuntimeType("MatchReplayWorldBootstrap"));
            state.GetType().GetField("ObjectId").SetValue(state, objectId);
            state.GetType().GetField("SourcePath").SetValue(state, PathOf(instance));
            ((IList)bootstrap.GetType().GetField("WorldObjects").GetValue(bootstrap)).Add(state);
        }

        private void Register(string id, GameObject instance)
        {
            _context.GetType().GetMethod("RegisterObject").Invoke(_context, new object[] { id, instance });
        }

        private GameObject Resolve(string id)
        {
            return (GameObject)_context.GetType().GetMethod("ResolveObject")
                .Invoke(_context, new object[] { id });
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }
    }
}
