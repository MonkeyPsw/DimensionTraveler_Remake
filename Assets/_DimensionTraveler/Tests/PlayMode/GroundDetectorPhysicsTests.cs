using System;
using System.Collections;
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
    public class GroundDetectorPhysicsTests
    {
        private const float DeltaTime = 0.02f;
        private Scene scene;
        private PhysicsScene physics;
        private GameObject floor;
        private GameObject player;
        private Rigidbody body;
        private PlayerMotor motor;
        private GroundDetector detector;
        private Collider playerCollider;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.CreateScene("Ground Detector " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            floor = Cube("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(12f, 1f, 12f));
            player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.position = new Vector3(0f, 3f, 0f);
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;
            detector = player.GetComponent<GroundDetector>();
            playerCollider = player.GetComponent<Collider>();
            var reference = new GameObject("Camera reference");
            SceneManager.MoveGameObjectToScene(reference, scene);
            motor.MovementCamera = reference.transform;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        private GameObject Cube(string name, Vector3 position, Vector3 scale)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            SceneManager.MoveGameObjectToScene(cube, scene);
            cube.transform.position = position;
            cube.transform.localScale = scale;
            return cube;
        }

        private void Step(Vector2 input = default)
        {
            motor.Simulate(input, DeltaTime);
            physics.Simulate(DeltaTime);
        }

        private void Land()
        {
            for (var i = 0; i < 150 && !detector.IsGrounded; i++)
                Step();
            Assert.That(detector.IsGrounded, Is.True, "A real physics contact must restore support.");
        }

        private void SetMode(PlayerMovementMode mode) => motor.MovementMode = mode;

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void FloorContactSuppliesNormalColliderAndIndependentProbe(PlayerMovementMode mode)
        {
            SetMode(mode);
            Assert.That(detector.State.IsGrounded, Is.False);
            Land();
            var state = detector.State;
            Assert.That(state.IsContactBased, Is.True);
            Assert.That(state.GroundCollider, Is.EqualTo(floor.GetComponent<Collider>()));
            Assert.That(state.GroundNormal.y, Is.GreaterThanOrEqualTo(0.65f));
            Assert.That(state.Probe.HasCandidate, Is.True);
            Assert.That(state.Probe.Collider, Is.EqualTo(state.GroundCollider));
            Assert.That(state.Probe.Distance, Is.InRange(0f, 0.08f));
            Assert.That(motor.IsGrounded, Is.EqualTo(state.IsGrounded));
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ProbeRangeAndUpwardVelocityNeverGrantAirborneSupport(PlayerMovementMode mode)
        {
            SetMode(mode);
            body.useGravity = false;
            body.position = Vector3.up * 1.05f;
            Physics.SyncTransforms();
            detector.PreparePhysicsStep();
            Assert.That(detector.State.Probe.HasCandidate, Is.True);
            Assert.That(detector.State.Probe.Distance, Is.EqualTo(0.05f).Within(0.002f));
            Assert.That(detector.IsGrounded, Is.False);
            Step();
            Assert.That(detector.IsGrounded, Is.False);
            body.linearVelocity = Vector3.up * 0.2f;
            Step();
            Assert.That(detector.State.Probe.HasCandidate, Is.True);
            Assert.That(detector.IsGrounded, Is.False);
            body.position = Vector3.up * 1.1f;
            Physics.SyncTransforms();
            detector.PreparePhysicsStep();
            Assert.That(detector.State.Probe.HasCandidate, Is.False);
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void JumpInvalidatesBeforeSimulationAndLandingRestoresContact(PlayerMovementMode mode)
        {
            SetMode(mode);
            Land();
            var saved = detector.State;
            motor.SetJumpInput(true);
            motor.Simulate(Vector2.zero, DeltaTime);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(6f));
            Assert.That(detector.IsGrounded, Is.False, "Launch must invalidate before Physics runs.");
            Assert.That(saved.IsGrounded, Is.True, "A prior value snapshot must not be mutated.");
            Assert.That(detector.State.IsContactBased, Is.False);
            physics.Simulate(DeltaTime);
            Assert.That(detector.IsGrounded, Is.False);
            Land();
            Assert.That(detector.State.IsContactBased, Is.True);
            Assert.That(motor.IsGrounded, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WallAndCeilingCallbacksDoNotSupplyGround(bool ceiling)
        {
            floor.SetActive(false);
            body.useGravity = false;
            body.position = Vector3.up * 4f;
            Cube("Obstacle", ceiling ? new Vector3(0f, 5.4f, 0f) : new Vector3(0f, 4f, 0.8f),
                ceiling ? new Vector3(10f, 1f, 10f) : new Vector3(10f, 10f, 1f));
            var start = body.position;
            for (var i = 0; i < 10; i++)
            {
                Step();
                Assert.That(detector.IsGrounded, Is.False);
            }
            Assert.That(Vector3.Distance(start, body.position), Is.GreaterThan(0.02f),
                "The obstacle must actually resolve contact, not merely be nearby.");
        }

        [Test]
        public void TriggerFloorIsIgnoredByContactsAndProbe()
        {
            floor.GetComponent<Collider>().isTrigger = true;
            var passedThrough = false;
            for (var i = 0; i < 100; i++)
            {
                Step();
                Assert.That(detector.IsGrounded, Is.False);
                Assert.That(detector.State.Probe.HasCandidate, Is.False);
                passedThrough |= body.position.y < -2f;
            }
            Assert.That(passedThrough, Is.True);
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void WalkingOffEdgeReleasesActualGroundDuringCoyoteWindow(PlayerMovementMode mode)
        {
            SetMode(mode);
            floor.transform.localScale = new Vector3(4f, 1f, 2f);
            Land();
            var leftGround = false;
            for (var i = 0; i < 100; i++)
            {
                Step(mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up);
                if (!detector.IsGrounded)
                {
                    leftGround = true;
                    break;
                }
            }
            Assert.That(leftGround, Is.True);
            Assert.That(body.position.z, Is.GreaterThan(1f));
            Assert.That(motor.IsGrounded, Is.False);
            motor.SetJumpInput(true);
            motor.Simulate(Vector2.zero, DeltaTime);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(6f), "Coyote permission remains in the motor.");
            Assert.That(detector.IsGrounded, Is.False);
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void LowerPlatformIsCandidateBeforeItsActualLanding(PlayerMovementMode mode)
        {
            SetMode(mode);
            Land();
            floor.GetComponent<Collider>().enabled = false;
            var lower = Cube("Lower floor", new Vector3(0f, -2.5f, 0f), new Vector3(12f, 1f, 12f));
            Assert.That(detector.IsGrounded, Is.False);
            var sawCandidateInAir = false;
            for (var i = 0; i < 150; i++)
            {
                detector.PreparePhysicsStep();
                if (detector.State.Probe.HasCandidate && !detector.IsGrounded)
                {
                    sawCandidateInAir = true;
                    Assert.That(detector.State.Probe.Collider, Is.EqualTo(lower.GetComponent<Collider>()));
                }
                Step();
                if (detector.IsGrounded)
                    break;
            }
            // A falling body may cross all 0.08m in one step: verify that diagnostic interval
            // independently at an exact pose, without depending on it being sampled in a fall.
            Assert.That(detector.IsGrounded, Is.True);
            Assert.That(detector.State.GroundCollider, Is.EqualTo(lower.GetComponent<Collider>()));
            TestContext.WriteLine("Probe interval sampled during fall: " + sawCandidateInAir);
            body.useGravity = false;
            body.position = new Vector3(0f, -0.95f, 0f);
            body.linearVelocity = Vector3.zero;
            detector.InvalidateForJump();
            Physics.SyncTransforms();
            detector.PreparePhysicsStep();
            Assert.That(detector.State.Probe.HasCandidate, Is.True);
            Assert.That(detector.IsGrounded, Is.False);
        }

        [Test]
        public void MultipleFloorsAndWallKeepRemainingSupportWhenOneFloorLeaves()
        {
            floor.transform.position = new Vector3(0f, -0.5f, -0.3f);
            floor.transform.localScale = new Vector3(12f, 1f, 0.6f);
            var second = Cube("Second floor", new Vector3(0f, -0.5f, 0.3f), new Vector3(12f, 1f, 0.6f));
            Cube("Wall", new Vector3(0.95f, 1f, 0f), new Vector3(1f, 10f, 10f));
            Land();
            for (var i = 0; i < 4; i++) Step();
            floor.GetComponent<Collider>().enabled = false;
            Step();
            Assert.That(detector.IsGrounded, Is.True);
            Assert.That(detector.State.GroundCollider, Is.EqualTo(second.GetComponent<Collider>()));
            second.GetComponent<Collider>().enabled = false;
            Step();
            Assert.That(detector.IsGrounded, Is.False, "Remaining wall contact must not preserve support.");
        }

        [Test]
        public void CompoundPlayerColliderExitCannotEraseAnotherOwnedColliderSupport()
        {
            var child = new GameObject("Second owned collider");
            child.transform.SetParent(player.transform, false);
            child.transform.localPosition = new Vector3(0f, -0.75f, 0.2f);
            var collider = child.AddComponent<SphereCollider>();
            collider.radius = 0.25f;
            Land();
            for (var i = 0; i < 5; i++) Step();
            collider.enabled = false;
            Step();
            Assert.That(detector.IsGrounded, Is.True);
            playerCollider.enabled = false;
            Assert.That(detector.IsGrounded, Is.False);
        }

        [TestCase("disable")]
        [TestCase("destroy")]
        [TestCase("trigger")]
        [TestCase("teleport")]
        public void InvalidSupportCannotLeaveStaleGroundBeforeNextSimulation(string action)
        {
            Land();
            var collider = floor.GetComponent<Collider>();
            if (action == "disable") collider.enabled = false;
            if (action == "destroy") Object.DestroyImmediate(floor);
            if (action == "trigger") collider.isTrigger = true;
            if (action == "teleport") body.position = Vector3.up * 4f;
            Physics.SyncTransforms();
            Assert.That(detector.IsGrounded, Is.False);
            for (var i = 0; i < 3; i++) Step();
            Assert.That(detector.IsGrounded, Is.False);
        }

        [Test]
        public void AwakeRecordsExpireWithoutRenewalButSleepingContactStaysValid()
        {
            Land();
            body.Sleep();
            for (var i = 0; i < 10; i++) detector.PreparePhysicsStep();
            Assert.That(body.IsSleeping(), Is.True);
            Assert.That(detector.IsGrounded, Is.True);
            body.WakeUp();
            detector.PreparePhysicsStep();
            Assert.That(detector.IsGrounded, Is.False, "Awake unrenewed contact must expire.");
            Step();
            Assert.That(detector.IsGrounded, Is.True);
            body.Sleep();
            floor.transform.position += Vector3.down;
            Physics.SyncTransforms();
            Assert.That(detector.IsGrounded, Is.False, "Sleeping does not preserve displaced support.");
        }

        [Test]
        public void RisingVelocityRejectsCachedContactImmediatelyAndApexDoesNotRestoreIt()
        {
            Land();
            body.linearVelocity = Vector3.up * 0.1f;
            Assert.That(detector.IsGrounded, Is.True);
            body.linearVelocity = Vector3.up * 0.10001f;
            Assert.That(detector.IsGrounded, Is.False);
            body.linearVelocity = Vector3.up * 2f;
            Step();
            Assert.That(detector.IsGrounded, Is.False);
            body.useGravity = false;
            body.linearVelocity = Vector3.zero;
            Assert.That(detector.IsGrounded, Is.False, "Ending ascent must not resurrect a stale contact.");
            detector.PreparePhysicsStep();
            Assert.That(detector.State.Probe.HasCandidate, Is.True);
            Assert.That(detector.IsGrounded, Is.False);
        }

        [Test]
        public void DisabledDetectorClearsStateAndReenableRequiresFreshPhysicsContact()
        {
            Land();
            body.Sleep();
            detector.enabled = false;
            Assert.That(detector.State.IsGrounded, Is.False);
            Assert.That(detector.State.Probe.HasCandidate, Is.False);
            detector.enabled = true;
            Assert.That(detector.IsGrounded, Is.False);
            Step();
            Assert.That(detector.IsGrounded, Is.True);
        }

        [Test]
        public void LayerMaskAppliesToContactAndProbeAndZeroDistanceDisablesOnlyProbe()
        {
            SetField("groundProbeDistance", 0f);
            Land();
            Assert.That(detector.State.Probe.HasCandidate, Is.False);
            SetField("groundProbeDistance", 0.08f);
            SetField("groundLayerMask", (LayerMask)0);
            detector.PreparePhysicsStep();
            Assert.That(detector.IsGrounded, Is.False);
            Assert.That(detector.State.Probe.HasCandidate, Is.False);
            SetField("groundLayerMask", (LayerMask)(1 << floor.layer));
            Step();
            Assert.That(detector.IsGrounded, Is.True);
            Assert.That(detector.State.Probe.HasCandidate, Is.True);
        }

        [TestCase(40f, true)]
        [TestCase(55f, false)]
        public void BasicSlopeUsesSameNormalBoundary(float degrees, bool expectedGround)
        {
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            floor.transform.rotation = Quaternion.Euler(degrees, 0f, 0f);
            // Start clear of the slope so travel and the final contact are independently verified.
            body.position = new Vector3(0f, 3f, 0f);
            body.constraints |= RigidbodyConstraints.FreezePositionX | RigidbodyConstraints.FreezePositionZ;
            var resolved = false;
            for (var i = 0; i < 100; i++)
            {
                Step();
                resolved |= body.position.y < 2.9f;
                if (detector.IsGrounded)
                    break;
            }
            Assert.That(resolved, Is.True);
            Assert.That(detector.IsGrounded, Is.EqualTo(expectedGround),
                "Position: " + body.position + ", velocity: " + body.linearVelocity
                + ", candidate normal: " + detector.State.Probe.Normal);
            if (expectedGround)
                Assert.That(detector.State.GroundNormal.y, Is.EqualTo(Mathf.Cos(degrees * Mathf.Deg2Rad)).Within(0.02f));
        }

        private void SetField(string name, object value)
        {
            typeof(GroundDetector).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(detector, value);
        }
    }
}
