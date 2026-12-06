using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class ElasticTetherSolverTests
    {
        [Test]
        public void Reset_PlacesEndpointAtRestAndClearsMotion()
        {
            SolverRig rig = new SolverRig();
            Vector3 anchor = new Vector3(2f, 3f, -4f);
            rig.Reset(anchor, Vector3.down * 8f);

            Assert.That(rig.IsInitialized, Is.True);
            Assert.That(Vector3.Distance(rig.Position, anchor + Vector3.down * rig.Length), Is.LessThan(0.000001f));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Angle(rig.Direction, Vector3.down), Is.LessThan(0.01f));
        }

        [Test]
        public void ResetCollapsed_PlacesEndpointAtAnchorAndClearsMotion()
        {
            SolverRig rig = SimulateLinearMotion(60);
            Vector3 anchor = new Vector3(2f, 3f, -4f);
            rig.ResetCollapsed(anchor, Vector3.down * 8f);

            Assert.That(rig.IsInitialized, Is.True);
            Assert.That(rig.Position, Is.EqualTo(anchor));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
            Assert.That(Vector3.Angle(rig.Direction, Vector3.down), Is.LessThan(0.01f));
        }

        [Test]
        public void CollapsedEndpoint_UnfoldsGraduallyThenRestoresNormalRopeLimits()
        {
            SolverRig rig = new SolverRig();
            rig.ResetCollapsed(Vector3.zero, Vector3.down);
            rig.Step(Vector3.zero, Vector3.down, 1f / 240f);
            float minimumLength = rig.Length * (1f - rig.MaxStretchRatio);

            Assert.That(rig.Position.magnitude, Is.GreaterThan(0f));
            Assert.That(rig.Position.magnitude, Is.LessThan(minimumLength * 0.1f));

            bool reachedNormalLength = false;
            for (int frame = 0; frame < 600; frame++)
            {
                rig.Step(Vector3.zero, Vector3.down, 1f / 240f);
                Assert.That(rig.Position.magnitude,
                    Is.LessThanOrEqualTo(rig.Length * (1f + rig.MaxStretchRatio) + 0.000001f));
                Assert.That(Vector3.Angle(rig.Position, Vector3.down),
                    Is.LessThanOrEqualTo(rig.MaxSwingAngle + 0.01f));
                reachedNormalLength |= rig.Position.magnitude >= minimumLength;
                if (reachedNormalLength)
                {
                    AssertBounded(rig, Vector3.zero, Vector3.down);
                }
            }

            Assert.That(reachedNormalLength, Is.True);
            Assert.That(rig.Velocity.magnitude, Is.LessThan(0.0001f));
            rig.SetSetting("Gravity", Vector3.up * 100f);
            for (int frame = 0; frame < 120; frame++)
            {
                rig.Step(Vector3.zero, Vector3.down, 1f / 240f);
                AssertBounded(rig, Vector3.zero, Vector3.down);
            }
        }

        [Test]
        public void Unfolding_KeepsSwingAndMaximumLengthConstraintsActive()
        {
            SolverRig rig = new SolverRig();
            rig.SetSetting("MaxSwingAngle", 5f);
            rig.SetSetting("DampingRatio", 0f);
            rig.SetSetting("Gravity", Vector3.down * 100f);
            rig.ResetCollapsed(Vector3.zero, Vector3.right);

            for (int frame = 0; frame < 120; frame++)
            {
                rig.Step(Vector3.zero, Vector3.right, 1f / 240f);
                Assert.That(rig.Position.magnitude,
                    Is.LessThanOrEqualTo(rig.Length * (1f + rig.MaxStretchRatio) + 0.000001f));
                Assert.That(Vector3.Angle(rig.Position, Vector3.right),
                    Is.LessThanOrEqualTo(rig.MaxSwingAngle + 0.01f));
            }
        }

        [Test]
        public void Unfolding_ZeroTimePreservesCurrentPositionAndVelocity()
        {
            SolverRig rig = new SolverRig();
            rig.ResetCollapsed(Vector3.zero, Vector3.down);
            rig.Step(Vector3.zero, Vector3.down, 1f / 240f);
            Vector3 previousPosition = rig.Position;
            Vector3 previousVelocity = rig.Velocity;
            rig.Step(Vector3.zero, Vector3.down, 0f);

            Assert.That(rig.Position, Is.EqualTo(previousPosition));
            Assert.That(rig.Velocity, Is.EqualTo(previousVelocity));
            rig.Step(Vector3.zero, Vector3.down, 1f / 240f);
            Assert.That(rig.Position.magnitude, Is.GreaterThan(previousPosition.magnitude));
            Assert.That(rig.Position.magnitude, Is.LessThan(rig.Length * (1f - rig.MaxStretchRatio)));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void Unfolding_InvalidTimeStillResetsToRestPose(float deltaTime)
        {
            SolverRig rig = new SolverRig();
            rig.ResetCollapsed(Vector3.zero, Vector3.down);
            rig.Step(Vector3.zero, Vector3.down, deltaTime);

            Assert.That(Vector3.Distance(rig.Position, Vector3.down * rig.Length), Is.LessThan(0.000001f));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Unfolding_TeleportUsesNormalRestPoseReset()
        {
            SolverRig rig = new SolverRig();
            rig.ResetCollapsed(Vector3.zero, Vector3.down);
            rig.Step(Vector3.zero, Vector3.down, 1f / 240f);
            Vector3 anchor = new Vector3(50f, 6f, -20f);
            rig.Step(anchor, Vector3.left, 1f / 60f);

            Assert.That(Vector3.Distance(rig.Position, anchor + Vector3.left * rig.Length), Is.LessThan(0.00001f));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Unfolding_ProducesEquivalentResultsAcrossFramePartitions()
        {
            SolverRig lowRate = new SolverRig();
            SolverRig highRate = new SolverRig();
            lowRate.ResetCollapsed(Vector3.zero, Vector3.down);
            highRate.ResetCollapsed(Vector3.zero, Vector3.down);

            for (int frame = 0; frame < 15; frame++)
            {
                lowRate.Step(Vector3.zero, Vector3.down, 1f / 30f);
                for (int subframe = 0; subframe < 4; subframe++)
                {
                    highRate.Step(Vector3.zero, Vector3.down, 1f / 120f);
                }
                Assert.That(Vector3.Distance(lowRate.Position, highRate.Position), Is.LessThan(0.00001f));
                Assert.That(Vector3.Distance(lowRate.Velocity, highRate.Velocity), Is.LessThan(0.0001f));
            }
        }

        [Test]
        public void StationaryAnchor_SettlesWithoutContinuousJitter()
        {
            SolverRig rig = new SolverRig();
            rig.Reset(Vector3.zero, Vector3.down);
            Vector3 previous = Vector3.zero;

            for (int frame = 0; frame < 600; frame++)
            {
                previous = rig.Position;
                rig.Step(Vector3.zero, Vector3.down, 1f / 60f);
            }

            Assert.That(Vector3.Distance(rig.Position, previous), Is.LessThan(0.000001f));
            Assert.That(rig.Velocity.magnitude, Is.LessThan(0.0001f));
            AssertBounded(rig, Vector3.zero, Vector3.down);
        }

        [Test]
        public void MovingAnchor_ProducesSmallSwayAndStaysInsideRopeLimits()
        {
            SolverRig rig = new SolverRig();
            rig.Reset(Vector3.zero, Vector3.down);
            float maximumSwing = 0f;

            for (int frame = 1; frame <= 360; frame++)
            {
                float time = frame / 60f;
                Vector3 anchor = new Vector3(Mathf.Sin(time * 5f) * 0.06f, 0f, time * 0.2f);
                rig.Step(anchor, Vector3.down, 1f / 60f);
                maximumSwing = Mathf.Max(maximumSwing, Vector3.Angle(rig.Position - anchor, Vector3.down));
                AssertBounded(rig, anchor, Vector3.down);
            }

            Assert.That(maximumSwing, Is.GreaterThan(1f));
        }

        [Test]
        public void LinearAnchorMotion_ProducesEquivalentResultsAcrossFramePartitions()
        {
            SolverRig lowRate = SimulateLinearMotion(30);
            SolverRig highRate = SimulateLinearMotion(120);

            Assert.That(Vector3.Distance(lowRate.Position, highRate.Position), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(lowRate.Velocity, highRate.Velocity), Is.LessThan(0.001f));
        }

        [Test]
        public void RotatingHost_ConstrainsSwingAroundCurrentRestDirection()
        {
            SolverRig rig = new SolverRig();
            rig.Reset(Vector3.zero, Vector3.down);

            for (int frame = 1; frame <= 180; frame++)
            {
                Vector3 restDirection = Quaternion.Euler(0f, 0f, frame * 0.5f) * Vector3.down;
                rig.Step(Vector3.zero, restDirection, 1f / 60f);
                AssertBounded(rig, Vector3.zero, restDirection);
            }
        }

        [Test]
        public void Teleport_ResetsEndpointAndDiscardsAccumulatedVelocity()
        {
            SolverRig rig = SimulateLinearMotion(60);
            Vector3 anchor = new Vector3(50f, 6f, -20f);
            rig.Step(anchor, Vector3.left, 1f / 60f);

            Assert.That(Vector3.Distance(rig.Position, anchor + Vector3.left * rig.Length), Is.LessThan(0.00001f));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void InvalidTime_ResetsToFiniteRestPose(float deltaTime)
        {
            SolverRig rig = SimulateLinearMotion(60);
            Vector3 anchor = new Vector3(0.5f, 0.2f, 0f);
            rig.Step(anchor, Vector3.zero, deltaTime);

            Assert.That(Vector3.Distance(rig.Position, anchor + Vector3.down * rig.Length), Is.LessThan(0.000001f));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void InvalidAnchor_DoesNotPoisonExistingSimulation()
        {
            SolverRig rig = new SolverRig();
            rig.Reset(Vector3.zero, Vector3.down);
            Vector3 previous = rig.Position;
            rig.Step(new Vector3(float.NaN, 0f, 0f), Vector3.down, 0.1f);

            Assert.That(rig.Position, Is.EqualTo(previous));
            rig.Step(Vector3.right * 0.01f, Vector3.down, 1f / 60f);
            AssertBounded(rig, Vector3.right * 0.01f, Vector3.down);
        }

        [Test]
        public void Settings_RejectNonFiniteAndOutOfRangeValues()
        {
            SolverRig rig = new SolverRig();
            rig.SetSetting("Length", float.NaN);
            rig.SetSetting("SpringFrequency", float.PositiveInfinity);
            rig.SetSetting("DampingRatio", -5f);
            rig.SetSetting("MaxSwingAngle", 180f);
            rig.SetSetting("MaxStretchRatio", -2f);
            rig.SetSetting("Gravity", new Vector3(float.NaN, 0f, 0f));
            rig.Reset(Vector3.zero, Vector3.down);

            Assert.That(rig.Length, Is.EqualTo(0.07f));
            Assert.That(rig.GetSetting<float>("SpringFrequency"), Is.EqualTo(3.5f));
            Assert.That(rig.GetSetting<float>("DampingRatio"), Is.Zero);
            Assert.That(rig.MaxSwingAngle, Is.EqualTo(85f));
            Assert.That(rig.MaxStretchRatio, Is.Zero);
            Assert.That(rig.GetSetting<Vector3>("Gravity"), Is.EqualTo(new Vector3(0f, -9.81f, 0f)));
        }

        [Test]
        public void ExtremeSettingsAndLongFrame_RemainFiniteAndBounded()
        {
            SolverRig rig = new SolverRig();
            rig.SetSetting("Length", 0.005f);
            rig.SetSetting("SpringFrequency", 12f);
            rig.SetSetting("DampingRatio", 2f);
            rig.SetSetting("Gravity", Vector3.down * 100f);
            rig.Reset(Vector3.zero, Vector3.down);

            for (int frame = 1; frame <= 100; frame++)
            {
                Vector3 anchor = new Vector3(frame * 0.002f, 0f, 0f);
                rig.Step(anchor, Vector3.down, frame == 50 ? 10f : 1f / 60f);
                AssertBounded(rig, anchor, Vector3.down);
                Assert.That(float.IsNaN(rig.Velocity.sqrMagnitude), Is.False);
                Assert.That(float.IsInfinity(rig.Velocity.sqrMagnitude), Is.False);
            }
        }

        [Test]
        public void ReplacingSettings_ReinitializesAtNewLength()
        {
            SolverRig rig = SimulateLinearMotion(60);
            Vector3 anchor = new Vector3(0.4f, 0f, 0f);
            rig.SetSetting("Length", 0.15f);
            rig.ApplySettings();

            Assert.That(Vector3.Distance(rig.Position, anchor + Vector3.down * 0.15f), Is.LessThan(0.000001f));
            Assert.That(rig.Velocity, Is.EqualTo(Vector3.zero));
        }

        private static SolverRig SimulateLinearMotion(int frameRate)
        {
            SolverRig rig = new SolverRig();
            rig.Reset(Vector3.zero, Vector3.down);
            for (int frame = 1; frame <= frameRate * 2; frame++)
            {
                Vector3 anchor = new Vector3(frame / (float)frameRate * 0.2f, 0f, 0f);
                rig.Step(anchor, Vector3.down, 1f / frameRate);
            }

            return rig;
        }

        private static void AssertBounded(SolverRig rig, Vector3 anchor, Vector3 restDirection)
        {
            float distance = Vector3.Distance(rig.Position, anchor);
            Assert.That(distance, Is.InRange(
                rig.Length * (1f - rig.MaxStretchRatio) - 0.000001f,
                rig.Length * (1f + rig.MaxStretchRatio) + 0.000001f));
            Assert.That(Vector3.Angle(rig.Position - anchor, restDirection), Is.LessThanOrEqualTo(rig.MaxSwingAngle + 0.01f));
        }

        private sealed class SolverRig
        {
            private readonly object _settings;
            private readonly object _solver;
            private readonly Type _settingsType;
            private readonly Type _solverType;

            public SolverRig()
            {
                _settingsType = FindType("ElasticTetherSettings");
                _solverType = FindType("ElasticTetherSolver");
                _settings = Activator.CreateInstance(_settingsType);
                _solver = Activator.CreateInstance(_solverType, _settings);
            }

            public Vector3 Position
            {
                get
                {
                    return (Vector3)_solverType.GetProperty("Position").GetValue(_solver);
                }
            }

            public Vector3 Direction
            {
                get
                {
                    return (Vector3)_solverType.GetProperty("Direction").GetValue(_solver);
                }
            }

            public Vector3 Velocity
            {
                get
                {
                    return (Vector3)_solverType.GetProperty("Velocity").GetValue(_solver);
                }
            }

            public bool IsInitialized
            {
                get
                {
                    return (bool)_solverType.GetProperty("IsInitialized").GetValue(_solver);
                }
            }

            public float Length
            {
                get
                {
                    return GetSetting<float>("Length");
                }
            }

            public float MaxSwingAngle
            {
                get
                {
                    return GetSetting<float>("MaxSwingAngle");
                }
            }

            public float MaxStretchRatio
            {
                get
                {
                    return GetSetting<float>("MaxStretchRatio");
                }
            }

            public void Reset(Vector3 anchor, Vector3 restDirection)
            {
                _solverType.GetMethod("Reset").Invoke(_solver, new object[] { anchor, restDirection });
            }

            public void ResetCollapsed(Vector3 anchor, Vector3 restDirection)
            {
                _solverType.GetMethod("ResetCollapsed").Invoke(_solver, new object[] { anchor, restDirection });
            }

            public void Step(Vector3 anchor, Vector3 restDirection, float deltaTime)
            {
                _solverType.GetMethod("Step").Invoke(_solver, new object[] { anchor, restDirection, deltaTime });
            }

            public void SetSetting(string name, object value)
            {
                _settingsType.GetProperty(name).SetValue(_settings, value);
            }

            public T GetSetting<T>(string name)
            {
                return (T)_settingsType.GetProperty(name).GetValue(_settings);
            }

            public void ApplySettings()
            {
                _solverType.GetMethod("SetSettings").Invoke(_solver, new[] { _settings });
            }

            private static Type FindType(string typeName)
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type type = assembly.GetType(typeName, false);
                    if (type != null)
                    {
                        return type;
                    }
                }

                Assert.Fail("Missing type: " + typeName);
                return null;
            }
        }
    }
}
