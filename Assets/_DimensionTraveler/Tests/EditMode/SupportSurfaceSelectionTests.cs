using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    public class SupportSurfaceSelectionTests
    {
        private GameObject a;
        private GameObject b;
        private GameObject c;

        [SetUp]
        public void SetUp()
        {
            a = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            a.name = "Support A";
            b.name = "Support B";
            c.name = "Support C";
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(a);
            Object.DestroyImmediate(b);
            Object.DestroyImmediate(c);
        }

        private static SupportSurface Surface(GameObject go, int count = 50, int total = 100,
            float depth = 0f, string id = null)
        {
            var collider = go.GetComponent<Collider>();
            return new SupportSurface(collider, id ?? go.name, SupportSurfaceIdentity.GetColliderKey(collider),
                true, Vector3.up, count, total, depth);
        }

        [Test]
        public void SingleCandidateIsSelectedAndNoCandidatesClearSupport()
        {
            var selected = SupportSurfaceSelector.Select(new[] { Surface(a) }, null, 0.15f);
            Assert.That(selected.Collider, Is.EqualTo(a.GetComponent<Collider>()));
            Assert.That(selected.IsValid, Is.True);
            Assert.That(SupportSurfaceSelector.Select(new SupportSurface[0], selected.Collider, 0.15f).IsValid,
                Is.False);
        }

        [TestCase(64, false)]
        [TestCase(65, false)]
        [TestCase(66, true)]
        public void AdvantageMustStrictlyExceedFifteenPercentagePoints(int competitorCount, bool switches)
        {
            var selected = SupportSurfaceSelector.Select(new[] { Surface(a), Surface(b, competitorCount) },
                a.GetComponent<Collider>(), 0.15f);
            Assert.That(selected.Collider, Is.EqualTo((switches ? b : a).GetComponent<Collider>()));
        }

        [Test]
        public void RelativePercentageDoesNotReplaceThePercentagePointDefinition()
        {
            // 10% -> 20% is a 100% relative advantage, but only ten percentage points.
            var selected = SupportSurfaceSelector.Select(new[] { Surface(a, 10), Surface(b, 20) },
                a.GetComponent<Collider>(), 0.15f);
            Assert.That(selected.Collider, Is.EqualTo(a.GetComponent<Collider>()));
        }

        [Test]
        public void TiesAndZeroSampleAmbiguityRetainAnActuallyPresentIncumbent()
        {
            foreach (var total in new[] { 0, 100 })
            {
                var selected = SupportSurfaceSelector.Select(new[] { Surface(a, 0, total), Surface(b, 0, total) },
                    b.GetComponent<Collider>(), 0.15f);
                Assert.That(selected.Collider, Is.EqualTo(b.GetComponent<Collider>()));
            }
        }

        [Test]
        public void MissingOrInvalidIncumbentSwitchesWithoutHysteresisDelay()
        {
            var selected = SupportSurfaceSelector.Select(new[] { default(SupportSurface), Surface(b, 0) },
                a.GetComponent<Collider>(), 1f);
            Assert.That(selected.Collider, Is.EqualTo(b.GetComponent<Collider>()));
        }

        [Test]
        public void InitialSelectionUsesStrengthThenDepthThenOrdinalStableId()
        {
            Assert.That(SupportSurfaceSelector.Select(new[] { Surface(a, 50, depth: 0f),
                Surface(b, 51, depth: 100f) }, null, 0.15f).Collider, Is.EqualTo(b.GetComponent<Collider>()));
            Assert.That(SupportSurfaceSelector.Select(new[] { Surface(a, depth: 2f, id: "A"),
                Surface(b, depth: 1f, id: "Z") }, null, 0.15f).Collider, Is.EqualTo(b.GetComponent<Collider>()));
            Assert.That(SupportSurfaceSelector.Select(new[] { Surface(a, id: "Z"),
                Surface(b, id: "A") }, null, 0.15f).Collider, Is.EqualTo(b.GetComponent<Collider>()));
        }

        [Test]
        public void AllCandidatePermutationsSelectTheSameInitialAndRetainedSurface()
        {
            var surfaces = new[] { Surface(a, 50, id: "Z"), Surface(b, 55, id: "B"), Surface(c, 55, id: "A") };
            foreach (var i in new[] { 0, 1, 2 })
            foreach (var j in new[] { 0, 1, 2 })
            foreach (var k in new[] { 0, 1, 2 })
            {
                if (i == j || j == k || i == k) continue;
                var permutation = new[] { surfaces[i], surfaces[j], surfaces[k] };
                Assert.That(SupportSurfaceSelector.Select(permutation, null, 0.15f).Collider,
                    Is.EqualTo(c.GetComponent<Collider>()));
                Assert.That(SupportSurfaceSelector.Select(permutation, a.GetComponent<Collider>(), 0.15f).Collider,
                    Is.EqualTo(a.GetComponent<Collider>()));
            }
        }

        [TestCase(-1f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(0.15f, 0.15f)]
        [TestCase(2f, 1f)]
        [TestCase(float.NaN, 0.15f)]
        [TestCase(float.PositiveInfinity, 0.15f)]
        [TestCase(float.NegativeInfinity, 0.15f)]
        public void InvalidHysteresisIsSanitized(float value, float expected)
        {
            Assert.That(SupportSurfaceSelector.SanitizeHysteresis(value), Is.EqualTo(expected));
        }

        [Test]
        public void MissingAndDuplicateIdsHaveDeterministicDistinctColliderKeys()
        {
            var missing = SupportSurfaceIdentity.Describe(a.GetComponent<Collider>(), Vector3.up, 0, 0, 0f);
            Assert.That(missing.HasExplicitId, Is.False);
            Assert.That(missing.Id, Does.StartWith("hierarchy:"));
            SetId(a, "duplicate");
            SetId(b, "duplicate");
            var first = SupportSurfaceIdentity.Describe(a.GetComponent<Collider>(), Vector3.up, 0, 0, 0f);
            var second = SupportSurfaceIdentity.Describe(b.GetComponent<Collider>(), Vector3.up, 0, 0, 0f);
            Assert.That(first.Id, Is.EqualTo(second.Id));
            Assert.That(first.ColliderKey, Is.Not.EqualTo(second.ColliderKey));
            var expected = string.CompareOrdinal(first.ColliderKey, second.ColliderKey) < 0 ? first : second;
            foreach (var pair in new[] { new[] { first, second }, new[] { second, first } })
                Assert.That(SupportSurfaceSelector.Select(pair, null, 0.15f).Collider, Is.EqualTo(expected.Collider));
        }

        [Test]
        public void SameObjectCollidersShareLogicalIdButKeepSeparatePhysicalKeys()
        {
            SetId(a, "compound");
            var additional = a.AddComponent<SphereCollider>();
            var first = SupportSurfaceIdentity.Describe(a.GetComponent<BoxCollider>(), Vector3.up, 0, 0, 0f);
            var second = SupportSurfaceIdentity.Describe(additional, Vector3.up, 0, 0, 0f);
            Assert.That(first.Id, Is.EqualTo("compound"));
            Assert.That(second.Id, Is.EqualTo(first.Id));
            Assert.That(second.ColliderKey, Is.Not.EqualTo(first.ColliderKey));
        }

        [Test]
        public void GroundAndSupportSnapshotShareOneSourceAndAreReadOnly()
        {
            var support = Surface(a);
            var state = new GroundState(support, default);
            Assert.That(state.IsGrounded, Is.EqualTo(state.SupportSurface.IsValid));
            Assert.That(state.GroundCollider, Is.EqualTo(state.SupportSurface.Collider));
            Assert.That(state.GroundNormal, Is.EqualTo(state.SupportSurface.Normal));
            Assert.That(new GroundState(default, default).IsGrounded, Is.False);
            Assert.That(typeof(SupportSurface).GetProperties().All(property => property.SetMethod == null), Is.True);
            Assert.That(typeof(SupportSurface).GetFields(), Is.Empty);
            Assert.That(typeof(SupportSurface).CustomAttributes.Any(attribute => attribute.AttributeType.FullName
                == "System.Runtime.CompilerServices.IsReadOnlyAttribute"), Is.True);
        }

        [TestCase(3, 5)]
        [TestCase(5, 13)]
        [TestCase(7, 29)]
        [TestCase(9, 49)]
        public void SampleGridsAreSymmetricAndHaveKnownCounts(int resolution, int expectedCount)
        {
            var samples = new List<Vector3>();
            SupportFootprint.BuildSamples(new Bounds(Vector3.up, new Vector3(1f, 2f, 1f)), 0.9f,
                resolution, 0.08f, samples);
            Assert.That(samples.Count, Is.EqualTo(expectedCount));
            Assert.That(samples.Sum(point => point.x), Is.EqualTo(0f).Within(0.00001f));
            Assert.That(samples.Sum(point => point.z), Is.EqualTo(0f).Within(0.00001f));
            foreach (var point in samples)
                Assert.That(samples.Any(other => Mathf.Abs(other.x + point.x) < 0.00001f
                    && Mathf.Abs(other.z + point.z) < 0.00001f), Is.True);
        }

        [Test]
        public void SamplingIncludesCoincidentCollidersAndExposesResolutionApproximation()
        {
            foreach (var go in new[] { a, b })
            {
                go.transform.position = new Vector3(800f, -0.5f, 800f);
                go.transform.localScale = new Vector3(4f, 1f, 4f);
            }
            Physics.SyncTransforms();
            var points = new List<Vector3>();
            var bounds = new Bounds(new Vector3(800f, 1f, 800f), new Vector3(1f, 2f, 1f));
            var distance = SupportFootprint.BuildSamples(bounds, 0.9f, 5, 0.08f, points);
            Assert.That(SupportFootprint.CountSupportedSamples(a.GetComponent<Collider>(), points, distance), Is.EqualTo(13));
            Assert.That(SupportFootprint.CountSupportedSamples(b.GetComponent<Collider>(), points, distance), Is.EqualTo(13));
            a.transform.localScale = new Vector3(4f, 1f, 0.3f);
            Physics.SyncTransforms();
            Assert.That(SupportFootprint.CountSupportedSamples(a.GetComponent<Collider>(), points, distance), Is.EqualTo(5));
            distance = SupportFootprint.BuildSamples(bounds, 0.9f, 3, 0.08f, points);
            Assert.That(SupportFootprint.CountSupportedSamples(a.GetComponent<Collider>(), points, distance), Is.EqualTo(1));
        }

        [TestCase(-10, 3)]
        [TestCase(4, 5)]
        [TestCase(100, 9)]
        public void InvalidSampleResolutionIsClampedToAnOddGrid(int value, int expected)
        {
            Assert.That(SupportFootprint.SanitizeResolution(value), Is.EqualTo(expected));
        }

        private static void SetId(GameObject go, string id)
        {
            var metadata = go.AddComponent<SupportSurfaceIdentity>();
            typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(metadata, id);
        }
    }
}
