using System;
using System.Collections;
using System.Reflection;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class JumpAssistPhysicsTests
    {
        private Scene scene;
        private PhysicsScene physics;
        private Rigidbody body;
        private PlayerMotor motor;
        private double now;
        private float stepTime;
        private bool held;
        private float lastLaunchY;

        [SetUp]
        public void SetUp()
        {
            scene = SceneManager.CreateScene("Jump Assist " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(floor, scene);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(12f, 1f, 4f);
            var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            SceneManager.MoveGameObjectToScene(player, scene);
            player.transform.position = new Vector3(0f, 3f, 0f);
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;
            var camera = new GameObject("Jump Assist Camera Reference");
            SceneManager.MoveGameObjectToScene(camera, scene);
            motor.MovementCamera = camera.transform;
            now = Time.fixedTimeAsDouble;
            stepTime = 0.02f;
            held = false;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.UnloadSceneAsync(scene);
        }

        private Vector3 Step(Vector2 input = default)
        {
            now += stepTime;
            motor.Simulate(input, stepTime, now);
            var applied = body.linearVelocity;
            physics.Simulate(stepTime);
            return applied;
        }

        private void Button(bool value)
        {
            motor.SubmitJumpInput(new JumpInput(value, value && !held, !value && held, now));
            held = value;
        }

        private void Settle()
        {
            for (var i = 0; i < 150 && !motor.IsGrounded; i++)
                Step();
            Assert.That(motor.IsGrounded, Is.True, "An actual upward static-floor contact is required.");
        }

        private Vector2 WalkInput => motor.MovementMode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up;

        private double WalkOffEdge()
        {
            Settle();
            for (var i = 0; i < 150; i++)
            {
                Step(WalkInput);
                if (!motor.IsGrounded)
                {
                    Assert.That(body.position.z, Is.GreaterThan(2f), "Must leave the physical platform edge.");
                    return now;
                }
            }
            Assert.Fail("The capsule did not walk off the platform.");
            return now;
        }

        private void Configure(float coyote, float buffer)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(PlayerMotor).GetField("coyoteTime", flags).SetValue(motor, coyote);
            typeof(PlayerMotor).GetField("jumpBufferTime", flags).SetValue(motor, buffer);
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void WalkOffCoyoteJumpUsesAirRatesAndCannotJumpAgain(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            var lostAt = WalkOffEdge();
            for (var i = 0; i < 3; i++)
                Step(WalkInput);
            var velocity = body.linearVelocity;
            velocity.z = 3f;
            body.linearVelocity = velocity;
            Button(true);
            var launch = Step(WalkInput);
            Assert.That(now - lostAt, Is.LessThan(0.1f));
            Assert.That(launch.y, Is.EqualTo(PlayerJumpMath.CalculateInitialSpeed(2.2f, Physics.gravity.y)).Within(0.0001f));
            Assert.That(launch.z, Is.EqualTo(3.56f).Within(0.0001f));
            Assert.That(motor.IsGrounded, Is.False, "Coyote permission must never extend actual ground.");
            Button(false);
            Step();
            var before = body.linearVelocity.y;
            Button(true);
            Assert.That(Step().y, Is.LessThanOrEqualTo(before));
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ExpiredCoyoteWindowCannotLaunch(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            WalkOffEdge();
            for (var i = 0; i < 5; i++)
                Step();
            Button(true);
            Assert.That(Step().y, Is.LessThan(0f));
            Assert.That(motor.IsGrounded, Is.False);
        }

        [TestCase(0.01f, true)]
        [TestCase(0.02f, true)]
        [TestCase(0.05f, true)]
        [TestCase(0.01f, false)]
        [TestCase(0.02f, false)]
        [TestCase(0.05f, false)]
        public void CoyoteDeadlineIsMeasuredFromContactLossAcrossPhysicsIntervals(float interval, bool atDeadline)
        {
            stepTime = interval;
            var lostAt = WalkOffEdge();
            var waits = (int)Math.Round(0.1d / interval) - (atDeadline ? 1 : 0);
            for (var i = 0; i < waits; i++)
                Step();
            Button(true);
            var applied = Step();
            Assert.That(now - lostAt, Is.EqualTo(atDeadline ? 0.1d : 0.1d + interval).Within(0.000001d));
            Assert.That(applied.y > 1f, Is.EqualTo(atDeadline));
            Assert.That(motor.IsGrounded, Is.False);
        }

        [TestCase(PlayerMovementMode.TwoD, false)]
        [TestCase(PlayerMovementMode.ThreeD, false)]
        [TestCase(PlayerMovementMode.TwoD, true)]
        [TestCase(PlayerMovementMode.ThreeD, true)]
        public void LandingConsumesBufferedRequestOnceWithMatchingVariableJump(PlayerMovementMode mode, bool shortTap)
        {
            motor.MovementMode = mode;
            body.position = new Vector3(0f, 1.12f, 0f);
            body.linearVelocity = Vector3.down * 1.5f;
            Button(true);
            if (shortTap)
                Button(false);
            var launch = WaitForBufferedLaunch();
            var height = shortTap ? 0.9f : 2.2f;
            Assert.That(launch.y, Is.EqualTo(PlayerJumpMath.CalculateInitialSpeed(height, Physics.gravity.y)).Within(0.0001f));
            var apexY = body.position.y;
            for (var i = 0; i < 150 && !motor.IsGrounded; i++)
            {
                Step();
                apexY = Mathf.Max(apexY, body.position.y);
            }
            Assert.That(motor.IsGrounded, Is.True);
            var measured = apexY - lastLaunchY;
            Assert.That(measured, Is.EqualTo(height).Within(0.1f));
            var report = new BufferedHeightReport { mode = mode.ToString(), shortTap = shortTap,
                height = measured, gravityY = Physics.gravity.y, deltaTime = stepTime };
            var reportPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,
                "../Logs/Task005/BufferedHeight_" + mode + "_" + (shortTap ? "Tap" : "Held") + ".json"));
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(reportPath));
            System.IO.File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            var landedY = body.position.y;
            for (var i = 0; i < 15; i++)
                Step();
            Assert.That(body.position.y, Is.EqualTo(landedY).Within(0.03f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(0f).Within(0.1f));
        }

        private Vector3 WaitForBufferedLaunch()
        {
            for (var i = 0; i < 12; i++)
            {
                var groundedBefore = motor.IsGrounded;
                var beforeY = body.position.y;
                var applied = Step();
                if (applied.y > 1f)
                {
                    Assert.That(groundedBefore, Is.True, "Buffered input must wait for actual ground.");
                    Assert.That(motor.IsGrounded, Is.False);
                    lastLaunchY = beforeY;
                    return applied;
                }
            }
            Assert.Fail("The valid buffered request did not execute on landing.");
            return Vector3.zero;
        }

        [Serializable]
        public class BufferedHeightReport
        {
            public string mode;
            public bool shortTap;
            public float height;
            public float gravityY;
            public float deltaTime;
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ExpiredBufferedInputDoesNotJumpOnLateLanding(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            Button(true);
            for (var i = 0; i < 70; i++)
                Assert.That(Step().y, Is.LessThanOrEqualTo(0.1f));
            Assert.That(motor.IsGrounded, Is.True);
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void BufferedTapOnPlatformEdgeHasShortJumpHeight(PlayerMovementMode mode)
        {
            motor.MovementMode = mode;
            body.position = new Vector3(0f, 1.12f, 2.1f);
            body.linearVelocity = Vector3.down * 1.5f;
            Button(true);
            Button(false);
            WaitForBufferedLaunch();
            var launchY = body.position.y;
            var apexY = launchY;
            for (var i = 0; i < 35; i++)
            {
                Step();
                apexY = Mathf.Max(apexY, body.position.y);
            }
            // The first integrated upward step is already included in launchY.
            Assert.That(apexY - launchY, Is.GreaterThan(0.6f).And.LessThan(1f));
        }

        [Test]
        public void LandingExactlyAtBufferDeadlineExecutesOnNextPhysicsStep()
        {
            // PhysX reports contact on the step after the capsule first reaches the surface.
            // This measured drop produces actual contact on the fifth (0.10s) step.
            body.position = new Vector3(0f, 1.11f, 0f);
            body.linearVelocity = Vector3.down;
            var pressedAt = now;
            Button(true);
            for (var i = 0; i < 4; i++)
            {
                Step();
                Assert.That(motor.IsGrounded, Is.False);
            }
            Step();
            Assert.That(motor.IsGrounded, Is.True);
            Assert.That(now - pressedAt, Is.EqualTo(0.1d).Within(0.000001d));
            Assert.That(Step().y, Is.GreaterThan(6f), "A timely landing must survive the next FixedUpdate boundary.");
        }

        [Test]
        public void LandingOneStepAfterBufferDeadlineDoesNotJump()
        {
            // This measured drop produces actual contact on the sixth (0.12s) step.
            body.position = new Vector3(0f, 1.15f, 0f);
            body.linearVelocity = Vector3.down;
            Button(true);
            for (var i = 0; i < 5; i++)
            {
                Step();
                Assert.That(motor.IsGrounded, Is.False);
            }
            Step();
            Assert.That(motor.IsGrounded, Is.True);
            Assert.That(Step().y, Is.LessThanOrEqualTo(0.1f));
        }

        [Test]
        public void NormalJumpDoesNotLeaveAnotherCoyoteJumpAvailable()
        {
            Settle();
            Button(true);
            Step();
            Button(false);
            Step();
            var rising = body.linearVelocity.y;
            Button(true);
            Assert.That(Step().y, Is.LessThanOrEqualTo(rising));
            Assert.That(motor.IsGrounded, Is.False);
        }

        [Test]
        public void ActualLandingRestoresOpportunityAfterExpiredGrace()
        {
            WalkOffEdge();
            for (var i = 0; i < 7; i++)
                Step();
            body.position = new Vector3(0f, 1.3f, 0f);
            body.linearVelocity = Vector3.down;
            Settle();
            Button(true);
            Assert.That(Step().y, Is.GreaterThan(6f));
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ZeroWindowsAllowNormalGroundJump(PlayerMovementMode mode)
        {
            Configure(0f, 0f);
            motor.MovementMode = mode;
            Settle();
            Button(true);
            Assert.That(Step().y, Is.GreaterThan(6f));
        }

        [Test]
        public void ZeroCoyoteTimeRejectsWalkOffJump()
        {
            Configure(0f, 0.1f);
            WalkOffEdge();
            Button(true);
            Assert.That(Step().y, Is.LessThanOrEqualTo(0f));
        }

        [Test]
        public void ZeroBufferTimeRejectsPreLandingTap()
        {
            Configure(0.1f, 0f);
            body.position = new Vector3(0f, 1.12f, 0f);
            body.linearVelocity = Vector3.down * 1.5f;
            Button(true);
            Button(false);
            for (var i = 0; i < 15; i++)
                Assert.That(Step().y, Is.LessThanOrEqualTo(0.1f));
            Assert.That(motor.IsGrounded, Is.True);
        }
    }
}
