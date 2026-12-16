using System.Collections;
using System.Linq;
using DimensionTraveler.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class InputReaderTests
    {
        private Keyboard keyboard;
        private Gamepad gamepad;
        private InputReader reader;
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

        private void KeyboardState(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }

        [UnityTest]
        public IEnumerator WasdInputReachesRigidbodyAndReleaseClearsInput()
        {
            var initialZ = body.position.z;
            KeyboardState(Key.D, Key.W);
            yield return null;
            yield return null;
            Assert.That(reader.MoveInput, Is.EqualTo(Vector2.one), "Vertical keys must not reduce 2D horizontal input.");
            for (var i = 0; i < 15; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(body.position.z, Is.GreaterThan(initialZ + 0.5f));
            KeyboardState();
            yield return null;
            yield return null;
            Assert.That(reader.MoveInput, Is.EqualTo(Vector2.zero));
            for (var i = 0; i < 10; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude, Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator ArrowKeysAreReadAsVector2()
        {
            KeyboardState(Key.LeftArrow, Key.DownArrow);
            yield return null;
            yield return null;
            Assert.That(reader.MoveInput, Is.EqualTo(new Vector2(-1f, -1f)));
        }

        [UnityTest]
        public IEnumerator GamepadLeftStickIsReadAndDisableClearsInput()
        {
            InputSystem.QueueStateEvent(gamepad, new GamepadState { leftStick = Vector2.right });
            InputSystem.Update();
            yield return null;
            yield return null;
            Assert.That(reader.MoveInput, Is.EqualTo(Vector2.right));
            reader.enabled = false;
            Assert.That(reader.MoveInput, Is.EqualTo(Vector2.zero));
            reader.enabled = true;
            yield return null;
            yield return null;
            Assert.That(reader.MoveInput, Is.EqualTo(Vector2.right));
        }
    }
}
