using System.Collections.Generic;
using System.Reflection;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class ProjectionGroundingTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();
        private WorldProjectionGenerator generator;

        private SupportSurfaceIdentity Source(string id, float x)
        {
            var go = new GameObject("Source " + id);
            objects.Add(go);
            go.transform.position = new Vector3(x, -0.5f, 0f);
            go.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, 8f);
            var identity = go.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", id);
            Set(identity, "hasProjectionDepth", true);
            return identity;
        }

        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        private void Generate(params SupportSurfaceIdentity[] sources)
        {
            var go = new GameObject("Projection owner");
            objects.Add(go);
            generator = go.AddComponent<WorldProjectionGenerator>();
            generator.SetSources(sources);
            Assert.That(generator.RefreshProjections(), Is.True, generator.LastReport);
            Assert.That(generator.SetProjectionCollisionsEnabled(true), Is.True);
            Physics.SyncTransforms();
        }

        private SupportSurface Surface(Collider original, int supported = 13, int total = 13)
        {
            Assert.That(generator.TryGetProjection(original, out var projection), Is.True);
            var link = projection.GetComponent<ProjectionColliderLink>();
            Assert.That(link.TryGetContactSource(out var source), Is.True);
            return new SupportSurface(projection, link, source, Vector3.up, supported, total, 0f);
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        [Test]
        public void ProjectionContactKeepsPhysicalColliderAndExplicitOriginalDepthSeparate()
        {
            var identity = Source("terrain.a", -5f);
            Set(identity, "projectionDepthLocalPoint", Vector3.right * 2f);
            Generate(identity);
            var original = identity.GetComponent<Collider>();
            var support = Surface(original);
            Assert.That(support.IsProjected && support.IsValid && support.HasValidSourceMapping, Is.True);
            Assert.That(support.Collider, Is.Not.SameAs(original));
            Assert.That(support.Collider.transform.position.x, Is.Zero);
            Assert.That(support.SourceCollider, Is.SameAs(original));
            Assert.That(support.SourceIdentity, Is.SameAs(identity));
            Assert.That(support.Id, Is.EqualTo(identity.SurfaceId));
            Assert.That(support.TryGetSourceDepth(out var depth), Is.True);
            Assert.That(depth, Is.EqualTo(-3f));
            Assert.That(support.DepthDistance, Is.EqualTo(5f), "Preserve the original bounds-center ranking rule.");
            Assert.That(support.ColliderKey, Is.EqualTo(SupportSurfaceIdentity.GetColliderKey(original)));
        }

        [Test]
        public void CompoundOriginalSharesIdButKeepsDistinctPhysicalSourceKeys()
        {
            var identity = Source("compound", 7f);
            var extra = identity.gameObject.AddComponent<BoxCollider>();
            extra.center = Vector3.forward * 2f;
            Generate(identity);
            var first = Surface(identity.GetComponent<BoxCollider>());
            var second = Surface(extra);
            Assert.That(first.Id, Is.EqualTo(second.Id));
            Assert.That(first.Collider, Is.Not.SameAs(second.Collider));
            Assert.That(first.ColliderKey, Is.Not.EqualTo(second.ColliderKey));
            Assert.That(second.SourceCollider, Is.SameAs(extra));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OriginalKeysAndExistingSelectorRemainStableAcrossProjectionRegistrationOrder(bool reverse)
        {
            var a = Source("A", -5f);
            var b = Source("B", 5f);
            Generate(reverse ? new[] { b, a } : new[] { a, b });
            var sa = Surface(a.GetComponent<Collider>(), 6);
            var sb = Surface(b.GetComponent<Collider>(), 6);
            var candidates = reverse ? new[] { sb, sa } : new[] { sa, sb };
            Assert.That(SupportSurfaceSelector.Select(candidates, null, 0.15f).Id, Is.EqualTo("A"));
            sb = Surface(b.GetComponent<Collider>(), 7);
            Assert.That(SupportSurfaceSelector.Select(new[] { sb, sa }, sa.Collider, 0.15f).Id, Is.EqualTo("A"));
            sb = Surface(b.GetComponent<Collider>(), 8);
            Assert.That(SupportSurfaceSelector.Select(new[] { sa, sb }, sa.Collider, 0.15f).Id, Is.EqualTo("B"));
            generator.Mapping.UnbindProjection(sb.Collider);
            Assert.That(SupportSurfaceSelector.Select(new[] { sb, sa }, sb.Collider, 0.15f).Id, Is.EqualTo("A"));
        }

        [TestCase("missingId")]
        [TestCase("duplicateId")]
        [TestCase("depth")]
        [TestCase("originalInactive")]
        [TestCase("projectionDisabled")]
        [TestCase("projectionDestroyed")]
        [TestCase("unmap")]
        [TestCase("clear")]
        public void InvalidMappingCannotLeaveLiveOriginalReferencesInProjectedSupport(string action)
        {
            var a = Source("A", -5f);
            var b = Source("B", 5f);
            Generate(a, b);
            var support = Surface(a.GetComponent<Collider>());
            if (action == "missingId") Set(a, "surfaceId", " ");
            if (action == "duplicateId") Set(b, "surfaceId", "A");
            if (action == "depth") Set(a, "hasProjectionDepth", false);
            if (action == "originalInactive") a.gameObject.SetActive(false);
            if (action == "projectionDisabled") support.Collider.enabled = false;
            if (action == "projectionDestroyed") Object.DestroyImmediate(support.Collider);
            if (action == "unmap") generator.Mapping.UnbindProjection(support.Collider);
            if (action == "clear") generator.ClearProjections();
            Assert.That(support.IsValid, Is.False);
            Assert.That(support.HasValidSourceMapping, Is.False);
            Assert.That(support.SourceCollider, Is.Null);
            Assert.That(support.SourceIdentity, Is.Null);
            Assert.That(support.TryGetSourceDepth(out _), Is.False);
        }

        [Test]
        public void MultipleOriginalsInOneRepresentationAreRejectedRatherThanInventingSelectionPolicy()
        {
            var a = Source("A", -5f);
            var b = Source("B", 5f);
            Generate(a, b);
            var support = Surface(a.GetComponent<Collider>());
            Assert.That(generator.Mapping.TryBindProjection(support.Collider,
                new[] { a.GetComponent<Collider>(), b.GetComponent<Collider>() }), Is.True);
            Assert.That(support.Collider.GetComponent<ProjectionColliderLink>().TryGetContactSource(out _), Is.False);
            Assert.That(support.IsValid, Is.False);
        }

        [Test]
        public void DormantProjectionCanResolveMetadataButCannotSupplyContactSupport()
        {
            var a = Source("A", -5f);
            Generate(a);
            var support = Surface(a.GetComponent<Collider>());
            var link = support.Collider.GetComponent<ProjectionColliderLink>();
            generator.SetProjectionCollisionsEnabled(false);
            Assert.That(link.TryGetSourceData(out var source), Is.True);
            Assert.That(source.SourceDepth, Is.EqualTo(-5f));
            Assert.That(link.TryGetContactSource(out _), Is.False);
            Assert.That(support.IsValid, Is.False);
        }
    }
}
