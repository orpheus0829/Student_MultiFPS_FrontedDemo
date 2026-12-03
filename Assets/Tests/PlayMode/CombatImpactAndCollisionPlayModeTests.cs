using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.SceneManagement;

namespace GunDemo.Tests
{
    public sealed class CombatImpactAndCollisionPlayModeTests
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly List<object> _infos = new List<object>();
        private Behaviour _manager;
        private bool _managerEnabled;
        private object _config;
        private object _state;
        private ScriptableObject _mode;
        private Scene _testScene;

        [SetUp]
        public void SetUp()
        {
            _testScene = SceneManager.CreateScene("ImpactCollisionTest_" + Guid.NewGuid().ToString("N"));
            _manager = (Behaviour)RuntimeType("MatchManager").GetProperty("Instance").GetValue(null);
            _managerEnabled = _manager.enabled;
            _manager.enabled = false;
            _config = Field(_manager, "_config");
            _state = Field(_manager, "_state");
            _mode = ScriptableObject.CreateInstance(RuntimeType("ModeDefinitionSO"));
            SetField(_mode, "_kind", Enum.Parse(RuntimeType("ModeKind"), "TeamDeathmatch"));
            SetField(_manager, "_config", Activator.CreateInstance(RuntimeType("MatchConfig"),
                new object[] { _mode, null, null }));
            SetField(_manager, "_state", Enum.Parse(RuntimeType("MatchState"), "InRound"));
        }

        [TearDown]
        public void TearDown()
        {
            IDictionary participants = (IDictionary)Field(_manager, "_participantsByInfo");
            foreach (object info in _infos) participants.Remove(info);
            _infos.Clear();
            foreach (GameObject item in _objects)
            {
                if (item) UnityEngine.Object.DestroyImmediate(item);
            }
            _objects.Clear();
            SetField(_manager, "_config", _config);
            SetField(_manager, "_state", _state);
            _manager.enabled = _managerEnabled;
            if (_mode) UnityEngine.Object.DestroyImmediate(_mode);
            SceneManager.UnloadSceneAsync(_testScene);
        }

        [Test]
        public void TeammatesPassThroughWhileEnemiesAndWorldStillBlock()
        {
            GameObject player = CreateActor(0, new Vector3(1300f, 1300f, 1300f));
            GameObject teammate = CreateActor(0, player.transform.position + Vector3.right);
            GameObject enemy = CreateActor(1, player.transform.position + Vector3.right * 3f);
            GameObject unknown = CreateActor(-1, player.transform.position + Vector3.back * 3f);
            RefreshAll();
            CharacterController first = player.GetComponent<CharacterController>();
            CharacterController friend = teammate.GetComponent<CharacterController>();
            CharacterController hostile = enemy.GetComponent<CharacterController>();
            Assert.That(Physics.GetIgnoreCollision(first, friend), Is.True);
            Assert.That(Physics.GetIgnoreCollision(first, hostile), Is.False);
            Assert.That(Physics.GetIgnoreCollision(friend, hostile), Is.False);
            Assert.That(Physics.GetIgnoreCollision(first, unknown.GetComponent<CharacterController>()), Is.False);

            Vector3 origin = player.transform.position;
            Physics.SyncTransforms();
            for (int i = 0; i < 40; i++) first.Move(Vector3.right * 0.1f);
            Assert.That(player.transform.position.x - origin.x, Is.InRange(1.5f, 2.6f),
                "应穿过队友并被敌人挡住");

            hostile.enabled = false;
            GameObject wall = NewObject("CollisionTestWall");
            wall.transform.position = origin + Vector3.right * 4f;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(0.2f, 4f, 4f);
            Physics.SyncTransforms();
            for (int i = 0; i < 30; i++) first.Move(Vector3.right * 0.1f);
            Assert.That(player.transform.position.x - origin.x, Is.InRange(3f, 3.9f),
                "忽略队友不能影响地图碰撞");

            Collider head = teammate.transform.Find("Head").GetComponent<Collider>();
            Physics.SyncTransforms();
            Assert.That(head.Raycast(new Ray(head.bounds.center - Vector3.forward,
                Vector3.forward), out RaycastHit _, 2f), Is.True,
                "队友头部命中体积仍须可被射线命中");
        }

