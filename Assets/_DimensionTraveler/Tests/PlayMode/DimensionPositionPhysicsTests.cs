using System;
using System.Collections;
using System.Reflection;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class DimensionPositionPhysicsTests
    {
        private Scene scene;
        private PhysicsScene physics;
        private GameObject player, floor;
        private Rigidbody body;
        private CapsuleCollider capsule;
        private GroundDetector detector;
        private PlayerMotor motor;
        private SupportSurfaceIdentity identity;
        private BoxCollider source;
        private WorldProjectionGenerator generator;
        private ProjectionPlayground setup;
        private DimensionController controller;
        private PositionOnlyDimensionExecutor executor;
        private double now;
        private static void Set(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private GameObject New(string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }
        private void Create(bool projected = true, float depth = -7f)
        {
            scene = SceneManager.CreateScene("Position physics " + Guid.NewGuid(),
                new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            floor = New("Original A");
            floor.transform.position = new Vector3(depth, -0.5f, 2f);
            source = floor.AddComponent<BoxCollider>();
            source.size = new Vector3(2f, 1f, 12f);
            identity = floor.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", "A");
            Set(identity, "hasProjectionDepth", true);
            generator = New("Position generator").AddComponent<WorldProjectionGenerator>();
            generator.SetSources(new[] { identity });
            player = New("Position player");
            player.SetActive(false);
            player.transform.position = new Vector3(projected ? 0f : depth, 3f, 2f);
            capsule = player.AddComponent<CapsuleCollider>();
            capsule.height = 2f;
            body = player.AddComponent<Rigidbody>();
            body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>();
            motor.enabled = false;
            motor.MovementMode = projected ? PlayerMovementMode.TwoD : PlayerMovementMode.ThreeD;
            motor.MovementCamera = New("Camera reference").transform;
            detector = player.GetComponent<GroundDetector>();
            executor = New("Position-only test executor").AddComponent<PositionOnlyDimensionExecutor>();
            controller = player.AddComponent<DimensionController>();
            Set(controller, "initialDimension", projected ? DimensionMode.Dimension2D : DimensionMode.Dimension3D);
            Set(controller, "transitionExecutor", executor);
            player.SetActive(true);
            executor.Configure(controller, generator);
            setup = New("Unchanged development setup").AddComponent<ProjectionPlayground>();
            setup.Configure(detector, generator, projected);
            Assert.That(setup.ApplySetup(), Is.True);
            Physics.SyncTransforms();
            now = Time.timeAsDouble;
            Land();
        }
        private void Step()
        {
            now += 0.02d;
            motor.Simulate(Vector2.zero, 0.02f, now);
            physics.Simulate(0.02f);
        }
        private void Land()
        {
            for (var i = 0; i < 180 && !detector.IsGrounded; i++) Step();
            Assert.That(detector.IsGrounded, Is.True);
            Step(); Step();
        }
        private DimensionPositionPlan Request()
        {
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(executor.Plan.Success, Is.True, executor.Plan.Failure.ToString());
            return executor.Plan;
        }
        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (controller != null) controller.CancelTransition();
            if (executor != null) executor.enabled = false;
            if (setup != null) setup.RestoreSetup();
            if (generator != null) generator.ClearProjections();
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }

        [TestCase(-7f)]
        [TestCase(5f)]
        public void ProjectedAAndBDepthsApplyNativePoseAndPreserveYZAndSource(float depth)
        {
            Create(depth: depth);
            Set(identity, "surfaceId", depth < 0f ? "A" : "B");
            Assert.That(generator.RefreshProjections(), Is.True);
            Physics.SyncTransforms();
            Step(); Step();
            var sourcePosition = floor.transform.position;
            var size = source.size;
            var plan = Request();
            var before = body.position;
            var result = executor.ApplyPendingAtPhysicsStep();
            Assert.That(result.PositionApplied, Is.True, result.Failure.ToString());
            Assert.That(plan.SourceId, Is.EqualTo(depth < 0f ? "A" : "B"));
            Assert.That(plan.SourceDepth, Is.EqualTo(depth));
            Assert.That(body.position, Is.EqualTo(new Vector3(depth, before.y, before.z)));
            Assert.That(floor.transform.position, Is.EqualTo(sourcePosition));
            Assert.That(source.size, Is.EqualTo(size));
            Assert.That(source.enabled, Is.True);
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Transitioning));
            Assert.That(detector.GeometryMode, Is.EqualTo(GroundGeometryMode.Projected));
            Assert.That(generator.CollisionsEnabled, Is.True);
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [TestCase(-5f)]
        [TestCase(6f)]
        public void OriginalToProjectionAppliesZeroWithoutActivatingCollisionMode(float depth)
        {
            Create(projected: false, depth: depth);
            var before = body.position;
            var plan = Request();
            Assert.That(generator.CollisionsEnabled, Is.False);
            Assert.That(executor.ApplyPendingAtPhysicsStep().PositionApplied, Is.True);
            Assert.That(body.position, Is.EqualTo(new Vector3(0f, before.y, before.z)));
            Assert.That(plan.SourceCollider, Is.SameAs(source));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(generator.CollisionsEnabled, Is.False);
            Assert.That(motor.MovementMode, Is.EqualTo(PlayerMovementMode.ThreeD));
        }

        [TestCase(RigidbodyInterpolation.None)]
        [TestCase(RigidbodyInterpolation.Interpolate)]
        public void PlacementAndRollbackPreserveAllVelocityComponentsAndBodySettings(RigidbodyInterpolation interpolation)
        {
            Create();
            body.interpolation = interpolation;
            body.linearVelocity = new Vector3(0.8f, -0.05f, 2.1f);
            body.angularVelocity = new Vector3(0.1f, 0.2f, 0.3f);
            var velocity = body.linearVelocity;
            var angular = body.angularVelocity;
            var constraints = body.constraints;
            var before = body.position;
            Request();
            Assert.That(executor.ApplyPendingAtPhysicsStep().PositionApplied, Is.True);
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.angularVelocity, Is.EqualTo(angular));
            Assert.That(body.interpolation, Is.EqualTo(interpolation));
            Assert.That(body.constraints, Is.EqualTo(constraints));
            executor.FailAfterPlacement();
            Assert.That(executor.LastRestore.Restored, Is.True);
            Assert.That(body.position, Is.EqualTo(before));
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.angularVelocity, Is.EqualTo(angular));
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [TestCase("disableSource")]
        [TestCase("destroySource")]
        [TestCase("clearGenerator")]
        [TestCase("movePlayer")]
        [TestCase("changeShape")]
        public void LiveChangesAfterCalculationRejectApplicationWithoutChangingPoseOrVelocity(string change)
        {
            Create();
            Request();
            switch (change)
            {
                case "disableSource": source.enabled = false; break;
                case "destroySource": Object.DestroyImmediate(floor); break;
                case "clearGenerator": generator.ClearProjections(); break;
                case "movePlayer": body.position += Vector3.forward * 0.1f; break;
                case "changeShape": capsule.center = Vector3.right * 3f; break;
            }
            Physics.SyncTransforms();
            var before = body.position;
            var velocity = body.linearVelocity;
            var result = executor.ApplyPendingAtPhysicsStep();
            Assert.That(result.PositionApplied, Is.False);
            Assert.That(result.Failure, Is.Not.EqualTo(DimensionPositionFailure.None));
            Assert.That(body.position, Is.EqualTo(before));
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [Test]
        public void OverlappingGeneralTerrainIsReportedAndDoesNotRejectOrPushPlacement()
        {
            Create();
            var obstacle = New("Allowed overlap").AddComponent<BoxCollider>();
            obstacle.transform.position = new Vector3(-7f, 1.5f, 2f);
            obstacle.size = Vector3.one;
            Physics.SyncTransforms();
            var originalExclude = capsule.excludeLayers;
            var plan = Request();
            Assert.That(plan.OverlappingColliders, Does.Contain(obstacle));
            var result = executor.ApplyPendingAtPhysicsStep();
            Assert.That(result.PositionApplied, Is.True);
            Assert.That(result.OverlappingColliders, Does.Contain(obstacle));
            Assert.That(body.position, Is.EqualTo(plan.TargetPosition));
            Assert.That(capsule.excludeLayers, Is.EqualTo(originalExclude));
            Assert.That(Physics.GetIgnoreCollision(capsule, obstacle), Is.False,
                "This step only reports overlap. Task 016 owns collision exceptions.");
        }

        [Test]
        public void DuplicateAndStaleApplicationOrRollbackCannotAffectNewRequests()
        {
            Create();
            var old = Request();
            executor.ApplyPendingAtPhysicsStep();
            Assert.That(executor.Placement.ApplyAtPhysicsStep(old).Failure, Is.EqualTo(DimensionPositionFailure.AlreadyApplied));
            controller.CancelTransition();
            var current = Request();
            executor.ApplyPendingAtPhysicsStep();
            var position = body.position;
            Assert.That(executor.Placement.RollbackAtPhysicsStep(old.TransitionId).Restored, Is.False);
            Assert.That(executor.Placement.ApplyAtPhysicsStep(old).PositionApplied, Is.False);
            Assert.That(executor.Placement.AppliedTransitionId, Is.EqualTo(current.TransitionId));
            Assert.That(body.position, Is.EqualTo(position));
            controller.CancelTransition();
            Assert.That(executor.LastRestore.Restored, Is.True);
        }

        [Test]
        public void CancelledPlanAndReadOnlyRevalidationNeverChangeControllerState()
        {
            Create();
            var plan = Request();
            Assert.That(controller.ValidateActiveTransition(plan.TransitionId), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(controller.ValidateActiveTransition(plan.TransitionId + 1), Is.EqualTo(DimensionRequestResult.StaleTransition));
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
            controller.CancelTransition();
            Assert.That(executor.Placement.ApplyAtPhysicsStep(plan).Failure, Is.EqualTo(DimensionPositionFailure.InvalidTransition));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
        }

        [Test]
        public void DisabledExecutorRollsBackAnAppliedPositionBeforeReportingCancellation()
        {
            Create();
            var before = body.position;
            Request();
            executor.ApplyPendingAtPhysicsStep();
            executor.enabled = false;
            Assert.That(executor.LastRestore.Restored, Is.True);
            Assert.That(body.position, Is.EqualTo(before));
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Cancelled));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [UnityTest]
        public IEnumerator DestroyedBodyBeforeAndAfterApplicationFailsWithoutTouchingAnotherObject()
        {
            for (var applyFirst = 0; applyFirst < 2; applyFirst++)
            {
                Create();
                var plan = Request();
                if (applyFirst == 1) Assert.That(executor.ApplyPendingAtPhysicsStep().PositionApplied, Is.True);
                Object.Destroy(player);
                yield return null;
                Assert.That(executor.Placement.ApplyAtPhysicsStep(plan).Failure, Is.EqualTo(DimensionPositionFailure.BodyUnavailable));
                // Normal GameObject destruction disables the Controller first. Its cancellation
                // has already restored/closed the position substep while the body was alive.
                if (applyFirst == 1) Assert.That(executor.LastRestore.Restored, Is.True);
                Assert.That(executor.Placement.AppliedTransitionId, Is.Null);
                Assert.That(executor.Placement.RollbackAtPhysicsStep(plan.TransitionId).Failure,
                    Is.EqualTo(DimensionPositionFailure.InvalidTransition));
                yield return TearDown();
            }
        }

        [Test]
        public void ExistingDepthConstraintUsesTheNewPhysicalAnchorAcrossSimulationAndRollback()
        {
            Create();
            body.constraints |= RigidbodyConstraints.FreezePositionX;
            var before = body.position;
            var plan = Request();
            Assert.That(executor.ApplyPendingAtPhysicsStep().PositionApplied, Is.True);
            body.useGravity = false;
            body.linearVelocity = Vector3.zero;
            Step();
            Assert.That(body.position.x, Is.EqualTo(plan.TargetPosition.x).Within(0.0001f));
            Assert.That((body.constraints & RigidbodyConstraints.FreezePositionX) != 0, Is.True);
            controller.CancelTransition();
            Assert.That(body.position, Is.EqualTo(before));
            Step();
            Assert.That(body.position.x, Is.EqualTo(before.x).Within(0.0001f));
        }

        [UnityTest]
        public IEnumerator ExplicitTestExecutorAppliesAtAutomaticFixedUpdateWithoutCommittingDimension()
        {
            Create();
            executor.AutoApply = true;
            var plan = Request();
            yield return new WaitForFixedUpdate();
            Assert.That(executor.LastApply.PositionApplied, Is.True, executor.LastApply.Failure.ToString());
            Assert.That(body.position, Is.EqualTo(plan.TargetPosition));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Transitioning));
            controller.CancelTransition();
            Assert.That(executor.LastRestore.Restored, Is.True);
        }
    }
}
