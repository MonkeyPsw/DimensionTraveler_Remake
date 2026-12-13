using System.Collections;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class PlayerMotorPhysicsTests
    {
        private GameObject player;
        private GameObject floor;
        private GameObject cameraReference;
        private Rigidbody body;
        private PlayerMotor motor;

        [SetUp]
        public void SetUp()
        {
            // Keep the rig away from any already open bootstrap scene geometry.
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(100f, -0.5f, 100f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.transform.position = new Vector3(100f, 3f, 100f);
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            cameraReference = new GameObject("Movement Camera Reference");
            motor.MovementCamera = cameraReference.transform;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(player);
            Object.Destroy(floor);
            Object.Destroy(cameraReference);
            yield return null;
        }

        private static IEnumerator Steps(int count)
        {
            for (var i = 0; i < count; i++)
                yield return new WaitForFixedUpdate();
        }

        private float HorizontalSpeed => new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude;

        [UnityTest]
        public IEnumerator RigidbodyMovesAlongZAndTwoDLocksPhysicalDepthUnderForce()
        {
            var initialPosition = body.position;
            motor.SetMoveInput(Vector2.one);
            for (var i = 0; i < 20; i++)
            {
                body.AddForce(Vector3.right * 500f, ForceMode.Acceleration);
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.x, Is.EqualTo(initialPosition.x).Within(0.001f));
            }
            Assert.That(body.position.z, Is.GreaterThan(initialPosition.z + 1f));
            Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(body.isKinematic, Is.False);
        }

        [UnityTest]
        public IEnumerator ThreeDAllowsMovementAlongBothXAndZ()
        {
            motor.MovementMode = PlayerMovementMode.ThreeD;
            var initialPosition = body.position;
            motor.SetMoveInput(Vector2.one);
            yield return Steps(20);
            Assert.That(body.position.x, Is.GreaterThan(initialPosition.x + 0.5f));
            Assert.That(body.position.z, Is.GreaterThan(initialPosition.z + 0.5f));
            Assert.That(body.constraints & RigidbodyConstraints.FreezePositionX, Is.EqualTo(RigidbodyConstraints.None));
        }

        [UnityTest]
        public IEnumerator ReleasingInputDeceleratesToRest()
        {
            motor.SetMoveInput(Vector2.right);
            // This fixture starts airborne; 28 m/s² needs at least 11 steps to reach 6 m/s.
            yield return Steps(12);
            var beforeRelease = HorizontalSpeed;
            Assert.That(beforeRelease, Is.GreaterThan(5.9f));
            motor.SetMoveInput(Vector2.zero);
            yield return Steps(1);
            Assert.That(HorizontalSpeed, Is.LessThan(beforeRelease).And.GreaterThan(0f));
            yield return Steps(10);
            Assert.That(HorizontalSpeed, Is.LessThan(0.001f));
        }

        [UnityTest]
        public IEnumerator DiagonalInputNeverExceedsSixMetresPerSecond()
        {
            motor.MovementMode = PlayerMovementMode.ThreeD;
            cameraReference.transform.rotation = Quaternion.Euler(40f, 25f, 0f);
            motor.SetMoveInput(Vector2.one);
            for (var i = 0; i < 20; i++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(HorizontalSpeed, Is.LessThanOrEqualTo(6.001f));
            }
            Assert.That(HorizontalSpeed, Is.EqualTo(6f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator MovementKeepsGravityAndFloorCollision()
        {
            var initialY = body.position.y;
            motor.SetMoveInput(Vector2.right);
            yield return Steps(10);
            Assert.That(body.position.y, Is.LessThan(initialY - 0.1f));
            Assert.That(body.linearVelocity.y, Is.LessThan(-1f));
            yield return Steps(60);
            yield return null;
            Assert.That(player.GetComponent<CapsuleCollider>().bounds.min.y,
                Is.EqualTo(floor.GetComponent<BoxCollider>().bounds.max.y).Within(0.05f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(0f).Within(0.1f));
            Assert.That(body.useGravity, Is.True);
        }

        [UnityTest]
        public IEnumerator RotatingCameraChangesMovementWithoutAddingVerticalSpeed()
        {
            body.useGravity = false;
            motor.MovementMode = PlayerMovementMode.ThreeD;
            motor.SetMoveInput(Vector2.up);
            // Allow the airborne body to reach the unchanged maximum speed before rotating the camera.
            yield return Steps(12);
            Assert.That(body.linearVelocity.z, Is.EqualTo(6f).Within(0.01f));
            Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.01f));
            cameraReference.transform.rotation = Quaternion.Euler(55f, 90f, 0f);
            yield return Steps(20);
            Assert.That(body.linearVelocity.x, Is.EqualTo(6f).Within(0.01f));
            Assert.That(body.linearVelocity.z, Is.EqualTo(0f).Within(0.01f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(0f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ModeChangesAndReenableKeepConstraintsConsistent()
        {
            motor.MovementMode = PlayerMovementMode.ThreeD;
            motor.SetMoveInput(Vector2.right);
            yield return Steps(10);
            var depth = body.position.x;
            motor.MovementMode = PlayerMovementMode.TwoD;
            yield return Steps(10);
            Assert.That(body.position.x, Is.EqualTo(depth).Within(0.001f));
            Assert.That(body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints.FreezeRotation | RigidbodyConstraints.FreezePositionX));
            motor.enabled = false;
            Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints.FreezeRotation));
            motor.MovementMode = PlayerMovementMode.ThreeD;
            motor.enabled = true;
            motor.SetMoveInput(Vector2.right);
            // Air acceleration turns the retained Z momentum toward X more slowly than ground acceleration.
            yield return Steps(12);
            Assert.That(body.position.x, Is.GreaterThan(depth + 0.5f));
            Assert.That(body.constraints, Is.EqualTo(RigidbodyConstraints.FreezeRotation));
        }

        [UnityTest]
        public IEnumerator ThreeDWithoutExplicitCameraDeceleratesSafely()
        {
            motor.MovementMode = PlayerMovementMode.ThreeD;
            motor.MovementCamera = null;
            motor.SetMoveInput(Vector2.one);
            yield return Steps(10);
            Assert.That(HorizontalSpeed, Is.Zero);
        }
    }
}
