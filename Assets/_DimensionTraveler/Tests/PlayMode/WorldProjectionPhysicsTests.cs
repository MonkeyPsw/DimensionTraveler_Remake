using System;
using System.Collections;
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
    public class WorldProjectionPhysicsTests
    {
        private const float Delta = 0.02f;
        private Scene scene;
        private PhysicsScene physics;
        private SupportSurfaceIdentity source;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.CreateScene("Projection source " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            source = CreateSource("A", 0f);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        private GameObject CreateObject(string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        private SupportSurfaceIdentity CreateSource(string id, float x)
        {
            var go = CreateObject(id);
            go.transform.position = new Vector3(x, -0.5f, 0f);
            go.transform.localScale = new Vector3(12f, 1f, 12f);
            go.AddComponent<BoxCollider>();
            var identity = go.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", id);
            Set(identity, "hasProjectionDepth", true);
            return identity;
        }

        private static void Set(SupportSurfaceIdentity identity, string field, object value)
        {
            typeof(SupportSurfaceIdentity).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(identity, value);
        }

        [Test]
        public void RealCompoundObjectResolvesOneIdentityAndDistinctSourceDepths()
        {
            var second = source.gameObject.AddComponent<SphereCollider>();
            var other = CreateSource("B", 10f);
            var map = new ProjectionMapping(new[] { other, source });
            Assert.That(map.TryGetSourceColliders("A", out var colliders), Is.True);
            Assert.That(colliders.Count, Is.EqualTo(2));
            foreach (var collider in colliders)
            {
                Assert.That(map.TryGetSourceData(collider, out var data), Is.True);
                Assert.That(data.SourceId, Is.EqualTo("A"));
                Assert.That(data.Identity, Is.SameAs(source));
                Assert.That(data.IsAvailable, Is.True);
            }
            Assert.That(map.TryGetSourceData(second, out _), Is.True);
            Assert.That(map.TryGetSourceDepth("B", out var x), Is.True);
            Assert.That(x, Is.EqualTo(10f));
            Assert.That(source.transform.position.y, Is.EqualTo(other.transform.position.y));
            Assert.That(source.transform.position.z, Is.EqualTo(other.transform.position.z));
        }

        [UnityTest]
        public IEnumerator DisableAndDeferredRemovalNeverLeaveUsableHistoricalShape()
        {
            var extra = source.gameObject.AddComponent<SphereCollider>();
            var map = new ProjectionMapping(new[] { source });
            Assert.That(map.TryGetSourceData(extra, out var old), Is.True);
            extra.enabled = false;
            Assert.That(old.IsValid, Is.True);
            Assert.That(old.IsAvailable, Is.False);
            extra.enabled = true;
            Assert.That(old.IsAvailable, Is.True);
            Object.Destroy(extra);
            yield return null;
            Assert.That(extra == null, Is.True);
            Assert.That(old.IsValid, Is.False);
            Assert.That(map.TryGetSourceData(extra, out _), Is.False);
            Assert.That(map.TryGetSourceColliders("A", out var remaining), Is.True);
            Assert.That(remaining.Count, Is.EqualTo(1));
            source.gameObject.SetActive(false);
            Assert.That(map.TryGetSourceData(remaining[0], out var inactive), Is.True);
            Assert.That(inactive.IsValid, Is.True);
            Assert.That(inactive.IsAvailable, Is.False);
            source.gameObject.SetActive(true);
            Assert.That(inactive.IsAvailable, Is.True);
            Object.Destroy(source.gameObject);
            yield return null;
            Assert.That(inactive.IsValid, Is.False);
            Assert.That(map.TryGetSourceDepth("A", out _), Is.False);
        }

        [Test]
        public void RepeatedReadsAndRepresentationBindingPreserveAllOriginalGeometry()
        {
            source.transform.rotation = Quaternion.Euler(5f, 25f, 10f);
            Set(source, "projectionDepthLocalPoint", new Vector3(0.3f, 0.5f, -0.4f));
            var collider = source.GetComponent<BoxCollider>();
            collider.center = new Vector3(0.2f, 0.1f, -0.3f);
            collider.size = new Vector3(0.8f, 1.2f, 1.5f);
            var extra = source.gameObject.AddComponent<SphereCollider>();
            extra.radius = 0.3f;
            var token = CreateObject("Disabled mapping token").AddComponent<BoxCollider>();
            token.enabled = false;
            var matrix = source.transform.localToWorldMatrix;
            var position = source.transform.position;
            var rotation = source.transform.rotation;
            var scale = source.transform.localScale;
            var center = collider.center;
            var size = collider.size;
            var bounds = collider.bounds;
            var layer = source.gameObject.layer;
            var beforeCount = scene.GetRootGameObjects().Sum(x => x.GetComponentsInChildren<Collider>(true).Length);
            var map = new ProjectionMapping(new[] { source });
            Assert.That(map.TryBindProjection(token, new Collider[] { extra, collider }), Is.True);
            for (var i = 0; i < 30; i++)
            {
                physics.Simulate(Delta);
                Assert.That(map.TryGetSourceData(collider, out _), Is.True);
                Assert.That(map.TryGetSourceDepth("A", out _), Is.True);
                Assert.That(map.TryGetProjectionSources(token, out var data), Is.True);
                Assert.That(data.Count, Is.EqualTo(2));
            }
            Assert.That(source.transform.localToWorldMatrix, Is.EqualTo(matrix));
            Assert.That(source.transform.position, Is.EqualTo(position));
            Assert.That(source.transform.rotation, Is.EqualTo(rotation));
            Assert.That(source.transform.localScale, Is.EqualTo(scale));
            Assert.That(collider.center, Is.EqualTo(center));
            Assert.That(collider.size, Is.EqualTo(size));
            Assert.That(collider.bounds, Is.EqualTo(bounds));
            Assert.That(collider.enabled && !collider.isTrigger, Is.True);
            Assert.That(extra.radius, Is.EqualTo(0.3f));
            Assert.That(source.gameObject.layer, Is.EqualTo(layer));
            Assert.That(scene.GetRootGameObjects().Sum(x => x.GetComponentsInChildren<Collider>(true).Length),
                Is.EqualTo(beforeCount));
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void RealGroundSelectionMovementAndJumpIgnoreProjectionDepth(PlayerMovementMode mode)
        {
            // The authored support depth deliberately differs from the current physical center.
            Set(source, "projectionDepthLocalPoint", Vector3.right * 0.25f);
            var map = new ProjectionMapping(new[] { source });
            var player = CreateObject("Player");
            player.transform.position = Vector3.up * 3f;
            player.AddComponent<CapsuleCollider>().height = 2f;
            var body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            var motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;
            motor.MovementMode = mode;
            motor.MovementCamera = CreateObject("Camera reference").transform;
            var detector = player.GetComponent<GroundDetector>();
            for (var i = 0; i < 150 && !detector.IsGrounded; i++)
            {
                motor.Simulate(Vector2.zero, Delta);
                physics.Simulate(Delta);
            }
            Assert.That(detector.IsGrounded, Is.True);
            var support = detector.State.SupportSurface;
            Assert.That(support.SourceIdentity, Is.SameAs(source));
            Assert.That(map.TryGetSourceData(support.Collider, out var data), Is.True);
            Assert.That(data.SourceId, Is.EqualTo(support.Id));
            Assert.That(data.SourceDepth, Is.EqualTo(3f));
            Assert.That(body.position.x, Is.EqualTo(0f).Within(0.001f));
            var forward = mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up;
            for (var i = 0; i < 20; i++)
            {
                motor.Simulate(forward, Delta);
                // Motor's 6m/s target is observed before PhysX applies contact friction.
                if (i == 19)
                    Assert.That(body.linearVelocity.z, Is.EqualTo(6f).Within(0.01f));
                physics.Simulate(Delta);
                Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            }
            Assert.That(body.position.z, Is.GreaterThan(0.5f));
            motor.SetJumpInput(true);
            motor.Simulate(Vector2.zero, Delta);
            Assert.That(body.linearVelocity.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 2.2f)).Within(0.001f));
            Assert.That(detector.State.SupportSurface.IsValid, Is.False);
            physics.Simulate(Delta);
            for (var i = 0; i < 160 && !detector.IsGrounded; i++)
            {
                motor.Simulate(Vector2.zero, Delta);
                physics.Simulate(Delta);
            }
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(body.position.x, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void DuplicateRuntimeCloneNeverReturnsArbitraryDepth()
        {
            var clone = Object.Instantiate(source.gameObject);
            SceneManager.MoveGameObjectToScene(clone, scene);
            clone.transform.position += Vector3.right * 15f;
            var map = new ProjectionMapping(new[] { clone.GetComponent<SupportSurfaceIdentity>(), source });
            Assert.That(map.GetSourceStatus("A", out var found), Is.EqualTo(ProjectionSourceStatus.DuplicateId));
            Assert.That(found, Is.Null);
            Assert.That(map.TryGetSourceDepth("A", out _), Is.False);
        }
    }
}
