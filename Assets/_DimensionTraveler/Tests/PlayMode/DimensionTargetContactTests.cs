using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
    public class DimensionTargetContactTests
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
        private SupportSurfaceIdentity identity;
        private BoxCollider primary, sibling, other, primaryProjection, siblingProjection, otherProjection;
        private DimensionTransition request;
        private DimensionPositionPlan plan;
        private double now;
        private readonly List<Frame> frames = new List<Frame>();
        private static object Read(object target, string field) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        private static void Set(object target, string field, object value) => target.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        private static string Name(Collider c) => c == null ? "None" : c.name + "#" + c.GetEntityId();
        private GameObject New(string name)
        {
            var go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, scene); return go;
        }
        private BoxCollider Source(string id, float depth, out SupportSurfaceIdentity metadata)
        {
            var go = New(id); go.transform.position = new Vector3(depth, -0.5f, 0f);
            var box = go.AddComponent<BoxCollider>(); box.size = new Vector3(2f, 1f, 4f);
            metadata = go.AddComponent<SupportSurfaceIdentity>();
            Set(metadata, "surfaceId", id); Set(metadata, "hasProjectionDepth", true); return box;
        }
        private void Create(DimensionMode initial = DimensionMode.Dimension3D, string extra = null)
        {
            frames.Clear(); request = default; plan = default; sibling = siblingProjection = null;
            scene = SceneManager.CreateScene("Target contacts " + Guid.NewGuid(), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            physics = scene.GetPhysicsScene();
            primary = Source("B", 5f, out identity);
            other = Source("A", -5f, out var otherIdentity);
            if (extra != null)
            {
                sibling = primary.gameObject.AddComponent<BoxCollider>(); sibling.size = primary.size;
                if (extra == "far") sibling.center = new Vector3(0f, 0f, 6f);
                if (extra == "lower") sibling.center = new Vector3(0f, -1f, 0f);
            }
            generator = New("Projection owner").AddComponent<WorldProjectionGenerator>();
            generator.SetSources(new[] { identity, otherIdentity }); Assert.That(generator.RefreshProjections(), Is.True);
            Assert.That(generator.TryGetProjection(primary, out primaryProjection), Is.True);
            Assert.That(generator.TryGetProjection(other, out otherProjection), Is.True);
            if (sibling != null && sibling.enabled) Assert.That(generator.TryGetProjection(sibling, out siblingProjection), Is.True);
            var player = New("Player"); player.SetActive(false);
            player.transform.position = new Vector3(initial == DimensionMode.Dimension2D ? 0f : 5f, 3f, 0f);
            capsule = player.AddComponent<CapsuleCollider>(); capsule.height = 2f;
            body = player.AddComponent<Rigidbody>(); body.constraints = RigidbodyConstraints.FreezeRotation;
            motor = player.AddComponent<PlayerMotor>(); motor.enabled = false; motor.MovementCamera = New("Movement reference").transform;
            ground = player.GetComponent<GroundDetector>();
            controller = player.AddComponent<DimensionController>(); Set(controller, "initialDimension", initial);
            executor = player.AddComponent<DimensionPhysicsTransition>(); Set(executor, "projectionGenerator", generator);
            executor.AutomaticPhysicsSteps = false;
            exceptions = player.GetComponent<DimensionOverlapExceptions>(); exceptions.AutomaticPhysicsSteps = false;
            player.SetActive(true); controller.CooldownSeconds = 0f; now = Time.timeAsDouble; Physics.SyncTransforms();
            // For the 2D case, approach the same B source without changing selector rules:
            // A and B tie at the plane, so keep A out of the initial contacts only.
            if (initial == DimensionMode.Dimension2D) Physics.IgnoreCollision(capsule, otherProjection, true);
            for (int i = 0; i < 180 && !ground.IsGrounded; i++) Step();
            // Let the solver settle the shallow landing penetration. The unchanged overlap
            // policy must not be mistaken for a missing candidate in these contact-only tests.
            for (int i = 0; i < 32; i++) Step();
            Assert.That(ground.State.SupportSurface.SourceCollider, Is.SameAs(primary));
            if (initial == DimensionMode.Dimension2D) Physics.IgnoreCollision(capsule, otherProjection, false);
            Capture("landed");
        }
        private void Simulate()
        {
            ground.PreparePhysicsStep(); physics.Simulate(0.02f); Capture("afterPhysics");
        }
        private void Step()
        {
            now += 0.02d;
            if (motor.IsTransitionSuspended) ground.PreparePhysicsStep();
            motor.Simulate(Vector2.zero, 0.02f, now);
            exceptions.ProcessPhysicsStep(); executor.ProcessPhysicsStep(); physics.Simulate(0.02f);
        }
        private void Begin()
        {
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            request = controller.ActiveTransition.Value;
            executor.ProcessPhysicsStep(); plan = executor.CurrentPlan; Capture("appliedBeforeSimulation");
            Assert.That(plan.Success, Is.True, plan.Failure.ToString());
            Assert.That(executor.HasAppliedPhysics, Is.True);
            Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(controller.CurrentDimension, Is.EqualTo(request.From));
        }
        private void Commit()
        {
            Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep(); Capture("committed");
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            Assert.That(controller.CurrentDimension, Is.EqualTo(request.Target));
            Assert.That(executor.LastFailure, Is.Null);
        }
        private void FailAfterWait(DimensionRequestResult reason)
        {
            for (int i = 0; i < 8; i++)
            {
                Assert.That(executor.ValidateCompletion(request), Is.EqualTo(reason));
                executor.ProcessPhysicsStep(); Capture("validation" + (i + 1));
                if (i < 7)
                {
                    Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Transitioning));
                    Simulate();
                }
            }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            Assert.That(executor.LastFailure, Is.EqualTo("Target physics/contact validation: " + reason));
        }

        [TestCase(DimensionMode.Dimension3D)]
        [TestCase(DimensionMode.Dimension2D)]
        public void CapturedSiblingContactCompletesWithoutPrimaryContact(DimensionMode initial)
        {
            Create(initial, "near"); Begin();
            Assert.That(plan.TargetSupports.Count, Is.EqualTo(2));
            Assert.That(plan.TargetSupports.Select(t => t.Source.SourceCollider), Does.Contain(sibling));
            var target = initial == DimensionMode.Dimension3D ? (Collider)primaryProjection : primary;
            var siblingTarget = initial == DimensionMode.Dimension3D ? (Collider)siblingProjection : sibling;
            Physics.IgnoreCollision(capsule, target, true); Simulate();
            Assert.That(ground.HasCurrentSupportContact(target), Is.False);
            Assert.That(ground.HasCurrentSupportContact(siblingTarget), Is.True);
            if (initial == DimensionMode.Dimension3D)
                Assert.That(ground.State.SupportSurface.SourceIdentity, Is.Not.SameAs(identity), "A remains the representative.");
            Commit();
        }

        [TestCase("far")]
        [TestCase("lower")]
        public void SameIdentityOutsidePlannedLandingFootprintCannotSubstitute(string layout)
        {
            Create(DimensionMode.Dimension3D, layout); var saved = new Snapshot(this); Begin();
            Assert.That(plan.TargetSupports.Count, Is.EqualTo(1));
            Physics.IgnoreCollision(capsule, primaryProjection, true);
            Physics.IgnoreCollision(capsule, otherProjection, true);
            body.position = layout == "far" ? new Vector3(0f, 1f, 6f) : new Vector3(0f, 0f, 0f);
            body.PublishTransform(); Simulate();
            Assert.That(ground.IsGrounded, Is.True);
            Assert.That(ground.State.SupportSurface.SourceIdentity, Is.SameAs(identity));
            Assert.That(ground.HasCurrentSupportContact(siblingProjection), Is.True);
            FailAfterWait(DimensionRequestResult.SupportChanged); saved.AssertRestored(this);
        }

        [Test]
        public void OtherIdentityContactAloneStillFailsAndRestoresFullSnapshot()
        {
            Create(); body.linearVelocity = new Vector3(0f, -0.05f, 0.2f);
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
            body.angularVelocity = new Vector3(0f, 0f, 0.02f);
            Assert.That(body.angularVelocity.z, Is.GreaterThan(0f));
            var saved = new Snapshot(this); Begin(); Simulate();
            Assert.That(ground.HasCurrentSupportContact(primaryProjection), Is.True);
            Physics.IgnoreCollision(capsule, primaryProjection, true); Simulate();
            Assert.That(ground.IsGrounded, Is.True);
            Assert.That(ground.State.SupportSurface.SourceCollider, Is.SameAs(other));
            Assert.That(ground.HasCurrentSupportContact(primaryProjection), Is.False);
            FailAfterWait(DimensionRequestResult.SupportChanged); saved.AssertRestored(this);
        }

        [Test]
        public void NoTargetOrOtherContactTimesOutAsNotGrounded()
        {
            Create(); var saved = new Snapshot(this); Begin();
            Physics.IgnoreCollision(capsule, primaryProjection, true);
            Physics.IgnoreCollision(capsule, otherProjection, true); Simulate();
            Assert.That(ground.IsGrounded, Is.False);
            FailAfterWait(DimensionRequestResult.NotGrounded); saved.AssertRestored(this);
        }

        [TestCase("source")]
        [TestCase("projection")]
        [TestCase("identity")]
        [TestCase("depth")]
        public void InvalidAnchorCannotBeReplacedByAnotherPlatformsContact(string change)
        {
            Create(); var saved = new Snapshot(this); Begin(); Simulate();
            Assert.That(ground.HasCurrentSupportContact(primaryProjection), Is.True);
            if (change == "source") Object.DestroyImmediate(primary.gameObject);
            if (change == "projection") Object.DestroyImmediate(primaryProjection);
            if (change == "identity") Object.DestroyImmediate(identity);
            if (change == "depth") Set(identity, "projectionDepthLocalPoint", Vector3.right);
            Assert.That(ground.IsGrounded, Is.True, "Other source A must still provide real support.");
            Assert.That(ground.HasCurrentSupportContact(primaryProjection), Is.False);
            Assert.That(executor.ValidateCompletion(request), Is.Not.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep(); Capture("invalidAnchorAborted");
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            saved.AssertRestored(this);
        }

        [TestCase("source")]
        [TestCase("projection")]
        public void RemovedSiblingCannotSupplyStaleContact(string change)
        {
            Create(DimensionMode.Dimension3D, "near"); var saved = new Snapshot(this); Begin();
            Physics.IgnoreCollision(capsule, primaryProjection, true); Simulate();
            Assert.That(ground.HasCurrentSupportContact(siblingProjection), Is.True);
            if (change == "source") Object.DestroyImmediate(sibling);
            else Object.DestroyImmediate(siblingProjection);
            Assert.That(ground.IsGrounded, Is.True);
            Assert.That(ground.HasCurrentSupportContact(siblingProjection), Is.False);
            FailAfterWait(DimensionRequestResult.SupportChanged); saved.AssertRestored(this);
        }

        [TestCase("source")]
        [TestCase("projection")]
        public void RemovedPrimaryAnchorFailsEvenWithAValidPlannedSiblingContact(string change)
        {
            Create(DimensionMode.Dimension3D, "near"); var saved = new Snapshot(this); Begin(); Simulate();
            Assert.That(ground.HasCurrentSupportContact(siblingProjection), Is.True);
            if (change == "source") Object.DestroyImmediate(primary);
            else Object.DestroyImmediate(primaryProjection);
            Assert.That(ground.HasCurrentSupportContact(siblingProjection), Is.True);
            Assert.That(executor.ValidateCompletion(request), Is.Not.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep(); Capture("primaryAnchorRemoved");
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            saved.AssertRestored(this);
        }

        [Test]
        public void RemappedProjectionCannotImpersonateThePlannedOriginal()
        {
            Create(DimensionMode.Dimension3D, "far"); var saved = new Snapshot(this); Begin(); Simulate();
            Assert.That(generator.Mapping.TryBindProjection(primaryProjection, new[] { sibling }), Is.True);
            Assert.That(ground.HasCurrentSupportContact(primaryProjection), Is.False);
            Assert.That(ground.IsGrounded, Is.True);
            FailAfterWait(DimensionRequestResult.SupportChanged); saved.AssertRestored(this);
        }

        [TestCase("filter")]
        [TestCase("motor")]
        [TestCase("geometry")]
        [TestCase("position")]
        [TestCase("depthConstraint")]
        [TestCase("rotationConstraints")]
        public void WrongTargetPhysicsCannotCommitEvenAfterRealContacts(string change)
        {
            Create(); var saved = new Snapshot(this); Begin(); Simulate();
            Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.Accepted));
            if (change == "filter") capsule.excludeLayers = ~0;
            if (change == "motor") motor.MovementMode = PlayerMovementMode.ThreeD;
            if (change == "geometry") ground.ConfigureGeometry(GroundGeometryMode.Original);
            if (change == "position")
            {
                var constraints = body.constraints;
                body.constraints &= ~RigidbodyConstraints.FreezePositionX;
                body.position += Vector3.right * 0.25f; body.PublishTransform(); body.constraints = constraints;
                Assert.That(body.position.x, Is.EqualTo(0.25f));
            }
            if (change == "depthConstraint") body.constraints &= ~RigidbodyConstraints.FreezePositionX;
            if (change == "rotationConstraints") body.constraints &= ~RigidbodyConstraints.FreezeRotation;
            // Keep the corrupted physical state observable until the unchanged 8-step timeout.
            // No Motor.Simulate call repairs the fault on behalf of the transaction.
            for (int i = 0; i < 8; i++)
            {
                Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.ExecutionFailed));
                executor.ProcessPhysicsStep(); Capture("corruptValidation" + (i + 1));
                if (i < 7) Simulate();
            }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            saved.AssertRestored(this);
        }

        [Test]
        public void CancellationAfterNewContactRestoresBeforePublishingCancelled()
        {
            Create(); body.linearVelocity = new Vector3(0f, -0.05f, 0.2f);
            body.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationY;
            body.angularVelocity = new Vector3(0f, 0f, 0.02f);
            Assert.That(body.angularVelocity.z, Is.GreaterThan(0f));
            var saved = new Snapshot(this); Begin(); Simulate();
            Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.Accepted));
            controller.CancelTransition(); Capture("cancelledAfterContact");
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Cancelled));
            Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.StaleTransition));
            saved.AssertRestored(this);
        }

        [Test]
        public void ContactQueryDoesNotAdvanceHistoryOrPublishGroundEventsAndProbeIsInsufficient()
        {
            Create(); var previousStep = Read(ground, "physicsStep");
            var retained = Read(ground, "retainedSupportCollider");
            var cacheCount = ((IDictionary)Read(ground, "contacts")).Count;
            var before = ground.State; int events = 0; ground.GroundedChanged += _ => events++;
            for (int i = 0; i < 100; i++)
            {
                Assert.That(ground.HasCurrentSupportContact(primary), Is.True);
                Assert.That(ground.HasCurrentSupportContact(otherProjection), Is.False);
                Assert.That(ground.HasCurrentSupportContact(null), Is.False);
            }
            Assert.That(Read(ground, "physicsStep"), Is.EqualTo(previousStep));
            Assert.That(Read(ground, "retainedSupportCollider"), Is.EqualTo(retained));
            Assert.That(((IDictionary)Read(ground, "contacts")).Count, Is.EqualTo(cacheCount));
            Assert.That(events, Is.Zero);
            Assert.That(ground.State.SupportSurface.Id, Is.EqualTo(before.SupportSurface.Id));
            Assert.That(ground.State.SupportSurface.SupportedSampleCount, Is.EqualTo(before.SupportSurface.SupportedSampleCount));
            body.position += Vector3.up * 0.05f; body.PublishTransform(); ground.PreparePhysicsStep(); Capture("probeOnlyGap");
            Assert.That(ground.State.Probe.HasCandidate, Is.True);
            Assert.That(ground.IsGrounded, Is.False);
            Assert.That(ground.HasCurrentSupportContact(primary), Is.False);
        }

        [Test]
        public void WallContactCannotCountAsTargetSupport()
        {
            Create(); Begin();
            Physics.IgnoreCollision(capsule, otherProjection, true);
            var contacts = body.gameObject.AddComponent<DimensionBoundaryContactObserver>();
            body.position = new Vector3(0f, -0.25f, 2.5f); body.PublishTransform(); Simulate();
            Assert.That(contacts.Contacts.Any(c => c.collider.StartsWith(primaryProjection.name + "#") && c.normal.y < 0.65f), Is.True);
            Assert.That(ground.HasCurrentSupportContact(primaryProjection), Is.False);
            Assert.That(executor.ValidateCompletion(request), Is.EqualTo(DimensionRequestResult.NotGrounded));
        }

        [TestCase("ignore")]
        [TestCase("disabled")]
        [TestCase("inactive")]
        [TestCase("ascending")]
        public void ContactQueryUsesExistingLiveValidityRules(string change)
        {
            Create(); Assert.That(ground.HasCurrentSupportContact(primary), Is.True);
            if (change == "ignore") Physics.IgnoreCollision(capsule, primary, true);
            if (change == "disabled") primary.enabled = false;
            if (change == "inactive") primary.gameObject.SetActive(false);
            if (change == "ascending") body.linearVelocity = Vector3.up * 0.11f;
            Capture("invalidLiveContact");
            Assert.That(ground.HasCurrentSupportContact(primary), Is.False);
            Assert.That(ground.IsGrounded, Is.False);
        }

        private sealed class Snapshot
        {
            private readonly Vector3 position, velocity, angular;
            private readonly Quaternion rotation;
            private readonly RigidbodyConstraints constraints;
            private readonly DimensionMode dimension;
            private readonly PlayerMovementMode movement;
            private readonly GroundGeometryMode geometry;
            private readonly int include, exclude, priority, owned;
            internal Snapshot(DimensionTargetContactTests t)
            {
                position = t.body.position; velocity = t.body.linearVelocity; angular = t.body.angularVelocity;
                rotation = t.body.rotation; constraints = t.body.constraints; dimension = t.controller.CurrentDimension;
                movement = t.motor.MovementMode; geometry = t.ground.GeometryMode; owned = t.exceptions.OwnedPairCount;
                include = t.capsule.includeLayers.value; exclude = t.capsule.excludeLayers.value; priority = t.capsule.layerOverridePriority;
            }
            internal void AssertRestored(DimensionTargetContactTests t)
            {
                Assert.That(t.controller.CurrentDimension, Is.EqualTo(dimension));
                Assert.That(t.controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
                Assert.That(t.body.position, Is.EqualTo(position)); Assert.That(t.body.rotation, Is.EqualTo(rotation));
                Assert.That(t.body.linearVelocity, Is.EqualTo(velocity)); Assert.That(t.body.angularVelocity, Is.EqualTo(angular));
                Assert.That(t.body.constraints, Is.EqualTo(constraints)); Assert.That(t.motor.MovementMode, Is.EqualTo(movement));
                Assert.That(t.ground.GeometryMode, Is.EqualTo(geometry)); Assert.That(t.motor.IsTransitionSuspended, Is.False);
                Assert.That(t.capsule.includeLayers.value, Is.EqualTo(include)); Assert.That(t.capsule.excludeLayers.value, Is.EqualTo(exclude));
                Assert.That(t.capsule.layerOverridePriority, Is.EqualTo(priority)); Assert.That(t.exceptions.OwnedPairCount, Is.EqualTo(owned));
                Assert.That(t.controller.ActiveTransition.HasValue, Is.False);
            }
        }

        private void Capture(string stage)
        {
            if (body == null || ground == null) return;
            var state = ground.State;
            frames.Add(new Frame { stage = stage, position = body.position, velocity = body.linearVelocity,
                angularVelocity = body.angularVelocity, constraints = body.constraints.ToString(),
                grounded = state.IsGrounded, support = state.SupportSurface.Id, representative = Name(state.GroundCollider),
                current = controller.CurrentDimension.ToString(), transitionState = controller.TransitionState.ToString(),
                result = controller.LastTransitionResult.ToString(), failure = executor.LastFailure,
                validation = request.Id == 0 ? "NoRequest" : executor.ValidateCompletion(request).ToString(),
                plannedTargets = plan.TargetSupports?.Select(t => Name(t.Source.SourceCollider) + " -> " + Name(t.Collider)
                    + " available=" + t.Source.IsAvailable + " contact=" + ground.HasCurrentSupportContact(t.Collider)).ToArray(),
                applied = executor.HasAppliedPhysics });
        }
        [UnityTearDown] public IEnumerator TearDown()
        {
            Capture("teardown");
            var directory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task017A/TargetContactRegressionTraces"));
            Directory.CreateDirectory(directory);
            var filename = string.Concat(TestContext.CurrentContext.Test.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            File.WriteAllText(Path.Combine(directory, filename + ".json"), JsonUtility.ToJson(new Trace {
                scenario = TestContext.CurrentContext.Test.FullName, frames = frames.ToArray() }, true));
            if (controller != null) controller.CancelTransition();
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
        [Serializable] private class Trace { public string scenario; public Frame[] frames; }
        [Serializable] private class Frame
        {
            public string stage, constraints, support, representative, current, transitionState, result, failure, validation;
            public Vector3 position, velocity, angularVelocity;
            public bool grounded, applied;
            public string[] plannedTargets;
        }
    }
}
