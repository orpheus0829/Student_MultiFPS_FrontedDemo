using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class MatchHighlightTests
    {
        [TestCase("Assets/SO/Modes/Solo.asset")]
        [TestCase("Assets/SO/Modes/TeamDeathmatch.asset")]
        [TestCase("Assets/SO/Modes/Bomb.asset")]
        public void BuiltInMode_ContainsHighlightConfiguration(string assetPath)
        {
            UnityEngine.Object mode = AssetDatabase.LoadMainAssetAtPath(assetPath);
            Assert.That(mode, Is.Not.Null);

            SerializedProperty items = new SerializedObject(mode).FindProperty("_items");
            Assert.That(FindItem(items, "highlight.enabled"), Is.Not.Null);
            Assert.That(FindItem(items, "highlight.sampleRate"), Is.Not.Null);
            Assert.That(FindItem(items, "highlight.score.pistol"), Is.Not.Null);
            Assert.That(FindItem(items, "highlight.multiplier.doubleKill"), Is.Not.Null);
        }

        [Test]
        public void Tracker_UsesComboMultiplier()
        {
            object tracker = CreateTracker();
            object killer = CreateParticipant(0, "测试玩家");
            object victim = CreateParticipant(1, "目标");

            Assert.That(RecordKill(tracker, killer, victim, 1d), Is.True);
            Assert.That(RecordKill(tracker, killer, victim, 2d), Is.True);

            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<float>(peak, "Score"), Is.EqualTo(362.5f).Within(0.01f));
            Assert.That(GetProperty<int>(peak, "ComboCount"), Is.EqualTo(2));
            Assert.That(GetProperty<double>(peak, "PeakTime"), Is.EqualTo(2d));
        }

        [Test]
        public void PossessionRegistry_KeepsStatOwnerSeparateFromActor()
        {
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object registry = Activator.CreateInstance(
                GetRuntimeType("MatchPossessionRegistry"));
            MethodInfo acquire = registry.GetType().GetMethod("TryAcquire");
            MethodInfo getOwner = registry.GetType().GetMethod("GetStatOwner");
            MethodInfo release = registry.GetType().GetMethod("ReleaseByActor");

            Assert.That((bool)acquire.Invoke(registry, new[] { owner, actor }), Is.True);
            Assert.That(getOwner.Invoke(registry, new[] { actor }), Is.SameAs(owner));
            Assert.That((bool)acquire.Invoke(registry, new[] { owner, actor }), Is.False);
            release.Invoke(registry, new[] { actor });
            Assert.That(getOwner.Invoke(registry, new[] { actor }), Is.SameAs(actor));
        }

        [Test]
        public void PossessedKill_AttributesPeakToOwnerAndReplayToActor()
        {
            object tracker = CreateTracker();
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object victim = CreateParticipant(2, "目标");

            Assert.That(RecordKill(tracker, owner, victim, 1d, actor), Is.True);
            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ParticipantSlot"), Is.EqualTo(0));
            Assert.That(GetProperty<int>(peak, "ActorSlot"), Is.EqualTo(1));
            Assert.That(GetProperty<string>(peak, "PlayerName"), Is.EqualTo("本地玩家"));
        }

        [Test]
        public void PossessedReplay_UsesActorFramesAndOwnersFinalKda()
        {
            object tracker = CreateTracker();
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object victim = CreateParticipant(2, "目标");
            RecordKill(tracker, owner, victim, 1d, actor);
            owner.GetType().GetMethod("AddKill",
                BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(owner, new object[] { 100 });
            object config = Activator.CreateInstance(
                GetRuntimeType("MatchHighlightConfig"), new object[] { null });
            object recorder = Activator.CreateInstance(
                GetRuntimeType("MatchReplayRecorder"), new[] { config });
            try
            {
                recorder.GetType().GetMethod("SelectPeak").Invoke(
                    recorder, new[] { GetProperty(tracker, "BestPeak") });
                System.Collections.IList frames = (System.Collections.IList)recorder
                    .GetType().GetField("_candidateFrames",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(recorder);
                Type frameType = GetRuntimeType("MatchReplayFrame");
                object first = Activator.CreateInstance(frameType);
                object second = Activator.CreateInstance(frameType);
                frameType.GetField("Time").SetValue(first, 0d);
                frameType.GetField("Time").SetValue(second, 2d);
                frames.Add(first);
                frames.Add(second);
                Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(
                    GetRuntimeType("MatchParticipant"));
                System.Collections.IList roster = (System.Collections.IList)
                    Activator.CreateInstance(listType);
                roster.Add(owner);
                roster.Add(actor);
                object clip = recorder.GetType().GetMethod("BuildClip").Invoke(
                    recorder, new object[] { null, roster });

                Assert.That(clip.GetType().GetField("HighlightSlot").GetValue(clip),
                    Is.EqualTo(1));
                Assert.That(clip.GetType().GetField("HighlightOwnerSlot").GetValue(clip),
                    Is.EqualTo(0));
                Assert.That(clip.GetType().GetField("FinalKills").GetValue(clip),
                    Is.EqualTo(1));
                Assert.That(GetProperty<bool>(clip, "IsValid"), Is.True);
            }
            finally
            {
                recorder.GetType().GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void AssistLedger_KeepsOwnerAfterPossessionEnds()
        {
            object tracker = Activator.CreateInstance(GetRuntimeType("AssistTracker"));
            object registry = Activator.CreateInstance(
                GetRuntimeType("MatchPossessionRegistry"));
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            object victim = CreateParticipant(2, "目标");
            object killer = CreateParticipant(3, "队友");
            registry.GetType().GetMethod("TryAcquire").Invoke(
                registry, new[] { owner, actor });
            object statOwner = registry.GetType().GetMethod("GetStatOwner").Invoke(
                registry, new[] { actor });
            tracker.GetType().GetMethod("RecordDamage").Invoke(
                tracker, new[] { statOwner, victim, (object)30f, (object)100f });
            registry.GetType().GetMethod("ReleaseByActor").Invoke(
                registry, new[] { actor });
            object assists = tracker.GetType().GetMethod("ResolveAssists").Invoke(
                tracker, new[] { killer, victim });
            Assert.That(((System.Collections.IList)assists)[0], Is.SameAs(owner));
        }

        [Test]
        public void PossessedBodyDeath_SeparatesDeathCountFromPhysicalAliveState()
        {
            object owner = CreateParticipant(0, "本地玩家");
            object actor = CreateParticipant(1, "被附身 AI", true);
            FieldInfo alive = owner.GetType().GetField("_isAlive",
                BindingFlags.Instance | BindingFlags.NonPublic);
            alive.SetValue(owner, true);
            alive.SetValue(actor, true);

            actor.GetType().GetMethod("MarkDead",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(actor, null);
            owner.GetType().GetMethod("AddDeath",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, null);

            Assert.That(GetProperty<int>(owner, "Deaths"), Is.EqualTo(1));
            Assert.That(GetProperty<bool>(owner, "IsAlive"), Is.True);
            Assert.That(GetProperty<int>(actor, "Deaths"), Is.Zero);
            Assert.That(GetProperty<bool>(actor, "IsAlive"), Is.False);
        }

        [Test]
        public void Tracker_KeepsEarlierPeakWhenLaterScoreIsEqual()
        {
            object tracker = CreateTracker();
            object firstKiller = CreateParticipant(0, "先达到峰值");
            object secondKiller = CreateParticipant(2, "后达到峰值");
            object victim = CreateParticipant(1, "目标");

            RecordKill(tracker, firstKiller, victim, 1d);
            RecordKill(tracker, secondKiller, victim, 2d);

            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ParticipantSlot"), Is.EqualTo(0));
            Assert.That(GetProperty<double>(peak, "PeakTime"), Is.EqualTo(1d));
        }

        [Test]
        public void Tracker_DisabledModeDoesNotProducePeak()
        {
            UnityEngine.Object mode = AssetDatabase.LoadMainAssetAtPath(
                "Assets/SO/Modes/Solo.asset");
            Type registryType = GetRuntimeType("ModeConfigRegistry");
            object registry = Activator.CreateInstance(
                registryType,
                new object[] { mode });
            registryType.GetMethod("Set", new[] { typeof(string), typeof(bool) })
                .Invoke(registry, new object[] { "highlight.enabled", false });
            Type configType = GetRuntimeType("MatchHighlightConfig");
            object config = Activator.CreateInstance(
                configType,
                new[] { registry });
            object tracker = Activator.CreateInstance(
                GetRuntimeType("MatchHighlightTracker"),
                new[] { config });

            bool recorded = RecordKill(
                tracker,
                CreateParticipant(0, "测试玩家"),
                CreateParticipant(1, "目标"),
                1d);

            Assert.That(recorded, Is.False);
            Assert.That(GetProperty(tracker, "BestPeak"), Is.Null);
        }

        [Test]
        public void Tracker_HoldsThenDecaysByConfiguredHalfLife()
        {
            object tracker = CreateTracker();
            object killer = CreateParticipant(0, "测试玩家");
            object victim = CreateParticipant(1, "目标");
            RecordKill(tracker, killer, victim, 0d);

            float held = GetCurrentScore(tracker, killer, 2d);
            float halved = GetCurrentScore(tracker, killer, 5d);

            Assert.That(held, Is.EqualTo(145f).Within(0.01f));
            Assert.That(halved, Is.EqualTo(72.5f).Within(0.01f));
        }

        [Test]
        public void Tracker_ResetsComboOutsideWindow()
        {
            object tracker = CreateTracker();
            object killer = CreateParticipant(0, "测试玩家");
            object victim = CreateParticipant(1, "目标");
            RecordKill(tracker, killer, victim, 0d);
            RecordKill(tracker, killer, victim, 6d);

            object peak = GetProperty(tracker, "BestPeak");
            Assert.That(GetProperty<int>(peak, "ComboCount"), Is.EqualTo(1));
        }

        [Test]
        public void ReplayConfig_UsesFixedTwelveSecondWindow()
        {
            Type configType = GetRuntimeType("MatchHighlightConfig");
            object config = Activator.CreateInstance(configType, new object[] { null });

            Assert.That(GetProperty<float>(config, "PreRollDuration"), Is.EqualTo(6f));
            Assert.That(GetProperty<float>(config, "PostRollDuration"), Is.EqualTo(6f));
            Assert.That(GetProperty<float>(config, "MaximumClipDuration"), Is.EqualTo(12f));
        }

        [Test]
        public void ReplaySchema_ContainsTimedSubtitleEvents()
        {
            Type clipType = GetRuntimeType("MatchReplayClip");
            Assert.That((int)clipType.GetField("CurrentVersion").GetRawConstantValue(),
                Is.EqualTo(14));
            Assert.That(GetRuntimeType("MatchReplayFrame").GetField("Bomb"), Is.Not.Null);
            Assert.That(GetRuntimeType("MatchReplayBombFrame").GetField("CarrierSlot"), Is.Not.Null);
            Assert.That(GetRuntimeType("MatchReplayBombFrame").GetField("DefuserSlot"), Is.Not.Null);
            Assert.That(GetRuntimeType("MatchReplayActorFrame").GetField("IsBombPlanting"), Is.Not.Null);

            Assert.That(clipType.GetField("HighlightOwnerSlot"), Is.Not.Null);
            Assert.That(clipType.GetField("FinalKills"), Is.Not.Null);
            Assert.That(clipType.GetField("FinalDeaths"), Is.Not.Null);
            Assert.That(clipType.GetField("FinalAssists"), Is.Not.Null);

            Type eventType = GetRuntimeType("MatchReplayEvent");
            Assert.That(eventType.GetField("HasHitPoint"), Is.Not.Null);
            Type eventKind = GetRuntimeType("MatchReplayEventType");
            Assert.That(Enum.IsDefined(eventKind, "Subtitle"), Is.True);
            Assert.That(Enum.IsDefined(eventKind, "Respawn"), Is.True);
            Assert.That(Enum.IsDefined(eventKind, "Projectile"), Is.True);
            Assert.That(Enum.IsDefined(eventKind, "Signal"), Is.True);
            Assert.That(GetRuntimeType("MatchReplayFrame").GetField("Signals"), Is.Not.Null);
            Assert.That(eventType.GetField("Signal"), Is.Not.Null);
            Assert.That(eventType.GetField("ProjectileSpeed"), Is.Not.Null);
            Assert.That(eventType.GetField("ProjectileTravelDistance"), Is.Not.Null);
            Assert.That(GetRuntimeType("MatchReplayActorFrame").GetField(
                "CrosshairSpreadDegrees"), Is.Not.Null);
            Assert.That(eventType.GetField("SpeakerName"), Is.Not.Null);
            Assert.That(eventType.GetField("SubtitleText"), Is.Not.Null);
            Assert.That(eventType.GetField("SubtitleDuration"), Is.Not.Null);
            Assert.That(eventType.GetField("SubtitleHearingDistance"), Is.Not.Null);
        }

        [Test]
        public void SubtitleUi_ProvidesPostGameAndReplayGates()
        {
            Type subtitleType = GetRuntimeType("CombatVoiceSubtitleUI");
            Assert.That(subtitleType.GetMethod("SetPostMatchSuppressed"), Is.Not.Null);
            Assert.That(subtitleType.GetMethod("BeginReplayOverride"), Is.Not.Null);
            Assert.That(subtitleType.GetMethod("ShowReplay"), Is.Not.Null);
            Assert.That(subtitleType.GetMethod("EndReplayOverride"), Is.Not.Null);
        }

        [Test]
        public void VictoryPoseWeaponPool_ExcludesSidearmsSmgAndMelee()
        {
            Type categoryType = GetRuntimeType("WeaponCategory");
            MethodInfo method = GetRuntimeType("MatchPostGameStage").GetMethod(
                "IsVictoryLongGun",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);

            Assert.That(InvokeCategoryFilter(method, categoryType, "AssaultRifle"), Is.True);
            Assert.That(InvokeCategoryFilter(method, categoryType, "SniperRifle"), Is.True);
            Assert.That(InvokeCategoryFilter(method, categoryType, "SubmachineGun"), Is.False);
            Assert.That(InvokeCategoryFilter(method, categoryType, "Pistol"), Is.False);
            Assert.That(InvokeCategoryFilter(method, categoryType, "Revolver"), Is.False);
            Assert.That(InvokeCategoryFilter(method, categoryType, "Melee"), Is.False);
        }

        [Test]
        public void ReplayPose_NormalTwentyHertzMovementCanInterpolate()
        {
            object current = CreateReplayActor(Vector3.zero, true);
            object next = CreateReplayActor(new Vector3(0.3f, 0f, 0f), true);

            Assert.That(CanInterpolateReplayPose(current, next, 0.05d, true), Is.True);
        }

        [Test]
        public void ReplayPose_RespawnJumpCannotInterpolate()
        {
            object current = CreateReplayActor(Vector3.zero, false);
            object next = CreateReplayActor(new Vector3(20f, 0f, 0f), true);

            Assert.That(CanInterpolateReplayPose(current, next, 0.05d, true), Is.False);
        }

        [Test]
        public void ReplayLife_OnlyDeadToAliveSameSlotIsRespawn()
        {
            Type utility = GetRuntimeType("MatchReplayLifeUtility");
            MethodInfo method = utility.GetMethod("IsRespawnTransition");
            Assert.That(method, Is.Not.Null);

            object dead = CreateReplayActor(Vector3.zero, false);
            object alive = CreateReplayActor(Vector3.zero, true);
            object otherSlot = CreateReplayActor(Vector3.zero, true);
            Type actorType = GetRuntimeType("MatchReplayActorFrame");
            actorType.GetField("Slot").SetValue(otherSlot, 1);

            Assert.That((bool)method.Invoke(null, new[] { dead, alive }), Is.True);
            Assert.That((bool)method.Invoke(null, new[] { alive, dead }), Is.False);
            Assert.That((bool)method.Invoke(null, new[] { alive, alive }), Is.False);
            Assert.That((bool)method.Invoke(null, new[] { dead, otherSlot }), Is.False);
        }

        [Test]
        public void ReplayRecorder_RecordsRoundRespawnAsTimedEvent()
        {
            Type frameType = GetRuntimeType("MatchReplayFrame");
            Type recorderType = GetRuntimeType("MatchReplayRecorder");
            object config = Activator.CreateInstance(
                GetRuntimeType("MatchHighlightConfig"), new object[] { null });
            object recorder = Activator.CreateInstance(recorderType, config);
            try
            {
                object before = Activator.CreateInstance(frameType);
                object after = Activator.CreateInstance(frameType);
                frameType.GetField("Time").SetValue(after, 9.5d);
                ((IList)frameType.GetField("Actors").GetValue(before)).Add(
                    CreateReplayActor(Vector3.zero, false));
                ((IList)frameType.GetField("Actors").GetValue(after)).Add(
                    CreateReplayActor(new Vector3(10f, 0f, 0f), true));

                MethodInfo record = recorderType.GetMethod(
                    "RecordRespawns", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(record, Is.Not.Null);
                record.Invoke(recorder, new[] { before, after });

                IList events = (IList)recorderType.GetField(
                    "_eventBuffer", BindingFlags.NonPublic | BindingFlags.Instance)
                    .GetValue(recorder);
                Assert.That(events.Count, Is.EqualTo(1));
                object replayEvent = events[0];
                Assert.That(replayEvent.GetType().GetField("Type").GetValue(replayEvent)
                    .ToString(), Is.EqualTo("Respawn"));
                Assert.That(replayEvent.GetType().GetField("Time").GetValue(replayEvent),
                    Is.EqualTo(9.5d));
                Assert.That(replayEvent.GetType().GetField("VictimSlot").GetValue(replayEvent),
                    Is.EqualTo(0));
            }
            finally
            {
                recorderType.GetMethod("Reset").Invoke(recorder, null);
            }
        }

        [Test]
        public void ReplayRecorder_RecordsEveryPelletAndItsActualFlightDistance()
        {
            Type recorderType = GetRuntimeType("MatchReplayRecorder");
            Type combatType = GetRuntimeType("WeaponCombatCtrl");
            Type projectileType = GetRuntimeType("WeaponProjectileCtrl");
            Type weaponType = GetRuntimeType("WeaponDefinitionSO");
            object config = Activator.CreateInstance(
                GetRuntimeType("MatchHighlightConfig"), new object[] { null });
            object recorder = Activator.CreateInstance(recorderType, config);
            GameObject shooter = new GameObject("ReplayPelletTestShooter");
            GameObject firstObject = new GameObject("ReplayPelletTestFirst");
            GameObject secondObject = new GameObject("ReplayPelletTestSecond");
            shooter.SetActive(false);
            firstObject.SetActive(false);
            secondObject.SetActive(false);
            UnityEngine.Object weapon = null;
            try
            {
                Component combat = shooter.AddComponent(combatType);
                Component first = firstObject.AddComponent(projectileType);
                Component second = secondObject.AddComponent(projectileType);
                weapon = ScriptableObject.CreateInstance(weaponType);
                object damage = GetProperty(weapon, "Damage");
                damage.GetType().GetField("_projectileSpeed",
                    BindingFlags.Instance | BindingFlags.NonPublic).SetValue(damage, 320f);
                damage.GetType().GetField("_maximumHitRange",
                    BindingFlags.Instance | BindingFlags.NonPublic).SetValue(damage, 220f);
                recorderType.GetField("_currentMatchTime",
                    BindingFlags.Instance | BindingFlags.NonPublic).SetValue(recorder, 2d);

                MethodInfo record = recorderType.GetMethod(
                    "RecordProjectile", BindingFlags.Instance | BindingFlags.NonPublic);
                record.Invoke(recorder, new object[]
                {
                    0, combat, weapon, first, new Ray(Vector3.zero, Vector3.forward)
                });
                record.Invoke(recorder, new object[]
                {
                    0, combat, weapon, second, new Ray(Vector3.zero, Vector3.right)
                });
                IList events = (IList)recorderType.GetField(
                    "_eventBuffer", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(recorder);
                Assert.That(events.Count, Is.EqualTo(2), "一枪多颗弹不能合并为一条弹道。");
                Assert.That(events[0].GetType().GetField("Type").GetValue(events[0]).ToString(),
                    Is.EqualTo("Projectile"));
                Assert.That(events[1].GetType().GetField("Direction").GetValue(events[1]),
                    Is.EqualTo(Vector3.right));

                firstObject.transform.position = Vector3.forward * 7f;
                projectileType.GetField("_isFlying",
                    BindingFlags.Instance | BindingFlags.NonPublic).SetValue(first, true);
                projectileType.GetMethod("NotifyFlightFinished",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(first, null);
                Assert.That((float)events[0].GetType().GetField(
                    "ProjectileTravelDistance").GetValue(events[0]),
                    Is.EqualTo(7f).Within(0.001f));
                Assert.That((float)events[1].GetType().GetField(
                    "ProjectileTravelDistance").GetValue(events[1]),
                    Is.EqualTo(220f).Within(0.001f));
            }
            finally
            {
                recorderType.GetMethod("Reset").Invoke(recorder, null);
                UnityEngine.Object.DestroyImmediate(shooter);
                UnityEngine.Object.DestroyImmediate(firstObject);
                UnityEngine.Object.DestroyImmediate(secondObject);
                if (weapon) UnityEngine.Object.DestroyImmediate(weapon);
            }
        }

        [Test]
        public void ReplayPose_VerticalTeleportCannotInterpolate()
        {
            object current = CreateReplayActor(Vector3.zero, true);
            object next = CreateReplayActor(new Vector3(0f, 5f, 0f), true);

            Assert.That(CanInterpolateReplayPose(current, next, 0.05d, true), Is.False);
        }

        private static SerializedProperty FindItem(SerializedProperty items, string key)
        {
            for (int index = 0; index < items.arraySize; index++)
            {
                SerializedProperty item = items.GetArrayElementAtIndex(index);
                if (item.FindPropertyRelative("_key").stringValue == key)
                {
                    return item;
                }
            }
            return null;
        }

        private static bool InvokeCategoryFilter(
            MethodInfo method,
            Type categoryType,
            string value)
        {
            return (bool)method.Invoke(null, new[] { Enum.Parse(categoryType, value) });
        }

        private static object CreateReplayActor(Vector3 position, bool alive)
        {
            Type actorType = GetRuntimeType("MatchReplayActorFrame");
            object actor = Activator.CreateInstance(actorType);
            actorType.GetField("Position").SetValue(actor, position);
            actorType.GetField("IsAlive").SetValue(actor, alive);
            return actor;
        }

        private static bool CanInterpolateReplayPose(
            object current,
            object next,
            double deltaTime,
            bool sameMatchState)
        {
            MethodInfo method = GetRuntimeType("MatchReplayPoseUtility").GetMethod(
                "CanInterpolate",
                BindingFlags.Public | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);
            return (bool)method.Invoke(
                null,
                new[] { current, next, (object)deltaTime, sameMatchState });
        }

        private static object CreateTracker()
        {
            Type configType = GetRuntimeType("MatchHighlightConfig");
            object config = Activator.CreateInstance(configType, new object[] { null });
            return Activator.CreateInstance(GetRuntimeType("MatchHighlightTracker"), config);
        }

        private static object CreateParticipant(
            int slot, string playerName, bool isAI = false)
        {
            Type slotType = GetRuntimeType("MatchSlotConfig");
            Type difficultyType = GetRuntimeType("AIDifficulty");
            object difficulty = Enum.Parse(difficultyType, "Normal");
            object slotConfig = Activator.CreateInstance(
                slotType,
                new object[]
                {
                    slot, 0, playerName, isAI, false, string.Empty,
                    difficulty, string.Empty, null
                });
            Type participantType = GetRuntimeType("MatchParticipant");
            ConstructorInfo constructor = participantType.GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { slotType },
                null);
            Assert.That(constructor, Is.Not.Null);
            return constructor.Invoke(new[] { slotConfig });
        }

        private static bool RecordKill(
            object tracker,
            object killer,
            object victim,
            double occurredAt,
            object actor = null)
        {
            Type categoryType = GetRuntimeType("WeaponCategory");
            object pistol = Enum.Parse(categoryType, "Pistol");
            Type nullableCategory = typeof(Nullable<>).MakeGenericType(categoryType);
            Type eventType = GetRuntimeType("KillAwardedEvent");
            Type[] signature = actor == null ? new[]
            {
                GetRuntimeType("MatchParticipant"),
                GetRuntimeType("MatchParticipant"),
                typeof(string),
                typeof(string),
                typeof(bool),
                nullableCategory,
                typeof(float),
                typeof(double),
                typeof(int)
            } : new[]
            {
                GetRuntimeType("MatchParticipant"),
                GetRuntimeType("MatchParticipant"),
                typeof(string),
                typeof(string),
                typeof(bool),
                nullableCategory,
                typeof(float),
                typeof(double),
                typeof(int),
                GetRuntimeType("MatchParticipant")
            };
            ConstructorInfo constructor = eventType.GetConstructor(signature);
            Assert.That(constructor, Is.Not.Null);
            object[] args = actor == null ? new object[]
            {
                killer, victim, "weapon.test.pistol", "测试手枪", false,
                pistol, 8f, occurredAt, 0
            } : new object[]
            {
                killer, victim, "weapon.test.pistol", "测试手枪", false,
                pistol, 8f, occurredAt, 0, actor
            };
            object killEvent = constructor.Invoke(args);
            return (bool)tracker.GetType().GetMethod("RecordKill").Invoke(
                tracker,
                new[] { killEvent });
        }

        private static float GetCurrentScore(object tracker, object participant, double time)
        {
            return (float)tracker.GetType().GetMethod("GetCurrentScore").Invoke(
                tracker,
                new[] { participant, (object)time });
        }

        private static T GetProperty<T>(object target, string propertyName)
        {
            return (T)GetProperty(target, propertyName);
        }

        private static object GetProperty(object target, string propertyName)
        {
            return target.GetType().GetProperty(propertyName).GetValue(target);
        }

        private static Type GetRuntimeType(string typeName)
        {
            Type type = Type.GetType(typeName + ", Assembly-CSharp");
            Assert.That(type, Is.Not.Null, "Assembly-CSharp 中缺少类型: " + typeName);
            return type;
        }
    }
}
