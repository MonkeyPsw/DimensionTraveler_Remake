using System;
using System.Collections;
using System.Reflection;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class DimensionControllerIntegrationTests
    {
        private Scene scene;
        private PhysicsScene physics;
        private GameObject floor, player;
        private SupportSurfaceIdentity identity;
        private GroundDetector detector;
        private PlayerMotor motor;
        private Rigidbody body;
        private DimensionController controller;
        private ManualDimensionTransitionExecutor executor;
        private ProjectionPlayground setup;
        private WorldProjectionGenerator generator;
        private InputReader reader;
        private InputActionAsset actions;
        private Keyboard keyboard;
        private SimulatedInputSettingsScope inputSettings;
        private double simulationTime;

        private static void Set(object target, string name, object value) => target.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private GameObject New(string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }
        private void Create(bool projected = false, bool input = false, bool rebind = false, bool controllerEnabled = true)
        {
            scene = SceneManager.CreateScene("Dimension controller " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            floor = New("Original support");
            floor.transform.position = new Vector3(projected ? -7f : 0f, -0.5f, 0f);
            floor.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, 20f);
            identity = floor.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", "source");
            Set(identity, "hasProjectionDepth", true);
            player = New("Controller player");
            player.SetActive(false);
            player.transform.position = Vector3.up * 3f;
            player.AddComponent<CapsuleCollider>().height = 2f;
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;
            motor.MovementMode = PlayerMovementMode.TwoD;
            detector = player.GetComponent<GroundDetector>();
            executor = New("Manual executor").AddComponent<ManualDimensionTransitionExecutor>();
            if (input)
            {
                inputSettings = new SimulatedInputSettingsScope();
                keyboard = InputSystem.AddDevice<Keyboard>();
                actions = ScriptableObject.CreateInstance<InputActionAsset>();
                var map = actions.AddActionMap("Player");
                map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
                map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
                reader = player.AddComponent<InputReader>();
                Set(reader, "inputActions", actions);
                if (rebind) Set(reader, "dimensionToggle", new InputAction("DimensionToggle", InputActionType.Button, "<Keyboard>/q"));
            }
            controller = player.AddComponent<DimensionController>();
            Set(controller, "transitionExecutor", executor);
            Set(controller, "initialDimension", projected ? DimensionMode.Dimension2D : DimensionMode.Dimension3D);
            controller.enabled = controllerEnabled;
            player.SetActive(true);
            if (projected)
            {
                generator = New("Projection owner").AddComponent<WorldProjectionGenerator>();
                generator.SetSources(new[] { identity });
                setup = New("Development setup").AddComponent<ProjectionPlayground>();
                setup.Configure(detector, generator, true);
                Assert.That(setup.ApplySetup(), Is.True);
            }
            simulationTime = Time.timeAsDouble;
            Physics.SyncTransforms();
        }
        private void Step()
        {
            simulationTime += 0.02d;
            motor.Simulate(Vector2.zero, 0.02f, simulationTime);
            physics.Simulate(0.02f);
        }
        private void Land()
        {
            for (var i = 0; i < 180 && !detector.IsGrounded; i++) Step();
            Assert.That(detector.IsGrounded, Is.True, "Actual 3D contacts must establish support.");
            Step(); Step();
        }
        private void KeyState(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
        }
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (reader != null) reader.enabled = false;
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            inputSettings?.Dispose();
            if (setup != null) setup.RestoreSetup();
            if (generator != null) generator.ClearProjections();
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            if (actions != null) Object.Destroy(actions);
        }

        [Test]
        public void InitiallyDisabledControllerRejectsRequestsUntilEnabled()
        {
            Create(controllerEnabled: false); Land();
            Assert.That(controller.CanToggle, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.ControllerDisabled));
            Assert.That(executor.Starts, Is.Zero);
            controller.enabled = true;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(executor.Starts, Is.EqualTo(1));
        }

        [Test]
        public void RealLandingAuthorizesAndJumpImmediatelyRejectsUntilLanding()
        {
            Create();
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            Land();
            Assert.That(controller.CanToggle, Is.True);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            controller.CancelTransition();
            motor.SetJumpInput(true);
            Step();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(0f));
            Assert.That(detector.IsGrounded, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            motor.SetJumpInput(false);
            Land();
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [Test]
        public void ActualEdgeLossWithCoyoteOpportunityStillRejectsTransition()
        {
            Create(); Land();
            body.position = new Vector3(0f, body.position.y, 20f);
            Physics.SyncTransforms();
            Step();
            Assert.That(detector.IsGrounded, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            motor.SetJumpInput(true);
            Step();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(5f), "Motor still has its independent coyote jump opportunity.");
        }

        [Test]
        public void ProjectedContactUsesOriginalDepthAndSuccessDoesNotApplyPhysicalModes()
        {
            Create(projected: true); Land();
            var position = body.position;
            var velocity = body.linearVelocity;
            var constraints = body.constraints;
            var collider = detector.State.GroundCollider;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(executor.Request.SourceDepth, Is.EqualTo(-7f));
            Assert.That(executor.Request.Support.IsProjected, Is.True);
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            executor.Finish();
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded));
            Assert.That(body.position, Is.EqualTo(position));
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.constraints, Is.EqualTo(constraints));
            Assert.That(motor.MovementMode, Is.EqualTo(PlayerMovementMode.TwoD));
            Assert.That(detector.GeometryMode, Is.EqualTo(GroundGeometryMode.Projected));
            Assert.That(detector.State.GroundCollider, Is.SameAs(collider));
            Assert.That(generator.CollisionsEnabled, Is.True);
        }

        [UnityTest]
        public IEnumerator DestroyedOriginalRejectsProjectedRequestAndPendingSuccess()
        {
            Create(projected: true); Land();
            controller.RequestToggle();
            Object.Destroy(floor);
            yield return null;
            Assert.That(detector.IsGrounded, Is.False);
            executor.Finish();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [Test]
        public void MissingIdentityOrReturnDepthRejectsWithoutChangingGroundRules()
        {
            Create(projected: true); Land();
            // The original setup supplies real contacts at X=0. Initialize a 2D controller
            // independently of this development geometry mode to exercise missing return depth.
            setup.RestoreSetup();
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            Physics.SyncTransforms();
            Land();
            Set(identity, "hasProjectionDepth", false);
            Assert.That(detector.IsGrounded, Is.True);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.SourceDepthUnavailable));
            Object.DestroyImmediate(identity);
            Assert.That(detector.IsGrounded, Is.True);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.InvalidSupportSurface));
        }

        [Test]
        public void GroundChangeDuringExecutionCannotCommitSuccess()
        {
            Create(); Land();
            controller.RequestToggle();
            motor.SetJumpInput(true);
            Step();
            executor.Finish();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [UnityTest]
        public IEnumerator DisabledExecutorRecoversAndLateSuccessCannotAffectRetry()
        {
            Create(); Land();
            controller.RequestToggle();
            var old = executor.Request.Id;
            var complete = executor.Completion;
            executor.enabled = false;
            yield return null;
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutorUnavailable));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
            executor.enabled = true;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            complete(old, DimensionExecutionResult.Succeeded);
            Assert.That(controller.ActiveTransition.Value.Id, Is.GreaterThan(old));
            executor.Finish(DimensionExecutionResult.Failed);
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.Finish();
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
        }

        [UnityTest]
        public IEnumerator InputReaderDropsBusyAndCooldownPressesAndHeldKeyNeverReplays()
        {
            Create(input: true); Land();
            controller.CooldownSeconds = 0.03f;
            KeyState(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
            KeyState(); KeyState(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.AlreadyTransitioning));
            Assert.That(executor.Starts, Is.EqualTo(1));
            executor.Finish();
            KeyState(); KeyState(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Cooldown));
            yield return new WaitForSeconds(0.06f);
            // This fixture owns a manual local PhysicsScene. Automatic detector FixedUpdates
            // can expire contacts while waiting for real gameplay time; renew real collisions.
            Step(); Step();
            KeyState(Key.E);
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(executor.Starts, Is.EqualTo(1));
            KeyState(); KeyState(Key.E);
            Assert.That(executor.Starts, Is.EqualTo(2));
            executor.Finish(DimensionExecutionResult.Failed);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            KeyState(); KeyState(Key.E);
            Assert.That(executor.Starts, Is.EqualTo(3));
        }

        [Test]
        public void InspectorBindingAndReaderLifecycleDeliverOnlySubscribedPresses()
        {
            Create(input: true, rebind: true); Land();
            KeyState(Key.E);
            Assert.That(executor.Starts, Is.Zero);
            KeyState(Key.Q);
            Assert.That(executor.Starts, Is.EqualTo(1));
            controller.enabled = false;
            executor.Finish();
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.ControllerDisabled));
            KeyState(); KeyState(Key.Q);
            Assert.That(executor.Starts, Is.EqualTo(1));
            controller.enabled = true;
            reader.enabled = false;
            KeyState(); KeyState(Key.Q);
            Assert.That(executor.Starts, Is.EqualTo(1));
            KeyState(); reader.enabled = true; KeyState(Key.Q);
            Assert.That(executor.Starts, Is.EqualTo(2), "Re-enable must not duplicate event subscriptions.");
        }
    }
}
