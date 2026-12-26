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

namespace DimensionTraveler.Tests
{
    [Category("Task017")]
    public class DimensionVelocityTransitionTests
    {
        private Scene scene;
        private PhysicsScene physics;
        private Rigidbody body;
        private GroundDetector ground;
        private PlayerMotor motor;
        private DimensionController controller;
        private DimensionPhysicsTransition executor;
        private static void Set(object o, string field, object value) => o.GetType()
            .GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, value);
        private GameObject New(string name)
        { var g = new GameObject(name); SceneManager.MoveGameObjectToScene(g, scene); return g; }
        private void Create(DimensionMode mode)
        {
            scene = SceneManager.CreateScene("Velocity commit " + Guid.NewGuid(), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            var floor = New("Source"); floor.transform.position = new Vector3(5f, -0.5f, 0f);
            floor.AddComponent<BoxCollider>().size = new Vector3(20f, 1f, 40f);
            var identity = floor.AddComponent<SupportSurfaceIdentity>(); Set(identity, "surfaceId", "velocity.floor"); Set(identity, "hasProjectionDepth", true);
            var generator = New("Projection").AddComponent<WorldProjectionGenerator>();
            generator.SetSources(new[] { identity }); Assert.That(generator.RefreshProjections(), Is.True);
            var actor = New("Player"); actor.SetActive(false);
            actor.transform.position = new Vector3(mode == DimensionMode.Dimension3D ? 5f : 0f, 3f, 0f);
            actor.AddComponent<CapsuleCollider>().height = 2f;
            body = actor.AddComponent<Rigidbody>(); body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
            motor = actor.AddComponent<PlayerMotor>(); motor.enabled = false;
            motor.MovementCamera = New("Movement basis").transform;
            ground = actor.GetComponent<GroundDetector>();
            controller = actor.AddComponent<DimensionController>(); Set(controller, "initialDimension", mode);
            var policy = actor.AddComponent<DimensionVelocityTestPolicy>();
            executor = actor.AddComponent<DimensionPhysicsTransition>(); Set(executor, "projectionGenerator", generator);
            Set(executor, "velocityPolicy", policy); executor.AutomaticPhysicsSteps = false;
            actor.GetComponent<DimensionOverlapExceptions>().AutomaticPhysicsSteps = false;
            actor.SetActive(true); controller.CooldownSeconds = 0f; Physics.SyncTransforms();
            for (int i = 0; i < 180 && !ground.IsGrounded; i++) Step();
            for (int i = 0; i < 32; i++) Step();
            Assert.That(ground.IsGrounded, Is.True);
        }
        private void Step()
        {
            if (motor.IsTransitionSuspended) ground.PreparePhysicsStep();
            motor.Simulate(Vector2.zero, 0.02f); executor.ProcessPhysicsStep(); physics.Simulate(0.02f);
        }
        [TestCase(DimensionMode.Dimension3D, 3f, 4f)]
        [TestCase(DimensionMode.Dimension3D, 6f, 0f)]
        [TestCase(DimensionMode.Dimension3D, 0f, -6f)]
        [TestCase(DimensionMode.Dimension3D, 0f, 0f)]
        [TestCase(DimensionMode.Dimension2D, 0f, 6f)]
        [TestCase(DimensionMode.Dimension2D, 0f, -6f)]
        [TestCase(DimensionMode.Dimension2D, 0f, 0f)]
        public void FinalHorizontalVelocityCommitsOnlyAfterActualContactWithoutChangingCurrentYOrAngularVelocity(DimensionMode mode, float x, float z)
        {
            Create(mode); var before = new Vector3(x, -0.05f, z);
            body.linearVelocity = before; body.angularVelocity = new Vector3(0f, 0f, 0.02f);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            var transition = controller.ActiveTransition.Value;
            executor.ProcessPhysicsStep();
            Assert.That(body.linearVelocity.y, Is.EqualTo(before.y));
            Assert.That(body.angularVelocity.z, Is.EqualTo(0.02f));
            Assert.That(executor.ValidateCompletion(transition), Is.EqualTo(DimensionRequestResult.NotGrounded));
            ground.PreparePhysicsStep(); physics.Simulate(0.02f);
            Assert.That(body.position.x, Is.EqualTo(mode == DimensionMode.Dimension3D ? 0f : 5f).Within(0.0001f),
                "New 3D X velocity must not invalidate the verified depth during the contact phase.");
            Assert.That(ground.HasCurrentSupportContact(executor.CurrentPlan.TargetSupport), Is.True);
            Assert.That(executor.ValidateCompletion(transition), Is.EqualTo(DimensionRequestResult.Accepted));
            float physicalY = body.linearVelocity.y; var physicalAngular = body.angularVelocity;
            executor.ProcessPhysicsStep();
            var expected = DimensionTransitionVelocity.Reinterpret(before, transition.Target, Quaternion.identity, 6f);
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            Assert.That(body.linearVelocity.x, Is.EqualTo(expected.x).Within(0.00001f));
            Assert.That(body.linearVelocity.z, Is.EqualTo(expected.z).Within(0.00001f));
            Assert.That(body.linearVelocity.y, Is.EqualTo(physicalY));
            Assert.That(body.angularVelocity, Is.EqualTo(physicalAngular));
            Assert.That(new Vector2(body.linearVelocity.x, body.linearVelocity.z).magnitude, Is.LessThanOrEqualTo(6.00001f));
        }

        [TestCase(DimensionMode.Dimension3D, true)]
        [TestCase(DimensionMode.Dimension3D, false)]
        [TestCase(DimensionMode.Dimension2D, true)]
        [TestCase(DimensionMode.Dimension2D, false)]
        public void CancelOrFailureRestoresPreTransitionVelocityAndConstraints(DimensionMode mode, bool cancel)
        {
            Create(mode);
            body.linearVelocity = mode == DimensionMode.Dimension3D ? new Vector3(3f, -0.05f, 4f) : new Vector3(0f, -0.05f, -4f);
            body.angularVelocity = new Vector3(0f, 0f, 0.02f);
            var position = body.position; var velocity = body.linearVelocity; var angular = body.angularVelocity;
            var constraints = body.constraints;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep(); ground.PreparePhysicsStep(); physics.Simulate(0.02f);
            if (cancel) controller.CancelTransition();
            else { executor.CurrentPlan.TargetSupport.enabled = false; executor.ProcessPhysicsStep(); }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(cancel ? DimensionRequestResult.Cancelled : DimensionRequestResult.ExecutionFailed));
            Assert.That(controller.CurrentDimension, Is.EqualTo(mode));
            Assert.That(body.position, Is.EqualTo(position)); Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(body.angularVelocity, Is.EqualTo(angular)); Assert.That(body.constraints, Is.EqualTo(constraints));
        }
        [UnityTearDown] public IEnumerator TearDown()
        {
            if (controller != null) controller.CancelTransition();
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }

    public sealed class DimensionVelocityTestPolicy : MonoBehaviour, IDimensionVelocityPolicy
    {
        public bool IsAvailable => isActiveAndEnabled;
        public Vector3 ReinterpretVelocity(DimensionTransition transition, Vector3 velocity, float maximumSpeed)
            => DimensionTransitionVelocity.Reinterpret(velocity, transition.Target, Quaternion.identity, maximumSpeed);
    }
}
