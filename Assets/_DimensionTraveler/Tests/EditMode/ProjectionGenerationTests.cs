using System;
using System.Collections.Generic;
using System.Reflection;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class ProjectionGenerationTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (var i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        private GameObject Create(string name)
        {
            var go = new GameObject(name);
            objects.Add(go);
            return go;
        }

        private SupportSurfaceIdentity Source(string id = "A", float x = 6f)
        {
            var go = Create("Original " + id);
            go.transform.position = new Vector3(x, 2f, 3f);
            go.AddComponent<BoxCollider>().size = new Vector3(2f, 4f, 6f);
            var identity = go.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", id);
            Set(identity, "hasProjectionDepth", true);
            return identity;
        }

        private WorldProjectionGenerator Generator(params SupportSurfaceIdentity[] sources)
        {
            var generator = Create("Projection owner").AddComponent<WorldProjectionGenerator>();
            generator.SetSources(sources);
            return generator;
        }

        private static void Set(object target, string name, object value)
        {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }

        private static Bounds Calculate(Collider collider, float thickness = 1f)
        {
            Assert.That(BoxProjectionGeometry.TryCalculate(collider, thickness, out var bounds, out var status), Is.True);
            Assert.That(status, Is.EqualTo(ProjectionGeometryStatus.Valid));
            return bounds;
        }

        [Test]
        public void UnitUnrotatedSourcePreservesYzBoundsAndUsesConfiguredXThickness()
        {
            var source = Source();
            var collider = source.GetComponent<BoxCollider>();
            var bounds = Calculate(collider, 1.25f);
            Assert.That(bounds.center, Is.EqualTo(new Vector3(0f, 2f, 3f)));
            Assert.That(bounds.size, Is.EqualTo(new Vector3(1.25f, 4f, 6f)));
            Assert.That(bounds.min.y, Is.EqualTo(collider.bounds.min.y));
            Assert.That(bounds.max.z, Is.EqualTo(collider.bounds.max.z));
        }

        [Test]
        public void DifferentOriginalDepthsProduceIdenticalProjectedYz()
        {
            var a = Source("A", -10f);
            var b = Source("B", 25f);
            Assert.That(Calculate(a.GetComponent<Collider>()), Is.EqualTo(Calculate(b.GetComponent<Collider>())));
        }

        [Test]
        public void ColliderCenterAndNestedParentPositionScaleUseExactWorldRange()
        {
            var parent = Create("Scaled parent");
            parent.transform.position = new Vector3(20f, 10f, -7f);
            parent.transform.localScale = new Vector3(2f, 3f, 4f);
            var source = Source();
            source.transform.SetParent(parent.transform, false);
            source.transform.localPosition = new Vector3(5f, 2f, 3f);
            source.transform.localScale = new Vector3(2f, 0.5f, 3f);
            var collider = source.GetComponent<BoxCollider>();
            collider.center = new Vector3(2f, 1f, -1f);
            Physics.SyncTransforms();
            var bounds = Calculate(collider, 2f);
            Assert.That(bounds.center, Is.EqualTo(new Vector3(0f, 17.5f, -7f)));
            Assert.That(bounds.size, Is.EqualTo(new Vector3(2f, 6f, 72f)));
            Assert.That(bounds.center.y, Is.EqualTo(collider.bounds.center.y));
            Assert.That(bounds.center.z, Is.EqualTo(collider.bounds.center.z));
            Assert.That(bounds.size.y, Is.EqualTo(collider.bounds.size.y));
            Assert.That(bounds.size.z, Is.EqualTo(collider.bounds.size.z));
        }

        [Test]
        public void GeometryCalculationAlsoWorksForDisabledShapeWithoutUsingEmptyBounds()
        {
            var source = Source();
            var collider = source.GetComponent<BoxCollider>();
            collider.enabled = false;
            Assert.That(Calculate(collider).size, Is.EqualTo(new Vector3(1f, 4f, 6f)));
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.False);
            Assert.That(generator.GeneratedCount, Is.Zero);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        [TestCase(float.Epsilon)]
        public void InvalidThicknessFailsRatherThanClampingOrGenerating(float thickness)
        {
            var source = Source();
            Assert.That(BoxProjectionGeometry.TryCalculate(source.GetComponent<Collider>(), thickness,
                out _, out var status), Is.False);
            Assert.That(status, Is.EqualTo(ProjectionGeometryStatus.InvalidThickness));
            var generator = Generator(source);
            Assert.That(generator.TrySetThickness(thickness), Is.False);
            Assert.That(generator.ProjectionThickness, Is.EqualTo(1f));
            Set(generator, "projectionThickness", thickness);
            Assert.That(generator.RefreshProjections(), Is.False);
            Assert.That(generator.GeneratedCount, Is.Zero);
        }

        [TestCase("trigger", ProjectionGeometryStatus.Trigger)]
        [TestCase("rotation", ProjectionGeometryStatus.RotatedTransform)]
        [TestCase("parentRotation", ProjectionGeometryStatus.RotatedTransform)]
        [TestCase("body", ProjectionGeometryStatus.DynamicBody)]
        [TestCase("kinematic", ProjectionGeometryStatus.DynamicBody)]
        [TestCase("zeroScale", ProjectionGeometryStatus.InvalidScale)]
        [TestCase("sphere", ProjectionGeometryStatus.UnsupportedCollider)]
        [TestCase("capsule", ProjectionGeometryStatus.UnsupportedCollider)]
        [TestCase("mesh", ProjectionGeometryStatus.UnsupportedCollider)]
        [TestCase("terrain", ProjectionGeometryStatus.UnsupportedCollider)]
        public void UnsupportedInputsReturnReasonAndNeverGenerateApproximation(string action, ProjectionGeometryStatus expected)
        {
            var source = Source();
            Collider collider = source.GetComponent<BoxCollider>();
            if (action == "trigger") collider.isTrigger = true;
            if (action == "rotation") source.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
            if (action == "parentRotation")
            {
                var parent = Create("Rotated parent");
                source.transform.SetParent(parent.transform, false);
                parent.transform.rotation = Quaternion.Euler(10f, 0f, 0f);
            }
            if (action == "body" || action == "kinematic")
                source.gameObject.AddComponent<Rigidbody>().isKinematic = action == "kinematic";
            if (action == "zeroScale") source.transform.localScale = new Vector3(1f, 0f, 1f);
            if (action == "sphere") collider = source.gameObject.AddComponent<SphereCollider>();
            if (action == "capsule") collider = source.gameObject.AddComponent<CapsuleCollider>();
            if (action == "mesh") collider = source.gameObject.AddComponent<MeshCollider>();
            if (action == "terrain") collider = source.gameObject.AddComponent<TerrainCollider>();
            Assert.That(BoxProjectionGeometry.TryCalculate(collider, 1f, out _, out var status), Is.False);
            Assert.That(status, Is.EqualTo(expected));
            // A mixed object may still project its supported BoxCollider.
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.False);
            Assert.That(generator.LastReport, Does.Contain(expected.ToString()));
            Assert.That(generator.GeneratedCount, Is.EqualTo(action == "sphere" || action == "capsule"
                || action == "mesh" || action == "terrain" ? 1 : 0));
        }

        [Test]
        public void GenerationKeepsOriginalGeometryAndAllOwnedCollidersSeparate()
        {
            var source = Source();
            var first = source.GetComponent<BoxCollider>();
            first.center = new Vector3(2f, 1f, 3f);
            source.gameObject.layer = 4;
            var second = source.gameObject.AddComponent<BoxCollider>();
            second.center = new Vector3(-1f, 6f, -2f);
            var pose = source.transform.localToWorldMatrix;
            var center = first.center;
            var size = first.size;
            var generator = Generator(source, source);
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.GeneratedCount, Is.EqualTo(2));
            foreach (var collider in new[] { first, second })
            {
                Assert.That(generator.TryGetProjection(collider, out var representation), Is.True);
                Assert.That(representation.transform.IsChildOf(source.transform), Is.False);
                Assert.That(representation.transform.IsChildOf(generator.transform), Is.False);
                Assert.That(representation.enabled, Is.True);
                Assert.That(representation.isTrigger, Is.False);
                Assert.That(representation.excludeLayers.value, Is.EqualTo(~0));
                Assert.That(representation.gameObject.layer, Is.EqualTo(2));
                Assert.That(representation.bounds.center.x, Is.Zero);
                Assert.That(generator.Mapping.TryGetProjectionSources(representation, out var data), Is.True);
                Assert.That(data.Count, Is.EqualTo(1));
                Assert.That(data[0].SourceId, Is.EqualTo("A"));
                Assert.That(data[0].SourceDepth, Is.EqualTo(6f));
                Assert.That(data[0].SourceCollider, Is.SameAs(collider));
                Assert.That(generator.Mapping.TryGetProjections(collider, out var reverse), Is.True);
                Assert.That(reverse, Is.EqualTo(new[] { representation }));
            }
            Assert.That(source.transform.localToWorldMatrix, Is.EqualTo(pose));
            Assert.That(first.center, Is.EqualTo(center));
            Assert.That(first.size, Is.EqualTo(size));
            Assert.That(first.enabled && !first.isTrigger, Is.True);
            Assert.That(source.gameObject.layer, Is.EqualTo(4));
            Assert.That(source.GetSourceColliders().Length, Is.EqualTo(2));
        }

        [Test]
        public void RepeatedRefreshKeepsInstanceAndExplicitUpdatesBoundsDepthAndThickness()
        {
            var source = Source();
            var collider = source.GetComponent<BoxCollider>();
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.TryGetProjection(collider, out var original), Is.True);
            var oldMap = generator.Mapping;
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.TryGetProjection(collider, out var same), Is.True);
            Assert.That(same, Is.SameAs(original));
            Assert.That(oldMap.TryGetProjectionSources(original, out _), Is.False);
            source.transform.position = new Vector3(15f, 5f, -8f);
            collider.center = Vector3.up;
            collider.size = new Vector3(1f, 2f, 3f);
            Assert.That(original.transform.position, Is.EqualTo(new Vector3(0f, 2f, 3f)));
            Assert.That(generator.TrySetThickness(2.5f), Is.True);
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.TryGetProjection(collider, out same), Is.True);
            Physics.SyncTransforms();
            Assert.That(same, Is.SameAs(original));
            Assert.That(same.bounds.center, Is.EqualTo(new Vector3(0f, 6f, -8f)));
            Assert.That(same.bounds.size, Is.EqualTo(new Vector3(2.5f, 2f, 3f)));
            Assert.That(generator.Mapping.TryGetProjectionSources(same, out var data), Is.True);
            Assert.That(data[0].SourceDepth, Is.EqualTo(15f));
            generator.transform.position = new Vector3(100f, 50f, -20f);
            generator.transform.localScale = Vector3.one * 2f;
            Assert.That(same.bounds.center, Is.EqualTo(new Vector3(0f, 6f, -8f)));
        }

        [TestCase("collider")]
        [TestCase("object")]
        [TestCase("parent")]
        [TestCase("destroy")]
        [TestCase("trigger")]
        public void InvalidOriginalIsUnboundAndOwnedShapeRemovedOnLifecycleCheck(string action)
        {
            var source = Source();
            var collider = source.GetComponent<Collider>();
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.TryGetProjection(collider, out var representation), Is.True);
            var map = generator.Mapping;
            if (action == "collider") collider.enabled = false;
            if (action == "object") source.gameObject.SetActive(false);
            if (action == "trigger") collider.isTrigger = true;
            if (action == "parent")
            {
                var parent = Create("Parent");
                source.transform.SetParent(parent.transform, true);
                parent.SetActive(false);
            }
            if (action == "destroy") Object.DestroyImmediate(source.gameObject);
            generator.PruneInvalidSources();
            Assert.That(generator.GeneratedCount, Is.Zero);
            Assert.That(representation == null, Is.True);
            Assert.That(map.TryGetProjectionSources(representation, out _), Is.False);
            Assert.That(map.TryGetProjections(collider, out _), Is.False);
        }

        [Test]
        public void RemovalClearAndDisableOnlyDestroyOwnedObjects()
        {
            var source = Source();
            var collider = source.GetComponent<Collider>();
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.True);
            var foreign = Create("Foreign child");
            foreign.transform.SetParent(generator.GeneratedRoot);
            Assert.That(generator.RemoveProjection(collider), Is.True);
            Assert.That(generator.RemoveProjection(collider), Is.False);
            Assert.That(generator.Mapping.TryGetProjections(collider, out _), Is.False);
            Assert.That(generator.RefreshProjections(), Is.True);
            var map = generator.Mapping;
            Assert.That(generator.TryGetProjection(collider, out var representation), Is.True);
            generator.enabled = false;
            Assert.That(generator.GeneratedCount, Is.Zero);
            Assert.That(generator.GeneratedRoot == null, Is.True);
            Assert.That(representation == null, Is.True);
            Assert.That(map.TryGetProjectionSources(representation, out _), Is.False);
            Assert.That(foreign != null, Is.True);
            Assert.That(foreign.transform.parent, Is.Null);
            Assert.That(source != null && collider.enabled, Is.True);
        }

        [TestCase("missing")]
        [TestCase("duplicate")]
        [TestCase("depth")]
        public void InvalidMetadataNeverGeneratesOrReturnsArbitraryOriginal(string action)
        {
            var source = Source();
            var other = Source("B");
            if (action == "missing") Set(source, "surfaceId", " ");
            if (action == "duplicate") Set(other, "surfaceId", "A");
            if (action == "depth") Set(source, "hasProjectionDepth", false);
            var generator = Generator(action == "duplicate" ? new[] { source, other } : new[] { source });
            Assert.That(generator.RefreshProjections(), Is.False);
            Assert.That(generator.GeneratedCount, Is.Zero);
            Assert.That(generator.TryGetProjection(source.GetComponent<Collider>(), out _), Is.False);
        }

        [Test]
        public void UnregisteredRepresentationAndRemovedSourceSetCannotResolve()
        {
            var source = Source();
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.True);
            var token = Create("Foreign token").AddComponent<BoxCollider>();
            Assert.That(generator.Mapping.TryGetProjectionSources(token, out _), Is.False);
            Assert.That(generator.TryGetProjection(source.GetComponent<Collider>(), out var representation), Is.True);
            generator.SetSources(Array.Empty<SupportSurfaceIdentity>());
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(representation == null, Is.True);
            Assert.That(generator.GeneratedCount, Is.Zero);
        }

        [Test]
        public void InvalidRefreshConfigurationClearsPreviouslyEnabledOwnedTerrain()
        {
            var source = Source();
            var generator = Generator(source);
            Assert.That(generator.RefreshProjections(), Is.True);
            generator.SetProjectionCollisionsEnabled(true);
            Assert.That(generator.TryGetProjection(source.GetComponent<Collider>(), out var projected), Is.True);
            var map = generator.Mapping;
            Set(generator, "projectionThickness", 0f);
            Assert.That(generator.RefreshProjections(), Is.False);
            Assert.That(projected == null, Is.True);
            Assert.That(generator.GeneratedCount, Is.Zero);
            Assert.That(map.TryGetProjectionSources(projected, out _), Is.False);
        }
    }
}
