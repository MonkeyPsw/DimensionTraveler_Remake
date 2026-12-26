#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DimensionTraveler.Tests
{
    // Task 016-B regression: planned contacts allow completion independently of the representative.
    // Task 016-A's original characterization traces remain preserved in Logs/Task016A.
    // All scene geometry, selector rules and motor tuning come from the stored scene unchanged.
    public class DimensionBoundaryTransitionDiagnosticsTests
    {
        private const string ScenePath = "Assets/_DimensionTraveler/Scenes/Prototype_DimensionTransition.unity";
        private Scene scene;
        private PhysicsScene physics;
        private DimensionController controller;
        private DimensionPhysicsTransition executor;
        private DimensionOverlapExceptions exceptions;
        private PlayerMotor motor;
        private GroundDetector ground;
        private Rigidbody body;
        private WorldProjectionGenerator generator;
        private DimensionBoundaryContactObserver observer;
        private Collider[] sources;
        private readonly List<Frame> frames = new List<Frame>();
        private DimensionTransition request;
        private DimensionPositionPlan preview;
        private double now;
        private int step;
        private bool recording, everApplied;
        private string caseSuffix;
        private static object Read(object value, string field) => value.GetType()
            .GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(value);
        private static string ColliderName(Collider collider) => collider == null ? "None"
            : collider.name + "#" + collider.GetEntityId();

        [UnitySetUp]
        public IEnumerator SetUp() => LoadScene(true);

        private IEnumerator LoadScene(bool localPhysics)
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath,
                new LoadSceneParameters(localPhysics ? LoadSceneMode.Additive : LoadSceneMode.Single,
                    localPhysics ? LocalPhysicsMode.Physics3D : LocalPhysicsMode.None));
            scene = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
                .Last(s => s.path == ScenePath);
            physics = scene.GetPhysicsScene();
            controller = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<DimensionController>()).Single();
            DimensionPhysicsSceneFixture.DisablePresentation(scene);
            body = controller.GetComponent<Rigidbody>();
            body.interpolation = RigidbodyInterpolation.None; // This fixture explicitly simulates native poses, without render frames.
            motor = controller.GetComponent<PlayerMotor>(); motor.enabled = !localPhysics;
            ground = controller.GetComponent<GroundDetector>();
            executor = controller.GetComponent<DimensionPhysicsTransition>(); executor.AutomaticPhysicsSteps = !localPhysics;
            exceptions = controller.GetComponent<DimensionOverlapExceptions>(); exceptions.AutomaticPhysicsSteps = !localPhysics;
            generator = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<WorldProjectionGenerator>()).Single();
            sources = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SupportSurfaceIdentity>())
                .Where(s => s.SurfaceId.StartsWith("projection.demo.", StringComparison.Ordinal))
                .OrderBy(s => s.SurfaceId).Select(s => s.GetComponent<Collider>()).ToArray();
            Assert.That(sources.Length, Is.EqualTo(3));
            observer = body.gameObject.AddComponent<DimensionBoundaryContactObserver>();
            controller.CooldownSeconds = 0f; // Isolates contact validation from the independent cooldown gate.
            now = Time.timeAsDouble; step = 0; recording = everApplied = false; frames.Clear();
            request = default; preview = default; caseSuffix = "";
            Assert.That(executor.IsAvailable, Is.True, executor.LastFailure);
            yield return DimensionPhysicsSceneFixture.StartInTwoD(controller, localPhysics ? (Action)(() => Step()) : null);
            everApplied = false;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            recording = false;
            if (scene.IsValid() && scene.isLoaded)
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var probe in root.GetComponentsInChildren<DimensionBoundaryEarlyProbe>(true))
                    { probe.Sample = null; probe.enabled = false; }
                    foreach (var probe in root.GetComponentsInChildren<DimensionBoundaryLateProbe>(true))
                    { probe.Sample = null; probe.enabled = false; }
                }
                // Unity cannot unload its last loaded scene. Keep an empty host, never a player.
                if (SceneManager.sceneCount == 1) SceneManager.CreateScene("Boundary diagnostics empty host");
            }
            if (controller != null) controller.CancelTransition();
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }

        private Vector2 InputAlongZ(float amount)
        {
            if (motor.MovementMode == PlayerMovementMode.TwoD) return new Vector2(amount, 0f);
            var rotation = motor.MovementCamera.rotation;
            var right = Vector3.ProjectOnPlane(rotation * Vector3.right, Vector3.up).normalized;
            var forward = Vector3.ProjectOnPlane(rotation * Vector3.forward, Vector3.up).normalized;
            return new Vector2(right.z, forward.z).normalized * amount;
        }

        private void Step(float input = 0f)
        {
            step++; now += 0.02d;
            Capture("beforeMotor", input);
            if (motor.IsTransitionSuspended) ground.PreparePhysicsStep();
            motor.Simulate(InputAlongZ(input), 0.02f, now);
            Capture("beforeExecutor", input);
            exceptions.ProcessPhysicsStep();
            executor.ProcessPhysicsStep();
            everApplied |= executor.HasAppliedPhysics;
            Capture("afterExecutor", input);
            observer.Contacts.Clear();
            physics.Simulate(0.02f);
            Capture("afterPhysics", input);
        }

        private void PlaceAndLandAtCenter(int source)
        {
            // Initial placement only, before requests or grounding. No terrain is ever moved.
            body.position = new Vector3(0f, 2.5f, sources[source].bounds.center.z);
            body.PublishTransform(); Physics.SyncTransforms();
            for (var i = 0; i < 180 && !ground.IsGrounded; i++) Step();
            Step(); Step();
            Assert.That(ground.IsGrounded, Is.True);
            Assert.That(ground.State.SupportSurface.SourceCollider, Is.SameAs(sources[source]));
        }

        private void Finish(float input = 0f)
        {
            for (var i = 0; i < 14 && controller.TransitionState == DimensionTransitionState.Transitioning; i++) Step(input);
            Assert.That(controller.TransitionState, Is.Not.EqualTo(DimensionTransitionState.Transitioning), executor.LastFailure);
        }

        private void Approach(int source, int boundary, string motion, bool nearSourceEdge = false)
        {
            float edge = (sources[boundary].bounds.max.z + sources[boundary + 1].bounds.min.z) * 0.5f;
            float sign = source == boundary ? 1f : -1f;
            if (nearSourceEdge) edge = (sign > 0f ? sources[source].bounds.max.z : sources[source].bounds.min.z) - sign * 0.25f;
            float amount = motion == "Stopped" ? 0.04f : 1f;
            float tolerance = motion == "Stopped" || nearSourceEdge ? 0.007f : 0.14f;
            for (var i = 0; i < 1600; i++)
            {
                if (Mathf.Abs(body.position.z - edge) <= tolerance
                    && (nearSourceEdge || ground.State.SupportSurface.SourceCollider == sources[source]))
                {
                    if (motion == "Stopped") { Step(); Step(); }
                    return;
                }
                // Approach the last 0.4m slowly for reproducible placement at the selector's
                // retained-support margin. Forward/reverse velocity cases use the midpoint matrix.
                Step(sign * (nearSourceEdge ? 0.04f : amount));
                if ((body.position.z - edge) * sign > 0.55f) break;
            }
            Assert.Fail("Could not approach boundary with requested source. z=" + body.position.z
                + " edge=" + edge + " support=" + ground.State.SupportSurface.Id);
        }

        [TestCase(0, -1, false, "Stopped")]
        [TestCase(1, -1, false, "Stopped")]
        [TestCase(0, 0, false, "Stopped")]
        [TestCase(1, 0, false, "Stopped")]
        [TestCase(1, 1, false, "Stopped")]
        [TestCase(2, 1, false, "Stopped")]
        [TestCase(0, 0, false, "Forward")]
        [TestCase(1, 0, false, "Forward")]
        [TestCase(1, 1, false, "Forward")]
        [TestCase(2, 1, false, "Forward")]
        [TestCase(0, 0, false, "Reverse")]
        [TestCase(1, 0, false, "Reverse")]
        [TestCase(1, 1, false, "Reverse")]
        [TestCase(2, 1, false, "Reverse")]
        [TestCase(0, -1, true, "Stopped")]
        [TestCase(1, -1, true, "Stopped")]
        [TestCase(0, 0, true, "Stopped")]
        [TestCase(1, 0, true, "Stopped")]
        [TestCase(1, 1, true, "Stopped")]
        [TestCase(2, 1, true, "Stopped")]
        [TestCase(0, 0, true, "Forward")]
        [TestCase(1, 0, true, "Forward")]
        [TestCase(1, 1, true, "Forward")]
        [TestCase(2, 1, true, "Forward")]
        [TestCase(0, 0, true, "Reverse")]
        [TestCase(1, 0, true, "Reverse")]
        [TestCase(1, 1, true, "Reverse")]
        [TestCase(2, 1, true, "Reverse")]
        public void StoredSceneBoundaryTransitionsSucceedWithPlannedContacts(int source, int boundary, bool from3D, string motion)
        {
            PlaceAndLandAtCenter(source);
            if (from3D)
            {
                Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted)); Finish();
                Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
                Step();
            }
            if (boundary >= 0) Approach(source, boundary, motion);
            Assert.That(ground.State.SupportSurface.SourceCollider, Is.SameAs(sources[source]));
            recording = true; everApplied = false;
            Capture("beforeRequest", 0f);
            var result = controller.RequestToggle();
            Assert.That(result, Is.EqualTo(DimensionRequestResult.Accepted));
            request = controller.ActiveTransition.Value;
            preview = new DimensionPositionPlacement(controller, generator).CalculateActive();
            Capture("requestAccepted", 0f);
            var sign = boundary < 0 || source == boundary ? 1f : -1f;
            Finish(motion == "Stopped" ? 0f : sign * (motion == "Reverse" ? -1f : 1f));
            Capture("terminal", 0f);
            var outcome = controller.LastTransitionResult == DimensionRequestResult.Succeeded ? "Succeeded"
                : everApplied ? "RolledBackAfterApply" : "FailedBeforeApply";
            WriteTrace(source, boundary, from3D, motion, result.ToString(), outcome);
            Assert.That(preview.Success, Is.True, "Initial target geometry: " + preview.Failure);
            Assert.That(everApplied, Is.True, "Expected a physically executed transition for this matrix case.");
            Assert.That(outcome, Is.EqualTo("Succeeded"), executor.LastFailure);
            Assert.That(executor.LastFailure, Is.Null);
            Assert.That(body.position.x, Is.EqualTo(from3D ? 0f : preview.SourceDepth).Within(0.0001f));
            Assert.That(frames.Any(f => f.stage == "afterExecutor" && f.applied
                && !f.grounded && f.validation == "NotGrounded"), Is.True, "Must await new physics contacts.");
            bool changedRepresentative = from3D && boundary >= 0 && source == boundary + 1;
            if (changedRepresentative)
            {
                Assert.That(frames.Any(f => f.stage == "afterPhysics" && f.grounded
                    && f.hasPlannedTargetContact && f.supportId != preview.SourceId && f.validation == "Accepted"), Is.True,
                    "A different representative must not reject the still valid planned target contact.");
            }
        }

        [TestCase(0, 0)]
        [TestCase(1, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 1)]
        public void TwoDToThreeDNearAuthoredEdgeUsesActualSelection(int source, int boundary)
        {
            PlaceAndLandAtCenter(source); Approach(source, boundary, "Stopped", true);
            var actualSource = Array.IndexOf(sources, ground.State.SupportSurface.SourceCollider);
            Assert.That(actualSource, Is.GreaterThanOrEqualTo(0));
            recording = true; caseSuffix = "_NearEdge_From" + (char)('A' + source); Capture("beforeRequest", 0f);
            var result = controller.RequestToggle(); Assert.That(result, Is.EqualTo(DimensionRequestResult.Accepted));
            request = controller.ActiveTransition.Value;
            preview = new DimensionPositionPlacement(controller, generator).CalculateActive();
            Capture("requestAccepted", 0f); Finish(); Capture("terminal", 0f);
            WriteTrace(actualSource, boundary, false, "Stopped", result.ToString(),
                controller.LastTransitionResult == DimensionRequestResult.Succeeded ? "Succeeded" : "RolledBackAfterApply");
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
        }

        [Test]
        public void AirborneRequestIsRejectedWithoutApplyingOrRollingBack()
        {
            PlaceAndLandAtCenter(0); motor.SetJumpInput(true);
            for (int i = 0; i < 3; i++) Step();
            Assert.That(ground.IsGrounded, Is.False);
            recording = true; caseSuffix = "_Airborne"; Capture("beforeRequest", 0f);
            var previousId = controller.LastTransitionId;
            var result = controller.RequestToggle(); Capture("requestRejected", 0f); Step(); Capture("terminal", 0f);
            WriteTrace(0, -1, false, "Stopped", result.ToString(), "RejectedBeforeExecution");
            Assert.That(result, Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(controller.ActiveTransition.HasValue, Is.False);
            Assert.That(everApplied, Is.False);
            Assert.That(controller.LastTransitionId, Is.EqualTo(previousId), "Rejected input must not issue a new request ID.");
            Assert.That(executor.LastFailure, Is.Null);
        }

        [UnityTest]
        public IEnumerator RealEKeyAndAutomaticPhysicsConfirmBothDirectionsAtBoundaries()
        {
            using (var inputScope = new SimulatedInputSettingsScope())
            {
                var keyboard = InputSystem.AddDevice<Keyboard>();
                void Keys(params Key[] keys) { InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); }
                try
                {
                    for (int boundary = 0; boundary < 2; boundary++)
                    {
                        yield return TearDown(); yield return LoadScene(false);
                        int source = boundary + 1;
                        body.position = new Vector3(0f, 2.5f, sources[source].bounds.center.z);
                        body.PublishTransform(); Physics.SyncTransforms();
                        for (int i = 0; i < 180 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
                        Assert.That(ground.IsGrounded, Is.True);
                        float edge = (sources[boundary].bounds.max.z + sources[boundary + 1].bounds.min.z) * 0.5f;
                        Keys(Key.A);
                        for (int i = 0; i < 120 && body.position.z > edge + 0.30f; i++) yield return new WaitForFixedUpdate();
                        Keys();
                        for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
                        Assert.That(ground.State.SupportSurface.SourceCollider, Is.SameAs(sources[source]));
                        body.gameObject.AddComponent<DimensionBoundaryEarlyProbe>().Sample = stage => { step++; Capture(stage, 0f); };
                        body.gameObject.AddComponent<DimensionBoundaryLateProbe>().Sample = stage => {
                            everApplied |= executor.HasAppliedPhysics; Capture(stage, 0f); observer.Contacts.Clear(); };
                        recording = true; caseSuffix = "_RealE"; Capture("beforeRequest", 0f);
                        Keys(Key.E);
                        Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
                        request = controller.ActiveTransition.Value;
                        preview = new DimensionPositionPlacement(controller, generator).CalculateActive(); Capture("requestAccepted", 0f);
                        for (int i = 0; i < 14 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                        {
                            yield return new WaitForFixedUpdate();
                            everApplied |= executor.HasAppliedPhysics; Capture("afterPhysics", 0f);
                        }
                        Capture("terminal", 0f);
                        WriteTrace(source, boundary, false, "Stopped", "Accepted",
                            controller.LastTransitionResult == DimensionRequestResult.Succeeded ? "Succeeded" : "RolledBackAfterApply");
                        Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
                        Keys(); frames.Clear(); everApplied = false; request = default; preview = default;
                        Capture("beforeRequest", 0f); Keys(Key.E);
                        Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
                        request = controller.ActiveTransition.Value;
                        preview = new DimensionPositionPlacement(controller, generator).CalculateActive(); Capture("requestAccepted", 0f);
                        for (int i = 0; i < 14 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                        {
                            yield return new WaitForFixedUpdate();
                            everApplied |= executor.HasAppliedPhysics; Capture("afterPhysics", 0f);
                        }
                        Capture("terminal", 0f);
                        WriteTrace(source, boundary, true, "Stopped", "Accepted",
                            controller.LastTransitionResult == DimensionRequestResult.Succeeded ? "Succeeded" : "RolledBackAfterApply");
                        Assert.That(everApplied, Is.True);
                        Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
                        Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
                        Assert.That(executor.LastFailure, Is.Null);
                        Assert.That(frames.Any(f => f.stage == "afterPhysics" && f.grounded && f.applied
                            && f.supportId != preview.SourceId && f.hasPlannedTargetContact && f.validation == "Accepted"), Is.True);
                        Keys(); recording = false;
                    }
                }
                finally { InputSystem.RemoveDevice(keyboard); }
            }
        }

        private void Capture(string stage, float input)
        {
            if (!recording) return;
            var state = ground.State;
            var support = state.SupportSurface;
            var active = controller.ActiveTransition;
            var plan = executor.HasAppliedPhysics ? executor.CurrentPlan : preview;
            if (!TestEvidence.Enabled)
            {
                // These phase observations are assertions, not optional diagnostic output.
                frames.Add(new Frame { stage = stage, applied = executor.HasAppliedPhysics,
                    grounded = state.IsGrounded, supportId = support.Id,
                    validation = active.HasValue ? executor.ValidateCompletion(active.Value).ToString() : "NoActiveRequest",
                    hasPlannedTargetContact = plan.TargetSupports != null
                        && plan.TargetSupports.Any(t => ground.HasCurrentSupportContact(t.Collider)) });
                return;
            }
            var candidates = ((IEnumerable<SupportSurface>)Read(ground, "candidates")).ToArray();
            var pairs = new List<string>();
            if (plan.OverlapPairs != null) foreach (var pair in plan.OverlapPairs)
                pairs.Add(ColliderName(pair.Player) + " -> " + ColliderName(pair.Terrain)
                    + " ignored=" + Physics.GetIgnoreCollision(pair.Player, pair.Terrain));
            var owned = new List<string>();
            foreach (DictionaryEntry entry in (IDictionary)Read(exceptions, "owned"))
                owned.Add(ColliderName((Collider)Read(entry.Key, "Item1")) + " -> "
                    + ColliderName((Collider)Read(entry.Key, "Item2")) + " request=" + entry.Value);
            var allIgnored = new List<string>();
            var own = body.GetComponentsInChildren<Collider>();
            var terrain = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Collider>())
                .Where(c => c.attachedRigidbody != body).ToArray();
            foreach (var a in own) foreach (var b in terrain)
                if (Physics.GetIgnoreCollision(a, b)) allIgnored.Add(ColliderName(a) + " -> " + ColliderName(b));
            var cache = new List<string>();
            foreach (DictionaryEntry entry in (IDictionary)Read(ground, "contacts"))
                cache.Add(ColliderName((Collider)Read(entry.Key, "Item2")) + " normal=" + Read(entry.Value, "GroundNormal")
                    + " step=" + Read(entry.Value, "Step"));
            bool hasDepth = support.TryGetSourceDepth(out float depth);
            string recalculation = request.Id == 0 ? "NoRequest" : DimensionPositionCalculator.Calculate(request, body, generator).Failure.ToString();
            frames.Add(new Frame {
                step = step, stage = stage, input = input, current = controller.CurrentDimension.ToString(),
                target = active?.Target.ToString() ?? (request.Id == 0 ? "None" : request.Target.ToString()),
                transitionState = controller.TransitionState.ToString(), requestId = active?.Id ?? controller.LastTransitionId,
                lastRequest = controller.LastRequestResult.ToString(), lastResult = controller.LastTransitionResult.ToString(),
                position = body.position, velocity = body.linearVelocity, angularVelocity = body.angularVelocity,
                constraints = body.constraints.ToString(),
                grounded = state.IsGrounded, supportId = support.Id, supportCollider = ColliderName(support.Collider),
                supportSource = ColliderName(support.SourceCollider), supportDepth = hasDepth ? depth.ToString("R") : "None",
                samples = support.SupportedSampleCount + "/" + support.SampleCount,
                original = ColliderName(plan.SourceCollider), originalDepth = plan.SourceDepth,
                targetSupport = ColliderName(plan.TargetSupport), targetPosition = plan.TargetPosition,
                initialGeometry = preview.Failure.ToString(), currentTargetGeometry = recalculation,
                applied = executor.HasAppliedPhysics, waitingSteps = (int)Read(executor, "waitingSteps"),
                validation = active.HasValue ? executor.ValidateCompletion(active.Value).ToString() : "NoActiveRequest",
                failure = executor.LastFailure, geometry = ground.GeometryMode.ToString(), ownedPairs = owned.ToArray(),
                allIgnoredPairs = allIgnored.ToArray(),
                overlappingColliders = plan.OverlappingColliders?.Select(ColliderName).ToArray() ?? Array.Empty<string>(),
                targetSupportIgnored = plan.TargetSupport != null && own.Any(c => Physics.GetIgnoreCollision(c, plan.TargetSupport)),
                hasPlannedTargetContact = plan.TargetSupports != null
                    && plan.TargetSupports.Any(t => ground.HasCurrentSupportContact(t.Collider)),
                plannedTargets = plan.TargetSupports?.Select(t => ColliderName(t.Source.SourceCollider)
                    + " -> " + ColliderName(t.Collider)).ToArray() ?? Array.Empty<string>(),
                overlapPairs = pairs.ToArray(), contacts = observer.Contacts.ToArray(), contactCache = cache.ToArray(),
                candidates = candidates.Select(c => c.Id + " " + ColliderName(c.Collider) + " samples="
                    + c.SupportedSampleCount + "/" + c.SampleCount + " depthDistance=" + c.DepthDistance).ToArray(),
                retainedSupport = ColliderName((Collider)Read(ground, "retainedSupportCollider")),
                physicalStep = (long)Read(ground, "physicsStep")
            });
        }

        private void WriteTrace(int source, int boundary, bool from3D, string motion, string result, string outcome)
        {
            if (!TestEvidence.Enabled) return;
            var id = (from3D ? "3D-2D" : "2D-3D") + "_" + (boundary < 0 ? "Center" : boundary == 0 ? "AB" : "BC")
                + "_" + (char)('A' + source) + "_" + motion + caseSuffix;
            var trace = new Trace { caseId = id, requestResult = result, outcome = outcome,
                failure = executor.LastFailure, scenePath = ScenePath,
                sourceBounds = sources.Select(c => c.name + " center=" + c.bounds.center + " size=" + c.bounds.size).ToArray(),
                frames = frames.ToArray() };
            TestEvidence.WriteJson(id + ".json", trace);
            TestContext.Out.WriteLine(id + " => " + outcome + "; " + executor.LastFailure);
        }

        [Serializable] private class Trace
        {
            public string caseId, scenePath, requestResult, outcome, failure;
            public string[] sourceBounds;
            public Frame[] frames;
        }
        [Serializable] private class Frame
        {
            public int step, waitingSteps;
            public long requestId, physicalStep;
            public float input, originalDepth;
            public Vector3 position, velocity, angularVelocity, targetPosition;
            public bool grounded, applied, targetSupportIgnored, hasPlannedTargetContact;
            public string stage, current, target, transitionState, lastRequest, lastResult, constraints,
                supportId, supportCollider, supportSource, supportDepth, samples, original, targetSupport,
                initialGeometry, currentTargetGeometry, validation, failure, geometry, retainedSupport;
            public string[] candidates, contactCache, overlapPairs, ownedPairs, allIgnoredPairs, overlappingColliders, plannedTargets;
            public DimensionBoundaryContactObserver.Contact[] contacts;
        }
    }

    [DefaultExecutionOrder(-90)]
    public sealed class DimensionBoundaryEarlyProbe : MonoBehaviour
    {
        public Action<string> Sample;
        private void FixedUpdate() => Sample?.Invoke("beforeMotor");
    }
    [DefaultExecutionOrder(1000)]
    public sealed class DimensionBoundaryLateProbe : MonoBehaviour
    {
        public Action<string> Sample;
        private void FixedUpdate() => Sample?.Invoke("afterExecutor");
    }

    // Passive, test-only contact recorder. Capture after Simulate, never select from callbacks.
    public sealed class DimensionBoundaryContactObserver : MonoBehaviour
    {
        [Serializable] public struct Contact
        {
            public string collider, self;
            public Vector3 point, normal, impulse;
            public float separation;
        }
        public readonly List<Contact> Contacts = new List<Contact>();
        private void OnCollisionEnter(Collision collision) => Observe(collision);
        private void OnCollisionStay(Collision collision) => Observe(collision);
        private void Observe(Collision collision)
        {
            for (int i = 0; i < collision.contactCount; i++)
            {
                var c = collision.GetContact(i);
                Contacts.Add(new Contact { collider = c.otherCollider.name + "#" + c.otherCollider.GetEntityId(),
                    self = c.thisCollider.name + "#" + c.thisCollider.GetEntityId(), point = c.point,
                    normal = c.normal, separation = c.separation, impulse = collision.impulse });
            }
        }
    }
}
#endif
