#if UNITY_EDITOR
using System.Collections;
using System;
using System.Linq;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class DimensionPhysicsSceneTests
    {
        [UnityTest, Category("Task017A")]
        public IEnumerator StoredDevelopmentSceneRunsRealInputFixedUpdatePhysicsAndAirRejection()
        {
            using (var input = new SimulatedInputSettingsScope())
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                void Keys(params Key[] keys)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update();
                }
                try
                {
                    yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                        "Assets/_DimensionTraveler/Scenes/Prototype_DimensionTransition.unity",
                        new LoadSceneParameters(LoadSceneMode.Single));
                    var controller = SceneManager.GetActiveScene().GetRootGameObjects()
                        .SelectMany(go => go.GetComponentsInChildren<DimensionController>()).Single();
                    DimensionPhysicsSceneFixture.DisablePresentation(controller.gameObject.scene);
                    yield return DimensionPhysicsSceneFixture.StartInTwoD(controller);
                    var body = controller.GetComponent<Rigidbody>();
                    body.interpolation = RigidbodyInterpolation.None;
                    body.position = new Vector3(0f, 2.5f, -3.5f); body.PublishTransform();
                    yield return new WaitForFixedUpdate();
                    var ground = controller.GetComponent<GroundDetector>();
                    var executor = controller.GetComponent<DimensionPhysicsTransition>();
                    for (var i = 0; i < 160 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
                    Assert.That(ground.IsGrounded, Is.True);
                    Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
                    Assert.That(ground.State.SupportSurface.TryGetSourceDepth(out var depth), Is.True);
                    controller.CooldownSeconds = 0.03f;
                    Keys(Key.E);
                    Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Transitioning));
                    for (var i = 0; i < 12 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
                    Assert.That(body.position.x, Is.EqualTo(depth).Within(0.0001f));
                    Assert.That(controller.GetComponent<DimensionOverlapExceptions>().OwnedPairCount, Is.GreaterThan(0));
                    var id = controller.LastTransitionId;
                    Keys(); Keys(Key.E);
                    // This scene has a registered camera gate, but presentation is disabled.
                    // There is no real blend to wait for and no fallback timer is added.
                    Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
                    Assert.That(controller.LastTransitionId, Is.EqualTo(id + 1));
                    for (var i = 0; i < 12 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D), executor.LastFailure);
                    Assert.That(body.position.x, Is.EqualTo(0f).Within(0.0001f));
                    yield return new WaitForSeconds(0.08f); Keys(Key.E);
                    Assert.That(controller.LastTransitionId, Is.EqualTo(id + 1), "Held key must not replay after recovery.");
                    Keys();
                    Keys(Key.Space);
                    yield return null;
                    for (var i = 0; i < 5 && body.linearVelocity.y < 1f; i++) yield return new WaitForFixedUpdate();
                    Assert.That(body.linearVelocity.y, Is.GreaterThan(1f));
                    yield return new WaitForSeconds(controller.CooldownSeconds + 0.02f);
                    Assert.That(ground.IsGrounded, Is.False);
                    Keys(Key.Space, Key.E);
                    Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.NotGrounded));
                    Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
                    Keys();
                    for (var i = 0; i < 180 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
                    Assert.That(ground.IsGrounded, Is.True);
                    Keys(Key.D);
                    for (var i = 0; i < 120 && body.position.z < 1.2f; i++) yield return new WaitForFixedUpdate();
                    Assert.That(ground.State.SupportSurface.Id, Is.EqualTo("projection.demo.b"));
                    Assert.That(ground.State.SupportSurface.TryGetSourceDepth(out var nextDepth), Is.True);
                    Assert.That(nextDepth, Is.EqualTo(5f));
                    Keys();
                    Keys(Key.E);
                    for (var i = 0; i < 12 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D), executor.LastFailure);
                    Assert.That(body.position.x, Is.EqualTo(nextDepth).Within(0.0001f));
                    Assert.That(ground.IsGrounded, Is.True);
                }
                finally { InputSystem.RemoveDevice(keyboard); }
            }
        }
    }

    // These pre-Task017 cases isolate the original physics contract. The development scene
    // now starts in 3D; use a real successful transition to prepare their unchanged 2D scenarios.
    internal static class DimensionPhysicsSceneFixture
    {
        internal static void DisablePresentation(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var c in root.GetComponentsInChildren<DimensionTraveler.Cameras.DimensionCameraCoordinator>()) c.enabled = false;
                foreach (var b in root.GetComponentsInChildren<Unity.Cinemachine.CinemachineBrain>()) b.enabled = false;
            }
        }
        internal static IEnumerator StartInTwoD(DimensionController controller, Action physicsStep = null)
        {
            if (controller.CurrentDimension == DimensionMode.Dimension2D) yield break;
            var detector = controller.GetComponent<GroundDetector>();
            var oldCooldown = controller.CooldownSeconds; controller.CooldownSeconds = 0f;
            for (int i = 0; i < 180 && !detector.IsGrounded; i++)
            {
                if (physicsStep != null) physicsStep(); else yield return new WaitForFixedUpdate();
            }
            Assert.That(controller.RequestTransition(DimensionMode.Dimension2D), Is.EqualTo(DimensionRequestResult.Accepted));
            for (int i = 0; i < 14 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
            {
                if (physicsStep != null) physicsStep(); else yield return new WaitForFixedUpdate();
            }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            controller.CooldownSeconds = oldCooldown;
        }
    }
}
#endif
