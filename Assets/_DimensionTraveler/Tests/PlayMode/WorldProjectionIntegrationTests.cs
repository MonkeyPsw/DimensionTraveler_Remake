using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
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
    public class WorldProjectionIntegrationTests
    {
        private readonly List<IntegrationRig> rigs = new List<IntegrationRig>();
        private int[] initialHandlers;
        [SetUp] public void SetUp() => initialHandlers = IntegrationRig.HandlerCounts();
        private IntegrationRig Create(IntegrationRig.Source[] sources, float startZ = 0f, float delta = .02f, bool reverse = false)
        { var rig = new IntegrationRig(sources, startZ, delta, reverse); rigs.Add(rig); return rig; }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var rig in rigs)
            {
                if (rig.Setup != null) rig.Setup.RestoreSetup();
                if (rig.Generator != null) rig.Generator.ClearProjections();
                yield return SceneManager.UnloadSceneAsync(rig.Scene);
            }
            rigs.Clear();
            Assert.That(IntegrationRig.HandlerCounts(), Is.EqualTo(initialHandlers), "All project event subscriptions must return to the baseline.");
        }

        [TestCase(false)] [TestCase(true)]
        public void SixSurfaceRouteReversalsStopsAndRealGapKeepPhysicalAndLogicalState(bool ccd)
        {
            var specs = Enumerable.Range(0, 7).Select(i => new IntegrationRig.Source("route." + i,
                (i % 2 == 0 ? -1f : 1f) * (5f + i), i == 6 ? 14.5f : -7.5f + 3f * i, 4f)).ToArray();
            var rig = Create(specs, -8.2f);
            if (ccd) rig.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rig.Settle();
            var fingerprint = rig.SourceFingerprint();
            var ids = new HashSet<string>(); var losses = 0; var maxVy = 0f; var maxRise = 0f;
            var rows = new List<string> { "pass,z,y,vy,vz,id,depth" };
            void Observe(bool grounded) { if (!grounded) losses++; }
            rig.Detector.GroundedChanged += Observe;
            try
            {
                for (var pass = 0; pass < 4; pass++)
                {
                    var direction = pass % 2 == 0 ? 1 : -1;
                    var target = direction * 8.2f;
                    for (var i = 0; i < 240 && direction * (rig.Body.position.z - target) < 0f; i++)
                    {
                        rig.Step(Vector2.right * direction);
                        rig.RequireGround();
                        ids.Add(rig.Detector.State.SupportSurface.Id);
                        maxVy = Mathf.Max(maxVy, rig.Body.linearVelocity.y);
                        maxRise = Mathf.Max(maxRise, rig.Body.position.y - 1f);
                        rows.Add(rig.Row(pass.ToString(CultureInfo.InvariantCulture)));
                    }
                    Assert.That(direction * (rig.Body.position.z - target), Is.GreaterThanOrEqualTo(0f));
                    for (var i = 0; i < 15; i++) { rig.Step(); rig.RequireGround(); rows.Add(rig.Row("stop_" + pass)); }
                    Assert.That(Mathf.Abs(rig.Body.linearVelocity.z), Is.LessThan(.0001f));
                }
                // Reverse direction at overlapping boundaries without a pause between opposite inputs.
                for (var i = 0; i < 80 && rig.Body.position.z < -6.5f; i++)
                { rig.Step(Vector2.right); rig.RequireGround(); rows.Add(rig.Row("approach_reversal")); }
                for (var pass = 0; pass < 3; pass++)
                    foreach (var direction in new[] { 1, -1 })
                        for (var i = 0; i < 12; i++)
                        { rig.Step(Vector2.right * -direction); rig.RequireGround(); rows.Add(rig.Row("reversal_" + pass + "_" + -direction)); }
            }
            finally { rig.Detector.GroundedChanged -= Observe; }
            Assert.That(ids, Is.SupersetOf(Enumerable.Range(0, 6).Select(i => "route." + i)));
            Assert.That(losses, Is.Zero); Assert.That(maxVy, Is.LessThanOrEqualTo(.0001f));
            Assert.That(maxRise, Is.LessThanOrEqualTo(.0001f));
            IntegrationRig.Save("SixSurfaceRoute_" + ccd, rows);
            // The seventh source is separated by a real 3m gap. It must not be merged or held as ground.
            for (var i = 0; i < 400 && rig.Body.position.y >= .5f; i++) rig.Step(Vector2.right);
            Assert.That(rig.Body.position.y, Is.LessThan(.5f));
            rig.RequireAir();
            Assert.That(rig.SourceFingerprint(), Is.EqualTo(fingerprint));
        }

        [Test]
        public void SixSurfaceBoundaryJumpsLandOnNextOriginalWithoutHistoricalSupport()
        {
            var rig = Create(Enumerable.Range(0, 6).Select(i => new IntegrationRig.Source("jump.route." + i,
                (i % 2 == 0 ? -1f : 1f) * (5f + i), -7.5f + 3f * i, 4f)).ToArray(), -8.2f);
            rig.Settle(); var fingerprint = rig.SourceFingerprint();
            var rows = new List<string> { "boundary,launchVy,apexRise,landingId,depth,z" };
            for (var boundary = 0; boundary < 5; boundary++)
            {
                var target = -6.5f + 3f * boundary;
                for (var i = 0; i < 200 && rig.Body.position.z < target; i++)
                { rig.Step(Vector2.right * .4f); rig.RequireGround(); }
                Assert.That(rig.Body.position.z, Is.GreaterThanOrEqualTo(target));
                for (var i = 0; i < 15; i++) { rig.Step(); rig.RequireGround(); }
                rig.TapJump(); var launch = rig.Step(Vector2.right * .35f);
                Assert.That(launch.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * .9f)).Within(.0001f));
                rig.RequireAir(); var apex = rig.Body.position.y;
                for (var i = 0; i < 200 && !rig.Detector.IsGrounded; i++)
                { rig.Step(Vector2.right * .35f); apex = Mathf.Max(apex, rig.Body.position.y); }
                var support = rig.Detector.State.SupportSurface;
                Assert.That(rig.Detector.IsGrounded, Is.True);
                Assert.That(support.Id, Is.EqualTo("jump.route." + (boundary + 1)));
                Assert.That(support.HasValidSourceMapping, Is.True);
                Assert.That(support.TryGetSourceDepth(out var depth), Is.True);
                Assert.That(apex - 1f, Is.EqualTo(.9f).Within(.1f));
                rows.Add(string.Join(",", boundary, IntegrationRig.F(launch.y), IntegrationRig.F(apex - 1f), support.Id, IntegrationRig.F(depth), IntegrationRig.F(rig.Body.position.z)));
                for (var i = 0; i < 15; i++) rig.Step();
            }
            Assert.That(rig.SourceFingerprint(), Is.EqualTo(fingerprint));
            IntegrationRig.Save("SixSurfaceJumps", rows);
        }

        [Test]
        public void MultipleBoxesOnOneIdentityKeepExplicitOffsetDepthAfterRegeneration()
        {
            var rig = Create(new[] { new IntegrationRig.Source("compound.terrain", -7.5f, 0f, 4f,
                new[] { -1.5f, 1.5f }, 1.25f) }, -2.8f);
            var fingerprint = rig.SourceFingerprint(); rig.Settle();
            Assert.That(rig.Generator.GeneratedCount, Is.EqualTo(2));
            var selected = new HashSet<Collider>();
            for (var i = 0; i < 100 && rig.Body.position.z < 2.6f; i++)
            {
                rig.Step(Vector2.right); rig.RequireGround();
                var support = rig.Detector.State.SupportSurface;
                Assert.That(support.Id, Is.EqualTo("compound.terrain"));
                Assert.That(support.TryGetSourceDepth(out var depth), Is.True);
                Assert.That(depth, Is.EqualTo(-6.25f));
                selected.Add(support.SourceCollider);
            }
            Assert.That(selected.Count, Is.EqualTo(2));
            var oldSupport = rig.Detector.State.SupportSurface;
            var oldMap = rig.Generator.Mapping;
            var oldShapes = rig.Shapes(); rig.Generator.ClearProjections();
            Assert.That(oldSupport.IsValid, Is.False); Assert.That(oldSupport.SourceCollider, Is.Null);
            rig.RequireAir();
            foreach (var old in oldShapes) Assert.That(oldMap.TryGetProjectionSources(old, out _), Is.False);
            rig.Refresh(); rig.Body.WakeUp(); rig.Settle();
            Assert.That(rig.Shapes().Intersect(oldShapes).Count(), Is.Zero);
            Assert.That(rig.Detector.State.SupportSurface.TryGetSourceDepth(out var currentDepth), Is.True);
            Assert.That(currentDepth, Is.EqualTo(-6.25f));
            rig.VerifyBindings(); Assert.That(rig.SourceFingerprint(), Is.EqualTo(fingerprint));
        }

        [TestCase(false)] [TestCase(true)]
        public void ThreeCoincidentSourcesUseActualCandidatesAndReevaluateEveryRemovedWinner(bool reverse)
        {
            var rig = Create(new[] { new IntegrationRig.Source("overlap.a", -5f, 0f, 6f),
                new IntegrationRig.Source("overlap.b", 5f, 0f, 6f), new IntegrationRig.Source("overlap.c", -10f, 0f, 6f) }, reverse: reverse);
            rig.Settle(); rig.VerifyBindings(); var removed = new HashSet<string>();
            var rows = new List<string> { "remaining,selected,observed" };
            for (var remaining = 3; remaining > 0; remaining--)
            {
                rig.RequireGround(); var state = rig.Detector.State;
                var candidates = (List<SupportSurface>)typeof(GroundDetector).GetField("candidates", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rig.Detector);
                var observed = rig.Shapes().Where(c => rig.Witness.HasSupport(c)).ToArray();
                Assert.That(candidates.Count, Is.GreaterThan(0));
                foreach (var candidate in candidates)
                {
                    Assert.That(observed, Does.Contain(candidate.Collider));
                    Assert.That(candidate.SampleCount, Is.EqualTo(13));
                    Assert.That(candidate.HasValidSourceMapping, Is.True);
                }
                if (remaining == 3 && candidates.Count == 3) Assert.That(state.SupportSurface.Id, Is.EqualTo("overlap.a"));
                rows.Add(remaining + "," + state.SupportSurface.Id + "," + string.Join("|", candidates.Select(c => c.Id)));
                Assert.That(removed.Add(state.SupportSurface.Id), Is.True);
                var previous = state.SupportSurface;
                previous.SourceIdentity.gameObject.SetActive(false); rig.Generator.PruneInvalidSources();
                Assert.That(previous.IsValid, Is.False); Assert.That(previous.SourceIdentity, Is.Null);
                Assert.That(previous.TryGetSourceDepth(out _), Is.False);
                rig.Body.WakeUp(); rig.Step();
                if (remaining > 1) { rig.Settle(); Assert.That(removed, Does.Not.Contain(rig.Detector.State.SupportSurface.Id)); }
            }
            rig.RequireAir(); IntegrationRig.Save("TripleOverlap_" + reverse, rows);
        }

        [Test]
        public void RepeatedOriginalAndProjectedSetupsInvalidateContactsWithoutChangingVelocityOrGlobalMatrix()
        {
            var rig = Create(new[] { new IntegrationRig.Source("mode.near", .2f, 0f, 10f),
                new IntegrationRig.Source("mode.far", -5f, 7f, 4f) }); rig.Settle();
            var fingerprint = rig.SourceFingerprint(); var matrix = IntegrationRig.Matrix();
            var rows = new List<string> { "phase,grounded,projected,id,depth,x,y,z,vx,vy,vz" };
            for (var cycle = 0; cycle < 3; cycle++)
            {
                var velocity = rig.Body.linearVelocity;
                rig.Setup.Configure(rig.Detector, rig.Generator, false); Assert.That(rig.Setup.ApplySetup(), Is.True);
                Assert.That(rig.Body.linearVelocity, Is.EqualTo(velocity)); rig.RequireAir();
                rig.Generator.SetProjectionCollisionsEnabled(true);
                rig.Motor.MovementMode = PlayerMovementMode.ThreeD;
                rig.Body.position = new Vector3(.2f, 2.5f, 0f); rig.Body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms(); rig.Settle();
                for (var i = 0; i < 15; i++) rig.Step(Vector2.up);
                var original = rig.Detector.State.SupportSurface;
                Assert.That(original.Collider, Is.SameAs(rig.Originals[0])); Assert.That(original.IsProjected, Is.False);
                Assert.That(rig.Raw.Contacts.Any(c => c.Name.StartsWith("Projected_", StringComparison.Ordinal)), Is.False);
                Assert.That(rig.Shapes().All(c => !c.hasModifiableContacts), Is.True);
                rows.Add(rig.ModeRow(cycle + "_original"));
                velocity = rig.Body.linearVelocity;
                rig.Setup.Configure(rig.Detector, rig.Generator, true); rig.Setup.ApplySetup();
                Assert.That(rig.Body.linearVelocity, Is.EqualTo(velocity)); rig.RequireAir();
                // Test placement only: establish the pose before enabling the existing X constraint.
                rig.Body.position = new Vector3(0f, 2.5f, 0f); rig.Body.linearVelocity = Vector3.zero;
                Physics.SyncTransforms(); rig.Step(); rig.Motor.MovementMode = PlayerMovementMode.TwoD; rig.Settle();
                rig.RequireGround();
                Assert.That(rig.Raw.Contacts.All(c => c.Name.StartsWith("Projected_", StringComparison.Ordinal)), Is.True);
                rows.Add(rig.ModeRow(cycle + "_projected"));
            }
            Assert.That(IntegrationRig.Matrix(), Is.EqualTo(matrix));
            Assert.That(rig.SourceFingerprint(), Is.EqualTo(fingerprint)); IntegrationRig.Save("RepeatedModes", rows);
        }

        [TestCase(.01f)] [TestCase(.02f)] [TestCase(.033333335f)]
        public void RepeatedThicknessRefreshAndRecreationKeepActiveRegistrationAndBoundaryState(float delta)
        {
            var rig = Create(new[] { new IntegrationRig.Source("refresh.a", -5f, -3f, 4f),
                new IntegrationRig.Source("refresh.b", 5f, 0f, 4f), new IntegrationRig.Source("refresh.c", -10f, 3f, 4f) }, -3.2f, delta);
            rig.Settle(); var fingerprint = rig.SourceFingerprint(); var rows = new List<string> { "cycle,thickness,generated,bindings" };
            var losses = 0; void Observe(bool ground) { if (!ground) losses++; }
            for (var cycle = 0; cycle < 12; cycle++)
            {
                var old = rig.Shapes();
                if (cycle % 3 == 0)
                {
                    rig.Generator.ClearProjections(); rig.RequireAir();
                    rig.Refresh(); rig.Body.WakeUp(); rig.Settle();
                    Assert.That(rig.Shapes().Intersect(old).Count(), Is.Zero);
                }
                var thickness = cycle % 2 == 0 ? 1f : 1.2f;
                Assert.That(rig.Generator.TrySetThickness(thickness), Is.True);
                var ids = rig.Shapes().Select(c => c.GetEntityId()).ToArray();
                for (var repeat = 0; repeat < 3; repeat++) rig.Refresh();
                Assert.That(rig.Shapes().Select(c => c.GetEntityId()), Is.EquivalentTo(ids));
                Assert.That(rig.Shapes().All(c => Mathf.Abs(c.bounds.size.x - thickness) < .0001f), Is.True);
                rig.VerifyBindings();
                rig.Detector.GroundedChanged += Observe;
                try
                {
                    var direction = cycle % 2 == 0 ? 1 : -1; var target = direction > 0 ? 2.7f : -3.2f;
                    for (var i = 0; i < 180 && direction * (rig.Body.position.z - target) < 0f; i++)
                    { rig.Step(Vector2.right * direction); rig.RequireGround(); }
                    for (var i = 0; i < 15; i++) { rig.Step(); rig.RequireGround(); }
                }
                finally { rig.Detector.GroundedChanged -= Observe; }
                rows.Add(cycle + "," + IntegrationRig.F(thickness) + "," + rig.Generator.GeneratedCount + "," + rig.BindingCount());
            }
            Assert.That(losses, Is.Zero); Assert.That(rig.SourceFingerprint(), Is.EqualTo(fingerprint));
            IntegrationRig.Save("RepeatedRefresh_" + IntegrationRig.F(delta), rows);
        }

        [UnityTest]
        public IEnumerator ScaleGenerationRefreshCleanupAndSubscriptionsRemainBounded()
        {
            foreach (var count in new[] { 10, 50, 100 })
            {
                var rig = Create(Enumerable.Range(0, count).Select(i => new IntegrationRig.Source("scale." + i,
                    i % 2 == 0 ? -5f - i : 5f + i, 3f * i, 4f)).ToArray());
                rig.Settle(); var fingerprint = rig.SourceFingerprint();
                rig.Generator.ClearProjections(); yield return null;
                var baselineCallbacks = IntegrationRig.HandlerCounts();
                GC.Collect(); var beforeMemory = GC.GetTotalMemory(false);
                var rows = new List<string> { "cycle,sourceCount,generatedBefore,bindingsBefore,generateMs,refreshFiveMs,clearImmediateMs,clearCompleteMs,bindingsAfter,remainingObjects,managedBytes,totalAllocatedBytes,boundarySteps,falseGroundEvents" };
                for (var cycle = 0; cycle < 10; cycle++)
                {
                    rig.Generator.SetProjectionCollisionsEnabled(true);
                    var t = Stopwatch.GetTimestamp(); Assert.That(rig.Generator.RefreshProjections(), Is.True);
                    var generate = IntegrationRig.Elapsed(t); Physics.SyncTransforms();
                    Assert.That(rig.Generator.GeneratedCount, Is.EqualTo(count)); Assert.That(rig.BindingCount(), Is.EqualTo(count));
                    var old = rig.Shapes();
                    var oldObjects = old.Select(c => c.gameObject).ToArray();
                    var oldRoot = rig.Generator.GeneratedRoot.gameObject;
                    var generatedBefore = rig.Generator.GeneratedCount;
                    var bindingsBefore = rig.BindingCount();
                    t = Stopwatch.GetTimestamp();
                    for (var i = 0; i < 5; i++) Assert.That(rig.Generator.RefreshProjections(), Is.True);
                    var refresh = IntegrationRig.Elapsed(t);
                    Assert.That(rig.Shapes(), Is.EquivalentTo(old));
                    rig.Body.WakeUp(); rig.Step(); rig.RequireGround();
                    var boundarySteps = 0; var falseEvents = 0;
                    void Observe(bool grounded) { if (!grounded) falseEvents++; }
                    rig.Detector.GroundedChanged += Observe;
                    try
                    {
                        var direction = cycle % 2 == 0 ? 1f : -1f; var target = direction > 0f ? 2.7f : 0f;
                        for (var i = 0; i < 100 && direction * (rig.Body.position.z - target) < 0f; i++)
                        { rig.Step(Vector2.right * direction); rig.RequireGround(); boundarySteps++; }
                        Assert.That(direction * (rig.Body.position.z - target), Is.GreaterThanOrEqualTo(0f));
                        for (var i = 0; i < 15; i++) { rig.Step(); rig.RequireGround(); }
                    }
                    finally { rig.Detector.GroundedChanged -= Observe; }
                    Assert.That(falseEvents, Is.Zero);
                    t = Stopwatch.GetTimestamp(); rig.Generator.ClearProjections();
                    var clear = IntegrationRig.Elapsed(t); rig.RequireAir();
                    Assert.That(rig.BindingCount(), Is.Zero);
                    yield return null;
                    var complete = IntegrationRig.Elapsed(t);
                    Assert.That(old.All(c => c == null), Is.True);
                    var remaining = oldObjects.Count(go => go != null) + (oldRoot != null ? 1 : 0);
                    Assert.That(remaining, Is.Zero);
                    Assert.That(rig.Shapes().Length, Is.Zero);
                    Assert.That(IntegrationRig.HandlerCounts(), Is.EqualTo(baselineCallbacks));
                    GC.Collect();
                    rows.Add(string.Join(",", cycle, count, generatedBefore, bindingsBefore, IntegrationRig.D(generate), IntegrationRig.D(refresh), IntegrationRig.D(clear),
                        IntegrationRig.D(complete), rig.BindingCount(), remaining, GC.GetTotalMemory(false), UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong(), boundarySteps, falseEvents));
                }
                rows.Add("memorySummary," + beforeMemory + "," + GC.GetTotalMemory(true));
                Assert.That(rig.SourceFingerprint(), Is.EqualTo(fingerprint)); IntegrationRig.Save("Scale_" + count, rows);
            }
        }
    }

    // Test-only fixture. No persisted scene objects or runtime diagnostic code.
    internal sealed class IntegrationRig
    {
        internal readonly struct Source
        {
            internal readonly string Id; internal readonly float X, Z, Length, DepthOffset; internal readonly float[] Centers;
            internal Source(string id, float x, float z, float length, float[] centers = null, float depthOffset = 0f)
            { Id = id; X = x; Z = z; Length = length; Centers = centers; DepthOffset = depthOffset; }
        }
        internal readonly Scene Scene;
        internal readonly WorldProjectionGenerator Generator;
        internal readonly ProjectionPlayground Setup;
        internal readonly Rigidbody Body;
        internal readonly PlayerMotor Motor;
        internal readonly GroundDetector Detector;
        internal readonly GroundSupportContactWitness Witness;
        internal readonly ProjectionBoundaryContactWitness Raw;
        internal readonly List<BoxCollider> Originals = new List<BoxCollider>();
        internal readonly List<SupportSurfaceIdentity> Identities = new List<SupportSurfaceIdentity>();
        internal readonly float Delta;
        private double now;
        internal IntegrationRig(Source[] sources, float z, float delta, bool reverse)
        {
            Delta = delta; Scene = SceneManager.CreateScene("World integration " + Guid.NewGuid(), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            foreach (var source in sources)
            {
                var go = New(source.Id); go.transform.position = new Vector3(source.X, -.5f, source.Z);
                foreach (var center in source.Centers ?? new[] { 0f })
                { var collider = go.AddComponent<BoxCollider>(); collider.center = new Vector3(0f, 0f, center); collider.size = new Vector3(2f, 1f, source.Length); Originals.Add(collider); }
                var identity = go.AddComponent<SupportSurfaceIdentity>();
                Field(identity, "surfaceId", source.Id); Field(identity, "hasProjectionDepth", true);
                Field(identity, "projectionDepthLocalPoint", new Vector3(source.DepthOffset, 0f, 0f)); Identities.Add(identity);
            }
            Generator = New("Owner").AddComponent<WorldProjectionGenerator>();
            Generator.SetSources(reverse ? Identities.AsEnumerable().Reverse() : Identities);
            var player = New("Player"); player.transform.position = new Vector3(0f, 2.5f, z);
            var capsule = player.AddComponent<CapsuleCollider>(); capsule.height = 2f; capsule.radius = .5f;
            Body = player.AddComponent<Rigidbody>(); Body.constraints = RigidbodyConstraints.FreezeRotation;
            Motor = player.AddComponent<PlayerMotor>(); Motor.enabled = false; Motor.MovementMode = PlayerMovementMode.TwoD;
            Motor.MovementCamera = New("Camera reference").transform;
            Detector = player.GetComponent<GroundDetector>(); Witness = player.AddComponent<GroundSupportContactWitness>(); Raw = player.AddComponent<ProjectionBoundaryContactWitness>();
            Setup = New("Setup").AddComponent<ProjectionPlayground>(); Setup.Configure(Detector, Generator, true); Assert.That(Setup.ApplySetup(), Is.True);
            now = Time.timeAsDouble; Physics.SyncTransforms();
        }
        private static void Field(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);
        private GameObject New(string name) { var go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, Scene); return go; }
        internal void Refresh() { Assert.That(Generator.RefreshProjections(), Is.True, Generator.LastReport); Generator.SetProjectionCollisionsEnabled(true); Physics.SyncTransforms(); }
        internal BoxCollider[] Shapes() => Generator.GeneratedRoot == null ? Array.Empty<BoxCollider>() : Generator.GeneratedRoot.GetComponentsInChildren<BoxCollider>(true);
        internal int BindingCount() => Generator.Mapping == null ? 0 : ((IDictionary)typeof(ProjectionMapping).GetField("projections", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Generator.Mapping)).Count;
        internal Vector3 Step(Vector2 input = default)
        { Generator.PruneInvalidSources(); Motor.Simulate(input, Delta, now += Delta); var applied = Body.linearVelocity; Raw.Contacts.Clear(); Scene.GetPhysicsScene().Simulate(Delta); return applied; }
        internal void TapJump()
        { Motor.SubmitJumpInput(new DimensionTraveler.Input.JumpInput(true, true, false, now)); Motor.SubmitJumpInput(new DimensionTraveler.Input.JumpInput(false, false, true, now)); }
        internal void Settle()
        { for (var i = 0; i < 220 && !Detector.IsGrounded; i++) Step(); Assert.That(Detector.IsGrounded, Is.True); for (var i = 0; i < 20; i++) Step(); }
        internal void RequireGround()
        {
            var state = Detector.State; Assert.That(state.IsGrounded, Is.True); var support = state.SupportSurface;
            Assert.That(support.IsProjected && support.HasValidSourceMapping, Is.True);
            Assert.That(support.Collider, Is.Not.SameAs(support.SourceCollider)); Assert.That(Witness.HasSupport(support.Collider), Is.True);
            Assert.That(support.TryGetSourceDepth(out var depth), Is.True); Assert.That(support.SourceIdentity.TryGetSourceDepth(out var expected), Is.True);
            Assert.That(depth, Is.EqualTo(expected)); Assert.That(Body.position.x, Is.EqualTo(0f).Within(.0001f));
            Assert.That(Body.position.y, Is.EqualTo(1f).Within(.0001f)); Assert.That(Body.linearVelocity.y, Is.EqualTo(0f).Within(.0001f));
        }
        internal void RequireAir()
        { var state = Detector.State; Assert.That(state.IsGrounded, Is.False); Assert.That(state.SupportSurface.IsValid, Is.False); Assert.That(state.SupportSurface.Collider, Is.Null); Assert.That(state.SupportSurface.SourceCollider, Is.Null); }
        internal void VerifyBindings()
        {
            foreach (var original in Originals)
            {
                Assert.That(Generator.TryGetProjection(original, out var projected), Is.True);
                Assert.That(Generator.Mapping.TryGetProjectionSources(projected, out var sources), Is.True);
                Assert.That(sources.Count, Is.EqualTo(1)); Assert.That(sources[0].SourceCollider, Is.SameAs(original));
                Assert.That(projected.bounds.center.x, Is.EqualTo(0f));
                Assert.That(projected.GetComponent<ProjectionColliderLink>().TryGetContactSource(out var data), Is.True);
                Assert.That(data.SourceDepth, Is.EqualTo(sources[0].SourceDepth));
            }
        }
        internal string SourceFingerprint() => string.Join("|", Originals.Select(c => c.name + ":" + V(c.transform.position) + ":" + c.transform.rotation
            + ":" + V(c.transform.lossyScale) + ":" + V(c.center) + ":" + V(c.size) + ":" + c.enabled + ":" + c.isTrigger
            + ":" + c.gameObject.layer + ":" + c.includeLayers.value + ":" + c.excludeLayers.value + ":" + c.layerOverridePriority
            + ":" + c.hasModifiableContacts + ":" + c.providesContacts + ":" + F(c.contactOffset)));
        internal string Row(string phase)
        { var s = Detector.State.SupportSurface; s.TryGetSourceDepth(out var depth); return string.Join(",", phase, F(Body.position.z), F(Body.position.y), F(Body.linearVelocity.y), F(Body.linearVelocity.z), s.Id, F(depth)); }
        internal string ModeRow(string phase)
        { var s = Detector.State.SupportSurface; s.TryGetSourceDepth(out var depth); return string.Join(",", phase, Detector.IsGrounded, s.IsProjected, s.Id, F(depth), F(Body.position.x), F(Body.position.y), F(Body.position.z), F(Body.linearVelocity.x), F(Body.linearVelocity.y), F(Body.linearVelocity.z)); }
        internal static int[] HandlerCounts() => new[] { "ContactEvent", "ContactModifyEvent", "ContactModifyEventCCD" }.Select(name =>
        {
            var field = typeof(Physics).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(field, Is.Not.Null, "Runtime event introspection must be supported before measuring lifetime.");
            var handler = field.GetValue(null) as Delegate;
            return handler?.GetInvocationList().Count(d => d.Target != null && d.Target.GetType().Namespace != null
                && d.Target.GetType().Namespace.StartsWith("DimensionTraveler", StringComparison.Ordinal)) ?? 0;
        }).ToArray();
        internal static string Matrix() => string.Concat(Enumerable.Range(0, 1024).Select(i => Physics.GetIgnoreLayerCollision(i / 32, i % 32) ? '1' : '0'));
        internal static double Elapsed(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
        internal static string F(float v) => v.ToString("R", CultureInfo.InvariantCulture);
        internal static string D(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        private static string V(Vector3 v) => F(v.x) + "/" + F(v.y) + "/" + F(v.z);
        internal static void Save(string name, IEnumerable<string> lines)
        { var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task013")); Directory.CreateDirectory(dir); File.WriteAllLines(Path.Combine(dir, name + ".csv"), lines); }
    }
}
