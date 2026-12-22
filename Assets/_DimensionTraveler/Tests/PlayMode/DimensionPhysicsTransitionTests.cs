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
    public class DimensionPhysicsTransitionTests
    {
        private Scene scene;
        private PhysicsScene physics;
        private Rigidbody body;
        private CapsuleCollider capsule;
        private GroundDetector ground;
        private PlayerMotor motor;
        private DimensionController controller;
        private DimensionPhysicsTransition executor;
        private DimensionOverlapExceptions exceptions;
        private WorldProjectionGenerator generator;
        private BoxCollider floor;
        private SupportSurfaceIdentity identity;
        private double now;
        private static void Set(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private GameObject New(string name)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }
        private void Create(DimensionMode initial = DimensionMode.Dimension3D, bool compound = false)
        {
            scene = SceneManager.CreateScene("Physical transition " + Guid.NewGuid(), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            var terrain = New("Source B");
            terrain.transform.position = new Vector3(-5f, -0.5f, 0f);
            floor = terrain.AddComponent<BoxCollider>(); floor.size = new Vector3(4f, 1f, 40f);
            identity = terrain.AddComponent<SupportSurfaceIdentity>();
            Set(identity, "surfaceId", "B"); Set(identity, "hasProjectionDepth", true);
            generator = New("Projection owner").AddComponent<WorldProjectionGenerator>();
            generator.SetSources(new[] { identity });
            Assert.That(generator.RefreshProjections(), Is.True);
            var player = New("Player"); player.SetActive(false);
            player.transform.position = new Vector3(initial == DimensionMode.Dimension2D ? 0f : -5f, 3f, 0f);
            capsule = player.AddComponent<CapsuleCollider>(); capsule.height = 2f;
            body = player.AddComponent<Rigidbody>(); body.constraints = RigidbodyConstraints.FreezeRotation;
            if (compound)
            {
                var child = New("Additional player shape"); child.transform.SetParent(player.transform, false);
                child.transform.localPosition = new Vector3(0f, 0f, 1.5f);
                child.AddComponent<SphereCollider>().radius = 0.2f;
            }
            motor = player.AddComponent<PlayerMotor>(); motor.enabled = false;
            motor.MovementCamera = New("Camera reference").transform;
            ground = player.GetComponent<GroundDetector>();
            controller = player.AddComponent<DimensionController>(); Set(controller, "initialDimension", initial);
            executor = player.AddComponent<DimensionPhysicsTransition>(); Set(executor, "projectionGenerator", generator);
            executor.AutomaticPhysicsSteps = false;
            exceptions = player.GetComponent<DimensionOverlapExceptions>(); exceptions.AutomaticPhysicsSteps = false;
            player.SetActive(true);
            controller.CooldownSeconds = 0f;
            Physics.SyncTransforms(); now = Time.timeAsDouble;
            Land();
        }
        private void Step(Vector2 input = default)
        {
            now += 0.02d;
            if (motor.IsTransitionSuspended) ground.PreparePhysicsStep();
            motor.Simulate(input, 0.02f, now);
            exceptions.ProcessPhysicsStep();
            executor.ProcessPhysicsStep();
            physics.Simulate(0.02f);
        }
        private void Land()
        {
            for (var i = 0; i < 180 && !ground.IsGrounded; i++) Step();
            Assert.That(ground.IsGrounded, Is.True, "Actual collision must establish grounding.");
            Step(); Step();
        }
        private void Toggle()
        {
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            for (var i = 0; i < 12 && controller.TransitionState == DimensionTransitionState.Transitioning; i++) Step();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            Step();
        }
        private BoxCollider Wall(string name, Vector3 position, Vector3? size = null)
        {
            var wall = New(name).AddComponent<BoxCollider>(); wall.transform.position = position;
            wall.size = size ?? new Vector3(1f, 2f, 1f); Physics.SyncTransforms(); return wall;
        }
        [UnityTearDown] public IEnumerator TearDown()
        {
            if (controller != null) controller.CancelTransition();
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }

        [TestCase(DimensionMode.Dimension3D)]
        [TestCase(DimensionMode.Dimension2D)]
        public void RealTransitionsCommitOnlyAfterTargetContactsAndSynchronizeModes(DimensionMode initial)
        {
            Create(initial);
            var y = body.position.y; var z = body.position.z;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            Step();
            Assert.That(controller.CurrentDimension, Is.EqualTo(initial));
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Transitioning));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.AlreadyTransitioning));
            Assert.That(executor.HasAppliedPhysics, Is.True, executor.LastFailure);
            for (var i = 0; i < 10 && controller.TransitionState == DimensionTransitionState.Transitioning; i++) Step();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            var projected = initial == DimensionMode.Dimension3D;
            Assert.That(body.position.x, Is.EqualTo(projected ? 0f : -5f).Within(0.0001f));
            Assert.That(body.position.y, Is.EqualTo(y).Within(0.001f));
            Assert.That(body.position.z, Is.EqualTo(z).Within(0.001f));
            Assert.That(ProjectionPlayerCollisionMode.Matches(body, projected, ProjectionPlayerCollisionMode.RuntimePriority), Is.True);
            Assert.That(motor.MovementMode, Is.EqualTo(projected ? PlayerMovementMode.TwoD : PlayerMovementMode.ThreeD));
            Assert.That(ground.State.SupportSurface.IsProjected, Is.EqualTo(projected));
            Assert.That(ground.State.SupportSurface.Id, Is.EqualTo("B"));
            Assert.That(ground.State.SupportSurface.TryGetSourceDepth(out var depth), Is.True);
            Assert.That(depth, Is.EqualTo(-5f));
        }

        [Test]
        public void OverlappingTerrainIgnoresOnlyPenetratingPairsAndProtectsNormalSupport()
        {
            Create(DimensionMode.Dimension2D, compound: true);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            var other = Wall("D outside", new Vector3(-5f, 1f, 5f));
            Toggle();
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
            Assert.That(Physics.GetIgnoreCollision(capsule, floor), Is.False);
            Assert.That(Physics.GetIgnoreCollision(capsule, other), Is.False);
            var extra = body.GetComponentInChildren<SphereCollider>();
            Assert.That(Physics.GetIgnoreCollision(extra, wall), Is.False);
            for (var i = 0; i < 20; i++) Step();
            Assert.That(body.position.x, Is.EqualTo(-5f).Within(0.001f));
            Assert.That(body.position.z, Is.EqualTo(0f).Within(0.001f));
            Assert.That(ground.State.GroundCollider, Is.SameAs(floor));
        }

        [Test]
        public void CompleteExitRestoresWallCollisionAndReapproachIsBlocked()
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            Toggle();
            for (var i = 0; i < 30; i++) Step(Vector2.up);
            Assert.That(body.position.z, Is.GreaterThan(1.2f));
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.False);
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            for (var i = 0; i < 60; i++) Step(Vector2.down);
            Assert.That(body.position.z, Is.GreaterThan(0.9f));
            Assert.That(ground.IsGrounded, Is.True);
        }

        [Test]
        public void RepeatedTransitionsRetainPendingExceptionsThenRemoveInactiveModePairs()
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            for (var i = 0; i < 4; i++)
            {
                Toggle(); Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
                Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
                Toggle(); Assert.That(exceptions.OwnedPairCount, Is.Zero);
                Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.False);
                Assert.That(body.position.x, Is.EqualTo(0f).Within(0.0001f));
            }
        }

        [TestCase("cancel")]
        [TestCase("disable")]
        [TestCase("removeTarget")]
        [TestCase("disableGenerator")]
        [TestCase("badFilter")]
        public void InterruptedPhysicalTransitionRestoresPoseVelocityModesAndNewExceptions(string failure)
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            body.linearVelocity = new Vector3(0f, -0.05f, 1f);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            // Apply without running the target simulation, allowing interruption of the transaction.
            var position = body.position; var velocity = body.linearVelocity;
            var constraints = body.constraints;
            executor.ProcessPhysicsStep();
            Assert.That(executor.HasAppliedPhysics, Is.True, executor.LastFailure);
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
            switch (failure)
            {
                case "cancel": controller.CancelTransition(); break;
                case "disable": executor.enabled = false; break;
                case "removeTarget": Object.DestroyImmediate(floor.gameObject); break;
                case "disableGenerator": generator.enabled = false; break;
                case "badFilter": capsule.excludeLayers = ~0; Set(executor, "contactWaitSteps", 1); break;
            }
            if (controller.TransitionState == DimensionTransitionState.Transitioning) executor.ProcessPhysicsStep();
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready), executor.LastFailure);
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(body.position, Is.EqualTo(position));
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.constraints, Is.EqualTo(constraints));
            Assert.That(ProjectionPlayerCollisionMode.Matches(body, true, ProjectionPlayerCollisionMode.RuntimePriority), Is.True);
            Assert.That(motor.MovementMode, Is.EqualTo(PlayerMovementMode.TwoD));
            Assert.That(ground.GeometryMode, Is.EqualTo(GroundGeometryMode.Projected));
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.False);
            Assert.That(motor.IsTransitionSuspended, Is.False);
            if (failure == "disableGenerator")
            {
                generator.enabled = true;
                Assert.That(generator.CollisionsEnabled, Is.True, "Active player leases survive a generator reactivation.");
                Land(); Toggle();
            }
        }

        [Test]
        public void AirCoyoteAndPostTransitionJumpUseUnchangedGroundRules()
        {
            Create(); Toggle();
            motor.SetJumpInput(true); Step();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(5f));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            motor.SetJumpInput(false); Land(); Toggle();
            body.position += Vector3.forward * 30f; body.PublishTransform(); Step();
            Assert.That(ground.IsGrounded, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            motor.SetJumpInput(true); Step();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(5f), "Independent coyote jump remains available.");
        }

        [Test] public void FailedReverseTransitionKeepsPreviouslyCommittedOverlapOwnership()
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            Toggle();
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep();
            exceptions.ProcessPhysicsStep();
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1), "Keep earlier ownership while rollback remains possible.");
            controller.CancelTransition();
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
            Assert.That(body.position.x, Is.EqualTo(-5f).Within(0.0001f));
        }
        [Test] public void RollbackFailureKeepsTransitioningUntilTheBodyCanBeRestored()
        {
            Create(DimensionMode.Dimension2D);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep();
            body.isKinematic = true;
            controller.CancelTransition();
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Transitioning));
            Assert.That(motor.IsTransitionSuspended, Is.True);
            body.isKinematic = false;
            controller.CancelTransition();
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(body.position.x, Is.EqualTo(0f).Within(0.0001f));
        }
        [Test] public void BorrowedCollisionIgnoreSurvivesTransitionExitAndCleanup()
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Borrowed overlap C", new Vector3(-5f, 1f, 0f));
            Physics.IgnoreCollision(capsule, wall, true);
            Toggle();
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            for (var i = 0; i < 30; i++) Step(Vector2.up);
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
        }
        [Test] public void SelectedOriginalColliderIsProtectedWithoutProtectingItsOtherShapes()
        {
            Create(DimensionMode.Dimension2D);
            var other = floor.gameObject.AddComponent<BoxCollider>();
            other.center = new Vector3(0f, 1.5f, 0f); other.size = Vector3.one;
            generator.RefreshProjections(); Physics.SyncTransforms();
            Toggle();
            Assert.That(Physics.GetIgnoreCollision(capsule, floor), Is.False);
            Assert.That(Physics.GetIgnoreCollision(capsule, other), Is.True);
            Assert.That(ground.State.GroundCollider, Is.SameAs(floor));
        }
        [Test] public void InvalidAuthoredDepthFailsBeforeAnyPhysicalModeMutation()
        {
            Create(DimensionMode.Dimension2D);
            Set(identity, "projectionDepthLocalPoint", Vector3.right * 4f);
            generator.RefreshProjections(); Physics.SyncTransforms();
            var position = body.position;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            Assert.That(body.position, Is.EqualTo(position));
            Assert.That(ProjectionPlayerCollisionMode.Matches(body, true, ProjectionPlayerCollisionMode.RuntimePriority), Is.True);
            Assert.That(executor.LastFailure, Does.Contain("OutsideSupport"));
        }
        [Test] public void TwoDConstraintClearsOnlyXVelocityAndCancellationRestoresTheOriginalVector()
        {
            Create();
            body.linearVelocity = new Vector3(1.25f, -0.05f, 2f);
            body.angularVelocity = new Vector3(0.1f, 0.2f, 0.3f);
            var velocity = body.linearVelocity; var angular = body.angularVelocity;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep();
            Assert.That(body.linearVelocity, Is.EqualTo(new Vector3(0f, velocity.y, velocity.z)));
            Assert.That(body.angularVelocity, Is.EqualTo(angular));
            controller.CancelTransition();
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.angularVelocity, Is.EqualTo(angular));
        }
        [Test] public void SeveralOverlapsIgnoreOnlyActiveSolidPairs()
        {
            Create(DimensionMode.Dimension2D, compound: true);
            var a = Wall("Overlap A", new Vector3(-5f, 1f, 0f));
            var b = Wall("Overlap B", new Vector3(-5f, 1f, 0.3f));
            var trigger = Wall("Trigger", new Vector3(-5f, 1f, 0f)); trigger.isTrigger = true;
            var inactive = Wall("Disabled", new Vector3(-5f, 1f, 0f)); inactive.enabled = false;
            Toggle();
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(2));
            Assert.That(Physics.GetIgnoreCollision(capsule, a), Is.True);
            Assert.That(Physics.GetIgnoreCollision(capsule, b), Is.True);
            Assert.That(Physics.GetIgnoreCollision(capsule, trigger), Is.False);
            Assert.That(Physics.GetIgnoreCollision(capsule, inactive), Is.False);
            for (var i = 0; i < 10; i++) Step();
            Assert.That(body.position.z, Is.EqualTo(0f).Within(0.001f));
        }
        [Test] public void OnePlayersReturnTo3DAndDestructionDoNotDisableAnotherPlayersProjection()
        {
            Create(DimensionMode.Dimension2D);
            var other = New("Second player"); other.SetActive(false);
            other.transform.position = new Vector3(0f, 1f, 10f);
            var shape = other.AddComponent<CapsuleCollider>(); shape.height = 2f;
            other.AddComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeRotation;
            var otherMotor = other.AddComponent<PlayerMotor>(); otherMotor.enabled = false;
            var otherController = other.AddComponent<DimensionController>();
            Set(otherController, "initialDimension", DimensionMode.Dimension2D);
            var otherExecutor = other.AddComponent<DimensionPhysicsTransition>();
            Set(otherExecutor, "projectionGenerator", generator); otherExecutor.AutomaticPhysicsSteps = false;
            other.GetComponent<DimensionOverlapExceptions>().AutomaticPhysicsSteps = false;
            other.SetActive(true); Physics.SyncTransforms();
            var wall = Wall("First player's overlap", new Vector3(-5f, 1f, 0f));
            Toggle();
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
            Assert.That(Physics.GetIgnoreCollision(shape, wall), Is.False);
            Object.DestroyImmediate(executor);
            other.GetComponent<GroundDetector>().PreparePhysicsStep(); physics.Simulate(0.02f);
            Assert.That(generator.CollisionsEnabled, Is.True);
            Assert.That(other.GetComponent<GroundDetector>().IsGrounded, Is.True);
            Assert.That(ProjectionPlayerCollisionMode.Matches(other.GetComponent<Rigidbody>(), true, ProjectionPlayerCollisionMode.RuntimePriority), Is.True);
        }
        [Test] public void PlayerDisableReleasesNativePairsAndReenableRestoresStillOverlappingOwnership()
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            Toggle();
            body.gameObject.SetActive(false);
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            body.gameObject.SetActive(true);
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.True);
            for (var i = 0; i < 3; i++) Step();
            Assert.That(body.position.z, Is.EqualTo(0f).Within(0.001f));
        }
        [Test] public void UnavailableExceptionServiceFailsRegistrationWithoutLeavingPartialPhysicsChanges()
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Overlap C", new Vector3(-5f, 1f, 0f));
            var position = body.position; var velocity = body.linearVelocity;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            exceptions.enabled = false;
            executor.ProcessPhysicsStep();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            Assert.That(executor.LastFailure, Does.Contain("registration failed"));
            Assert.That(body.position, Is.EqualTo(position));
            Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(ProjectionPlayerCollisionMode.Matches(body, true, ProjectionPlayerCollisionMode.RuntimePriority), Is.True);
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.False);
            Assert.That(motor.IsTransitionSuspended, Is.False);
        }
        [TestCase(0, false, true)]
        [TestCase(7, true, true)]
        [TestCase(63, true, false)]
        [TestCase(64, true, true)]
        public void TargetContactOverridesMatchNativePhysicsAndDoNotCreateUnneededExceptions(int priority, bool excludePlayer, bool contactEnabled)
        {
            Create(DimensionMode.Dimension2D);
            var wall = Wall("Authored collision override", new Vector3(-5f, 1f, 0f));
            wall.excludeLayers = excludePlayer ? 1 << capsule.gameObject.layer : 0;
            wall.layerOverridePriority = priority;
            Assert.That(ProjectionPlayerCollisionMode.CanCollideInTarget(capsule, wall, false, generator), Is.EqualTo(contactEnabled));
            Toggle();
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(contactEnabled ? 1 : 0));
            exceptions.RollbackRequest(controller.LastTransitionId);
            body.useGravity = false; body.linearVelocity = Vector3.zero;
            var before = body.position;
            body.WakeUp();
            for (var i = 0; i < 4; i++) physics.Simulate(0.02f); // Independent native check, without the exception owner reasserting a pair.
            if (contactEnabled) Assert.That(Vector3.Distance(body.position, before), Is.GreaterThan(0.01f));
            else Assert.That(Vector3.Distance(body.position, before), Is.LessThan(0.001f));
            Assert.That(wall.excludeLayers.value, Is.EqualTo(excludePlayer ? 1 << capsule.gameObject.layer : 0));
        }
        [Test] public void TwoDModeExcludesOrdinaryTerrainEvenWhenItRequestsPlayerContacts()
        {
            Create(DimensionMode.Dimension3D);
            var wall = Wall("Original terrain at projected plane", new Vector3(0f, 1f, 0f));
            wall.includeLayers = 1 << capsule.gameObject.layer;
            wall.layerOverridePriority = 7;
            Toggle();
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            Assert.That(Physics.GetIgnoreCollision(capsule, wall), Is.False);
            for (var i = 0; i < 12; i++) Step();
            Assert.That(body.position.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(body.position.z, Is.EqualTo(0f).Within(0.001f));
            Assert.That(ground.State.SupportSurface.IsProjected, Is.True);
        }
    }
}
