using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DimensionTraveler.Player;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class PlayerJumpPhysicsTests
    {
        private GameObject player;
        private GameObject floor;
        private GameObject cameraReference;
        private GameObject obstacle;
        private Rigidbody body;
        private PlayerMotor motor;
        private GroundDetector contact;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(200f, -0.5f, 200f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            player.transform.position = new Vector3(200f, 3f, 200f);
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            contact = player.GetComponent<GroundDetector>();
            cameraReference = new GameObject("Jump Test Camera Reference");
            motor.MovementCamera = cameraReference.transform;
            yield return WaitForGround();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Object.Destroy(player);
            Object.Destroy(floor);
            Object.Destroy(cameraReference);
            if (obstacle != null)
                Object.Destroy(obstacle);
            yield return null;
        }

        private static IEnumerator Steps(int count)
        {
            for (var i = 0; i < count; i++)
                yield return new WaitForFixedUpdate();
        }

        private IEnumerator WaitForGround()
        {
            for (var i = 0; i < 150; i++)
            {
                if (motor.IsGrounded && Mathf.Abs(body.linearVelocity.y) < 0.1f)
                    yield break;
                yield return new WaitForFixedUpdate();
            }
            Assert.Fail("The test capsule did not make a static upward floor contact.");
        }

        [UnityTest]
        public IEnumerator TwoDJumpKeepsHorizontalMovementAndReleaseDoesNotResetIt()
        {
            yield return CheckHorizontalJump(PlayerMovementMode.TwoD);
        }

        [UnityTest]
        public IEnumerator ThreeDJumpKeepsBothHorizontalVelocityComponents()
        {
            yield return CheckHorizontalJump(PlayerMovementMode.ThreeD);
        }

        private IEnumerator CheckHorizontalJump(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            motor.SetMoveInput(mode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.one);
            yield return Steps(10);
            var start = body.position;
            motor.SetJumpInput(true);
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(6f));
            Assert.That(body.linearVelocity.z, Is.GreaterThan(mode == PlayerMovementMode.TwoD ? 5.5f : 3.8f));
            if (mode == PlayerMovementMode.ThreeD)
                Assert.That(body.linearVelocity.x, Is.GreaterThan(3.8f));
            motor.SetJumpInput(false);
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(0f).And.LessThan(4.21f));
            Assert.That(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude, Is.GreaterThan(5.5f));
            yield return Steps(10);
            Assert.That(body.position.z, Is.GreaterThan(start.z + 0.5f));
            if (mode == PlayerMovementMode.TwoD)
                Assert.That(body.position.x, Is.EqualTo(start.x).Within(0.001f));
            else
                Assert.That(body.position.x, Is.GreaterThan(start.x + 0.5f));
            Assert.That(body.isKinematic, Is.False);
        }

        [UnityTest]
        public IEnumerator PressesDuringAscentAndDescentCannotRestartJump()
        {
            motor.SetJumpInput(true);
            yield return Steps(2);
            motor.SetJumpInput(false);
            yield return Steps(1);
            var risingSpeed = body.linearVelocity.y;
            motor.SetJumpInput(true);
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(0f).And.LessThan(risingSpeed));
            motor.SetJumpInput(false);
            for (var i = 0; i < 80 && body.linearVelocity.y >= -0.3f; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(motor.IsGrounded, Is.False);
            var fallingSpeed = body.linearVelocity.y;
            motor.SetJumpInput(true);
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.LessThan(fallingSpeed));
        }

        [UnityTest]
        public IEnumerator HoldingThroughLandingDoesNotRepeatAndFreshPressCanJumpAgain()
        {
            motor.SetJumpInput(true);
            yield return Steps(2);
            Assert.That(motor.IsGrounded, Is.False);
            yield return WaitForGround();
            var landedY = body.position.y;
            for (var i = 0; i < 20; i++)
            {
                motor.SetJumpInput(true);
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.y, Is.EqualTo(landedY).Within(0.03f));
            }
            motor.SetJumpInput(false);
            motor.SetJumpInput(true);
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(6f));
        }

        [UnityTest]
        public IEnumerator PressJustBeforeLandingIsDiscardedWithoutGameplayBuffer()
        {
            DisableJumpAssists();
            motor.SetJumpInput(true);
            yield return Steps(2);
            motor.SetJumpInput(false);
            for (var i = 0; i < 100 && (body.linearVelocity.y >= 0f || body.position.y > 1.3f); i++)
                yield return new WaitForFixedUpdate();
            Assert.That(motor.IsGrounded, Is.False);
            Assert.That(body.linearVelocity.y, Is.LessThan(0f));
            motor.SetJumpInput(true);
            yield return WaitForGround();
            var landedY = body.position.y;
            yield return Steps(20);
            Assert.That(body.position.y, Is.EqualTo(landedY).Within(0.03f));
            Assert.That(Mathf.Abs(body.linearVelocity.y), Is.LessThan(0.1f));
        }

        [UnityTest]
        public IEnumerator LosingGroundBeforePhysicsDiscardsRequestWithoutCoyoteTime()
        {
            DisableJumpAssists();
            motor.SetJumpInput(true);
            floor.GetComponent<Collider>().enabled = false;
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.LessThanOrEqualTo(0f));
            Assert.That(motor.IsGrounded, Is.False);
            floor.GetComponent<Collider>().enabled = true;
            yield return WaitForGround();
            yield return Steps(15);
            Assert.That(Mathf.Abs(body.linearVelocity.y), Is.LessThan(0.1f));
        }

        private void DisableJumpAssists()
        {
            // These legacy tests explicitly cover the behavior with both correction features disabled.
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.NonPublic;
            typeof(PlayerMotor).GetField("coyoteTime", flags).SetValue(motor, 0f);
            typeof(PlayerMotor).GetField("jumpBufferTime", flags).SetValue(motor, 0f);
        }

        [UnityTest]
        public IEnumerator WallContactIsNotGround()
        {
            yield return CheckNonGroundContact(false);
        }

        [UnityTest]
        public IEnumerator CeilingContactIsNotGround()
        {
            yield return CheckNonGroundContact(true);
        }

        private IEnumerator CheckNonGroundContact(bool ceiling)
        {
            body.useGravity = false;
            body.position = new Vector3(200f, 4f, 200f);
            body.linearVelocity = Vector3.zero;
            contact.InvalidateForJump();
            obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstacle.transform.position = ceiling ? new Vector3(200f, 5.4f, 200f) : new Vector3(200f, 4f, 200.6f);
            obstacle.transform.localScale = ceiling ? new Vector3(10f, 1f, 10f) : new Vector3(10f, 10f, 1f);
            yield return Steps(10);
            Assert.That(contact.IsGrounded, Is.False);
            motor.SetJumpInput(true);
            yield return Steps(1);
            Assert.That(body.linearVelocity.y, Is.LessThan(0.1f));
        }

        [Serializable]
        public class HeightSample
        {
            public string mode;
            public int releaseAfterPhysicsSteps;
            public float actualHeight;
        }

        [Serializable]
        public class HeightReport
        {
            public float gravityY;
            public float fixedDeltaTime;
            public float maximumHeightTarget;
            public float minimumHeightTarget;
            public HeightSample[] samples;
        }

        [UnityTest]
        public IEnumerator MeasureVariableHeightsAndRequireEqualTwoDThreeDPerformance()
        {
            var samples = new List<HeightSample>();
            foreach (var mode in new[] { PlayerMovementMode.TwoD, PlayerMovementMode.ThreeD })
            {
                motor.MovementMode = mode;
                foreach (var releaseStep in new[] { 0, 2, -1 })
                {
                    yield return WaitForGround();
                    var startY = body.position.y;
                    var apexY = startY;
                    motor.SetJumpInput(true);
                    if (releaseStep == 0)
                        motor.SetJumpInput(false);
                    var leftGround = false;
                    var landed = false;
                    for (var step = 1; step <= 150; step++)
                    {
                        yield return new WaitForFixedUpdate();
                        apexY = Mathf.Max(apexY, body.position.y);
                        leftGround |= body.linearVelocity.y > 0.1f;
                        if (step == releaseStep)
                            motor.SetJumpInput(false);
                        if (leftGround && motor.IsGrounded)
                        {
                            landed = true;
                            break;
                        }
                    }
                    Assert.That(landed, Is.True, "Jump must finish with a real landing.");
                    samples.Add(new HeightSample { mode = mode.ToString(), releaseAfterPhysicsSteps = releaseStep,
                        actualHeight = apexY - startY });
                    motor.SetJumpInput(false);
                    yield return Steps(2);
                }
            }

            var report = new HeightReport { gravityY = Physics.gravity.y, fixedDeltaTime = Time.fixedDeltaTime,
                maximumHeightTarget = 2.2f, minimumHeightTarget = 0.9f, samples = samples.ToArray() };
            var reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task003/JumpHeights.json"));
            Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            TestContext.WriteLine(JsonUtility.ToJson(report));
            for (var i = 0; i < 3; i++)
                Assert.That(samples[i + 3].actualHeight, Is.EqualTo(samples[i].actualHeight).Within(0.01f));
            foreach (var offset in new[] { 0, 3 })
            {
                // Semi-implicit Rigidbody integration at 0.02s yields slightly lower apexes than continuous math.
                Assert.That(samples[offset].actualHeight, Is.EqualTo(0.9f).Within(0.1f));
                Assert.That(samples[offset + 2].actualHeight, Is.EqualTo(2.2f).Within(0.1f));
                Assert.That(samples[offset + 1].actualHeight, Is.GreaterThan(samples[offset].actualHeight + 0.1f)
                    .And.LessThan(samples[offset + 2].actualHeight - 0.3f));
            }
        }
    }
}
