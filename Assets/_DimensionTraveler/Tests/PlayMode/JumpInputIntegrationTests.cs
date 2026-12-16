using System.Collections;
using System.Linq;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class JumpInputIntegrationTests
    {
        private Keyboard keyboard;
        private Gamepad gamepad;
        private InputReader reader;
        private PlayerMotor motor;
        private Rigidbody body;
        private SimulatedInputSettingsScope inputSettings;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            inputSettings = new SimulatedInputSettingsScope();
            keyboard = InputSystem.AddDevice<Keyboard>();
            gamepad = InputSystem.AddDevice<Gamepad>();
            yield return SceneManager.LoadSceneAsync(
                "Assets/_DimensionTraveler/Scenes/Prototype_Bootstrap.unity", LoadSceneMode.Single);
            var player = SceneManager.GetActiveScene().GetRootGameObjects().Single(go => go.name == "Temporary Player");
            reader = player.GetComponent<InputReader>();
            motor = player.GetComponent<PlayerMotor>();
            body = player.GetComponent<Rigidbody>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (reader != null)
                reader.enabled = false;
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(gamepad);
            inputSettings?.Dispose();
            yield return null;
        }

        private IEnumerator WaitForGround()
        {
            for (var i = 0; i < 150 && !motor.IsGrounded; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(motor.IsGrounded, Is.True);
        }

        [UnityTest]
        public IEnumerator ShortTapReachesAutomaticMotorAcrossModesAndPhysicsIntervals()
        {
            var originalInterval = Time.fixedDeltaTime;
            var originalMode = motor.MovementMode;
            var originalCamera = motor.MovementCamera.rotation;
            var reports = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var interval in new[] { 0.01f, 0.02f, 0.05f })
                foreach (var mode in new[] { PlayerMovementMode.TwoD, PlayerMovementMode.ThreeD })
                {
                    Time.fixedDeltaTime = interval;
                    motor.MovementMode = mode;
                    motor.MovementCamera.rotation = Quaternion.Euler(40f, 0f, 0f);
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                    yield return null;
                    body.position = new Vector3(0f, 3f, 0f);
                    body.linearVelocity = Vector3.zero;
                    motor.GetComponent<GroundDetector>().InvalidateForJump();
                    yield return WaitForGround();
                    var startY = body.position.y;
                    var apex = startY;
                    var leftGround = false;
                    var landed = false;
                    // Both events are processed before the next automatic FixedUpdate.
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                    Assert.That(reader.JumpHeld, Is.False);
                    var deadline = Time.timeAsDouble + 2d;
                    while (Time.timeAsDouble < deadline)
                    {
                        yield return new WaitForFixedUpdate();
                        apex = Mathf.Max(apex, body.position.y);
                        leftGround |= body.linearVelocity.y > 0.1f;
                        if (leftGround && motor.IsGrounded)
                        {
                            landed = true;
                            break;
                        }
                    }
                    Assert.That(leftGround && landed, Is.True, $"Short tap lost: {mode}, dt={interval}");
                    Assert.That(apex - startY, Is.GreaterThan(0.6f).And.LessThan(1f));
                    var restUntil = Time.timeAsDouble + 0.16d;
                    while (Time.timeAsDouble < restUntil)
                    {
                        yield return new WaitForFixedUpdate();
                        Assert.That(motor.IsGrounded, Is.True, "A consumed tap cannot repeat.");
                    }
                    reports.Add($"{mode}, dt={interval:F2}, height={apex - startY:F6}, oneJump=true");
                }
                System.IO.File.WriteAllLines("Logs/Task006/AutomaticInputIntervals.txt", reports);
            }
            finally
            {
                Time.fixedDeltaTime = originalInterval;
                motor.MovementMode = originalMode;
                motor.MovementCamera.rotation = originalCamera;
            }
        }

        [UnityTest]
        public IEnumerator SpacePressAndReleaseWithinOneInputUpdateStillStartsShortJump()
        {
            yield return WaitForGround();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            Assert.That(reader.JumpHeld, Is.False);
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(0f).And.LessThan(4.21f));
            Assert.That(motor.IsGrounded, Is.False);
        }

        [UnityTest]
        public IEnumerator GamepadSouthButtonStartsJumpAndReleaseCutsRise()
        {
            yield return WaitForGround();
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.South));
            InputSystem.Update();
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(reader.JumpHeld, Is.True);
            Assert.That(body.linearVelocity.y, Is.GreaterThan(5.8f));
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            InputSystem.Update();
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(0f).And.LessThan(4.21f));
        }

        [UnityTest]
        public IEnumerator SpaceTapBeforeLandingIsBufferedWithoutHoldingButton()
        {
            for (var i = 0; i < 100 && (body.position.y > 1.2f || body.linearVelocity.y >= 0f); i++)
                yield return new WaitForFixedUpdate();
            Assert.That(motor.IsGrounded, Is.False);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
            yield return null;
            var jumped = false;
            for (var i = 0; i < 10; i++)
            {
                yield return new WaitForFixedUpdate();
                if (body.linearVelocity.y > 0.5f)
                {
                    jumped = true;
                    Assert.That(body.linearVelocity.y, Is.LessThan(4.21f));
                    break;
                }
            }
            Assert.That(jumped, Is.True);
            Assert.That(reader.JumpHeld, Is.False);
        }

        [UnityTest]
        public IEnumerator SpacePressedInAirDoesNotExecuteAfterLanding()
        {
            Assert.That(motor.IsGrounded, Is.False);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            InputSystem.Update();
            yield return null;
            yield return null;
            yield return WaitForGround();
            var landedY = body.position.y;
            for (var i = 0; i < 20; i++)
            {
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.y, Is.EqualTo(landedY).Within(0.03f));
            }
            Assert.That(reader.JumpHeld, Is.True);
            Assert.That(Mathf.Abs(body.linearVelocity.y), Is.LessThan(0.1f));
        }
    }
}
