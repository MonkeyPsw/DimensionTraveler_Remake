using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class ProjectionGenerationPhysicsTests
    {
        private const float Delta = 0.02f;
        private Scene scene;
        private PhysicsScene physics;
        private SupportSurfaceIdentity source;
        private WorldProjectionGenerator generator;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.CreateScene("Projection generation " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            source = CreateSource("A", 6f);
            generator = Create("Projection owner").AddComponent<WorldProjectionGenerator>();
            generator.SetSources(new[] { source });
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (generator != null) generator.ClearProjections();
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        private GameObject Create(string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        private SupportSurfaceIdentity CreateSource(string id, float x)
        {
            var go = Create("Original " + id);
            go.transform.position = new Vector3(x, -0.5f, 0f);
            go.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, 8f);
            var identity = go.AddComponent<SupportSurfaceIdentity>();
            typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(identity, id);
            typeof(SupportSurfaceIdentity).GetField("hasProjectionDepth", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(identity, true);
            return identity;
        }

        private Rigidbody Body(float x = 0f)
        {
            var go = Create("Falling body");
            go.transform.position = new Vector3(x, 3f, 0f);
            go.AddComponent<CapsuleCollider>().height = 2f;
            var body = go.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            go.AddComponent<ProjectionContactWitness>();
            return body;
        }

        private BoxCollider Generate()
        {
            Assert.That(generator.RefreshProjections(), Is.True, generator.LastReport);
            Assert.That(generator.TryGetProjection(source.GetComponent<BoxCollider>(), out var projected), Is.True);
            Physics.SyncTransforms();
            return projected;
        }

        [Test]
        public void EnabledMappedProjectionIsQueryableButBlocksNoContactsByDefault()
        {
            var projected = Generate();
            Assert.That(projected.enabled && projected.gameObject.activeInHierarchy, Is.True);
            Assert.That(projected.bounds.center, Is.EqualTo(new Vector3(0f, -0.5f, 0f)));
            Assert.That(projected.bounds.size, Is.EqualTo(new Vector3(1f, 1f, 8f)));
            Assert.That(generator.Mapping.TryGetProjectionSources(projected, out var data), Is.True);
            Assert.That(data[0].IsAvailable, Is.True);
            Assert.That(physics.Raycast(Vector3.up * 3f, Vector3.down, out var hit, 8f, 1 << 2), Is.True);
            Assert.That(hit.collider, Is.SameAs(projected));
            Assert.That(physics.Raycast(Vector3.up * 3f, Vector3.down, out _, 8f, Physics.DefaultRaycastLayers), Is.False);
            var body = Body();
            var detector = body.gameObject.AddComponent<GroundDetector>();
            for (var i = 0; i < 100; i++)
            {
                generator.PruneInvalidSources();
                detector.PreparePhysicsStep();
                physics.Simulate(Delta);
                Assert.That(detector.IsGrounded, Is.False);
                Assert.That(detector.State.Probe.HasCandidate, Is.False);
            }
            Assert.That(body.position.y, Is.LessThan(-5f));
            Assert.That(body.GetComponent<ProjectionContactWitness>().Contacts, Has.No.Member(projected));
            Assert.That(projected.enabled, Is.True);
        }

        [Test]
        public void ExplicitCollisionActivationProducesRealContactAndCanBeRevoked()
        {
            var projected = Generate();
            Assert.That(generator.SetProjectionCollisionsEnabled(true), Is.True);
            Assert.That(projected.gameObject.layer, Is.EqualTo(LayerMask.NameToLayer("WorldProjection")));
            Assert.That(projected.excludeLayers.value, Is.Zero);
            var body = Body();
            var witness = body.GetComponent<ProjectionContactWitness>();
            for (var i = 0; i < 100; i++) physics.Simulate(Delta);
            Assert.That(witness.Contacts, Does.Contain(projected));
            Assert.That(body.position.y, Is.EqualTo(1f).Within(0.03f));
            Assert.That(generator.Mapping.TryGetProjectionSources(projected, out var data), Is.True);
            Assert.That(data[0].SourceDepth, Is.EqualTo(6f));
            Assert.That(generator.SetProjectionCollisionsEnabled(false), Is.True);
            body.WakeUp();
            for (var i = 0; i < 100; i++) physics.Simulate(Delta);
            Assert.That(body.position.y, Is.LessThan(-5f));
            Assert.That(projected.enabled, Is.True);
        }

        [Test]
        public void DifferentDepthsAndMultipleBoxesKeepSeparateShapesAndBidirectionalBindings()
        {
            var second = source.gameObject.AddComponent<BoxCollider>();
            second.center = new Vector3(1f, 2f, 3f);
            second.size = new Vector3(3f, 2f, 4f);
            var other = CreateSource("B", -12f);
            generator.SetSources(new[] { other, source, source });
            Generate();
            Assert.That(generator.GeneratedCount, Is.EqualTo(3));
            foreach (var identity in new[] { source, other })
            foreach (var collider in identity.GetSourceColliders())
            {
                Assert.That(generator.TryGetProjection(collider, out var projected), Is.True);
                Assert.That(projected.transform.position.x, Is.Zero);
                Assert.That(projected.bounds.center.y, Is.EqualTo(collider.bounds.center.y));
                Assert.That(projected.bounds.center.z, Is.EqualTo(collider.bounds.center.z));
                Assert.That(projected.bounds.size.y, Is.EqualTo(collider.bounds.size.y));
                Assert.That(projected.bounds.size.z, Is.EqualTo(collider.bounds.size.z));
                Assert.That(generator.Mapping.TryGetProjectionSources(projected, out var data), Is.True);
                Assert.That(data.Single().SourceCollider, Is.SameAs(collider));
                Assert.That(data.Single().SourceId, Is.EqualTo(identity.SurfaceId));
                Assert.That(generator.Mapping.TryGetProjections(collider, out var reverse), Is.True);
                Assert.That(reverse, Is.EqualTo(new[] { projected }));
            }
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ExistingPlayerGroundMovementAndJumpContinueOnOriginalTerrain(PlayerMovementMode mode)
        {
            source.transform.position = new Vector3(0f, -0.5f, 0f);
            source.GetComponent<BoxCollider>().size = new Vector3(12f, 1f, 12f);
            var matrix = source.transform.localToWorldMatrix;
            var projected = Generate();
            var body = Body();
            var motor = body.gameObject.AddComponent<PlayerMotor>();
            motor.enabled = false;
            motor.MovementMode = mode;
            motor.MovementCamera = Create("Camera reference").transform;
            var detector = body.GetComponent<GroundDetector>();
            var witness = body.GetComponent<ProjectionContactWitness>();
            for (var i = 0; i < 150 && !detector.IsGrounded; i++) Step(motor);
            Assert.That(detector.IsGrounded, Is.True);
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(detector.State.SupportSurface.Collider, Is.SameAs(source.GetComponent<BoxCollider>()));
            Assert.That(witness.Contacts, Does.Contain(source.GetComponent<BoxCollider>()));
            Assert.That(witness.Contacts, Has.No.Member(projected));
            var forward = mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up;
            for (var i = 0; i < 20; i++) Step(motor, forward);
            Assert.That(body.position.z, Is.GreaterThan(0.5f));
            motor.SetJumpInput(true);
            motor.Simulate(Vector2.zero, Delta);
            Assert.That(body.linearVelocity.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 2.2f)).Within(0.001f));
            Assert.That(detector.State.SupportSurface.IsValid, Is.False);
            physics.Simulate(Delta);
            for (var i = 0; i < 160 && !detector.IsGrounded; i++) Step(motor);
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(source.transform.localToWorldMatrix, Is.EqualTo(matrix));
            Assert.That(projected.enabled && !projected.isTrigger, Is.True);
        }

        private void Step(PlayerMotor motor, Vector2 input = default)
        {
            generator.PruneInvalidSources();
            motor.Simulate(input, Delta);
            physics.Simulate(Delta);
        }

        [UnityTest]
        public IEnumerator DisabledSourceIsRemovedBeforePhysicsAndReactivationRequiresExplicitRefresh()
        {
            var projected = Generate();
            generator.SetProjectionCollisionsEnabled(true);
            var map = generator.Mapping;
            source.GetComponent<Collider>().enabled = false;
            generator.PruneInvalidSources();
            Assert.That(projected.gameObject.activeInHierarchy, Is.False);
            Assert.That(map.TryGetProjectionSources(projected, out _), Is.False);
            Assert.That(generator.GeneratedCount, Is.Zero);
            yield return null;
            Assert.That(projected == null, Is.True);
            source.GetComponent<Collider>().enabled = true;
            generator.PruneInvalidSources();
            Assert.That(generator.GeneratedCount, Is.Zero);
            Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.GeneratedCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator AutomaticFixedStagePrunesInactiveSourceWithoutSceneScan()
        {
            var projected = Generate();
            source.gameObject.SetActive(false);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.That(generator.GeneratedCount, Is.Zero);
            Assert.That(projected == null, Is.True);
        }

        [UnityTest]
        public IEnumerator DeferredOriginalDestructionAndOwnerDestructionUnbindEveryRepresentation()
        {
            var projected = Generate();
            var map = generator.Mapping;
            Object.Destroy(source.gameObject);
            yield return null;
            generator.PruneInvalidSources();
            Assert.That(map.TryGetProjectionSources(projected, out _), Is.False);
            yield return null;
            Assert.That(projected == null, Is.True);
            source = CreateSource("B", 8f);
            generator.SetSources(new[] { source });
            projected = Generate();
            map = generator.Mapping;
            var root = generator.GeneratedRoot;
            Object.Destroy(generator);
            yield return null;
            Assert.That(map.TryGetProjectionSources(projected, out _), Is.False);
            yield return null;
            Assert.That(projected == null && root == null, Is.True);
            Assert.That(source != null && source.GetComponent<Collider>().enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator RepeatedCreationRefreshClearAndReenableLeaveNoOwnedObjectLeaks()
        {
            for (var iteration = 0; iteration < 4; iteration++)
            {
                var first = Generate();
                Assert.That(generator.RefreshProjections(), Is.True);
                Assert.That(generator.TryGetProjection(source.GetComponent<Collider>(), out var same), Is.True);
                Assert.That(same, Is.SameAs(first));
                Assert.That(generator.GeneratedCount, Is.EqualTo(1));
                generator.ClearProjections();
                Assert.That(first.gameObject.activeInHierarchy, Is.False);
                yield return null;
                Assert.That(first == null, Is.True);
                Assert.That(scene.GetRootGameObjects().Any(go => go.name.StartsWith("ProjectedGeometry_")), Is.False);
            }
            Generate();
            generator.SetProjectionCollisionsEnabled(true);
            generator.enabled = false;
            yield return null;
            Assert.That(generator.GeneratedCount, Is.Zero);
            generator.enabled = true;
            Assert.That(generator.GeneratedCount, Is.EqualTo(1));
            Assert.That(generator.CollisionsEnabled, Is.False);
        }

        [Test]
        public void ExplicitRefreshUpdatesWorldGeometryWithoutChangingOriginalCollider()
        {
            var projected = Generate();
            var original = source.GetComponent<BoxCollider>();
            original.center = new Vector3(2f, 1f, 3f);
            source.transform.localScale = new Vector3(2f, 3f, 4f);
            var matrix = source.transform.localToWorldMatrix;
            var center = original.center;
            var size = original.size;
            generator.TrySetThickness(2f);
            Assert.That(generator.RefreshProjections(), Is.True);
            Physics.SyncTransforms();
            Assert.That(projected.bounds.center, Is.EqualTo(new Vector3(0f, 2.5f, 12f)));
            Assert.That(projected.bounds.size, Is.EqualTo(new Vector3(2f, 3f, 32f)));
            Assert.That(original.center, Is.EqualTo(center));
            Assert.That(original.size, Is.EqualTo(size));
            Assert.That(source.transform.localToWorldMatrix, Is.EqualTo(matrix));
            Assert.That(original.enabled && !original.isTrigger, Is.True);
        }

        [UnityTest]
        public IEnumerator RemovingOneCompoundColliderOnlyRemovesItsProjection()
        {
            var extra = source.gameObject.AddComponent<BoxCollider>();
            extra.center = Vector3.up * 2f;
            Generate();
            Assert.That(generator.GeneratedCount, Is.EqualTo(2));
            Assert.That(generator.TryGetProjection(extra, out var projectedExtra), Is.True);
            Object.Destroy(extra);
            yield return null;
            generator.PruneInvalidSources();
            yield return null;
            Assert.That(projectedExtra == null, Is.True);
            Assert.That(generator.GeneratedCount, Is.EqualTo(1));
            Assert.That(generator.TryGetProjection(source.GetComponent<BoxCollider>(), out _), Is.True);
            Assert.That(generator.Mapping.TryGetProjections(extra, out _), Is.False);
        }
    }

    public sealed class ProjectionContactWitness : MonoBehaviour
    {
        public readonly HashSet<Collider> Contacts = new HashSet<Collider>();
        private void OnCollisionEnter(Collision collision) => Contacts.Add(collision.collider);
        private void OnCollisionStay(Collision collision) => Contacts.Add(collision.collider);
    }
}
