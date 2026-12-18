using System;
using System.Collections;
using System.Collections.Generic;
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
    public class ProjectionGroundingPhysicsTests
    {
        private readonly List<Rig> rigs = new List<Rig>();
        private Rig Create(float x = -5f, float z = 0f, float length = 12f, bool compound = false)
        {
            var rig = new Rig(x, z, length, compound);
            rigs.Add(rig);
            return rig;
        }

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

        [TestCase(false)]
        [TestCase(true)]
        public void RealProjectedLandingMovementAndVariableJumpKeepOriginalIdentity(bool shortTap)
        {
            var rig = Create();
            rig.Land();
            var landed = rig.Detector.State.SupportSurface;
            Assert.That(landed.Collider, Is.SameAs(rig.Projection(rig.A)));
            Assert.That(landed.SourceCollider, Is.SameAs(rig.A.GetComponent<Collider>()));
            Assert.That(landed.TryGetSourceDepth(out var depth), Is.True);
            Assert.That(depth, Is.EqualTo(-5f));
            Assert.That(landed.SampleCount, Is.EqualTo(13));
            var acceleration = rig.Step(Vector2.right);
            Assert.That(acceleration.z, Is.EqualTo(0.7f).Within(0.0001f));
            for (var i = 0; i < 15; i++) rig.Step(Vector2.right);
            Assert.That(rig.Body.position.z, Is.GreaterThan(0.5f));
            rig.Button(true);
            if (shortTap) rig.Button(false);
            var startY = rig.Body.position.y;
            var beforeJumpHorizontal = rig.Body.linearVelocity.z;
            var launch = rig.Step();
            Assert.That(launch.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * (shortTap ? 0.9f : 2.2f))).Within(0.001f));
            RequireAir(rig.Detector.State);
            Assert.That(beforeJumpHorizontal - launch.z, Is.EqualTo(32f * Rig.Delta).Within(0.0001f));
            var beforeAirControl = rig.Body.linearVelocity.z;
            var controlled = rig.Step(Vector2.right);
            Assert.That(controlled.z - beforeAirControl, Is.EqualTo(28f * Rig.Delta).Within(0.0001f));
            var apex = rig.Body.position.y;
            for (var i = 0; i < 180 && !rig.Detector.IsGrounded; i++)
            {
                rig.Step();
                apex = Mathf.Max(apex, rig.Body.position.y);
            }
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(apex - startY, Is.EqualTo(shortTap ? 0.9f : 2.2f).Within(0.1f));
            for (var i = 0; i < 20; i++)
            {
                rig.Step();
                Assert.That(rig.Detector.IsGrounded, Is.True, "Held/released input cannot automatically repeat a consumed jump.");
            }
            rig.Body.linearVelocity = new Vector3(0f, 0f, 2f);
            var stopped = rig.Step();
            Assert.That(stopped.z, Is.EqualTo(1.1f).Within(0.0001f));
            Assert.That(rig.Body.position.x, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void DifferentDepthsConnectAcrossPartialOverlapAndSwitchSupportOnce()
        {
            var rig = Create(-5f, -1.95f, 4.1f);
            rig.Body.position = new Vector3(0f, 3f, -1f);
            var b = rig.AddSource("B", 5f, 1.95f, 4.1f);
            rig.Refresh();
            rig.Land();
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            var changes = 0;
            var previous = "A";
            var hadBothAtSwitch = false;
            for (var i = 0; i < 250 && rig.Body.position.z < 1f; i++)
            {
                rig.Step(Vector2.right * 0.1f);
                var state = rig.Detector.State;
                Assert.That(state.IsGrounded, Is.True);
                if (state.SupportSurface.Id != previous)
                {
                    changes++;
                    hadBothAtSwitch = rig.Witness.HasSupport(rig.Projection(rig.A)) && rig.Witness.HasSupport(rig.Projection(b));
                }
                previous = state.SupportSurface.Id;
            }
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(previous, Is.EqualTo("B"));
            Assert.That(hadBothAtSwitch, Is.True, "Switch occurs while both surfaces still supply actual support.");
            Assert.That(rig.Detector.State.SupportSurface.TryGetSourceDepth(out var depth), Is.True);
            Assert.That(depth, Is.EqualTo(5f));
        }

        [Test]
        public void RetainedPartialOverlapIsReevaluatedAfterJumpLanding()
        {
            var rig = Create(-5f, -1.95f, 4.1f);
            rig.Body.position = new Vector3(0f, 3f, 0.017f);
            rig.Land(); // Establish A before B is physically available.
            var b = rig.AddSource("B", 5f, 1.95f, 4.1f);
            rig.Refresh();
            rig.Body.WakeUp();
            rig.Step(); rig.Step();
            Assert.That(rig.Witness.HasSupport(rig.Projection(rig.A)) && rig.Witness.HasSupport(rig.Projection(b)), Is.True);
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            for (var i = 0; i < 20; i++)
            {
                rig.Step();
                Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            }
            rig.Button(true);
            rig.Step();
            RequireAir(rig.Detector.State);
            rig.Land();
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("B"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CoincidentProjectionsUseOnlyObservedContactsAndReevaluateRemovedWinner(bool reverse)
        {
            var rig = Create();
            var b = rig.AddSource("B", 5f, 0f, 12f);
            rig.Refresh(reverse);
            rig.Land();
            var pa = rig.Projection(rig.A);
            var pb = rig.Projection(b);
            var observedA = rig.Witness.HasSupport(pa);
            var observedB = rig.Witness.HasSupport(pb);
            Assert.That(observedA || observedB, Is.True);
            var selected = rig.Detector.State.SupportSurface;
            Assert.That(rig.Witness.HasSupport(selected.Collider), Is.True);
            if (observedA && observedB)
                Assert.That(selected.Id, Is.EqualTo("A"), "Equal samples/depth use the existing ordinal ID tie rule.");
            var remaining = selected.Id == "A" ? b : rig.A;
            var hadRemainingContact = rig.Witness.HasSupport(rig.Projection(remaining));
            TestContext.WriteLine("Full overlap: A=" + observedA + ", B=" + observedB + ", winner=" + selected.Id);
            var evidenceFolder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Logs/Task012"));
            System.IO.Directory.CreateDirectory(evidenceFolder);
            System.IO.File.WriteAllText(System.IO.Path.Combine(evidenceFolder, "FullOverlap_" + reverse + ".txt"),
                "A=" + observedA + ", B=" + observedB + ", winner=" + selected.Id
                + ", remainingContact=" + hadRemainingContact);
            rig.Generator.RemoveProjection(selected.SourceCollider);
            if (hadRemainingContact)
                Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo(remaining.SurfaceId));
            rig.Body.WakeUp();
            rig.Step();
            rig.Land();
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo(remaining.SurfaceId));
        }

        [TestCase("projectionDisable")]
        [TestCase("projectionDestroy")]
        [TestCase("linkDestroy")]
        [TestCase("originalDisable")]
        [TestCase("originalDestroy")]
        [TestCase("originalColliderDestroy")]
        [TestCase("unmap")]
        [TestCase("clear")]
        public void InvalidOriginalOrProjectionReleasesCurrentSupportWithoutExitDependency(string action)
        {
            var rig = Create();
            rig.Land();
            var selected = rig.Detector.State.SupportSurface;
            var projectedObject = selected.Collider.gameObject;
            rig.Body.Sleep();
            if (action == "projectionDisable") selected.Collider.enabled = false;
            if (action == "projectionDestroy") Object.DestroyImmediate(selected.Collider);
            if (action == "linkDestroy") Object.DestroyImmediate(selected.Collider.GetComponent<ProjectionColliderLink>());
            if (action == "originalDisable") rig.A.GetComponent<Collider>().enabled = false;
            if (action == "originalDestroy") Object.DestroyImmediate(rig.A.gameObject);
            if (action == "originalColliderDestroy")
            {
                var originalCollider = selected.SourceCollider;
                Object.DestroyImmediate(rig.A);
                Object.DestroyImmediate(originalCollider);
                Assert.That(originalCollider == null, Is.True);
            }
            if (action == "unmap") rig.Generator.Mapping.UnbindProjection(selected.Collider);
            if (action == "clear") rig.Generator.ClearProjections();
            RequireAir(rig.Detector.State);
            Assert.That(selected.SourceIdentity, Is.Null);
            Assert.That(selected.TryGetSourceDepth(out _), Is.False);
            rig.Generator.PruneInvalidSources();
            Assert.That(projectedObject == null || !projectedObject.activeInHierarchy, Is.True);
            rig.Step();
            RequireAir(rig.Detector.State);
        }

        [Test]
        public void RegeneratedColliderRequiresFreshContactAndRestoresCorrectSource()
        {
            var rig = Create();
            rig.Land();
            var old = rig.Detector.State.SupportSurface;
            rig.Generator.ClearProjections();
            RequireAir(rig.Detector.State);
            rig.Refresh();
            Assert.That(rig.Projection(rig.A), Is.Not.SameAs(old.Collider));
            RequireAir(rig.Detector.State);
            rig.Body.WakeUp(); rig.Step(); rig.Land();
            Assert.That(rig.Detector.State.SupportSurface.Id, Is.EqualTo("A"));
            Assert.That(rig.Detector.State.SupportSurface.SourceIdentity, Is.SameAs(rig.A));
        }

        [Test]
        public void PhysicalContactInWrongGeometryModeCannotSupplyGroundAndProbeAloneCannotEither()
        {
            var rig = Create();
            rig.Land();
            rig.Detector.ConfigureGeometry(GroundGeometryMode.Original);
            rig.Body.WakeUp();
            for (var i = 0; i < 5; i++) rig.Step();
            Assert.That(rig.Witness.HasSupport(rig.Projection(rig.A)), Is.True);
            RequireAir(rig.Detector.State);
            rig.Detector.ConfigureGeometry(GroundGeometryMode.Projected, rig.Generator);
            rig.Body.WakeUp(); rig.Step(); rig.Land();
            rig.Body.position = new Vector3(0f, 1.04f, 0f);
            rig.Body.useGravity = false;
            rig.Body.linearVelocity = Vector3.zero;
            Physics.SyncTransforms();
            rig.Detector.PreparePhysicsStep();
            Assert.That(rig.Detector.State.Probe.HasCandidate, Is.True);
            RequireAir(rig.Detector.State);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NearCoincidentOriginalAndProjectedTerrainAreIsolatedWithCompoundPlayerAndRestored(bool projected)
        {
            var rig = Create(0.2f, compound: true);
            var collider = rig.Body.GetComponent<Collider>();
            rig.Setup.RestoreSetup();
            collider.includeLayers = 1 << 5;
            collider.excludeLayers = 1 << 2;
            collider.layerOverridePriority = 7;
            var matrix = CollisionMatrix();
            rig.Setup.Configure(rig.Detector, rig.Generator, projected);
            Assert.That(rig.Setup.ApplySetup(), Is.True);
            rig.Motor.MovementMode = projected ? PlayerMovementMode.TwoD : PlayerMovementMode.ThreeD;
            // Even active projections cannot affect an original-mode player's filter.
            rig.Generator.SetProjectionCollisionsEnabled(true);
            rig.Land();
            var projection = rig.Projection(rig.A);
            var original = rig.A.GetComponent<Collider>();
            Assert.That(rig.Detector.State.SupportSurface.Collider, Is.SameAs(projected ? projection : original));
            Assert.That(rig.Witness.HasCollision(projected ? original : projection), Is.False);
            foreach (var own in rig.Body.GetComponentsInChildren<Collider>(true))
                Assert.That(own.layerOverridePriority, Is.EqualTo(WorldProjectionGenerator.CollisionOverridePriority));
            rig.Setup.enabled = false;
            Assert.That(collider.includeLayers.value, Is.EqualTo(1 << 5));
            Assert.That(collider.excludeLayers.value, Is.EqualTo(1 << 2));
            Assert.That(collider.layerOverridePriority, Is.EqualTo(7));
            Assert.That(CollisionMatrix(), Is.EqualTo(matrix));
        }

        [Test]
        public void ProjectedWalkOffGrantsOnlyOneCoyoteJumpAndNoHistoricalSupport()
        {
            var rig = Create(-5f, -2f, 4f);
            rig.Body.position = new Vector3(0f, 3f, -0.3f);
            rig.Land();
            for (var i = 0; i < 180 && rig.Detector.IsGrounded; i++) rig.Step(Vector2.right * 0.4f);
            RequireAir(rig.Detector.State);
            rig.Button(true);
            var launched = rig.Step();
            Assert.That(launched.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 2.2f)).Within(0.001f));
            rig.Button(false); rig.Step();
            rig.Button(true);
            var second = rig.Step();
            Assert.That(second.y, Is.LessThan(5f));
            RequireAir(rig.Detector.State);
        }

        [Test]
        public void ExpiredCoyoteThenActualLowerLandingDeliversBufferedTapOnce()
        {
            var rig = Create(-5f, -2f, 4f);
            rig.Body.position = new Vector3(0f, 3f, -0.3f);
            var b = rig.AddSource("B", 5f, 4f, 8f, -2f);
            rig.Refresh();
            rig.Land();
            for (var i = 0; i < 180 && rig.Detector.IsGrounded; i++) rig.Step(Vector2.right * 0.4f);
            RequireAir(rig.Detector.State);
            for (var i = 0; i < 7; i++) rig.Step();
            rig.Button(true);
            Assert.That(rig.Step().y, Is.LessThan(0f), "Expired coyote cannot launch.");
            rig.Button(false);
            for (var i = 0; i < 100 && rig.Body.position.y > -0.75f; i++) rig.Step();
            RequireAir(rig.Detector.State);
            rig.Button(true); rig.Button(false);
            var launched = false;
            var landedOnB = false;
            for (var i = 0; i < 12 && !launched; i++)
            {
                var applied = rig.Step();
                landedOnB |= rig.Detector.State.SupportSurface.Id == "B";
                if (applied.y > 0.1f)
                {
                    launched = true;
                    Assert.That(landedOnB, Is.True);
                    Assert.That(applied.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 0.9f)).Within(0.001f));
                    RequireAir(rig.Detector.State);
                }
            }
            Assert.That(launched, Is.True);
            rig.Land();
            Assert.That(rig.Detector.State.SupportSurface.SourceIdentity, Is.SameAs(b));
            for (var i = 0; i < 20; i++)
            {
                rig.Step();
                Assert.That(rig.Detector.IsGrounded, Is.True);
            }
        }

        private static string CollisionMatrix()
        {
            var bits = new System.Text.StringBuilder();
            for (var a = 0; a < 32; a++) for (var b = 0; b < 32; b++)
                bits.Append(Physics.GetIgnoreLayerCollision(a, b) ? '1' : '0');
            return bits.ToString();
        }

        private static void RequireAir(GroundState state)
        {
            Assert.That(state.IsGrounded, Is.False);
            Assert.That(state.SupportSurface.IsValid, Is.False);
            Assert.That(state.SupportSurface.Collider, Is.Null);
            Assert.That(state.SupportSurface.SourceCollider, Is.Null);
            Assert.That(state.SupportSurface.SourceIdentity, Is.Null);
        }

        private sealed class Rig
        {
            public const float Delta = 0.02f;
            public readonly Scene Scene;
            public readonly PhysicsScene PhysicsScene;
            public readonly Rigidbody Body;
            public readonly PlayerMotor Motor;
            public readonly GroundDetector Detector;
            public readonly WorldProjectionGenerator Generator;
            public readonly ProjectionPlayground Setup;
            public readonly GroundSupportContactWitness Witness;
            public readonly SupportSurfaceIdentity A;
            private readonly List<SupportSurfaceIdentity> sources = new List<SupportSurfaceIdentity>();
            private bool held;
            private double now;

            public Rig(float x, float z, float length, bool compound)
            {
                Scene = SceneManager.CreateScene("Projection grounding " + Guid.NewGuid(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                PhysicsScene = Scene.GetPhysicsScene();
                A = AddSource("A", x, z, length);
                Generator = New("Projection owner").AddComponent<WorldProjectionGenerator>();
                var player = New("Player");
                player.transform.position = new Vector3(0f, 3f, z);
                player.AddComponent<CapsuleCollider>().height = 2f;
                Body = player.AddComponent<Rigidbody>();
                Body.constraints = RigidbodyConstraints.FreezeRotation;
                if (compound)
                {
                    var child = New("Compound child");
                    child.transform.SetParent(player.transform, false);
                    child.transform.localPosition = new Vector3(0f, -0.5f, 0.1f);
                    child.AddComponent<SphereCollider>().radius = 0.2f;
                }
                Motor = player.AddComponent<PlayerMotor>();
                Motor.enabled = false;
                Motor.MovementMode = PlayerMovementMode.TwoD;
                Motor.MovementCamera = New("Camera reference").transform;
                Detector = player.GetComponent<GroundDetector>();
                Witness = player.AddComponent<GroundSupportContactWitness>();
                Setup = New("Development setup").AddComponent<ProjectionPlayground>();
                Generator.SetSources(sources);
                Setup.Configure(Detector, Generator, true);
                Assert.That(Setup.ApplySetup(), Is.True);
                now = Time.timeAsDouble;
                Physics.SyncTransforms();
            }

            public GameObject New(string name)
            {
                var go = new GameObject(name);
                SceneManager.MoveGameObjectToScene(go, Scene);
                return go;
            }

            public SupportSurfaceIdentity AddSource(string id, float x, float z, float length, float top = 0f)
            {
                var go = New("Original " + id);
                go.transform.position = new Vector3(x, top - 0.5f, z);
                go.AddComponent<BoxCollider>().size = new Vector3(2f, 1f, length);
                var identity = go.AddComponent<SupportSurfaceIdentity>();
                typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(identity, id);
                typeof(SupportSurfaceIdentity).GetField("hasProjectionDepth", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(identity, true);
                sources.Add(identity);
                return identity;
            }

            public void Refresh(bool reverse = false)
            {
                Generator.SetSources(reverse ? sources.AsEnumerable().Reverse() : sources);
                Assert.That(Generator.RefreshProjections(), Is.True, Generator.LastReport);
                Generator.SetProjectionCollisionsEnabled(true);
                Physics.SyncTransforms();
            }

            public BoxCollider Projection(SupportSurfaceIdentity identity)
            {
                Assert.That(Generator.TryGetProjection(identity.GetComponent<Collider>(), out var projected), Is.True);
                return projected;
            }

            public Vector3 Step(Vector2 input = default)
            {
                Generator.PruneInvalidSources();
                now += Delta;
                Motor.Simulate(input, Delta, now);
                var applied = Body.linearVelocity;
                PhysicsScene.Simulate(Delta);
                var state = Detector.State;
                if (state.IsGrounded)
                {
                    Assert.That(state.SupportSurface.IsProjected,
                        Is.EqualTo(Detector.GeometryMode == GroundGeometryMode.Projected));
                    if (state.SupportSurface.IsProjected)
                        Assert.That(state.SupportSurface.HasValidSourceMapping, Is.True);
                    Assert.That(Witness.HasSupport(state.GroundCollider), Is.True);
                }
                else RequireAir(state);
                Assert.That(Body.position.x, Is.EqualTo(0f).Within(0.001f));
                return applied;
            }

            public void Button(bool value)
            {
                Motor.SubmitJumpInput(new DimensionTraveler.Input.JumpInput(value, value && !held, !value && held, now));
                held = value;
            }

            public void Land()
            {
                for (var i = 0; i < 180 && !Detector.IsGrounded; i++) Step();
                Assert.That(Detector.IsGrounded, Is.True, "Actual projected collision must establish ground.");
                Step(); Step();
            }
        }
    }
}
