using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class ProjectionDataTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (var go in objects)
                if (go != null) Object.DestroyImmediate(go);
            objects.Clear();
        }

        private GameObject NewObject(string name)
        {
            var go = new GameObject(name);
            objects.Add(go);
            return go;
        }

        private SupportSurfaceIdentity Source(string id, float depth = 3f)
        {
            var go = NewObject("Terrain " + id);
            go.transform.position = new Vector3(depth, 2f, 4f);
            go.AddComponent<BoxCollider>();
            var source = go.AddComponent<SupportSurfaceIdentity>();
            Set(source, "surfaceId", id);
            Set(source, "hasProjectionDepth", true);
            return source;
        }

        private Collider Token() => NewObject("Mapping token (no generated projection)").AddComponent<BoxCollider>();

        private static void Set(SupportSurfaceIdentity identity, string field, object value)
        {
            typeof(SupportSurfaceIdentity).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(identity, value);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UniqueIdsResolveIndependentlyOfCollectionAndHierarchyOrder(bool reverse)
        {
            var a = Source(" A ", -5f);
            var b = Source("B", 9f);
            var map = new ProjectionMapping(reverse ? new[] { b, a } : new[] { a, b, a });
            a.name = "Renamed";
            a.transform.SetSiblingIndex(0);
            Assert.That(map.GetSourceStatus("A", out var found), Is.EqualTo(ProjectionSourceStatus.Valid));
            Assert.That(found, Is.SameAs(a));
            Assert.That(found.SurfaceId, Is.EqualTo("A"));
            Assert.That(map.TryGetSourceDepth("A", out var x), Is.True);
            Assert.That(x, Is.EqualTo(-5f));
            Assert.That(map.TryGetSourceDepth("B", out x), Is.True);
            Assert.That(x, Is.EqualTo(9f));
        }

        [Test]
        public void ExplicitIdAndDepthSurviveSerializedRoundTrip()
        {
            var source = Source("authored.stable-id");
            Set(source, "projectionDepthLocalPoint", new Vector3(2f, 0f, 0f));
            var copy = Source("temporary");
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(source), copy);
            Assert.That(copy.SurfaceId, Is.EqualTo("authored.stable-id"));
            Assert.That(copy.TryGetSourceDepth(out var depth), Is.True);
            Assert.That(depth, Is.EqualTo(5f));
        }

        [Test]
        public void SameYzDifferentDepthsAndCaseSensitiveIdsStayDistinct()
        {
            var a = Source("terrain", -4f);
            var b = Source("Terrain", 7f);
            var map = new ProjectionMapping(new[] { a, b });
            Assert.That(a.transform.position.y, Is.EqualTo(b.transform.position.y));
            Assert.That(a.transform.position.z, Is.EqualTo(b.transform.position.z));
            Assert.That(map.TryGetSourceDepth("terrain", out var first), Is.True);
            Assert.That(map.TryGetSourceDepth("Terrain", out var second), Is.True);
            Assert.That(first, Is.EqualTo(-4f));
            Assert.That(second, Is.EqualTo(7f));
        }

        [Test]
        public void MultipleColliderShapesShareOneSourceAndChildIsNotImplicitlyOwned()
        {
            var source = Source("compound");
            var second = source.gameObject.AddComponent<SphereCollider>();
            var child = NewObject("Separate child");
            child.transform.SetParent(source.transform);
            var childCollider = child.AddComponent<BoxCollider>();
            var map = new ProjectionMapping(new[] { source });
            Assert.That(map.TryGetSourceColliders("compound", out var colliders), Is.True);
            Assert.That(colliders.Count, Is.EqualTo(2));
            Assert.That(colliders, Does.Contain(second));
            foreach (var collider in colliders)
            {
                Assert.That(map.TryGetSourceData(collider, out var data), Is.True);
                Assert.That(data.Identity, Is.SameAs(source));
                Assert.That(data.SourceObject, Is.SameAs(source.gameObject));
                Assert.That(data.SourceId, Is.EqualTo("compound"));
            }
            Assert.That(map.TryGetSourceData(childCollider, out _), Is.False);
            Assert.That(ProjectionSourceData.TryCreate(source, childCollider, out _), Is.False);
        }

        [Test]
        public void ExplicitLocalPointUsesRotatedScaledWorldXInsteadOfBoundsCenter()
        {
            var source = Source("rotated", 5f);
            source.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            source.transform.localScale = new Vector3(2f, 3f, 4f);
            Set(source, "projectionDepthLocalPoint", new Vector3(0f, 0f, 2f));
            var collider = source.GetComponent<BoxCollider>();
            collider.center = new Vector3(1f, 0f, -3f);
            Assert.That(ProjectionSourceData.TryCreate(source, collider, out var data), Is.True);
            Assert.That(data.SourceDepth, Is.EqualTo(13f).Within(0.0001f));
            Assert.That(data.SourceDepth, Is.Not.EqualTo(collider.bounds.center.x).Within(0.01f));
            Assert.That(data.ProjectionPlane.normal, Is.EqualTo(Vector3.right));
            Assert.That(data.ProjectionPlane.ClosestPointOnPlane(new Vector3(20f, 6f, 8f)),
                Is.EqualTo(new Vector3(0f, 6f, 8f)));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("  ")]
        public void MissingIdHasNoProjectionFallbackButStillSupportsGrounding(string id)
        {
            var source = Source(id);
            var collider = source.GetComponent<Collider>();
            var map = new ProjectionMapping(new[] { source });
            Assert.That(map.GetSourceStatus(id, out var found), Is.EqualTo(ProjectionSourceStatus.MissingId));
            Assert.That(found, Is.Null);
            Assert.That(map.TryGetSourceDepth(id, out var depth), Is.False);
            Assert.That(depth, Is.Zero);
            Assert.That(map.TryGetSourceData(collider, out _), Is.False);
            var support = SupportSurfaceIdentity.Describe(collider, Vector3.up, 1, 1, 0f);
            Assert.That(support.IsValid, Is.True);
            Assert.That(support.HasExplicitId, Is.False);
            Assert.That(support.Id, Does.StartWith("hierarchy:"));
            Assert.That(support.SourceIdentity, Is.SameAs(source));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DuplicateIdsIncludingInactiveMalformedCopiesRejectEveryDepth(bool reverse)
        {
            var a = Source("duplicate", -8f);
            var b = Source(" duplicate ", 12f);
            b.gameObject.SetActive(false);
            Set(b, "hasProjectionDepth", false);
            var map = new ProjectionMapping(reverse ? new[] { b, a } : new[] { a, b });
            Assert.That(map.GetSourceStatus("duplicate", out var found), Is.EqualTo(ProjectionSourceStatus.DuplicateId));
            Assert.That(found, Is.Null);
            Assert.That(map.TryGetSourceDepth("duplicate", out var depth), Is.False);
            Assert.That(depth, Is.Zero);
            Assert.That(map.TryGetSourceData(a.GetComponent<Collider>(), out _), Is.False);
            Set(b, "surfaceId", "unique-copy");
            Assert.That(map.TryGetSourceDepth("duplicate", out depth), Is.True);
            Assert.That(depth, Is.EqualTo(-8f));
        }

        [Test]
        public void InstantiatedPrefabLikeCopyMustReceiveDistinctAuthoredId()
        {
            var source = Source("prefab.id");
            var clone = Object.Instantiate(source.gameObject);
            objects.Add(clone);
            var cloneIdentity = clone.GetComponent<SupportSurfaceIdentity>();
            var map = new ProjectionMapping(new[] { source, cloneIdentity });
            Assert.That(map.GetSourceStatus("prefab.id", out _), Is.EqualTo(ProjectionSourceStatus.DuplicateId));
            Set(cloneIdentity, "surfaceId", "prefab.instance-2");
            Assert.That(map.GetSourceStatus("prefab.id", out _), Is.EqualTo(ProjectionSourceStatus.Valid));
            Assert.That(map.GetSourceStatus("prefab.instance-2", out _), Is.EqualTo(ProjectionSourceStatus.Valid));
        }

        [Test]
        public void MissingDepthIsInvalidAndNeverAssumedToBePivotOrBounds()
        {
            var source = Source("no-depth");
            Set(source, "hasProjectionDepth", false);
            Assert.That(new ProjectionMapping(new[] { source }).GetSourceStatus("no-depth", out _),
                Is.EqualTo(ProjectionSourceStatus.InvalidSource));
            Assert.That(source.TryGetSourceDepth(out var depth), Is.False);
            Assert.That(depth, Is.Zero);
        }

        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void NonFiniteDepthReferenceIsRejected(float value)
        {
            var source = Source("bad-depth");
            Set(source, "projectionDepthLocalPoint", new Vector3(value, 0f, 0f));
            Assert.That(source.TryGetSourceDepth(out _), Is.False);
            Assert.That(ProjectionSourceData.TryCreate(source, source.GetComponent<Collider>(), out _), Is.False);
        }

        [Test]
        public void InvalidUnregisteredAndDestroyedReferencesDoNotResolve()
        {
            var source = Source("original");
            var foreign = Source("original");
            var map = new ProjectionMapping(new[] { source, null });
            Assert.That(map.TryGetSourceData(foreign.GetComponent<Collider>(), out _), Is.False);
            Assert.That(map.TryGetSourceData(null, out _), Is.False);
            Assert.That(ProjectionSourceData.TryCreate(null, source.GetComponent<Collider>(), out _), Is.False);
            Assert.That(default(ProjectionSourceData).IsValid, Is.False);
            Assert.That(default(SupportSurface).SourceIdentity, Is.Null);
            Object.DestroyImmediate(source.gameObject);
            Assert.That(map.GetSourceStatus("original", out _), Is.EqualTo(ProjectionSourceStatus.NotFound));
            Assert.That(map.TryGetSourceColliders("original", out var none), Is.False);
            Assert.That(none, Is.Empty);
            Assert.Throws<ArgumentNullException>(() => new ProjectionMapping(null));
        }

        [Test]
        public void RemovedOrAddedShapesAreReadLiveAndOldSnapshotIsInvalidated()
        {
            var source = Source("shapes");
            var map = new ProjectionMapping(new[] { source });
            var extra = source.gameObject.AddComponent<SphereCollider>();
            Assert.That(map.TryGetSourceData(extra, out var old), Is.True);
            Object.DestroyImmediate(extra);
            Assert.That(old.IsValid, Is.False);
            Assert.That(map.TryGetSourceColliders("shapes", out var remaining), Is.True);
            Assert.That(remaining.Count, Is.EqualTo(1));
        }

        [TestCase("collider")]
        [TestCase("object")]
        [TestCase("parent")]
        [TestCase("trigger")]
        public void PhysicalAvailabilityIsIndependentOfStructuralIdentity(string action)
        {
            var source = Source("availability");
            var collider = source.GetComponent<Collider>();
            var map = new ProjectionMapping(new[] { source });
            Assert.That(map.TryGetSourceData(collider, out var data), Is.True);
            if (action == "collider") collider.enabled = false;
            if (action == "object") source.gameObject.SetActive(false);
            if (action == "trigger") collider.isTrigger = true;
            if (action == "parent")
            {
                var parent = NewObject("Inactive parent");
                source.transform.SetParent(parent.transform);
                parent.SetActive(false);
            }
            Assert.That(data.IsValid, Is.True);
            Assert.That(data.IsAvailable, Is.False);
            Assert.That(map.TryGetSourceDepth("availability", out var depth), Is.True);
            Assert.That(depth, Is.EqualTo(3f));
        }

        [Test]
        public void MetadataDisableDoesNotDisablePhysicalShape()
        {
            var source = Source("metadata");
            source.enabled = false;
            Assert.That(ProjectionSourceData.TryCreate(source, source.GetComponent<Collider>(), out var data), Is.True);
            Assert.That(data.IsAvailable, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RepresentationSupportsSeveralSourcesWithStableOrderAndMultipleShapes(bool reverse)
        {
            var a = Source("A", -2f);
            var b = Source("B", 7f);
            var extra = a.gameObject.AddComponent<SphereCollider>();
            var aCollider = a.GetComponent<BoxCollider>();
            var bCollider = b.GetComponent<BoxCollider>();
            var map = new ProjectionMapping(new[] { b, a });
            var token = Token();
            token.enabled = false;
            var order = new Collider[] { extra, bCollider, aCollider, extra };
            Assert.That(map.TryBindProjection(token, reverse ? order.Reverse() : order), Is.True);
            Assert.That(map.TryGetProjectionSources(token, out var data), Is.True);
            Assert.That(data.Select(x => x.SourceId), Is.EqualTo(new[] { "A", "A", "B" }));
            Assert.That(data.Select(x => x.SourceCollider), Is.EqualTo(new Collider[] { aCollider, extra, bCollider }));
            Assert.That(data.Select(x => x.SourceDepth), Is.EqualTo(new[] { -2f, -2f, 7f }));
            Assert.That(map.UnbindProjection(token), Is.True);
            Assert.That(map.TryGetProjectionSources(token, out data), Is.False);
            Assert.That(data, Is.Empty);
        }

        [Test]
        public void FailedReplacementPreservesOldBindingAndOriginalCannotBeRepresentation()
        {
            var source = Source("A");
            var collider = source.GetComponent<Collider>();
            var map = new ProjectionMapping(new[] { source });
            var token = Token();
            Assert.That(map.TryBindProjection(token, new[] { collider }), Is.True);
            Assert.That(map.TryBindProjection(token, new[] { collider, null }), Is.False);
            Assert.That(map.TryBindProjection(token, Array.Empty<Collider>()), Is.False);
            Assert.That(map.TryBindProjection(token, null), Is.False);
            Assert.That(map.TryBindProjection(null, new[] { collider }), Is.False);
            Assert.That(map.TryBindProjection(collider, new[] { collider }), Is.False);
            Assert.That(map.TryGetProjectionSources(token, out var data), Is.True);
            Assert.That(data.Single().Identity, Is.SameAs(source));
        }

        [TestCase("id")]
        [TestCase("depth")]
        [TestCase("identity")]
        [TestCase("duplicate")]
        public void ChangedOriginalCannotSilentlyRedirectExistingBinding(string action)
        {
            var source = Source("A");
            var other = Source("B");
            var collider = source.GetComponent<Collider>();
            var map = new ProjectionMapping(new[] { source, other });
            var token = Token();
            Assert.That(map.TryBindProjection(token, new[] { collider }), Is.True);
            if (action == "id") Set(source, "surfaceId", "new-id");
            if (action == "depth") source.transform.position += Vector3.right;
            if (action == "identity") Object.DestroyImmediate(source);
            if (action == "duplicate") Set(other, "surfaceId", "A");
            Assert.That(map.TryGetProjectionSources(token, out var data), Is.False);
            Assert.That(data, Is.Empty);
            if (action == "id" || action == "depth")
            {
                Assert.That(map.TryBindProjection(token, new[] { collider }), Is.True);
                Assert.That(map.TryGetProjectionSources(token, out data), Is.True);
            }
        }

        [Test]
        public void DestroyedRepresentationCanBeExplicitlyUnbound()
        {
            var source = Source("A");
            var map = new ProjectionMapping(new[] { source });
            var token = Token();
            Assert.That(map.TryBindProjection(token, source.GetSourceColliders()), Is.True);
            Object.DestroyImmediate(token.gameObject);
            Assert.That(map.TryGetProjectionSources(token, out _), Is.False);
            Assert.That(map.UnbindProjection(token), Is.True);
        }

        [Test]
        public void SupportSurfaceBridgeReusesIdWithoutChangingSelectionDepthMetric()
        {
            var source = Source("same-id", 6f);
            Set(source, "projectionDepthLocalPoint", Vector3.right * 20f);
            var collider = source.GetComponent<Collider>();
            var support = SupportSurfaceIdentity.Describe(collider, Vector3.up, 2, 3, 0f);
            var map = new ProjectionMapping(new[] { support.SourceIdentity });
            Assert.That(map.TryGetSourceData(support.Collider, out var data), Is.True);
            Assert.That(data.SourceId, Is.EqualTo(support.Id));
            Assert.That(data.SourceDepth, Is.EqualTo(26f));
            Assert.That(support.DepthDistance, Is.EqualTo(Mathf.Abs(collider.bounds.center.x)));
            Assert.That(support.SupportedSampleCount, Is.EqualTo(2));
        }
    }
}