        [Test]
        public void CollisionRelationsRestoreAfterTeamModeAndControllerChanges()
        {
            GameObject first = CreateActor(0, Vector3.one * 1500f);
            GameObject second = CreateActor(0, first.transform.position + Vector3.right);
            CharacterController firstController = first.GetComponent<CharacterController>();
            CharacterController secondController = second.GetComponent<CharacterController>();
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            secondController.enabled = false;
            secondController.enabled = true;
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);

            BindTeam(second, 1);
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False);
            BindTeam(second, 0);
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            SetField(_mode, "_kind", Enum.Parse(RuntimeType("ModeKind"), "Solo"));
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False,
                "个人战不能因默认队号相同而互相穿过");
            SetField(_mode, "_kind", Enum.Parse(RuntimeType("ModeKind"), "Bomb"));
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            Behaviour collision = (Behaviour)first.GetComponent(RuntimeType("PlayerCollisionCtrl"));
            collision.enabled = false;
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False);
            collision.enabled = true;
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.True);
            SetField(_manager, "_state", Enum.Parse(RuntimeType("MatchState"), "Idle"));
            RefreshAll();
            Assert.That(Physics.GetIgnoreCollision(firstController, secondController), Is.False);
        }

        [UnityTest]
        public IEnumerator ProjectileBloodMistUsesAppliedDamageAndReplaysAtSameSize()
        {
            GameObject shooter = CreateActor(0, Vector3.one * 1700f);
            GameObject victim = CreateActor(1, shooter.transform.position + Vector3.forward * 3f);
            Component impact = shooter.AddComponent(RuntimeType("BulletImpactCtrl"));
            Task load = (Task)Field(impact, "_loadTask");
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!load.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(load.IsCompletedSuccessfully, Is.True);
            GameObject projectileObject = NewObject("BloodMistProjectileTest");
            Component projectile = projectileObject.AddComponent(RuntimeType("WeaponProjectileCtrl"));
            ScriptableObject weapon = ScriptableObject.CreateInstance(RuntimeType("WeaponDefinitionSO"));
            object recorder = null;
            try
            {
                projectile.GetType().GetMethod("Initialize").Invoke(projectile, new object[] {
                    weapon, shooter.GetComponent(RuntimeType("PlayerInfo")), shooter.transform,
                    impact, (LayerMask)0, Vector3.forward });
                Component targetHealth = victim.GetComponent(RuntimeType("CharacterHealth"));
                Component head = victim.transform.Find("Head").GetComponent<Collider>();
                Vector3 hitPoint = head.transform.position - Vector3.forward * 0.13f;
                MethodInfo resolve = projectile.GetType().GetMethod("ResolveCharacterHit", PrivateInstance);
                resolve.Invoke(projectile, new object[] { head, hitPoint });
                Assert.That((float)targetHealth.GetType().GetProperty("CurrentHealth").GetValue(targetHealth), Is.LessThan(100f));
                deadline = Time.realtimeSinceStartup + 2f;
                BloodMistInstance(impact, out Component mist);
                while (!mist && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    BloodMistInstance(impact, out mist);
                }
                Assert.That(mist, Is.Not.Null);
                Assert.That(mist.transform.localScale, Is.EqualTo(BloodMistPrefab(impact).transform.localScale));
                Assert.That(Vector3.Distance(mist.transform.position, hitPoint), Is.LessThan(0.001f));
                ParticleSystem particle = mist.GetComponentInChildren<ParticleSystem>();
                Assert.That(particle.main.startColor.color.r, Is.GreaterThan(particle.main.startColor.color.g * 10f));
                Assert.That(particle.main.loop, Is.False);
                particle.Simulate(0.07f, true, true, true);
                Assert.That(particle.particleCount, Is.GreaterThan(0));
                Assert.That(particle.GetComponent<ParticleSystemRenderer>().sharedMaterial.shader.isSupported, Is.True);
                particle.Play(true);

                deadline = Time.realtimeSinceStartup + 2f;
                while (mist && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    BloodMistInstance(impact, out mist);
                }
                Assert.That(mist, Is.Null, "血雾结束后须释放实例");
                BindTeam(victim, 0);
                resolve.Invoke(projectile, new object[] { head, hitPoint });
                yield return null;
                BloodMistInstance(impact, out mist);
                Assert.That(mist, Is.Null, "屏蔽的队友伤害不能生成血雾");
                BindTeam(victim, 1);
                Component protection = victim.AddComponent(RuntimeType("PlayerSpawnProtectionCtrl"));
                SetField(protection, "_isProtected", true);
                SetField(protection, "_expiresAt", float.PositiveInfinity);
                resolve.Invoke(projectile, new object[] { head, hitPoint });
                yield return null;
                BloodMistInstance(impact, out mist);
                Assert.That(mist, Is.Null, "出生保护不能生成血雾");
                protection.GetType().GetMethod("Revoke").Invoke(protection, null);

                object request = Activator.CreateInstance(RuntimeType("DamageRequest"),
                    new object[] { targetHealth, 1f });
                SetProperty(request, "SourceWeaponCategory", Enum.Parse(RuntimeType("WeaponCategory"), "Pistol"));
                SetProperty(request, "HitPoint", hitPoint);
                SetProperty(request, "HitDirection", Vector3.forward);
                object result = RuntimeType("CombatDamage").GetMethod("Apply",
                    new[] { RuntimeType("DamageRequest") }).Invoke(null, new[] { request });
                object highlightConfig = Activator.CreateInstance(RuntimeType("MatchHighlightConfig"), new object[] { null });
                recorder = Activator.CreateInstance(RuntimeType("MatchReplayRecorder"), new[] { highlightConfig });
                recorder.GetType().GetMethod("RecordDamage").Invoke(recorder, new[] { (object)1d, result, _manager });
                IList events = (IList)Field(recorder, "_eventBuffer");
                Assert.That(events.Count, Is.EqualTo(1));
                Assert.That((bool)events[0].GetType().GetField("HasHitPoint").GetValue(events[0]), Is.True);
                deadline = Time.realtimeSinceStartup + 2f;
                BloodMistInstance(impact, out mist);
                while (!mist && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    BloodMistInstance(impact, out mist);
                }
                Assert.That(mist, Is.Not.Null);
                GameObject replay = UnityEngine.Object.Instantiate(mist.gameObject);
                _objects.Add(replay);
                Component replayVisual = replay.GetComponent(RuntimeType("BloodMistVisual"));
                replayVisual.GetType().GetMethod("Play").Invoke(replayVisual, new object[] { hitPoint });
                Assert.That(replay.transform.localScale, Is.EqualTo(mist.transform.localScale));
                Assert.That(replay.GetComponentInChildren<ParticleSystem>().randomSeed,
                    Is.EqualTo(mist.GetComponentInChildren<ParticleSystem>().randomSeed));
                ((Behaviour)impact).enabled = false;
                Assert.That((int)Field(impact, "_bloodMists").GetType().GetProperty("Count").GetValue(Field(impact, "_bloodMists")), Is.Zero);
            }
            finally
            {
                if (recorder != null) recorder.GetType().GetMethod("Reset").Invoke(recorder, null);
                UnityEngine.Object.DestroyImmediate(weapon);
            }
        }

        [UnityTest]
        public IEnumerator GenericDamageUsesKnownPositionOnceAndIgnoresObjectScale()
        {
            GameObject host = NewObject("ImpactPresenter");
            Component impact = host.AddComponent(RuntimeType("BulletImpactCtrl"));
            GameObject secondHost = NewObject("SecondImpactPresenter");
            Component secondImpact = secondHost.AddComponent(RuntimeType("BulletImpactCtrl"));
            Task load = (Task)Field(impact, "_loadTask");
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!load.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(load.IsCompletedSuccessfully, Is.True);
            GameObject target = NewObject("GenericDamageable");
            target.transform.localScale = Vector3.one * 30f;
            Component health = target.AddComponent(RuntimeType("CharacterHealth"));
            MethodInfo apply = RuntimeType("CombatDamage").GetMethod("Apply", new[] { RuntimeType("DamageRequest") });
            object request = Activator.CreateInstance(RuntimeType("DamageRequest"), new object[] { health, 1f });
            object result = apply.Invoke(null, new[] { request });
            Assert.That((bool)result.GetType().GetProperty("HasHitPoint").GetValue(result), Is.False);
            BloodMistInstance(impact, out Component mist);
            Assert.That(mist, Is.Null);
            SetProperty(request, "HitPoint", Vector3.zero);
            object copied = Activator.CreateInstance(RuntimeType("DamageRequest"), new[] { request });
            Assert.That((bool)copied.GetType().GetProperty("HasHitPoint").GetValue(copied), Is.True);
            apply.Invoke(null, new[] { copied });
            deadline = Time.realtimeSinceStartup + 2f;
            BloodMistInstance(impact, out mist);
            while (!mist && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
                BloodMistInstance(impact, out mist);
            }
            Assert.That(mist, Is.Not.Null, "没有武器来源和头部的受伤物体也应生成血雾");
            Assert.That(mist.transform.position, Is.EqualTo(Vector3.zero), "世界原点是有效命中位置");
            Assert.That(mist.transform.localScale, Is.EqualTo(BloodMistPrefab(impact).transform.localScale));
            BloodMistInstance(secondImpact, out Component duplicate);
            Assert.That(duplicate, Is.Null, "多个玩家不能重复响应同一伤害生成血雾");
        }

        private GameObject CreateActor(int team, Vector3 position)
        {
            GameObject actor = NewObject("CollisionActor");
            actor.transform.position = position;
            actor.AddComponent(RuntimeType("PlayerInfo"));
            actor.AddComponent(RuntimeType("CharacterHealth"));
            CharacterController controller = actor.AddComponent<CharacterController>();
            controller.radius = 0.3f;
            controller.height = 1.8f;
            GameObject head = new GameObject("Head");
            head.transform.SetParent(actor.transform, false);
            head.transform.localPosition = Vector3.up * 0.7f;
            SphereCollider collider = head.AddComponent<SphereCollider>();
            collider.radius = 0.13f;
            collider.isTrigger = true;
            Component hitbox = head.AddComponent(RuntimeType("BodyHitbox"));
            SetField(hitbox, "_bodyPart", Enum.Parse(RuntimeType("BodyPart"), "Head"));
            actor.AddComponent(RuntimeType("PlayerCollisionCtrl"));
            if (team >= 0) BindTeam(actor, team);
            return actor;
        }

        private void BindTeam(GameObject actor, int team)
        {
            Component info = actor.GetComponent(RuntimeType("PlayerInfo"));
            object slot = Activator.CreateInstance(RuntimeType("MatchSlotConfig"));
            SetField(slot, "_team", team);
            SetField(slot, "_isAI", true);
            object participant = Activator.CreateInstance(RuntimeType("MatchParticipant"),
                PrivateInstance, null, new[] { slot }, null);
            participant.GetType().GetMethod("Bind", PrivateInstance).Invoke(participant,
                new object[] { info, actor.GetComponent(RuntimeType("CharacterHealth")) });
            ((IDictionary)Field(_manager, "_participantsByInfo"))[info] = participant;
            if (!_infos.Contains(info)) _infos.Add(info);
        }

        private void RefreshAll()
        {
            foreach (GameObject actor in _objects)
            {
                Component collision = actor.GetComponent(RuntimeType("PlayerCollisionCtrl"));
                if (collision) collision.GetType().GetMethod("RefreshCollisions").Invoke(collision, null);
            }
        }

        private GameObject NewObject(string name)
        {
            GameObject instance = new GameObject(name);
            SceneManager.MoveGameObjectToScene(instance, _testScene);
            _objects.Add(instance);
            return instance;
        }

        private static void BloodMistInstance(Component impact, out Component instance)
        {
            instance = null;
            foreach (object item in (IEnumerable)Field(impact, "_bloodMists"))
            {
                if (item is Component component && component) instance = component;
            }
        }

        private static Type RuntimeType(string name)
        {
            return Type.GetType(name + ", Assembly-CSharp", true);
        }

        private static GameObject BloodMistPrefab(Component impact)
        {
            object resources = Field(impact, "_resourceMgr");
            MethodInfo getLoaded = resources.GetType().GetMethod("TryGetLoaded").MakeGenericMethod(typeof(GameObject));
            object[] arguments = { "effect.impact.blood_mist", null };
            Assert.That((bool)getLoaded.Invoke(resources, arguments), Is.True);
            return (GameObject)arguments[1];
        }

        private static object Field(object instance, string name)
        {
            return instance.GetType().GetField(name, PrivateInstance).GetValue(instance);
        }

        private static void SetField(object instance, string name, object value)
        {
            instance.GetType().GetField(name, PrivateInstance).SetValue(instance, value);
        }

        private static void SetProperty(object instance, string name, object value)
        {
            instance.GetType().GetProperty(name).SetValue(instance, value);
        }
    }
}
