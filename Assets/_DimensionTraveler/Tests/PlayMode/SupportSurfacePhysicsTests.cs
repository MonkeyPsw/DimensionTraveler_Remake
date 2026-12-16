using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class SupportSurfacePhysicsTests
    {
        private const float DeltaTime = 0.02f;
        private Scene scene;
        private PhysicsScene physics;
        private GameObject floorA;
        private GameObject floorB;
        private Rigidbody body;
        private PlayerMotor motor;
        private GroundDetector detector;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.CreateScene("Support Selection " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            floorA = Floor("Floor A", "A", new Vector3(0f, -0.5f, 0f), new Vector3(12f, 1f, 12f));
            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.position = Vector3.up * 3f;
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;
            detector = player.GetComponent<GroundDetector>();
            var camera = new GameObject("Camera reference");
            SceneManager.MoveGameObjectToScene(camera, scene);
            motor.MovementCamera = camera.transform;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        private GameObject Floor(string name, string id, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.name = name;
            go.transform.position = position;
            go.transform.localScale = scale;
            SetId(go, id);
            return go;
        }

        private static void SetId(GameObject go, string id)
        {
            var metadata = go.GetComponent<SupportSurfaceIdentity>() ?? go.AddComponent<SupportSurfaceIdentity>();
            typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(metadata, id);
        }

        private void Step(Vector2 input = default)
        {
            motor.Simulate(input, DeltaTime);
            physics.Simulate(DeltaTime);
            CheckConsistency();
        }

        private GroundState CheckConsistency()
        {
            var state = detector.State;
            Assert.That(state.IsGrounded, Is.EqualTo(state.SupportSurface.IsValid));
            Assert.That(state.GroundCollider, Is.EqualTo(state.SupportSurface.Collider));
            Assert.That(state.GroundNormal, Is.EqualTo(state.SupportSurface.Normal));
            return state;
        }

        private void Land()
        {
            for (var i = 0; i < 150 && !detector.IsGrounded; i++) Step();
            Assert.That(detector.IsGrounded, Is.True, "Real Rigidbody contact must establish support.");
            Step();
            Step();
        }

        private void Pair(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            floorA.transform.position = new Vector3(0f, -0.5f, -2f);
            floorA.transform.localScale = new Vector3(8f, 1f, 4f);
            floorB = Floor("Floor B", "B", new Vector3(0f, -0.5f, 2f), new Vector3(8f, 1f, 4f));
            body.position = new Vector3(0f, 3f, -0.1f);
            Land();
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void SingleSurfaceJumpAndLandingKeepSnapshotAndMotorConsistent(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            Land();
            var saved = detector.State;
            Assert.That(saved.SupportSurface.Collider, Is.EqualTo(floorA.GetComponent<Collider>()));
            Assert.That(saved.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(saved.SupportSurface.SupportRatio, Is.EqualTo(1f));
            Assert.That(saved.SupportSurface.SampleCount, Is.EqualTo(13));
            Assert.That(saved.SupportSurface.Transform, Is.EqualTo(floorA.transform));
            motor.SetJumpInput(true);
            motor.Simulate(Vector2.zero, DeltaTime);
            Assert.That(CheckConsistency().SupportSurface.IsValid, Is.False);
            Assert.That(motor.IsGrounded, Is.False);
            Assert.That(saved.SupportSurface.IsValid, Is.True);
            Assert.That(saved.SupportSurface.Id, Is.EqualTo("A"));
            physics.Simulate(DeltaTime);
            Land();
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(0.1f));
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void BoundaryJitterRetainsIncumbentAndSustainedMovementChangesItOnce(PlayerMovementMode mode)
        {
            Pair(mode);
            for (var i = 0; i < 16; i++)
            {
                // Move at most 0.01m per real step: both upward contact manifolds remain valid.
                var target = i < 10 ? -0.09f + i * 0.01f : (i % 2 == 0 ? 0.005f : -0.005f);
                body.position = new Vector3(0f, body.position.y, target);
                body.linearVelocity = Vector3.zero;
                Step();
                Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            }
            var switches = 0;
            var last = "A";
            for (var i = 0; i < 80 && body.position.z < 1f; i++)
            {
                Step(mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up);
                var id = detector.State.SupportSurface.Id;
                Assert.That(detector.IsGrounded, Is.True);
                if (id != last) switches++;
                last = id;
            }
            Assert.That(last, Is.EqualTo("B"));
            Assert.That(switches, Is.EqualTo(1));
        }

        [TestCase(3, 0.25f)]
        [TestCase(5, 0.15f)]
        [TestCase(7, 0.15f)]
        [TestCase(9, 0.15f)]
        public void SampleResolutionAndThresholdPreserveSmallBoundaryJitter(int resolution, float threshold)
        {
            SetDetector("supportSampleResolution", resolution);
            SetDetector("supportSwitchHysteresis", threshold);
            Pair(PlayerMovementMode.TwoD);
            // Reach the boundary without teleporting away from the previous contact anchors.
            for (var i = 1; i <= 10; i++)
            {
                body.position = new Vector3(0f, body.position.y, -0.1f + i * 0.01f);
                body.linearVelocity = Vector3.zero;
                Step();
            }
            for (var i = 0; i < 20; i++)
            {
                body.position = new Vector3(0f, body.position.y, i % 2 == 0 ? 0.005f : -0.005f);
                body.linearVelocity = Vector3.zero;
                Step();
                Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            }
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ClearFootprintAdvantageSwitchesBeforeOldContactIsLost(PlayerMovementMode mode)
        {
            Pair(mode);
            for (var i = 0; i < 100 && detector.State.SupportSurface.Id == "A"; i++)
                Step((mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up) * 0.05f);
            var selected = detector.State.SupportSurface;
            Assert.That(selected.Id, Is.EqualTo("B"));
            // Removing the new selection before another simulation proves the previous A
            // still has a valid collision record when the score-based switch happens.
            floorB.GetComponent<Collider>().enabled = false;
            var remaining = CheckConsistency().SupportSurface;
            Assert.That(remaining.Id, Is.EqualTo("A"));
            Assert.That(selected.SupportRatio - remaining.SupportRatio, Is.GreaterThan(0.15f));
            TestContext.WriteLine("Switch at Z=" + body.position.z + ", A=" + remaining.SupportRatio
                + ", B=" + selected.SupportRatio);
        }

        [Test]
        public void RealEdgeContactRemainsValidWhenFootprintSamplesMissIt()
        {
            floorA.transform.position = new Vector3(0f, -0.5f, -2f);
            floorA.transform.localScale = new Vector3(8f, 1f, 4f);
            SetDetector("groundProbeRadiusScale", 0.01f);
            body.position = new Vector3(0f, 3f, 0.03f);
            Land();
            var state = CheckConsistency();
            Assert.That(state.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(state.SupportSurface.SupportRatio, Is.Zero);
            Assert.That(state.IsContactBased, Is.True);
            Assert.That(state.Probe.HasCandidate, Is.False);
        }

        [TestCase("disable")]
        [TestCase("destroy")]
        [TestCase("trigger")]
        public void InvalidIncumbentImmediatelySelectsRemainingContact(string action)
        {
            floorB = Floor("Floor B", "B", floorA.transform.position, floorA.transform.localScale);
            Land();
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            if (action == "disable") floorA.GetComponent<Collider>().enabled = false;
            if (action == "destroy") Object.DestroyImmediate(floorA);
            if (action == "trigger") floorA.GetComponent<Collider>().isTrigger = true;
            Assert.That(CheckConsistency().SupportSurface.Id, Is.EqualTo("B"));
            floorB.GetComponent<Collider>().enabled = false;
            Assert.That(CheckConsistency().SupportSurface.IsValid, Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CoincidentSurfaceSelectionIgnoresCreationAndCallbackObservationOrder(bool reverse)
        {
            Object.DestroyImmediate(floorA);
            if (reverse)
            {
                floorB = Floor("Floor B", "B", Vector3.down * 0.5f, new Vector3(12f, 1f, 12f));
                floorA = Floor("Floor A", "A", Vector3.down * 0.5f, new Vector3(12f, 1f, 12f));
            }
            else
            {
                floorA = Floor("Floor A", "A", Vector3.down * 0.5f, new Vector3(12f, 1f, 12f));
                floorB = Floor("Floor B", "B", Vector3.down * 0.5f, new Vector3(12f, 1f, 12f));
            }
            var observer = body.gameObject.AddComponent<SupportCallbackObserver>();
            observer.Detector = detector;
            Land();
            Assert.That(observer.ColliderNames, Does.Contain("Floor A"));
            Assert.That(observer.ColliderNames, Does.Contain("Floor B"));
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(detector.State.SupportSurface.SupportRatio, Is.EqualTo(1f));
            floorA.GetComponent<Collider>().enabled = false;
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("B"),
                "The coincident collider must also have been collected as an actual contact.");
            TestContext.WriteLine("Actual callback order: " + string.Join(",", observer.ColliderNames));
        }

        [Test]
        public void NearerFullFootprintWithoutActualContactCannotReplaceNarrowSupport()
        {
            floorA.transform.localScale = new Vector3(12f, 1f, 0.2f);
            floorB = Floor("Nearby lower floor", "0", new Vector3(0f, -0.55f, 0f), new Vector3(12f, 1f, 12f));
            Land();
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(detector.State.SupportSurface.SupportRatio, Is.LessThan(1f));
            body.useGravity = false;
            body.linearVelocity = Vector3.zero;
            floorA.GetComponent<Collider>().enabled = false;
            detector.PreparePhysicsStep();
            Assert.That(detector.State.Probe.HasCandidate, Is.True);
            Assert.That(detector.State.Probe.Collider, Is.EqualTo(floorB.GetComponent<Collider>()));
            Assert.That(CheckConsistency().SupportSurface.IsValid, Is.False);
        }

        [Test]
        public void TriggerWithFullFootprintNeverBecomesSelectedSupport()
        {
            floorA.transform.localScale = new Vector3(12f, 1f, 0.2f);
            floorB = Floor("Trigger", "0", floorA.transform.position, new Vector3(12f, 1f, 12f));
            floorB.GetComponent<Collider>().isTrigger = true;
            Land();
            Assert.That(detector.State.SupportSurface.Id, Is.EqualTo("A"));
            floorA.GetComponent<Collider>().enabled = false;
            Step();
            Assert.That(CheckConsistency().SupportSurface.IsValid, Is.False);
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void EdgeLossAndCoyoteJumpNeverRetainHistoricalSupport(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            floorA.transform.localScale = new Vector3(12f, 1f, 1f);
            Land();
            for (var i = 0; i < 120 && detector.IsGrounded; i++)
                Step(mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up);
            Assert.That(body.position.z, Is.GreaterThan(0.5f));
            Assert.That(CheckConsistency().SupportSurface.IsValid, Is.False);
            motor.SetJumpInput(true);
            motor.Simulate(Vector2.zero, DeltaTime);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(6f));
            Assert.That(CheckConsistency().SupportSurface.IsValid, Is.False);
        }

        [Test]
        public void MissingMetadataIdKeepsRealSupportUsingHierarchyFallback()
        {
            SetId(floorA, " ");
            Land();
            Assert.That(detector.State.SupportSurface.IsValid, Is.True);
            Assert.That(detector.State.SupportSurface.HasExplicitId, Is.False);
            Assert.That(detector.State.SupportSurface.Id, Does.StartWith("hierarchy:"));
        }

        [Test]
        public void DuplicateDeclaredIdsAreResolvedByPhysicalColliderKey()
        {
            floorB = Floor("Floor B", "A", floorA.transform.position, floorA.transform.localScale);
            Land();
            var selected = detector.State.SupportSurface;
            Assert.That(selected.Id, Is.EqualTo("A"));
            Assert.That(selected.Collider, Is.EqualTo(floorA.GetComponent<Collider>()));
            floorA.GetComponent<Collider>().enabled = false;
            var next = detector.State.SupportSurface;
            Assert.That(next.Id, Is.EqualTo(selected.Id));
            Assert.That(next.ColliderKey, Is.Not.EqualTo(selected.ColliderKey));
            Assert.That(next.Collider, Is.EqualTo(floorB.GetComponent<Collider>()));
        }

        private void SetDetector(string name, object value)
        {
            typeof(GroundDetector).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(detector, value);
        }
    }

    public sealed class SupportCallbackObserver : MonoBehaviour
    {
        public GroundDetector Detector;
        public readonly List<string> ColliderNames = new List<string>();

        private void OnCollisionEnter(Collision collision)
        {
            ColliderNames.Add(collision.collider.name);
            // Deliberately read partial callback snapshots; reads must not commit history.
            for (var i = 0; i < 3; i++)
            {
                var state = Detector.State;
                Assert.That(state.IsGrounded, Is.EqualTo(state.SupportSurface.IsValid));
            }
        }
    }
}
