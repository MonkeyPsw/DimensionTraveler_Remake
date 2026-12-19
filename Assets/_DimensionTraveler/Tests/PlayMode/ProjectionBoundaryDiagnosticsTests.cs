using System;
using System.Collections;
using System.Collections.Generic;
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
    // Characterization of the reported defect, not a claim that seam lift is desired behavior.
    // These tests retain the present failure mechanism until a separately authorized fix replaces it.
    public class ProjectionBoundaryDiagnosticsTests
    {
        public enum Layout { ProjectedBoxes, OriginalBoxes, ContinuousProjectedControl }
        private readonly List<Rig> rigs = new List<Rig>();

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (var rig in rigs)
            {
                rig.Setup.RestoreSetup();
                rig.Generator.ClearProjections();
                yield return SceneManager.UnloadSceneAsync(rig.Scene);
            }
            rigs.Clear();
        }

        [TestCase(Layout.ProjectedBoxes, -2f, 1, "A_to_B")]
        [TestCase(Layout.ProjectedBoxes, -1f, -1, "B_to_A")]
        [TestCase(Layout.ProjectedBoxes, 1f, 1, "B_to_C")]
        [TestCase(Layout.ProjectedBoxes, 2f, -1, "C_to_B")]
        [TestCase(Layout.OriginalBoxes, -2f, 1, "A_to_B")]
        [TestCase(Layout.OriginalBoxes, -1f, -1, "B_to_A")]
        [TestCase(Layout.OriginalBoxes, 1f, 1, "B_to_C")]
        [TestCase(Layout.OriginalBoxes, 2f, -1, "C_to_B")]
        [TestCase(Layout.ContinuousProjectedControl, -2f, 1, "A_to_B")]
        [TestCase(Layout.ContinuousProjectedControl, -1f, -1, "B_to_A")]
        [TestCase(Layout.ContinuousProjectedControl, 1f, 1, "B_to_C")]
        [TestCase(Layout.ContinuousProjectedControl, 2f, -1, "C_to_B")]
        [Category("ProjectionBoundaryDiagnostic")]
        public void CoplanarBoundaryCharacterization(Layout layout, float edgeZ, int direction, string crossing)
        {
            var rig = new Rig(layout, edgeZ - direction * 1.2f);
            rigs.Add(rig);
            for (var i = 0; i < 180 && !rig.Detector.IsGrounded; i++) rig.Step(0);
            Assert.That(rig.Detector.IsGrounded, Is.True, "Must establish real landing before the crossing.");
            for (var i = 0; i < 20; i++) rig.Step(0);
            Assert.That(rig.Body.position.y, Is.EqualTo(1f).Within(.001f));
            var samples = new List<BoundaryFrame>();
            var startFilters = rig.FilterSignature();
            for (var i = 0; i < 100 && direction * (rig.Body.position.z - edgeZ) < 1.2f; i++)
                samples.Add(rig.Step(direction));
            Assert.That(direction * (rig.Body.position.z - edgeZ), Is.GreaterThanOrEqualTo(1.2f));
            Assert.That(rig.FilterSignature(), Is.EqualTo(startFilters), "No collision policy changes during crossing.");
            Assert.That(samples.All(s => Mathf.Abs(s.Position.x) < .0001f), Is.True);
            Assert.That(samples.All(s => Mathf.Abs(s.BeforeVelocity.y - s.MotorVelocity.y) < .00001f), Is.True,
                "No jump input is sent, and the motor does not create the upward speed.");

            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/Task012BoundaryDiagnostic"));
            Directory.CreateDirectory(path);
            File.WriteAllLines(Path.Combine(path, layout + "_" + crossing + ".csv"),
                new[] { BoundaryFrame.Header }.Concat(samples.Select(s => s.Csv())));
            var lift = samples.FirstOrDefault(s => s.Velocity.y > .1f);
            if (layout == Layout.ContinuousProjectedControl)
            {
                Assert.That(lift, Is.Null, "One uninterrupted top face has no incoming internal box edge.");
                Assert.That(samples.All(s => s.State.IsGrounded), Is.True);
                Assert.That(samples.Max(s => s.Position.y), Is.EqualTo(1f).Within(.001f));
            }
            else
            {
                Assert.That(lift, Is.Not.Null, "Reproduce the existing unsolicited physical lift at the incoming edge.");
                Assert.That(lift.MotorState.IsGrounded, Is.True, "Ground is present immediately before simulation.");
                Assert.That(lift.MotorVelocity.y, Is.LessThanOrEqualTo(.1f));
                Assert.That(lift.State.IsGrounded, Is.False);
                Assert.That(lift.State.SupportSurface.IsValid, Is.False);
                Assert.That(lift.State.SupportSurface.Collider, Is.Null);
                Assert.That(lift.State.SupportSurface.SourceCollider, Is.Null);
                Assert.That(direction * lift.Velocity.z, Is.LessThan(direction * lift.MotorVelocity.z - .1f),
                    "The same solver step both slows horizontal motion and adds upward speed.");
                Assert.That(lift.Contacts.Any(c => c.Normal.y >= .65f && direction * c.Normal.z < -.01f
                    && Mathf.Abs(c.Point.z - edgeZ) < .02f && c.Impulse.y > .1f), Is.True,
                    "An actual incoming top-corner contact supplies the oblique impulse.");
                Assert.That(samples.Max(s => s.Position.y), Is.GreaterThan(1.002f));
                Assert.That(samples.Last().State.IsGrounded, Is.True, "Actual grounding returns after the short lift.");
            }
        }

        private sealed class Rig
        {
            private const float Delta = .02f;
            public readonly Scene Scene;
            public readonly Rigidbody Body;
            public readonly GroundDetector Detector;
            public readonly PlayerMotor Motor;
            public readonly WorldProjectionGenerator Generator;
            public readonly ProjectionPlayground Setup;
            private readonly ProjectionBoundaryContactWitness witness;
            private double now;

            public Rig(Layout layout, float startZ)
            {
                Scene = SceneManager.CreateScene("Boundary diagnostic " + Guid.NewGuid(),
                    new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                var sources = new List<SupportSurfaceIdentity>();
                var continuous = layout == Layout.ContinuousProjectedControl;
                var projected = layout != Layout.OriginalBoxes;
                for (var i = 0; i < (continuous ? 1 : 3); i++)
                {
                    var original = New("Original " + (char)('A' + i));
                    original.transform.position = new Vector3(projected ? new[] { -5f, 5f, -10f }[i] : 0f,
                        -.5f, continuous ? 0f : -3f + 3f * i);
                    // The original-mode control has the exact physical shape of a projection.
                    original.AddComponent<BoxCollider>().size = new Vector3(projected ? 2f : 1f, 1f, continuous ? 10f : 4f);
                    var identity = original.AddComponent<SupportSurfaceIdentity>();
                    typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.NonPublic | BindingFlags.Instance)
                        .SetValue(identity, "boundary.diagnostic." + i);
                    typeof(SupportSurfaceIdentity).GetField("hasProjectionDepth", BindingFlags.NonPublic | BindingFlags.Instance)
                        .SetValue(identity, true);
                    sources.Add(identity);
                }
                Generator = New("Generator").AddComponent<WorldProjectionGenerator>();
                Generator.SetSources(sources);
                var player = New("Player");
                player.transform.position = new Vector3(0f, 2.5f, startZ);
                var capsule = player.AddComponent<CapsuleCollider>();
                capsule.height = 2f;
                capsule.radius = .5f;
                Body = player.AddComponent<Rigidbody>();
                Body.constraints = RigidbodyConstraints.FreezeRotation;
                Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                Motor = player.AddComponent<PlayerMotor>();
                Motor.enabled = false;
                Motor.MovementMode = PlayerMovementMode.TwoD;
                Detector = player.GetComponent<GroundDetector>();
                witness = player.AddComponent<ProjectionBoundaryContactWitness>();
                Setup = New("Setup").AddComponent<ProjectionPlayground>();
                // Preserve the measured pre-fix defect as an explicit uncorrected control.
                Setup.CorrectInternalContacts = false;
                Setup.Configure(Detector, Generator, projected);
                Assert.That(Setup.ApplySetup(), Is.True);
                now = Time.timeAsDouble;
                Physics.SyncTransforms();
            }

            private GameObject New(string name)
            {
                var go = new GameObject(name);
                SceneManager.MoveGameObjectToScene(go, Scene);
                return go;
            }

            public string FilterSignature() => string.Join("|", Scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Collider>())
                .Select(c => c.name + ":" + c.gameObject.layer + ":" + c.includeLayers.value + ":"
                    + c.excludeLayers.value + ":" + c.layerOverridePriority));

            public BoundaryFrame Step(int direction)
            {
                var frame = new BoundaryFrame { BeforeVelocity = Body.linearVelocity };
                Generator.PruneInvalidSources();
                Motor.Simulate(Vector2.right * direction, Delta, now += Delta);
                frame.MotorVelocity = Body.linearVelocity;
                frame.MotorState = Detector.State;
                witness.Contacts.Clear();
                Scene.GetPhysicsScene().Simulate(Delta);
                frame.Position = Body.position;
                frame.Velocity = Body.linearVelocity;
                frame.State = Detector.State;
                frame.Contacts = witness.Contacts.ToArray();
                return frame;
            }
        }

        private sealed class BoundaryFrame
        {
            public Vector3 Position, BeforeVelocity, MotorVelocity, Velocity;
            public GroundState MotorState, State;
            public ProjectionBoundaryContactWitness.Contact[] Contacts;
            public const string Header = "y,z,beforeVy,motorVy,motorVz,postVy,postVz,motorGrounded,postGrounded,support,supportedSamples,totalSamples,contacts";
            public string Csv() => string.Join(",", F(Position.y), F(Position.z), F(BeforeVelocity.y),
                F(MotorVelocity.y), F(MotorVelocity.z), F(Velocity.y), F(Velocity.z),
                MotorState.IsGrounded, State.IsGrounded, State.SupportSurface.Id ?? "None",
                State.SupportSurface.SupportedSampleCount, State.SupportSurface.SampleCount,
                string.Join("|", Contacts.Select(c => c.Name + ":point=" + V(c.Point) + ":normal=" + V(c.Normal)
                    + ":separation=" + F(c.Separation) + ":impulse=" + V(c.Impulse))));
            private static string F(float value) => value.ToString("F6", CultureInfo.InvariantCulture);
            private static string V(Vector3 value) => F(value.x) + "/" + F(value.y) + "/" + F(value.z);
        }
    }

    // Test-only passive observer. Does not write player velocity or GroundDetector state.
    public sealed class ProjectionBoundaryContactWitness : MonoBehaviour
    {
        public struct Contact
        {
            public string Name;
            public Vector3 Point, Normal, Impulse;
            public float Separation;
        }
        public readonly List<Contact> Contacts = new List<Contact>();
        private void OnCollisionEnter(Collision collision) => Observe(collision);
        private void OnCollisionStay(Collision collision) => Observe(collision);
        private void Observe(Collision collision)
        {
            for (var i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                Contacts.Add(new Contact { Name = collision.collider.name, Point = contact.point,
                    Normal = contact.normal, Separation = contact.separation, Impulse = collision.impulse });
            }
        }
    }
}
