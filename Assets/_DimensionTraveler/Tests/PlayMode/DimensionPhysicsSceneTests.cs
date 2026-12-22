#if UNITY_EDITOR
using System.Collections;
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
        [UnityTest]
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
                    var body = controller.GetComponent<Rigidbody>();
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
                    Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Cooldown));
                    yield return new WaitForSeconds(0.08f);
                    Keys(Key.E);
                    Assert.That(controller.LastTransitionId, Is.EqualTo(id), "Held key must not replay after cooldown.");
                    Keys(); Keys(Key.E);
                    for (var i = 0; i < 12 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D), executor.LastFailure);
                    Assert.That(body.position.x, Is.EqualTo(0f).Within(0.0001f));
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
}
#endif
