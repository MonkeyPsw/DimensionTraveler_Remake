using System.Linq;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    public class GroundDetectorTests
    {
        [TestCase(1f, true)]
        [TestCase(0.8f, true)]
        [TestCase(0.65f, true)]
        [TestCase(0.64999f, false)]
        [TestCase(0f, false)]
        [TestCase(-1f, false)]
        [TestCase(float.NaN, false)]
        public void SupportNormalIncludesBoundaryAndExcludesWallsAndCeilings(float y, bool expected)
        {
            var normal = new Vector3(Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)), y, 0f);
            Assert.That(GroundContactRules.IsSupportNormal(normal), Is.EqualTo(expected));
        }

        [TestCase(-5f, true)]
        [TestCase(0f, true)]
        [TestCase(0.1f, true)]
        [TestCase(0.10001f, false)]
        [TestCase(float.NaN, false)]
        [TestCase(float.PositiveInfinity, false)]
        public void RisingSpeedHasStrictPointOneBoundary(float speed, bool expected)
        {
            Assert.That(GroundContactRules.AllowsGrounding(speed), Is.EqualTo(expected));
        }

        [Test]
        public void ColliderRulesRejectTriggerSelfChildDisabledAndExcludedLayers()
        {
            var player = new GameObject("Owner");
            var surface = new GameObject("Surface");
            var child = new GameObject("Owned child");
            try
            {
                var owner = player.AddComponent<Rigidbody>();
                var own = player.AddComponent<CapsuleCollider>();
                child.transform.SetParent(player.transform);
                var ownChild = child.AddComponent<BoxCollider>();
                var collider = surface.AddComponent<BoxCollider>();
                Assert.That(GroundContactRules.IsSupportCollider(collider, owner, ~0), Is.True);
                Assert.That(GroundContactRules.IsSupportCollider(own, owner, ~0), Is.False);
                Assert.That(GroundContactRules.IsSupportCollider(ownChild, owner, ~0), Is.False);
                collider.isTrigger = true;
                Assert.That(GroundContactRules.IsSupportCollider(collider, owner, ~0), Is.False);
                collider.isTrigger = false;
                collider.enabled = false;
                Assert.That(GroundContactRules.IsSupportCollider(collider, owner, ~0), Is.False);
                collider.enabled = true;
                surface.SetActive(false);
                Assert.That(GroundContactRules.IsSupportCollider(collider, owner, ~0), Is.False);
                surface.SetActive(true);
                Assert.That(GroundContactRules.IsSupportCollider(collider, owner, 0), Is.False);
                Assert.That(GroundContactRules.IsSupportCollider(null, owner, ~0), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(surface);
            }
        }

        [Test]
        public void CandidateSnapshotDoesNotCreateActualGroundOrContactInformation()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                floor.transform.position = new Vector3(700f, 0f, 700f);
                Physics.SyncTransforms();
                Assert.That(Physics.Raycast(floor.transform.position + Vector3.up * 2f,
                    Vector3.down, out var hit, 3f), Is.True);
                var state = new GroundState(false, Vector3.up, hit.collider, new GroundProbeResult(hit, 0f));
                Assert.That(state.Probe.HasCandidate, Is.True);
                Assert.That(state.Probe.Collider, Is.EqualTo(hit.collider));
                Assert.That(state.IsGrounded, Is.False);
                Assert.That(state.IsContactBased, Is.False);
                Assert.That(state.GroundCollider, Is.Null);
                Assert.That(state.GroundNormal, Is.EqualTo(Vector3.zero));
            }
            finally { Object.DestroyImmediate(floor); }
        }

        [Test]
        public void SnapshotsHaveNoWritableFieldsOrProperties()
        {
            foreach (var type in new[] { typeof(GroundState), typeof(GroundProbeResult) })
            {
                Assert.That(type.IsValueType, Is.True);
                Assert.That(type.GetProperties().All(property => property.SetMethod == null), Is.True);
                Assert.That(type.GetFields().Length, Is.Zero);
                Assert.That(type.CustomAttributes.Any(attribute => attribute.AttributeType.FullName
                    == "System.Runtime.CompilerServices.IsReadOnlyAttribute"), Is.True);
            }
            Assert.That(typeof(GroundDetector).GetProperty("State").CanWrite, Is.False);
            Assert.That(typeof(GroundDetector).GetProperty("IsGrounded").CanWrite, Is.False);
        }

        [TestCase(-1f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(0.08f, 0.08f)]
        [TestCase(float.NaN, 0.08f)]
        [TestCase(float.PositiveInfinity, 0.08f)]
        [TestCase(float.NegativeInfinity, 0.08f)]
        public void InvalidProbeDistancesAreSanitized(float value, float expected)
        {
            Assert.That(GroundContactRules.SanitizeProbeDistance(value), Is.EqualTo(expected));
        }

        [TestCase(-1f, 0.01f)]
        [TestCase(0f, 0.01f)]
        [TestCase(0.9f, 0.9f)]
        [TestCase(2f, 1f)]
        [TestCase(float.NaN, 0.9f)]
        [TestCase(float.PositiveInfinity, 0.9f)]
        public void InvalidProbeRadiusScalesAreSanitized(float value, float expected)
        {
            Assert.That(GroundContactRules.SanitizeProbeRadiusScale(value), Is.EqualTo(expected));
        }
    }
}
