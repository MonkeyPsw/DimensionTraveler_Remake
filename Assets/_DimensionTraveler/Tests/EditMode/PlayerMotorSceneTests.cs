using System.Linq;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace DimensionTraveler.Tests
{
    public class PlayerMotorSceneTests
    {
        [Test]
        public void BootstrapConnectsExistingMoveActionAndExplicitCameraToMotor()
        {
            const string path = "Assets/_DimensionTraveler/Scenes/Prototype_Bootstrap.unity";
            var scene = SceneManager.GetSceneByPath(path);
            var openedByTest = !scene.IsValid() || !scene.isLoaded;
            if (openedByTest)
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                var roots = scene.GetRootGameObjects();
                var player = roots.Single(go => go.name == "Temporary Player");
                var reader = player.GetComponent<InputReader>();
                var motor = player.GetComponent<PlayerMotor>();
                Assert.That(reader, Is.Not.Null);
                Assert.That(motor, Is.Not.Null);
                var detector = player.GetComponent<GroundDetector>();
                Assert.That(detector, Is.Not.Null);
                var detectorSettings = new SerializedObject(detector);
                Assert.That(detectorSettings.FindProperty("groundProbeDistance").floatValue, Is.EqualTo(0.08f));
                Assert.That(detectorSettings.FindProperty("groundProbeRadiusScale").floatValue, Is.EqualTo(0.9f));
                Assert.That(detectorSettings.FindProperty("groundLayerMask").intValue & 1, Is.EqualTo(1));
                Assert.That(motor.MovementMode, Is.EqualTo(PlayerMovementMode.TwoD));
                Assert.That(motor.MovementCamera, Is.EqualTo(roots.Single(go => go.name == "Main Camera").transform));
                Assert.That(new SerializedObject(motor).FindProperty("inputReader").objectReferenceValue, Is.EqualTo(reader));
                var actions = new SerializedObject(reader).FindProperty("inputActions").objectReferenceValue;
                Assert.That(AssetDatabase.GetAssetPath(actions), Is.EqualTo("Assets/InputSystem_Actions.inputactions"));
                var move = ((InputActionAsset)actions).FindAction("Player/Move", true);
                Assert.That(move.type, Is.EqualTo(InputActionType.Value));
                Assert.That(move.expectedControlType, Is.EqualTo("Vector2"));
                Assert.That(Time.fixedDeltaTime, Is.EqualTo(0.02f).Within(0.000001f));
            }
            finally
            {
                if (openedByTest)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
