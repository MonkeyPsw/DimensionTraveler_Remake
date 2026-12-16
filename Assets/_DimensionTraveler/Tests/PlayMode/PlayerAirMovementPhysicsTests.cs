using System;
using System.Collections;
using DimensionTraveler.Player;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class PlayerAirMovementPhysicsTests
    {
        private const float DeltaTime = 0.02f;
        private Scene scene;
        private PhysicsScene physics;
        private GameObject floor;
        private Rigidbody body;
        private PlayerMotor motor;
        private GroundDetector contact;
        private Transform cameraReference;

        [SetUp]
        public void SetUp()
        {
            // A local physics scene gives exact, real Rigidbody steps without changing global physics settings.
            scene = SceneManager.CreateScene("Air Movement " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(floor, scene);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);

            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.position = new Vector3(0f, 3f, 0f);
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            contact = player.GetComponent<GroundDetector>();
            // Exercise the same public physics stage explicitly, instead of also running automatic FixedUpdate.
            motor.enabled = false;
            var reference = new GameObject("Air Movement Camera Reference");
            SceneManager.MoveGameObjectToScene(reference, scene);
            cameraReference = reference.transform;
            motor.MovementCamera = cameraReference;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        private Vector3 Step(Vector2 input)
        {
            motor.Simulate(input, DeltaTime);
            // Read the actual assigned body velocity before contact friction and gravity are integrated.
            var applied = body.linearVelocity;
            physics.Simulate(DeltaTime);
            return applied;
        }

        private void SettleOnFloor()
        {
            for (var step = 0; step < 150; step++)
            {
                Step(Vector2.zero);
                if (motor.IsGrounded && Mathf.Abs(body.linearVelocity.y) < 0.1f)
                    return;
            }
            Assert.Fail("The capsule did not settle on the static floor.");
        }

        [Test]
        public void AirborneInputAcceleratesAndReleasedInputDeceleratesAtAirRates()
        {
            Assert.That(motor.IsGrounded, Is.False);
            Assert.That(Step(Vector2.right).z, Is.EqualTo(0.56f).Within(0.0001f));
            body.linearVelocity = new Vector3(0f, -2f, 6f);
            var applied = Step(Vector2.zero);
            Assert.That(applied.z, Is.EqualTo(5.36f).Within(0.0001f));
            Assert.That(applied.y, Is.EqualTo(-2f));
            Assert.That(body.linearVelocity.z, Is.EqualTo(5.36f).Within(0.0001f));
        }

        [Test]
        public void GroundAndAirHaveDifferentAccelerationAndReleaseResponses()
        {
            SettleOnFloor();
            body.linearVelocity = Vector3.zero;
            Assert.That(Step(Vector2.right).z, Is.EqualTo(0.7f).Within(0.0001f));
            body.linearVelocity = Vector3.forward * 6f;
            Assert.That(Step(Vector2.zero).z, Is.EqualTo(5.1f).Within(0.0001f));

            floor.GetComponent<Collider>().enabled = false;
            body.position = new Vector3(0f, 3f, 0f);
            body.linearVelocity = Vector3.zero;
            Assert.That(Step(Vector2.right).z, Is.EqualTo(0.56f).Within(0.0001f));
            body.linearVelocity = Vector3.forward * 6f;
            Assert.That(Step(Vector2.zero).z, Is.EqualTo(5.36f).Within(0.0001f));
        }

        [Test]
        public void LaunchUsesAirAccelerationImmediatelyAndRetainsExistingMomentum()
        {
            SettleOnFloor();
            var startY = body.position.y;
            body.linearVelocity = Vector3.forward * 2f;
            motor.SetJumpInput(true);
            var applied = Step(Vector2.right);
            Assert.That(applied.z, Is.EqualTo(2.56f).Within(0.0001f));
            Assert.That(applied.y, Is.EqualTo(PlayerJumpMath.CalculateInitialSpeed(2.2f, Physics.gravity.y)).Within(0.0001f));
            Assert.That(motor.IsGrounded, Is.False);
            Assert.That(body.position.y, Is.GreaterThan(startY));
            Assert.That(body.linearVelocity.z, Is.EqualTo(2.56f).Within(0.001f));
        }

        [Test]
        public void ImmediateJumpReleaseUsesAirDecelerationWithoutChangingJumpCut()
        {
            SettleOnFloor();
            body.linearVelocity = Vector3.forward * 3f;
            motor.SetJumpInput(true);
            motor.SetJumpInput(false);
            var applied = Step(Vector2.zero);
            Assert.That(applied.z, Is.EqualTo(2.36f).Within(0.0001f));
            Assert.That(applied.y, Is.EqualTo(PlayerJumpMath.CalculateInitialSpeed(0.9f, Physics.gravity.y)).Within(0.0001f));
            Assert.That(motor.IsGrounded, Is.False);
        }

        [Test]
        public void AirReverseInputCrossesZeroAndMovesInTheOppositeDirection()
        {
            body.useGravity = false;
            body.linearVelocity = Vector3.forward * 6f;
            Assert.That(Step(Vector2.left).z, Is.EqualTo(5.44f).Within(0.0001f));
            for (var step = 1; step < 22; step++)
            {
                Step(Vector2.left);
                Assert.That(Mathf.Abs(body.linearVelocity.z), Is.LessThanOrEqualTo(6.0001f));
            }
            Assert.That(body.linearVelocity.z, Is.EqualTo(-6f).Within(0.0001f));
            var turnPosition = body.position.z;
            for (var step = 0; step < 5; step++)
                Step(Vector2.left);
            Assert.That(body.position.z, Is.LessThan(turnPosition - 0.5f));
        }

        [Test]
        public void AirDiagonalMovementKeepsTheSharedSixMetrePerSecondLimit()
        {
            body.useGravity = false;
            motor.MovementMode = PlayerMovementMode.ThreeD;
            cameraReference.rotation = Quaternion.Euler(40f, 50f, 0f);
            for (var step = 0; step < 30; step++)
            {
                Step(Vector2.one);
                Assert.That(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude,
                    Is.LessThanOrEqualTo(6.0001f));
            }
            Assert.That(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude,
                Is.EqualTo(6f).Within(0.0001f));
        }

        [Test]
        public void TwoDAirReversalKeepsDepthLockedUnderExternalForce()
        {
            SettleOnFloor();
            var depth = body.position.x;
            var startY = body.position.y;
            motor.SetJumpInput(true);
            var apex = startY;
            for (var step = 0; step < 45; step++)
            {
                body.AddForce(Vector3.right * 500f, ForceMode.Acceleration);
                Step(step < 10 ? Vector2.right : Vector2.left);
                apex = Mathf.Max(apex, body.position.y);
                Assert.That(body.position.x, Is.EqualTo(depth).Within(0.001f));
                Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
            }
            Assert.That(apex - startY, Is.GreaterThan(2f));
            Assert.That(body.linearVelocity.z, Is.LessThan(0f));
            Assert.That(body.isKinematic, Is.False);
        }

        [Test]
        public void ThreeDAirMovementFollowsTiltedCameraRotationWithoutChangingVerticalVelocity()
        {
            body.useGravity = false;
            body.linearVelocity = Vector3.up * 2f;
            motor.MovementMode = PlayerMovementMode.ThreeD;
            cameraReference.rotation = Quaternion.Euler(55f, 0f, 0f);
            for (var step = 0; step < 12; step++)
                Step(Vector2.up);
            Assert.That(body.linearVelocity.z, Is.EqualTo(6f).Within(0.001f));
            cameraReference.rotation = Quaternion.Euler(65f, 90f, 0f);
            for (var step = 0; step < 20; step++)
            {
                Assert.That(Step(Vector2.up).y, Is.EqualTo(2f));
                Assert.That(body.linearVelocity.y, Is.EqualTo(2f));
            }
            Assert.That(body.linearVelocity.x, Is.EqualTo(6f).Within(0.001f));
            Assert.That(body.linearVelocity.z, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void LandingUsesAirUntilContactConfirmationThenRestoresGroundRates()
        {
            SettleOnFloor();
            motor.SetJumpInput(true);
            Step(Vector2.zero);
            Assert.That(motor.IsGrounded, Is.False);
            var landed = false;
            for (var step = 0; step < 150; step++)
            {
                var velocity = body.linearVelocity;
                velocity.z = 3f;
                body.linearVelocity = velocity;
                Assert.That(Step(Vector2.zero).z, Is.EqualTo(2.36f).Within(0.0001f));
                if (motor.IsGrounded)
                {
                    landed = true;
                    break;
                }
            }
            Assert.That(landed, Is.True);
            body.linearVelocity = Vector3.forward * 2f;
            Assert.That(Step(Vector2.right).z, Is.EqualTo(2.7f).Within(0.0001f));
            body.linearVelocity = Vector3.forward * 6f;
            Assert.That(Step(Vector2.zero).z, Is.EqualTo(5.1f).Within(0.0001f));
        }

        [Test]
        public void UpwardVelocityRejectsStaleGroundContactForAirRateSelection()
        {
            SettleOnFloor();
            Assert.That(contact.IsGrounded, Is.True);
            body.linearVelocity = new Vector3(0f, 2f, 3f);
            Assert.That(motor.IsGrounded, Is.False);
            Assert.That(Step(Vector2.right).z, Is.EqualTo(3.56f).Within(0.0001f));
            Assert.That(motor.IsGrounded, Is.False);
        }

        [Test]
        public void LostOrUnconfirmedFloorContactDefaultsToAirRates()
        {
            SettleOnFloor();
            floor.GetComponent<Collider>().enabled = false;
            body.linearVelocity = Vector3.forward * 3f;
            Assert.That(motor.IsGrounded, Is.False);
            Assert.That(Step(Vector2.zero).z, Is.EqualTo(2.36f).Within(0.0001f));
            Assert.That(body.linearVelocity.y, Is.LessThan(0f));
        }
    }
}
