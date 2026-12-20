using System.Collections.Generic;
using System.Reflection;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class DimensionPositionTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();
        private Rigidbody body;
        private CapsuleCollider capsule;
        private BoxCollider source;
        private SupportSurfaceIdentity identity;
        private WorldProjectionGenerator generator;
        private const float Y = 1000f, Z = 12000f;
        private GameObject New(string name)
        { var go = new GameObject(name); objects.Add(go); return go; }
        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        [SetUp]
        public void SetUp()
        {
            var floor = New("Position source");
            floor.transform.position = new Vector3(-7f, Y - 0.5f, Z);
            source = floor.AddComponent<BoxCollider>();
            source.size = new Vector3(2f, 1f, 10f);
            identity = floor.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", "position-source");
            Set(identity, "hasProjectionDepth", true);
            var player = New("Position player");
            player.transform.position = new Vector3(0f, Y + 1f, Z);
            capsule = player.AddComponent<CapsuleCollider>();
            capsule.height = 2f;
            body = player.AddComponent<Rigidbody>();
            body.useGravity = false;
            generator = New("Position generator").AddComponent<WorldProjectionGenerator>();
            Refresh();
        }
        private void Refresh()
        {
            generator.SetSources(new[] { identity });
            Assert.That(generator.RefreshProjections(), Is.True, generator.LastReport);
            generator.SetProjectionCollisionsEnabled(true);
            Physics.SyncTransforms();
        }
        private DimensionTransition Request(bool projected = true, Collider selected = null)
        {
            selected = selected != null ? selected : source;
            SupportSurface support;
            if (projected)
            {
                Assert.That(generator.TryGetProjection(selected, out var projection), Is.True);
                Assert.That(generator.Mapping.TryGetSourceData(selected, out var data), Is.True);
                support = new SupportSurface(projection, projection.GetComponent<ProjectionColliderLink>(),
                    data, Vector3.up, 13, 13, body.position.x);
            }
            else support = SupportSurfaceIdentity.Describe(selected, Vector3.up, 13, 13, body.position.x);
            support.TryGetSourceDepth(out var depth);
            return new DimensionTransition(1, projected ? DimensionMode.Dimension2D : DimensionMode.Dimension3D,
                projected ? DimensionMode.Dimension3D : DimensionMode.Dimension2D, support, projected ? (float?)depth : null);
        }
        [TearDown]
        public void TearDown()
        {
            if (generator != null) generator.ClearProjections();
            for (var i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [TestCase(-7f)]
        [TestCase(5f)]
        [TestCase(0f)]
        public void ProjectedSupportResolvesAuthoredDepthAndPreservesYZWithoutMovingBody(float depth)
        {
            source.transform.position = new Vector3(depth, Y - 0.5f, Z);
            Refresh();
            var request = Request();
            var before = body.position;
            var a = DimensionPositionCalculator.Calculate(request, body, generator);
            var b = DimensionPositionCalculator.Calculate(request, body, generator);
            Assert.That(a.Success, Is.True, a.Failure.ToString());
            Assert.That(a.TargetPosition, Is.EqualTo(new Vector3(depth, before.y, before.z)));
            Assert.That(b.TargetPosition, Is.EqualTo(a.TargetPosition));
            Assert.That(a.SourceId, Is.EqualTo("position-source"));
            Assert.That(a.SourceCollider, Is.SameAs(source));
            Assert.That(a.SourceDepth, Is.EqualTo(depth));
            Assert.That(a.Support.Collider.transform.position.x, Is.EqualTo(0f));
            Assert.That(body.position, Is.EqualTo(before));
        }

        [TestCase(-7f)]
        [TestCase(5f)]
        public void OriginalSupportTargetsPreparedDormantProjectionAtZero(float depth)
        {
            source.transform.position = new Vector3(depth, Y - 0.5f, Z);
            body.position = new Vector3(depth, Y + 1f, Z);
            Refresh();
            generator.SetProjectionCollisionsEnabled(false);
            var plan = DimensionPositionCalculator.Calculate(Request(false), body, generator);
            Assert.That(plan.Success, Is.True, plan.Failure.ToString());
            Assert.That(plan.TargetPosition, Is.EqualTo(new Vector3(0f, Y + 1f, Z)));
            Assert.That(generator.CollisionsEnabled, Is.False);
        }

        [Test]
        public void ExplicitDepthOutsideSelectedColliderIsNotReplacedByBoundsCenter()
        {
            Set(identity, "projectionDepthLocalPoint", new Vector3(4f, 0f, 0f));
            Refresh();
            var plan = DimensionPositionCalculator.Calculate(Request(), body, generator);
            Assert.That(plan.SourceDepth, Is.EqualTo(-3f));
            Assert.That(plan.Failure, Is.EqualTo(DimensionPositionFailure.OutsideSupport));
        }

        [Test]
        public void CompoundOriginalDoesNotSubstituteAnotherColliderForTheSelectedOne()
        {
            var other = source.gameObject.AddComponent<BoxCollider>();
            other.center = new Vector3(4f, 0f, 0f);
            other.size = source.size;
            Refresh();
            Assert.That(DimensionPositionCalculator.Calculate(Request(), body, generator).Success, Is.True);
            var invalid = DimensionPositionCalculator.Calculate(Request(true, other), body, generator);
            Assert.That(invalid.SourceCollider, Is.SameAs(other));
            Assert.That(invalid.Failure, Is.EqualTo(DimensionPositionFailure.OutsideSupport));
        }

        [TestCase("depth", DimensionPositionFailure.SourceDepthUnavailable)]
        [TestCase("identity", DimensionPositionFailure.SourceUnavailable)]
        [TestCase("mapping", DimensionPositionFailure.ProjectionUnavailable)]
        [TestCase("sourceDisabled", DimensionPositionFailure.InvalidSupport)]
        public void MissingSourceInformationReturnsSpecificFailure(string change, DimensionPositionFailure expected)
        {
            body.position = new Vector3(-7f, Y + 1f, Z);
            var request = Request(false);
            switch (change)
            {
                case "depth": Set(identity, "hasProjectionDepth", false); break;
                case "identity": Object.DestroyImmediate(identity); break;
                case "mapping": generator.ClearProjections(); break;
                case "sourceDisabled": source.enabled = false; break;
            }
            Assert.That(DimensionPositionCalculator.Calculate(request, body, generator).Failure, Is.EqualTo(expected));
        }

        [Test]
        public void MetadataEditInvalidatesCapturedProjectionBeforeCalculation()
        {
            var request = Request();
            Set(identity, "projectionDepthLocalPoint", Vector3.right);
            Assert.That(DimensionPositionCalculator.Calculate(request, body, generator).Success, Is.False);
        }

        [Test]
        public void UnrefreshedSourceGeometryCannotUseAnOldGeneratedShape()
        {
            var request = Request();
            source.size = new Vector3(2f, 1f, 3f);
            Physics.SyncTransforms();
            Assert.That(DimensionPositionCalculator.Calculate(request, body, generator).Failure,
                Is.EqualTo(DimensionPositionFailure.ProjectionUnavailable));
        }

        [TestCase("center")]
        [TestCase("height")]
        [TestCase("corner")]
        public void PlayerShapeAndCapFootprintCanRejectAnAabbOnlyPlacement(string change)
        {
            if (change == "center") capsule.center = Vector3.right * 3f;
            if (change == "height") capsule.height = 4f;
            if (change == "corner") body.position += new Vector3(0f, 0f, 5.4f);
            Physics.SyncTransforms();
            Assert.That(DimensionPositionCalculator.Calculate(Request(), body, generator).Failure,
                Is.EqualTo(DimensionPositionFailure.OutsideSupport));
        }

        [TestCase("box")]
        [TestCase("sphere")]
        [TestCase("scaledCapsule")]
        [TestCase("compound")]
        public void SupportedPlayerShapesUseActualDimensions(string shape)
        {
            if (shape == "box" || shape == "sphere") Object.DestroyImmediate(capsule);
            if (shape == "box") body.gameObject.AddComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
            if (shape == "sphere") body.gameObject.AddComponent<SphereCollider>().radius = 1f;
            if (shape == "scaledCapsule") body.transform.localScale = new Vector3(0.5f, 1f, 0.5f);
            if (shape == "compound")
            {
                var child = New("Player child");
                child.transform.SetParent(body.transform, false);
                child.AddComponent<SphereCollider>().radius = 0.2f;
            }
            Physics.SyncTransforms();
            var plan = DimensionPositionCalculator.Calculate(Request(), body, generator);
            Assert.That(plan.Success, Is.True, plan.Failure.ToString());
        }

        [Test]
        public void WrongSupportKindAndUnsupportedShapesAreExplicitFailures()
        {
            var original = Request(false).Support;
            var mismatch = new DimensionTransition(1, DimensionMode.Dimension2D, DimensionMode.Dimension3D, original, -7f);
            Assert.That(DimensionPositionCalculator.Calculate(mismatch, body, generator).Failure,
                Is.EqualTo(DimensionPositionFailure.WrongSupportKind));
            capsule.direction = 0;
            Assert.That(DimensionPositionCalculator.Calculate(Request(), body, generator).Failure,
                Is.EqualTo(DimensionPositionFailure.UnsupportedPlayerShape));
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void NonfinitePositionsAndDepthAreRejectedWithoutWritingNativePhysics(float value)
        {
            Assert.That(DimensionPositionCalculator.TryCalculateTargetPosition(new Vector3(0f, value, 1f),
                DimensionMode.Dimension3D, 5f, out _), Is.False);
            Assert.That(DimensionPositionCalculator.TryCalculateTargetPosition(Vector3.one,
                DimensionMode.Dimension3D, value, out _), Is.False);
        }

        [Test]
        public void DefaultAndSameDimensionPlansCannotApply()
        {
            Assert.That(default(DimensionPositionPlan).Success, Is.False);
            var same = new DimensionTransition(1, DimensionMode.Dimension2D, DimensionMode.Dimension2D, Request().Support, -7f);
            Assert.That(DimensionPositionCalculator.Calculate(same, body, generator).Failure,
                Is.EqualTo(DimensionPositionFailure.InvalidTransition));
        }
    }
}
