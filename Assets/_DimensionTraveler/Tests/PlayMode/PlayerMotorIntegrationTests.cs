using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class PlayerMotorIntegrationTests
    {
        private readonly List<Scene> scenes = new List<Scene>();

        private Rig CreateRig(PlayerMovementMode mode, bool platform = false)
        {
            var rig = new Rig(mode, platform);
            scenes.Add(rig.Scene);
            return rig;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var scene in scenes)
                yield return SceneManager.UnloadSceneAsync(scene);
            scenes.Clear();
        }

        // One continuous physical sequence covers the interaction between movement, reversal,
        // a normal jump, a buffered second jump and the return to ground rates in both modes.
        [TestCase(false)]
        [TestCase(true)]
        public void MovingJumpReversalBufferedLandingAndGroundRecoveryMatchAcrossModes(bool bufferedTap)
        {
            MotionReport previous = null;
            foreach (var mode in new[] { PlayerMovementMode.TwoD, PlayerMovementMode.ThreeD })
            {
                var rig = CreateRig(mode);
                rig.Settle();
                var report = new MotionReport { mode = mode.ToString(), bufferedTap = bufferedTap };
                var before = rig.Body.linearVelocity;
                var applied = rig.Step(rig.Forward);
                report.groundAcceleration = (applied.z - before.z) / Rig.Delta;
                Assert.That(report.groundAcceleration, Is.EqualTo(35f).Within(0.001f));
                for (var i = 0; i < 100 && applied.z < 5.9999f; i++)
                    applied = rig.Step(rig.Forward);
                Assert.That(applied.z, Is.EqualTo(6f).Within(0.0001f));
                report.maximumAssignedSpeed = applied.z;
                report.groundSolverSpeed = rig.Body.linearVelocity.z;

                var firstLaunchY = rig.Body.position.y;
                before = rig.Body.linearVelocity;
                rig.Button(true);
                applied = rig.Step(rig.Forward);
                Assert.That(applied.z, Is.EqualTo(Mathf.Min(6f, before.z + 28f * Rig.Delta)).Within(0.0001f));
                Assert.That(applied.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 2.2f)).Within(0.0001f));
                Assert.That(rig.Motor.IsGrounded, Is.False);
                report.launchHorizontalSpeed = applied.z;
                var firstApex = rig.Body.position.y;

                // Reverse while rising. Compare vertical velocity before physics, then let gravity run.
                var reversed = false;
                for (var i = 0; i < 30; i++)
                {
                    before = rig.Body.linearVelocity;
                    applied = rig.Step(-rig.Forward);
                    Assert.That(applied.y, Is.EqualTo(before.y).Within(0.00001f));
                    Assert.That(applied.z, Is.EqualTo(Mathf.Max(-6f, before.z - 28f * Rig.Delta)).Within(0.0001f));
                    if (i == 0)
                        report.airAcceleration = (before.z - applied.z) / Rig.Delta;
                    firstApex = Mathf.Max(firstApex, rig.Body.position.y);
                    if (applied.z < 0f && !reversed)
                    {
                        reversed = true;
                        report.reverseElapsed = (i + 1) * Rig.Delta;
                        report.reverseVerticalSpeed = applied.y;
                    }
                }
                Assert.That(reversed, Is.True);
                Assert.That(report.reverseVerticalSpeed, Is.GreaterThan(0f));
                before = rig.Body.linearVelocity;
                applied = rig.Step(Vector2.zero);
                report.airDeceleration = (applied.z - before.z) / Rig.Delta;
                Assert.That(report.airDeceleration, Is.EqualTo(32f).Within(0.001f));
                Assert.That(applied.y, Is.EqualTo(before.y));
                firstApex = Mathf.Max(firstApex, rig.Body.position.y);

                var requested = false;
                var secondLaunchY = 0f;
                var secondApex = 0f;
                var bufferedLaunched = false;
                var landedAfterSecond = false;
                var requestedAt = 0d;
                for (var i = 0; i < 250; i++)
                {
                    if (!requested && rig.Body.linearVelocity.y < -0.5f
                        && rig.Body.position.y - firstLaunchY < 0.18f)
                    {
                        Assert.That(rig.Motor.IsGrounded, Is.False, "The new request must precede actual landing.");
                        rig.Button(false);
                        rig.Button(true);
                        if (bufferedTap)
                            rig.Button(false);
                        requestedAt = rig.Now;
                        requested = true;
                    }
                    var groundedBefore = rig.Motor.IsGrounded;
                    var beforeY = rig.Body.position.y;
                    before = rig.Body.linearVelocity;
                    applied = rig.Step(-rig.Forward);
                    if (!bufferedLaunched && requested && applied.y > 0.5f)
                    {
                        Assert.That(groundedBefore, Is.True, "A consumed normal jump cannot grant another coyote jump.");
                        Assert.That(rig.LastLandingTime - requestedAt, Is.InRange(0d, 0.100001d));
                        Assert.That(applied.z, Is.EqualTo(Mathf.Max(-6f, before.z - 28f * Rig.Delta)).Within(0.0001f));
                        Assert.That(Mathf.Abs(applied.z), Is.GreaterThan(1f), "Buffered launch must retain movement.");
                        Assert.That(applied.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * (bufferedTap ? 0.9f : 2.2f)))
                            .Within(0.0001f));
                        bufferedLaunched = true;
                        secondLaunchY = beforeY;
                        secondApex = rig.Body.position.y;
                        report.bufferLandingElapsed = (float)(rig.LastLandingTime - requestedAt);
                        report.bufferExecutionElapsed = (float)(rig.Now - requestedAt);
                        report.bufferLaunchHorizontalSpeed = applied.z;
                    }
                    if (!bufferedLaunched)
                        firstApex = Mathf.Max(firstApex, rig.Body.position.y);
                    else
                    {
                        secondApex = Mathf.Max(secondApex, rig.Body.position.y);
                        if (rig.Motor.IsGrounded)
                        {
                            landedAfterSecond = true;
                            break;
                        }
                    }
                }
                Assert.That(bufferedLaunched && landedAfterSecond, Is.True);
                report.normalHeight = firstApex - firstLaunchY;
                report.bufferedHeight = secondApex - secondLaunchY;
                Assert.That(report.normalHeight, Is.EqualTo(2.2f).Within(0.1f));
                Assert.That(report.bufferedHeight, Is.EqualTo(bufferedTap ? 0.9f : 2.2f).Within(0.1f));

                before = rig.Body.linearVelocity;
                applied = rig.Step(rig.Forward);
                report.landingAcceleration = (applied.z - before.z) / Rig.Delta;
                Assert.That(report.landingAcceleration, Is.EqualTo(35f).Within(0.001f));
                before = rig.Body.linearVelocity;
                applied = rig.Step(Vector2.zero);
                report.landingDeceleration = (applied.z - before.z) / Rig.Delta;
                Assert.That(report.landingDeceleration, Is.EqualTo(45f).Within(0.001f));
                for (var i = 0; i < 20; i++)
                {
                    Assert.That(rig.Step(Vector2.zero).y, Is.LessThanOrEqualTo(0.1f));
                    Assert.That(rig.Motor.IsGrounded, Is.True, "Held input must not repeat after landing.");
                }
                if (previous != null)
                {
                    Assert.That(report.normalHeight, Is.EqualTo(previous.normalHeight).Within(0.0001f));
                    Assert.That(report.bufferedHeight, Is.EqualTo(previous.bufferedHeight).Within(0.0001f));
                    Assert.That(report.reverseElapsed, Is.EqualTo(previous.reverseElapsed));
                    Assert.That(report.maximumAssignedSpeed, Is.EqualTo(previous.maximumAssignedSpeed));
                    Assert.That(report.bufferLandingElapsed, Is.EqualTo(previous.bufferLandingElapsed).Within(0.0001f));
                }
                previous = report;
                WriteReport("Motion_" + mode + "_" + (bufferedTap ? "Tap" : "Held"), report);
            }
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ExpiredCoyoteRequestWaitsForActualLowerPlatformContactThenUsesBuffer(PlayerMovementMode mode)
        {
            var rig = CreateRig(mode, true);
            rig.Settle();
            for (var i = 0; i < 150 && rig.Motor.IsGrounded; i++)
                rig.Step(rig.Forward);
            Assert.That(rig.Motor.IsGrounded, Is.False);
            var lostAt = rig.Now;
            while (rig.Now - lostAt <= 0.100001d)
                rig.Step(rig.Forward);
            // Expired grace alone does not imply landing is imminent. Request only once the
            // capsule is actually approaching the lower surface, inside the buffer's time range.
            for (var i = 0; i < 100 && rig.LowerFloorClearance > 0.12f && !rig.Motor.IsGrounded; i++)
                rig.Step(rig.Forward);
            Assert.That(rig.Motor.IsGrounded, Is.False);
            rig.Button(true);
            var requestedAt = rig.Now;
            var before = rig.Body.linearVelocity;
            Assert.That(rig.Step(rig.Forward).y, Is.EqualTo(before.y), "Expired coyote must not launch in air.");
            var launched = false;
            for (var i = 0; i < 25; i++)
            {
                var groundedBefore = rig.Motor.IsGrounded;
                var applied = rig.Step(rig.Forward);
                if (applied.y <= 1f)
                    continue;
                Assert.That(groundedBefore, Is.True, "Only a real lower-platform landing may restore the chance.");
                Assert.That(rig.LastLandingTime - requestedAt, Is.InRange(0d, 0.100001d));
                Assert.That(rig.Motor.IsGrounded, Is.False);
                WriteReport("ExpiredCoyoteThenBuffer_" + mode, new GraceBufferReport
                {
                    mode = mode.ToString(), requestAfterLoss = requestedAt - lostAt,
                    landingAfterRequest = rig.LastLandingTime - requestedAt,
                    launchAfterRequest = rig.Now - requestedAt, launchSpeedY = applied.y
                });
                launched = true;
                break;
            }
            Assert.That(launched, Is.True, "The valid buffer should execute after expired grace, on actual landing.");
        }

        private static void WriteReport(string name, object report)
        {
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task006"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".json"), JsonUtility.ToJson(report, true));
        }

        [Serializable]
        public class MotionReport
        {
            public string mode;
            public bool bufferedTap;
            public float maximumAssignedSpeed, groundSolverSpeed, launchHorizontalSpeed;
            public float groundAcceleration, airAcceleration, airDeceleration;
            public float landingAcceleration, landingDeceleration;
            public float reverseElapsed, reverseVerticalSpeed, normalHeight, bufferedHeight;
            public float bufferLandingElapsed, bufferExecutionElapsed, bufferLaunchHorizontalSpeed;
        }

        [Serializable]
        public class GraceBufferReport
        {
            public string mode;
            public double requestAfterLoss, landingAfterRequest, launchAfterRequest;
            public float launchSpeedY;
        }

        private sealed class Rig
        {
            public const float Delta = 0.02f;
            public readonly Scene Scene;
            public readonly Rigidbody Body;
            public readonly PlayerMotor Motor;
            private readonly PhysicsScene physics;
            private bool held;
            public double Now { get; private set; }
            public double LastLandingTime { get; private set; }
            public float LowerFloorClearance => Body.GetComponent<CapsuleCollider>().bounds.min.y + 0.45f;
            public Vector2 Forward => Motor.MovementMode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up;

            public Rig(PlayerMovementMode mode, bool platform)
            {
                Scene = SceneManager.CreateScene("Motor Integration " + Guid.NewGuid(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                physics = Scene.GetPhysicsScene();
                AddFloor(new Vector3(0f, -0.5f, 0f), new Vector3(80f, 1f, platform ? 4f : 80f));
                if (platform)
                    AddFloor(new Vector3(0f, -0.95f, 0f), new Vector3(80f, 1f, 80f));
                var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                SceneManager.MoveGameObjectToScene(player, Scene);
                player.transform.position = new Vector3(0f, 3f, 0f);
                Body = player.AddComponent<Rigidbody>();
                Body.constraints = RigidbodyConstraints.FreezeRotation;
                Motor = player.AddComponent<PlayerMotor>();
                Motor.enabled = false;
                Motor.MovementMode = mode;
                var camera = new GameObject("Aligned Tilted Camera Reference");
                SceneManager.MoveGameObjectToScene(camera, Scene);
                camera.transform.rotation = Quaternion.Euler(40f, 0f, 0f);
                Motor.MovementCamera = camera.transform;
                Now = Time.timeAsDouble;
            }

            private void AddFloor(Vector3 position, Vector3 scale)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SceneManager.MoveGameObjectToScene(floor, Scene);
                floor.transform.position = position;
                floor.transform.localScale = scale;
            }

            public Vector3 Step(Vector2 input)
            {
                Now += Delta;
                var wasGrounded = Motor.IsGrounded;
                Motor.Simulate(input, Delta, Now);
                var applied = Body.linearVelocity;
                physics.Simulate(Delta);
                if (!wasGrounded && Motor.IsGrounded)
                    LastLandingTime = Now;
                Assert.That(new Vector2(applied.x, applied.z).magnitude, Is.LessThanOrEqualTo(6.0001f));
                if (Motor.MovementMode == PlayerMovementMode.TwoD)
                    Assert.That(Body.position.x, Is.EqualTo(0f).Within(0.001f));
                return applied;
            }

            public void Button(bool value)
            {
                Motor.SubmitJumpInput(new JumpInput(value, value && !held, !value && held, Now));
                held = value;
            }

            public void Settle()
            {
                for (var i = 0; i < 150 && !Motor.IsGrounded; i++)
                    Step(Vector2.zero);
                Assert.That(Motor.IsGrounded, Is.True);
            }
        }
    }
}
