using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DimensionTraveler.Grounding;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class GroundSupportMotorIntegrationTests
    {
        private readonly List<Scene> scenes = new List<Scene>();

        private Rig CreateRig(PlayerMovementMode mode, bool reverseCreation = false, float lowerBy = 0f,
            bool extendLowerFloor = false)
        {
            var rig = new Rig(mode, reverseCreation, lowerBy, extendLowerFloor);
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

        [TestCase(PlayerMovementMode.TwoD, false)]
        [TestCase(PlayerMovementMode.ThreeD, false)]
        [TestCase(PlayerMovementMode.TwoD, true)]
        [TestCase(PlayerMovementMode.ThreeD, true)]
        public void BoundaryPauseThenJumpReevaluatesLandingWithoutHistoricalPreference(
            PlayerMovementMode mode, bool reverseCreation)
        {
            var rig = CreateRig(mode, reverseCreation);
            rig.ReachRetainedBoundary();
            for (var i = 0; i < 30; i++)
            {
                var stopped = rig.Step();
                Assert.That(stopped.AfterPhysics.SupportSurface.Id, Is.EqualTo("A"));
                Assert.That(rig.Body.linearVelocity.z, Is.EqualTo(0f).Within(0.01f));
            }
            var old = rig.Detector.State;
            var startZ = rig.Body.position.z;
            rig.Button(true);
            var launch = rig.Step();
            Assert.That(launch.Applied.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 2.2f)).Within(0.0001f));
            RequireAir(launch.AfterMotor);
            RequireAir(launch.AfterPhysics);
            var landing = rig.WaitForLanding();
            var landingZ = rig.Body.position.z;
            Assert.That(landing.SupportSurface.Id, Is.EqualTo("B"));
            Assert.That(rig.Body.position.z, Is.EqualTo(startZ).Within(0.03f));
            Assert.That(landing.SupportSurface.SupportRatio - old.SupportSurface.SupportRatio,
                Is.GreaterThan(0f).And.LessThan(0.15f),
                "Landing must reconsider the small B advantage that could not displace grounded A.");
            Assert.That(old.SupportSurface.Id, Is.EqualTo("A"), "The prior snapshot retains its historical value.");

            // The new landing must restore ground rates as well as a new support identity.
            var velocity = rig.Body.linearVelocity;
            velocity.z = 2f;
            rig.Body.linearVelocity = velocity;
            var accelerated = rig.Step(rig.Forward);
            Assert.That(accelerated.Applied.z - accelerated.BeforeVelocity.z, Is.EqualTo(35f * Rig.Delta).Within(0.0001f));
            Assert.That(accelerated.AfterMotor.SupportSurface.Id, Is.EqualTo("B"));
            var decelerated = rig.Step();
            Assert.That(decelerated.BeforeVelocity.z - decelerated.Applied.z, Is.EqualTo(45f * Rig.Delta).Within(0.0001f));
            Record("Boundary_" + mode + "_" + reverseCreation,
                $"startZ={startZ:F6}, landedZ={landingZ:F6}, old=A:{old.SupportSurface.SupportRatio:F6}, "
                + $"landing=B:{landing.SupportSurface.SupportRatio:F6}, checkpoints={rig.Checkpoints}");
        }

        [TestCase(PlayerMovementMode.TwoD, false)]
        [TestCase(PlayerMovementMode.ThreeD, false)]
        [TestCase(PlayerMovementMode.TwoD, true)]
        [TestCase(PlayerMovementMode.ThreeD, true)]
        public void BoundaryLandingBufferClearsSupportAndExecutesExactlyOneVariableJump(
            PlayerMovementMode mode, bool shortTap)
        {
            var rig = CreateRig(mode);
            rig.ReachRetainedBoundary();
            rig.Button(true);
            RequireAir(rig.Step().AfterMotor);
            // Release the old request only after the apex; it must not shorten the first jump.
            for (var i = 0; i < 100 && rig.Body.linearVelocity.y >= -0.5f; i++) rig.Step();
            rig.Button(false);
            for (var i = 0; i < 100 && rig.Body.GetComponent<Collider>().bounds.min.y > 0.14f; i++) rig.Step();
            RequireAir(rig.Detector.State);
            Assert.That(rig.Body.linearVelocity.y, Is.LessThan(0f));
            rig.Button(true);
            if (shortTap) rig.Button(false);
            var requestedAt = rig.Now;
            var landedAt = double.NaN;
            var launched = false;
            var startY = 0f;
            var apex = 0f;
            for (var i = 0; i < 20; i++)
            {
                var frame = rig.Step();
                if (frame.AfterPhysics.IsGrounded)
                {
                    Assert.That(frame.AfterPhysics.SupportSurface.Id, Is.EqualTo("B"));
                    landedAt = rig.Now;
                }
                if (frame.Applied.y <= 0.5f) continue;
                Assert.That(frame.Before.IsGrounded, Is.True, "The buffer needs a completed real landing first.");
                Assert.That(frame.Before.SupportSurface.Id, Is.EqualTo("B"));
                Assert.That(landedAt - requestedAt, Is.InRange(0d, 0.100001d));
                Assert.That(frame.Applied.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * (shortTap ? 0.9f : 2.2f)))
                    .Within(0.0001f));
                RequireAir(frame.AfterMotor);
                RequireAir(frame.AfterPhysics);
                startY = frame.BeforePosition.y;
                apex = rig.Body.position.y;
                launched = true;
                break;
            }
            Assert.That(launched, Is.True);
            var landedAgain = false;
            for (var i = 0; i < 150; i++)
            {
                var frame = rig.Step();
                // A consumed buffer cannot restart a jump during ascent or descent.
                Assert.That(frame.Applied.y, Is.LessThanOrEqualTo(frame.BeforeVelocity.y + 0.0001f));
                apex = Mathf.Max(apex, rig.Body.position.y);
                if (!frame.AfterPhysics.IsGrounded) continue;
                Assert.That(frame.AfterPhysics.SupportSurface.Id, Is.EqualTo("B"));
                landedAgain = true;
                break;
            }
            Assert.That(landedAgain, Is.True);
            Assert.That(apex - startY, Is.EqualTo(shortTap ? 0.9f : 2.2f).Within(0.1f));
            for (var i = 0; i < 20; i++)
            {
                var rest = rig.Step();
                Assert.That(rest.AfterPhysics.SupportSurface.Id, Is.EqualTo("B"));
                Assert.That(rest.Applied.y, Is.LessThanOrEqualTo(0.1f));
            }
            Record("Buffer_" + mode + "_" + shortTap,
                $"height={apex - startY:F6}, landingAfterRequest={landedAt - requestedAt:F6}, "
                + $"oneBufferJump=true, landingId=B, checkpoints={rig.Checkpoints}");
        }

        [TestCase(PlayerMovementMode.TwoD)]
        [TestCase(PlayerMovementMode.ThreeD)]
        public void ExpiredCoyoteWaitsForActualLowerSupportBeforeBufferedJump(PlayerMovementMode mode)
        {
            var rig = CreateRig(mode, lowerBy: 0.45f, extendLowerFloor: true);
            rig.SettleA();
            for (var i = 0; i < 150 && rig.Detector.IsGrounded; i++) rig.Step(rig.Forward);
            RequireAir(rig.Detector.State);
            var leftAt = rig.Now;
            while (rig.Now - leftAt <= 0.100001d) rig.Step(rig.Forward);
            for (var i = 0; i < 100 && rig.Body.GetComponent<Collider>().bounds.min.y - rig.B.bounds.max.y > 0.12f; i++)
            {
                RequireAir(rig.Detector.State);
                rig.Step(rig.Forward);
            }
            RequireAir(rig.Detector.State);
            rig.Button(true);
            var requestedAt = rig.Now;
            var waiting = rig.Step(rig.Forward);
            Assert.That(waiting.Applied.y, Is.EqualTo(waiting.BeforeVelocity.y).Within(0.0001f),
                "Expired coyote permission must not launch while current support is empty.");
            var launched = false;
            for (var i = 0; i < 15; i++)
            {
                var frame = rig.Step(rig.Forward);
                if (frame.Applied.y <= 0.5f) continue;
                Assert.That(frame.Before.SupportSurface.Id, Is.EqualTo("B"));
                RequireAir(frame.AfterMotor);
                RequireAir(frame.AfterPhysics);
                Assert.That(rig.Now - requestedAt, Is.LessThanOrEqualTo(0.12d + 0.000001d));
                launched = true;
                break;
            }
            Assert.That(launched, Is.True);
            Record("GraceThenBuffer_" + mode,
                $"requestAfterLoss={requestedAt - leftAt:F6}, bufferLaunchAfterRequest={rig.Now - requestedAt:F6}, "
                + $"actualLandingId=B, airborneSupportEmpty=true, checkpoints={rig.Checkpoints}");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ModeChangesAndMixedContactsAcrossSmallHeightDifferenceRejectRemovedSupport(bool destroy)
        {
            var rig = CreateRig(PlayerMovementMode.TwoD, lowerBy: 0.03f);
            rig.SettleA();
            for (var i = 0; i < 150 && (rig.Detector.State.SupportSurface.Id != "B" || rig.Body.position.z < 0.5f); i++)
                rig.Step(rig.Forward * 0.2f);
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("B"));
            rig.Step();
            var trigger = rig.AddObstacle("Trigger", new Vector3(0f, 1f, 1f), new Vector3(12f, 4f, 12f), true);
            var wall = rig.AddObstacle("Wall", new Vector3(1.4f, 1f, 1f), new Vector3(1f, 4f, 12f));
            rig.Motor.MovementMode = PlayerMovementMode.ThreeD;
            rig.Motor.MovementCamera.rotation = Quaternion.Euler(40f, 90f, 0f);
            for (var i = 0; i < 100 && !rig.Witness.HasCollision(wall); i++)
                rig.Step(Vector2.up * 0.5f);
            Assert.That(rig.Body.position.x, Is.GreaterThan(0.2f), "3D must actually unlock and move world X.");
            Assert.That(rig.Witness.HasCollision(wall), Is.True);
            Assert.That(rig.Witness.Triggers.Contains(trigger), Is.True);
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("B"));
            var depth = rig.Body.position.x;
            rig.Motor.MovementMode = PlayerMovementMode.TwoD;
            for (var i = 0; i < 5; i++)
            {
                rig.Step();
                Assert.That(rig.Body.position.x, Is.EqualTo(depth).Within(0.001f));
                Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("B"));
            }
            rig.Button(true);
            RequireAir(rig.Step().AfterMotor);
            rig.Motor.MovementMode = PlayerMovementMode.ThreeD;
            RequireAir(rig.Step().AfterPhysics);
            Assert.That(rig.WaitForLanding().SupportSurface.Id, Is.EqualTo("B"));
            if (destroy)
            {
                // Unity prevents removal of a required Collider while its metadata is attached.
                // Remove that dependency first, then verify the component really was destroyed.
                Object.DestroyImmediate(rig.B.GetComponent<SupportSurfaceIdentity>());
                Object.DestroyImmediate(rig.B);
                Assert.That(rig.B == null, Is.True);
            }
            else rig.B.enabled = false;
            RequireAir(rig.Detector.State);
            for (var i = 0; i < 12; i++) RequireAir(rig.Step().AfterPhysics);
            Record("ModesAndContacts_" + destroy,
                $"heightStep=0.03, 3DDepth={depth:F6}, wallContact=true, triggerContact=true, "
                + $"removedSupportEmpty=true, checkpoints={rig.Checkpoints}");
        }

        private static void RequireAir(GroundState state)
        {
            Assert.That(state.IsGrounded, Is.False);
            Assert.That(state.IsContactBased, Is.False);
            Assert.That(state.SupportSurface.IsValid, Is.False);
            Assert.That(state.SupportSurface.Collider, Is.Null);
            Assert.That(state.GroundCollider, Is.Null);
            Assert.That(state.GroundNormal, Is.EqualTo(Vector3.zero));
        }

        private static void Record(string name, string text)
        {
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task009"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".txt"), text);
            TestContext.WriteLine(text);
        }

        private readonly struct Frame
        {
            public readonly GroundState Before, AfterMotor, AfterPhysics;
            public readonly Vector3 BeforeVelocity, Applied, BeforePosition;

            public Frame(GroundState before, GroundState afterMotor, GroundState afterPhysics,
                Vector3 beforeVelocity, Vector3 applied, Vector3 beforePosition)
            {
                Before = before;
                AfterMotor = afterMotor;
                AfterPhysics = afterPhysics;
                BeforeVelocity = beforeVelocity;
                Applied = applied;
                BeforePosition = beforePosition;
            }
        }

        private sealed class Rig
        {
            public const float Delta = 0.02f;
            public readonly Scene Scene;
            public readonly Rigidbody Body;
            public readonly PlayerMotor Motor;
            public readonly GroundDetector Detector;
            public readonly GroundSupportContactWitness Witness;
            public readonly Collider A, B;
            private readonly PhysicsScene physics;
            private bool held;
            public double Now { get; private set; }
            public int Checkpoints { get; private set; }
            public Vector2 Forward => Motor.MovementMode == PlayerMovementMode.TwoD ? Vector2.right : Vector2.up;

            public Rig(PlayerMovementMode mode, bool reverseCreation, float lowerBy, bool extendLowerFloor)
            {
                Scene = SceneManager.CreateScene("Ground Support Motor " + Guid.NewGuid(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                physics = Scene.GetPhysicsScene();
                if (reverseCreation)
                {
                    B = AddFloor("B", new Vector3(0f, -0.5f - lowerBy, extendLowerFloor ? 0f : 2f),
                        new Vector3(12f, 1f, extendLowerFloor ? 20f : 4f));
                    A = AddFloor("A", new Vector3(0f, -0.5f, -2f), new Vector3(12f, 1f, 4f));
                }
                else
                {
                    A = AddFloor("A", new Vector3(0f, -0.5f, -2f), new Vector3(12f, 1f, 4f));
                    B = AddFloor("B", new Vector3(0f, -0.5f - lowerBy, extendLowerFloor ? 0f : 2f),
                        new Vector3(12f, 1f, extendLowerFloor ? 20f : 4f));
                }
                var player = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                SceneManager.MoveGameObjectToScene(player, Scene);
                player.transform.position = new Vector3(0f, 3f, -0.1f);
                Body = player.AddComponent<Rigidbody>();
                Body.constraints = RigidbodyConstraints.FreezeRotation;
                Motor = player.AddComponent<PlayerMotor>();
                Motor.enabled = false;
                Motor.MovementMode = mode;
                Detector = player.GetComponent<GroundDetector>();
                Witness = player.AddComponent<GroundSupportContactWitness>();
                var camera = new GameObject("Tilted camera reference");
                SceneManager.MoveGameObjectToScene(camera, Scene);
                camera.transform.rotation = Quaternion.Euler(40f, 0f, 0f);
                Motor.MovementCamera = camera.transform;
                Now = Time.timeAsDouble;
            }

            private Collider AddFloor(string id, Vector3 position, Vector3 scale)
            {
                var collider = AddObstacle(id, position, scale);
                var identity = collider.gameObject.AddComponent<SupportSurfaceIdentity>();
                typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(identity, id);
                return collider;
            }

            public Collider AddObstacle(string name, Vector3 position, Vector3 scale, bool trigger = false)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                SceneManager.MoveGameObjectToScene(go, Scene);
                go.name = name;
                go.transform.position = position;
                go.transform.localScale = scale;
                var collider = go.GetComponent<Collider>();
                collider.isTrigger = trigger;
                return collider;
            }

            public Frame Step(Vector2 input = default)
            {
                var before = Check(false);
                var beforeVelocity = Body.linearVelocity;
                var beforePosition = Body.position;
                Now += Delta;
                Motor.Simulate(input, Delta, Now);
                var applied = Body.linearVelocity;
                var afterMotor = Check(false);
                physics.Simulate(Delta);
                var afterPhysics = Check(true);
                Assert.That(new Vector2(applied.x, applied.z).magnitude, Is.LessThanOrEqualTo(6.0001f));
                return new Frame(before, afterMotor, afterPhysics, beforeVelocity, applied, beforePosition);
            }

            private GroundState Check(bool afterPhysics)
            {
                var state = Detector.State;
                Checkpoints++;
                Assert.That(Motor.IsGrounded, Is.EqualTo(state.IsGrounded));
                Assert.That(state.IsGrounded, Is.EqualTo(state.SupportSurface.IsValid));
                Assert.That(state.GroundCollider, Is.EqualTo(state.SupportSurface.Collider));
                Assert.That(state.GroundNormal, Is.EqualTo(state.SupportSurface.Normal));
                if (!state.IsGrounded) RequireAir(state);
                else
                {
                    Assert.That(state.SupportSurface.Normal.y, Is.GreaterThanOrEqualTo(0.65f));
                    Assert.That(state.SupportSurface.Collider.isTrigger, Is.False);
                    Assert.That(Body.linearVelocity.y, Is.LessThanOrEqualTo(0.1f));
                    if (afterPhysics)
                        Assert.That(Witness.HasSupport(state.GroundCollider), Is.True,
                            "The selected surface needs independent evidence from an actual collision callback.");
                }
                if (afterPhysics && Body.linearVelocity.y <= 0.1f && Witness.AnySupport)
                    Assert.That(state.IsGrounded, Is.True, "Confirmed valid support must not be lost by selection.");
                return state;
            }

            public void Button(bool value)
            {
                Motor.SubmitJumpInput(new JumpInput(value, value && !held, !value && held, Now));
                held = value;
            }

            public void SettleA()
            {
                WaitForLanding();
                Step();
                Step();
                Assert.That(Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            }

            public void ReachRetainedBoundary()
            {
                SettleA();
                for (var i = 0; i < 200 && Body.position.z < 0.003f; i++) Step(Forward * 0.05f);
                Step();
                Assert.That(Body.position.z, Is.InRange(0.003f, 0.03f));
                Assert.That(Witness.HasSupport(A) && Witness.HasSupport(B), Is.True);
                Assert.That(Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            }

            public GroundState WaitForLanding()
            {
                for (var i = 0; i < 150 && !Detector.IsGrounded; i++) Step();
                Assert.That(Detector.IsGrounded, Is.True, "A real landing must finish the physical sequence.");
                return Detector.State;
            }
        }
    }

    // Test-only observer of public Unity collision messages. It neither drives the detector
    // nor reads its private candidate/selection fields. Sleeping contacts need no new Stay.
    public sealed class GroundSupportContactWitness : MonoBehaviour
    {
        private readonly HashSet<Collider> collisions = new HashSet<Collider>();
        private readonly HashSet<Collider> supports = new HashSet<Collider>();
        public readonly HashSet<Collider> Triggers = new HashSet<Collider>();
        public bool AnySupport
        {
            get
            {
                foreach (var collider in supports) if (IsLive(collider)) return true;
                return false;
            }
        }

        public bool HasSupport(Collider collider) => IsLive(collider) && supports.Contains(collider);
        public bool HasCollision(Collider collider) => IsLive(collider) && collisions.Contains(collider);
        private static bool IsLive(Collider collider) => collider != null && collider.enabled
            && collider.gameObject.activeInHierarchy && !collider.isTrigger;
        private void OnCollisionEnter(Collision collision) => Observe(collision);
        private void OnCollisionStay(Collision collision) => Observe(collision);
        private void OnCollisionExit(Collision collision)
        {
            collisions.Remove(collision.collider);
            supports.Remove(collision.collider);
        }
        private void Observe(Collision collision)
        {
            collisions.Add(collision.collider);
            supports.Remove(collision.collider);
            for (var i = 0; i < collision.contactCount; i++)
                if (collision.GetContact(i).normal.y >= 0.65f) supports.Add(collision.collider);
        }
        private void OnTriggerEnter(Collider collider) => Triggers.Add(collider);
        private void OnTriggerStay(Collider collider) => Triggers.Add(collider);
        private void OnTriggerExit(Collider collider) => Triggers.Remove(collider);
    }
}
