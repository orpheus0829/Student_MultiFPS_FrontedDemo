using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace GunDemo.Tests
{
    public sealed class ElasticTetherCurveTests
    {
        [Test]
        public void Fill_PreservesStraightFixedSectionAndBothEndpoints()
        {
            Vector3 origin = new Vector3(1f, 2f, -3f);
            Vector3 direction = Quaternion.Euler(25f, -43f, 17f) * Vector3.forward;
            Vector3 exit = origin + direction * 0.012f;
            Vector3 end = exit + Vector3.down * 0.058f;
            Vector3[] points = new Vector3[24];
            Fill(points, origin, direction, 0.012f, end, Vector3.down * 9.81f, 0.058f);

            AssertVector(points[0], origin);
            AssertVector(points[1], origin + direction * 0.006f);
            AssertVector(points[2], exit);
            AssertVector(points[points.Length - 1], end);
            Assert.That(Vector3.Angle(points[1] - points[0], points[2] - points[1]), Is.LessThan(0.05f));
        }

        [Test]
        public void FreeCurve_StartTangentMatchesFixedExitAndBendsTowardEndpoint()
        {
            Vector3 exit = Vector3.zero;
            Vector3 direction = Vector3.forward;
            Vector3 end = Vector3.down * 0.06f;
            Vector3 first = Evaluate(exit, direction, end, Vector3.down * 9.81f, 0.08f, 0.0001f);
            Vector3 middle = Evaluate(exit, direction, end, Vector3.down * 9.81f, 0.08f, 0.5f);
            Vector3 last = Evaluate(exit, direction, end, Vector3.down * 9.81f, 0.08f, 0.9999f);

            Assert.That(Vector3.Angle(first - exit, direction), Is.LessThan(0.1f));
            Assert.That(middle.z, Is.GreaterThan(0f));
            Assert.That(middle.y, Is.LessThan(0f));
            Assert.That(Vector3.Angle(end - last, Vector3.down), Is.LessThan(0.1f));
        }

        [Test]
        public void FreeCurve_SlackSagFollowsConfiguredGravityInsteadOfWorldDown()
        {
            Vector3 end = Vector3.down * 0.06f;
            Vector3 baseline = Evaluate(Vector3.zero, Vector3.forward, end, Vector3.zero, 0.12f, 0.5f);
            Vector3 sagged = Evaluate(Vector3.zero, Vector3.forward, end, Vector3.left * 4f, 0.12f, 0.5f);
            Vector3 change = sagged - baseline;

            Assert.That(change.x, Is.LessThan(-0.001f));
            Assert.That(Mathf.Abs(change.y), Is.LessThan(0.000001f));
            Assert.That(Mathf.Abs(change.z), Is.LessThan(0.000001f));
        }

        [Test]
        public void CollapsedFreeSection_RemainsAtExitWithoutInventingALoop()
        {
            Vector3 origin = new Vector3(-2f, 1f, 3f);
            Vector3 exit = origin + Vector3.forward * 0.012f;
            Vector3[] points = new Vector3[24];
            Fill(points, origin, Vector3.forward, 0.012f, exit, Vector3.down * 9.81f, 0.058f);

            for (int i = 2; i < points.Length; i++)
            {
                AssertVector(points[i], exit);
            }
        }

        [Test]
        public void Fill_IsInvariantUnderRigidRotationAndTranslation()
        {
            Vector3 origin = new Vector3(0.02f, 0.01f, -0.03f);
            Vector3 end = new Vector3(0.03f, -0.04f, -0.01f);
            Quaternion rotation = Quaternion.Euler(43f, 79f, -18f);
            Vector3 translation = new Vector3(2f, -3f, 1f);
            Vector3[] original = new Vector3[24];
            Vector3[] transformed = new Vector3[24];
            Fill(original, origin, Vector3.forward, 0.012f, end, Vector3.down * 9.81f, 0.08f);
            Fill(transformed, translation + rotation * origin, rotation * Vector3.forward, 0.012f,
                translation + rotation * end, rotation * Vector3.down * 9.81f, 0.08f);

            for (int i = 0; i < original.Length; i++)
            {
                AssertVector(transformed[i], translation + rotation * original[i]);
            }
        }

        private static void Fill(Vector3[] points, Vector3 origin, Vector3 direction, float fixedLength,
            Vector3 end, Vector3 gravity, float freeLength)
        {
            FindCurveType().GetMethod("Fill").Invoke(null,
                new object[] { points, origin, direction, fixedLength, end, gravity, freeLength });
        }

        private static Vector3 Evaluate(Vector3 exit, Vector3 direction, Vector3 end, Vector3 gravity,
            float freeLength, float time)
        {
            return (Vector3)FindCurveType().GetMethod("Evaluate").Invoke(null,
                new object[] { exit, direction, end, gravity, freeLength, time });
        }

        private static Type FindCurveType()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType("ElasticTetherCurve", false);
                if (type != null)
                {
                    return type;
                }
            }
            Assert.Fail("Missing type: ElasticTetherCurve");
            return null;
        }

        private static void AssertVector(Vector3 actual, Vector3 expected)
        {
            Assert.That(Vector3.Distance(actual, expected), Is.LessThan(0.00001f));
        }
    }
}
