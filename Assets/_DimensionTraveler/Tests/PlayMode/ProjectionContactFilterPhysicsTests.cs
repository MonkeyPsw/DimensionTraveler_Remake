using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using DimensionTraveler.World;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class ProjectionContactFilterPhysicsTests
    {
        private readonly List<Rig> rigs = new List<Rig>();
        private Rig Create(float z = -3.2f, bool correction = true, bool compound = false)
        { var rig = new Rig(z, correction, compound); rigs.Add(rig); return rig; }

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
        }

        [TestCase(-2f, 1, false)] [TestCase(-1f, -1, false)]
        [TestCase(1f, 1, false)] [TestCase(2f, -1, false)]
        [TestCase(-2f, 1, true)] [TestCase(-1f, -1, true)]
        [TestCase(1f, 1, true)] [TestCase(2f, -1, true)]
        public void FullSpeedCrossingAndOldContactExitHaveNoLiftSlowdownOrGroundLoss(float edge, int direction, bool continuousDetection)
        {
            var rig = Create(edge - direction * 1.2f);
            if (continuousDetection) rig.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rig.Settle();
            var flatSpeed = -1f;
            var rows = new List<string> { "z,y,vy,vz,grounded,id,depth" };
            var ids = new HashSet<string>();
            var falseNotifications = 0;
            void Observe(bool grounded) { if (!grounded) falseNotifications++; }
            rig.Detector.GroundedChanged += Observe;
            try
            {
                for (var i = 0; i < 100 && direction * (rig.Body.position.z - edge) < 1.7f; i++)
                {
                    var beforeZ = rig.Body.position.z;
                    var applied = rig.Step(direction);
                    var state = rig.Detector.State;
                    Assert.That(state.IsGrounded, Is.True);
                    Assert.That(state.SupportSurface.IsProjected && state.SupportSurface.HasValidSourceMapping, Is.True);
                    Assert.That(state.SupportSurface.Collider, Is.Not.SameAs(state.SupportSurface.SourceCollider));
                    Assert.That(rig.Witness.HasSupport(state.GroundCollider), Is.True);
                    Assert.That(rig.Body.linearVelocity.y, Is.EqualTo(0f).Within(.0001f));
                    Assert.That(rig.Body.position.y, Is.EqualTo(1f).Within(.0001f));
                    Assert.That(rig.Body.position.x, Is.EqualTo(0f).Within(.0001f));
                    if (Mathf.Abs(applied.z) >= 5.999f)
                    {
                        if (flatSpeed < 0f && direction * (beforeZ - edge) < -.3f)
                            flatSpeed = Mathf.Abs(rig.Body.linearVelocity.z);
                        Assert.That(flatSpeed, Is.GreaterThan(0f), "Measure the ordinary flat-floor friction before the seam.");
                        Assert.That(Mathf.Abs(rig.Body.linearVelocity.z), Is.EqualTo(flatSpeed).Within(.0001f));
                    }
                    var support = state.SupportSurface;
                    Assert.That(support.TryGetSourceDepth(out var depth), Is.True);
                    Assert.That(depth, Is.EqualTo(support.SourceCollider.bounds.center.x));
                    ids.Add(support.Id);
                    rows.Add(string.Join(",", F(rig.Body.position.z), F(rig.Body.position.y), F(rig.Body.linearVelocity.y),
                        F(rig.Body.linearVelocity.z), state.IsGrounded, support.Id, F(depth)));
                }
            }
            finally { rig.Detector.GroundedChanged -= Observe; }
            Save("Crossing_" + F(edge) + "_" + direction + "_" + continuousDetection, rows);
            Assert.That(direction * (rig.Body.position.z - edge), Is.GreaterThanOrEqualTo(1.7f));
            Assert.That(falseNotifications, Is.Zero, "Exit-before-Stay cannot create a false event within the completed contact batch.");
            Assert.That(ids.Count, Is.EqualTo(2), "Original surfaces remain separately selectable.");
        }

        [TestCase(-2f, 1)] [TestCase(-1f, -1)] [TestCase(1f, 1)] [TestCase(2f, -1)]
        public void StopAfterEnteringBoundaryRetainsActualGround(float edge, int direction)
        {
            var rig = Create(edge - direction * 1.2f); rig.Settle();
            for (var i = 0; i < 100 && direction * (rig.Body.position.z - edge) < 0f; i++)
            { rig.Step(direction); Assert.That(rig.Detector.IsGrounded, Is.True); }
            for (var i = 0; i < 30; i++)
            { rig.Step(); Assert.That(rig.Detector.IsGrounded, Is.True); Assert.That(rig.Body.position.y, Is.EqualTo(1f).Within(.0001f)); }
            Assert.That(Mathf.Abs(rig.Body.linearVelocity.z), Is.LessThan(.0001f));
        }

        [TestCase(-2f, false)] [TestCase(-1f, true)] [TestCase(1f, true)] [TestCase(2f, false)]
        public void BoundaryJumpAndLandingKeepVariableHeightAndOriginalMapping(float edge, bool shortTap)
        {
            var rig = Create(edge); rig.Settle();
            rig.Motor.SubmitJumpInput(new DimensionTraveler.Input.JumpInput(true, true, false, rig.Now));
            if (shortTap) rig.Motor.SubmitJumpInput(new DimensionTraveler.Input.JumpInput(false, false, true, rig.Now));
            var applied = rig.Step();
            Assert.That(applied.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * (shortTap ? .9f : 2.2f))).Within(.0001f));
            Assert.That(rig.Detector.IsGrounded, Is.False);
            Assert.That(rig.Detector.State.SupportSurface.IsValid, Is.False);
            var apex = rig.Body.position.y;
            for (var i = 0; i < 180 && !rig.Detector.IsGrounded; i++)
            { rig.Step(); apex = Mathf.Max(apex, rig.Body.position.y); }
            Assert.That(apex - 1f, Is.EqualTo(shortTap ? .9f : 2.2f).Within(.1f));
            Assert.That(rig.Detector.State.SupportSurface.HasValidSourceMapping, Is.True);
        }

        [TestCase(.25f)] [TestCase(2f)]
        public void RealStepAndWallMatchUncorrectedPhysics(float top)
        {
            var corrected = Create(); var original = Create(correction: false);
            foreach (var rig in new[] { corrected, original })
            { rig.Sources[1].transform.position += Vector3.up * top; rig.Refresh(); rig.Settle(); }
            for (var i = 0; i < 80; i++)
            {
                corrected.Step(1); original.Step(1);
                Assert.That(Vector3.Distance(corrected.Body.position, original.Body.position), Is.LessThan(.0001f));
                Assert.That(Vector3.Distance(corrected.Body.linearVelocity, original.Body.linearVelocity), Is.LessThan(.0001f));
            }
            Assert.That(corrected.Body.position.z, Is.LessThan(-2f));
        }

        [TestCase(false)] [TestCase(true)]
        public void RealGapAndOuterEdgeStillLoseGroundAndFall(bool gap)
        {
            var rig = Create(gap ? -3.2f : 3.5f);
            if (gap)
            {
                rig.Sources[1].transform.position = new Vector3(5f, -.5f, 4f);
                rig.Sources[2].gameObject.SetActive(false); rig.Refresh();
            }
            rig.Settle();
            for (var i = 0; i < 100 && rig.Body.position.y >= .5f; i++) rig.Step(1);
            Assert.That(rig.Body.position.y, Is.LessThan(.5f));
            Assert.That(rig.Body.linearVelocity.y, Is.LessThan(0f));
            Assert.That(rig.Detector.IsGrounded, Is.False);
            Assert.That(rig.Detector.State.SupportSurface.IsValid, Is.False);
        }

        [TestCase("sourceDisable")] [TestCase("sourceDestroy")] [TestCase("projectionDisable")]
        [TestCase("projectionDestroy")] [TestCase("linkDestroy")] [TestCase("unmap")]
        public void RemovedNeighborCannotRemainInContactSnapshot(string action)
        {
            var rig = Create(); rig.Settle(); var projected = rig.Projected(1);
            // Isolate A/B lifetime; the distant C wall can otherwise catch a falling capsule.
            rig.Sources[2].gameObject.SetActive(false);
            if (action == "sourceDisable") rig.Sources[1].gameObject.SetActive(false);
            if (action == "sourceDestroy") Object.DestroyImmediate(rig.Sources[1].gameObject);
            if (action == "projectionDisable") projected.enabled = false;
            if (action == "projectionDestroy") Object.DestroyImmediate(projected);
            if (action == "linkDestroy") Object.DestroyImmediate(projected.GetComponent<ProjectionColliderLink>());
            if (action == "unmap") rig.Generator.Mapping.UnbindProjection(projected);
            rig.Generator.PruneInvalidSources();
            Assert.That(projected == null || !projected.gameObject.activeInHierarchy, Is.True);
            for (var i = 0; i < 80 && rig.Body.position.y >= .5f; i++) rig.Step(1);
            Assert.That(rig.Body.position.y, Is.LessThan(.5f));
            Assert.That(rig.Detector.IsGrounded, Is.False);
        }

        [TestCase(false)] [TestCase(true)]
        public void ClearOrDisableAndRegenerateRebuildsOwnedContactFlags(bool disableOwner)
        {
            var rig = Create(); rig.Settle(); var old = rig.Projected(0);
            Assert.That(old.hasModifiableContacts, Is.True);
            if (disableOwner) { rig.Generator.enabled = false; rig.Generator.enabled = true; }
            else rig.Generator.ClearProjections();
            Assert.That(old == null || !old.gameObject.activeInHierarchy, Is.True);
            rig.Refresh(); rig.Body.WakeUp(); rig.Settle();
            Assert.That(rig.Projected(0).hasModifiableContacts, Is.True);
            for (var i = 0; i < 100 && rig.Body.position.z < -.8f; i++)
            { rig.Step(1); Assert.That(rig.Detector.IsGrounded, Is.True); Assert.That(rig.Body.position.y, Is.EqualTo(1f).Within(.0001f)); }
        }

        [Test]
        public void CompoundPlayerAndRegistrationLifetimeRestorePreviousFlags()
        {
            var rig = Create(compound: true); rig.Settle();
            var method = typeof(WorldProjectionGenerator).GetMethod("RegisterProjectionPlayer", BindingFlags.NonPublic | BindingFlags.Instance);
            var extra = (IDisposable)method.Invoke(rig.Generator, new object[] { rig.Body });
            extra.Dispose(); extra.Dispose();
            Assert.That(rig.Projected(0).hasModifiableContacts, Is.True);
            for (var i = 0; i < 100 && rig.Body.position.z < -.8f; i++)
            { rig.Step(1); Assert.That(rig.Detector.IsGrounded, Is.True); }
            var box = rig.Projected(0);
            rig.Setup.RestoreSetup();
            Assert.That(box.hasModifiableContacts, Is.False);
            box.hasModifiableContacts = true;
            rig.Setup.ApplySetup(); rig.Setup.RestoreSetup();
            Assert.That(box.hasModifiableContacts, Is.True, "Restore the preexisting flag, including another subscriber's flag.");
        }

        [Test]
        public void ForeignGeneratorContactIsNeverCorrectedByRegisteredOwner()
        {
            var rig = Create();
            rig.Generator.SetSources(new[] { rig.Sources[0] }); rig.Refresh();
            var other = rig.New("Foreign owner").AddComponent<WorldProjectionGenerator>();
            other.SetSources(new[] { rig.Sources[1] }); other.RefreshProjections(); other.SetProjectionCollisionsEnabled(true);
            rig.Settle(); var maxVy = 0f;
            for (var i = 0; i < 40; i++) { rig.Step(1); maxVy = Mathf.Max(maxVy, rig.Body.linearVelocity.y); }
            Assert.That(maxVy, Is.GreaterThan(.1f), "Unowned geometry is deliberately left unchanged, not smoothed by layer.");
        }

        [Test]
        public void UnregisteredBodyReceivesUnmodifiedContacts()
        {
            var rig = Create(); rig.Settle();
            var player = rig.New("Unregistered player"); player.transform.position = new Vector3(0f, 2.5f, -3.2f);
            var capsule = player.AddComponent<CapsuleCollider>(); capsule.height = 2f;
            capsule.includeLayers = 1 << 8; capsule.excludeLayers = ~(1 << 8); capsule.layerOverridePriority = 64;
            var body = player.AddComponent<Rigidbody>(); body.constraints = RigidbodyConstraints.FreezeRotation;
            var motor = player.AddComponent<PlayerMotor>(); motor.enabled = false; motor.MovementMode = PlayerMovementMode.TwoD;
            player.GetComponent<GroundDetector>().ConfigureGeometry(GroundGeometryMode.Projected, rig.Generator);
            var now = Time.timeAsDouble; var maxVy = 0f;
            for (var i = 0; i < 140; i++)
            {
                rig.Generator.PruneInvalidSources(); motor.Simulate(i < 60 ? Vector2.zero : Vector2.right, .02f, now += .02d);
                rig.Scene.GetPhysicsScene().Simulate(.02f);
                if (i >= 60) maxVy = Mathf.Max(maxVy, body.linearVelocity.y);
            }
            Assert.That(maxVy, Is.GreaterThan(.1f));
        }

        [Test]
        public void ActualCcdSweepRetainsSolidTopAndCallbackLifetime()
        {
            var rig = Create(-2f);
            rig.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var calls = 0; var id = rig.Body.GetEntityId();
            void Observe(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs)
            { foreach (var p in pairs) if (p.bodyEntityId == id || p.otherBodyEntityId == id) Interlocked.Increment(ref calls); }
            Physics.ContactModifyEventCCD += Observe;
            try
            {
                rig.Body.linearVelocity = Vector3.down * 100f;
                for (var i = 0; i < 10; i++) rig.Step();
                Assert.That(calls, Is.GreaterThan(0), "Exercise an actual CCD callback, not only a CCD setting.");
                Assert.That(rig.Body.position.y, Is.GreaterThan(.95f));
                Assert.That(rig.Detector.IsGrounded, Is.True);
            }
            finally { Physics.ContactModifyEventCCD -= Observe; }
        }

        [Test]
        public void TouchingCoplanarBoxesRemainContinuousWithoutOverlap()
        {
            var rig = Create(-2.2f);
            rig.Sources[1].transform.position += Vector3.forward;
            rig.Refresh(); rig.Settle();
            for (var i = 0; i < 80 && rig.Body.position.z < .2f; i++)
            {
                rig.Step(1);
                Assert.That(rig.Detector.IsGrounded, Is.True);
                Assert.That(rig.Body.position.y, Is.EqualTo(1f).Within(.0001f));
                Assert.That(rig.Body.linearVelocity.y, Is.EqualTo(0f).Within(.0001f));
            }
            Assert.That(rig.Detector.State.SupportSurface.SourceIdentity, Is.SameAs(rig.Sources[1]));
        }

        [Test]
        public void OriginalModeRestoresFlagsAndProjectionModeCanBeReapplied()
        {
            var rig = Create(); rig.Settle();
            var matrix = string.Concat(Enumerable.Range(0, 1024).Select(i => Physics.GetIgnoreLayerCollision(i / 32, i % 32) ? '1' : '0'));
            rig.Setup.Configure(rig.Detector, rig.Generator, false); rig.Setup.ApplySetup();
            rig.Generator.SetProjectionCollisionsEnabled(true);
            Assert.That(rig.Projected(0).hasModifiableContacts, Is.False);
            rig.Motor.MovementMode = PlayerMovementMode.ThreeD;
            rig.Body.position = new Vector3(-5f, 2.5f, -3f); rig.Body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms(); rig.Settle();
            Assert.That(rig.Detector.State.SupportSurface.Collider, Is.SameAs(rig.Sources[0].GetComponent<Collider>()));
            Assert.That(rig.Detector.State.SupportSurface.IsProjected, Is.False);
            rig.Setup.Configure(rig.Detector, rig.Generator, true); rig.Setup.ApplySetup();
            rig.Body.position = new Vector3(0f, 2.5f, -3.2f); rig.Body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            // Establish the authored physical pose before freezing X; this is not depth alignment.
            rig.Step();
            rig.Motor.MovementMode = PlayerMovementMode.TwoD;
            rig.Settle();
            Assert.That(rig.Projected(0).hasModifiableContacts, Is.True);
            Assert.That(rig.Detector.State.SupportSurface.IsProjected, Is.True);
            var after = string.Concat(Enumerable.Range(0, 1024).Select(i => Physics.GetIgnoreLayerCollision(i / 32, i % 32) ? '1' : '0'));
            Assert.That(after, Is.EqualTo(matrix));
        }

        [Test]
        public void DestroyedRegisteredPlayerReleasesOwnedContactFlags()
        {
            var rig = Create(); rig.Settle(); var box = rig.Projected(0);
            Object.DestroyImmediate(rig.Body.gameObject);
            rig.Generator.PruneInvalidSources();
            Assert.That(box.hasModifiableContacts, Is.False);
        }

        private static string F(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static void Save(string name, IEnumerable<string> rows)
        {
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task012B"));
            Directory.CreateDirectory(folder); File.WriteAllLines(Path.Combine(folder, name + ".csv"), rows);
        }

        private sealed class Rig
        {
            internal readonly Scene Scene;
            internal readonly List<SupportSurfaceIdentity> Sources = new List<SupportSurfaceIdentity>();
            internal readonly WorldProjectionGenerator Generator;
            internal readonly ProjectionPlayground Setup;
            internal readonly Rigidbody Body;
            internal readonly PlayerMotor Motor;
            internal readonly GroundDetector Detector;
            internal readonly GroundSupportContactWitness Witness;
            internal double Now;
            internal Rig(float z, bool correction, bool compound)
            {
                Scene = SceneManager.CreateScene("Contact filter " + Guid.NewGuid(), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                for (var i = 0; i < 3; i++)
                {
                    var source = New("Original " + i); source.transform.position = new Vector3(new[] { -5f, 5f, -10f }[i], -.5f, -3f + 3f * i);
                    source.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, 4f);
                    var identity = source.AddComponent<SupportSurfaceIdentity>();
                    typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(identity, "filter." + i);
                    typeof(SupportSurfaceIdentity).GetField("hasProjectionDepth", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(identity, true);
                    Sources.Add(identity);
                }
                Generator = New("Owner").AddComponent<WorldProjectionGenerator>(); Generator.SetSources(Sources);
                var player = New("Player"); player.transform.position = new Vector3(0f, 2.5f, z);
                var capsule = player.AddComponent<CapsuleCollider>(); capsule.height = 2f; capsule.radius = .5f;
                Body = player.AddComponent<Rigidbody>(); Body.constraints = RigidbodyConstraints.FreezeRotation;
                if (compound)
                { var child = New("Child"); child.transform.SetParent(player.transform, false); child.transform.localPosition = new Vector3(0f, -.8f, .1f); child.AddComponent<SphereCollider>().radius = .2f; }
                Motor = player.AddComponent<PlayerMotor>(); Motor.enabled = false; Motor.MovementMode = PlayerMovementMode.TwoD;
                Detector = player.GetComponent<GroundDetector>(); Witness = player.AddComponent<GroundSupportContactWitness>();
                Setup = New("Setup").AddComponent<ProjectionPlayground>(); Setup.CorrectInternalContacts = correction;
                Setup.Configure(Detector, Generator, true); Assert.That(Setup.ApplySetup(), Is.True);
                Now = Time.timeAsDouble; Physics.SyncTransforms();
            }
            internal GameObject New(string name) { var go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, Scene); return go; }
            internal BoxCollider Projected(int i) { Assert.That(Generator.TryGetProjection(Sources[i].GetComponent<Collider>(), out var box), Is.True); return box; }
            internal void Refresh() { Generator.RefreshProjections(); Generator.SetProjectionCollisionsEnabled(true); Physics.SyncTransforms(); }
            internal Vector3 Step(int input = 0)
            {
                Generator.PruneInvalidSources(); Motor.Simulate(Vector2.right * input, .02f, Now += .02d);
                var applied = Body.linearVelocity; Scene.GetPhysicsScene().Simulate(.02f); return applied;
            }
            internal void Settle()
            {
                for (var i = 0; i < 180 && !Detector.IsGrounded; i++) Step();
                if (!Detector.IsGrounded)
                    Save("SettleFailure", new[] { "position=" + Body.position + ", velocity=" + Body.linearVelocity
                        + ", mode=" + Detector.GeometryMode + ", motor=" + Motor.MovementMode
                        + ", projections=" + Generator.CollisionsEnabled + ", sleeping=" + Body.IsSleeping()
                        + ", constraints=" + Body.constraints + ", filter=" + Body.GetComponent<Collider>().excludeLayers.value });
                Assert.That(Detector.IsGrounded, Is.True);
                for (var i = 0; i < 20; i++) Step();
            }
        }
    }
}
