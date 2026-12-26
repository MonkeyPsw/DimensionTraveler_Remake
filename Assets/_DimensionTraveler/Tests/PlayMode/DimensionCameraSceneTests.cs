#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using DimensionTraveler.Cameras;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using Unity.Cinemachine;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    [Category("Task017")]
    public class DimensionCameraSceneTests
    {
        private Scene scene;
        private SimulatedInputSettingsScope inputScope;
        private Keyboard keyboard;
        private Mouse mouse;
        private DimensionController controller;
        private DimensionPhysicsTransition executor;
        private DimensionCameraCoordinator coordinator;
        private PlayerMotor motor;
        private GroundDetector ground;
        private Rigidbody body;
        private Camera output;
        private CinemachineBrain brain;
        private CinemachineCamera side, orbit;
        private static readonly bool[] BlendLookVariants = { false, true };

        private T One<T>() where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>()).Single();
        private void Keys(params Key[] keys) { InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); }
        private void LookAtYaw(float yaw) => coordinator.ApplyLook(
            new Vector2(Mathf.DeltaAngle(coordinator.OrbitAngles.x, yaw) / 0.12f, 0f), true, 0.02f);
        private void ConfigureReturn(DimensionCameraCoordinator.ThreeDReturnPolicy policy, float yaw, float pitch)
        {
            var settings = new UnityEditor.SerializedObject(coordinator);
            settings.FindProperty("returnPolicy").enumValueIndex = (int)policy;
            settings.FindProperty("defaultYaw").floatValue = yaw;
            settings.FindProperty("defaultPitch").floatValue = pitch;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        [UnitySetUp] public IEnumerator SetUp()
        {
            inputScope = new SimulatedInputSettingsScope();
            keyboard = InputSystem.AddDevice<Keyboard>(); mouse = InputSystem.AddDevice<Mouse>();
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/_DimensionTraveler/Scenes/Prototype_DimensionTransition.unity", new LoadSceneParameters(LoadSceneMode.Single));
            scene = SceneManager.GetActiveScene(); controller = One<DimensionController>();
            executor = controller.GetComponent<DimensionPhysicsTransition>(); motor = controller.GetComponent<PlayerMotor>();
            ground = controller.GetComponent<GroundDetector>(); body = controller.GetComponent<Rigidbody>();
            coordinator = One<DimensionCameraCoordinator>(); output = One<Camera>(); brain = One<CinemachineBrain>();
            var cameras = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<CinemachineCamera>()).ToArray();
            side = cameras.Single(c => c.Lens.Orthographic); orbit = cameras.Single(c => !c.Lens.Orthographic);
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(coordinator.IsAvailable, Is.True);
            for (int i = 0; i < 180 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
            Assert.That(ground.IsGrounded, Is.True);
            yield return new WaitForSeconds(0.4f);
        }

        private IEnumerator Toggle(bool settle = true)
        {
            for (int i = 0; i < 120 && !controller.CanToggle; i++) yield return new WaitForFixedUpdate();
            var previousCamera = coordinator.SelectedCamera;
            Keys(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(coordinator.SelectedCamera, Is.SameAs(previousCamera));
            Keys();
            for (int i = 0; i < 16 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
            { yield return new WaitForFixedUpdate(); }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            yield return null; yield return null;
            Assert.That(coordinator.SelectedCamera, Is.SameAs(controller.CurrentDimension == DimensionMode.Dimension2D ? side : orbit));
            if (settle) yield return FinishBlend();
        }
        private IEnumerator FinishBlend()
        {
            float end = Time.time + 1.2f;
            while (brain.IsBlending && Time.time < end) { yield return null; }
            Assert.That(brain.IsBlending, Is.False);
        }
        private void AssertSideAxes()
        {
            Assert.That(output.orthographic, Is.True);
            Assert.That(Vector3.Dot(output.transform.right, Vector3.forward), Is.GreaterThan(0.99999f));
            Assert.That(Vector3.Dot(output.transform.up, Vector3.up), Is.GreaterThan(0.99999f));
            Assert.That(Vector3.Dot(output.transform.forward, Vector3.left), Is.GreaterThan(0.99999f));
            Assert.That(output.transform.position.x, Is.EqualTo(side.GetComponent<CinemachinePositionComposer>().CameraDistance).Within(0.001f));
        }

        [UnityTest] public IEnumerator SceneStartsInThreeDAndRealMouseLookIsLimitedWithoutRotatingBody()
        {
            Assert.That(coordinator.SelectedCamera, Is.SameAs(orbit));
            Assert.That(brain.ActiveVirtualCamera, Is.SameAs(orbit));
            Assert.That(output.orthographic, Is.False);
            Assert.That(body.position.x, Is.EqualTo(-5f).Within(0.0001f));
            Assert.That(body.interpolation, Is.EqualTo(RigidbodyInterpolation.Interpolate));
            var before = coordinator.OrbitAngles; var rotation = body.rotation;
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(150f, 30f));
            yield return null; yield return null;
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(before.x, coordinator.OrbitAngles.x)), Is.GreaterThan(1f));
            coordinator.ApplyLook(new Vector2(0f, -10000f), true, 0.02f);
            Assert.That(coordinator.OrbitAngles.y, Is.EqualTo(45f));
            coordinator.ApplyLook(new Vector2(0f, 10000f), true, 0.02f);
            Assert.That(coordinator.OrbitAngles.y, Is.EqualTo(-10f));
            yield return new WaitForSeconds(0.3f);
            Assert.That(body.rotation, Is.EqualTo(rotation));
            Assert.That(Vector3.Dot(output.transform.up, Vector3.up), Is.GreaterThan(0.98f));
            }

        [UnityTest, Category("Task017A")] public IEnumerator SuccessfulPhysicsBlendsRealPoseThenSettlesToExactSideAxes(
            [ValueSource(nameof(BlendLookVariants))] bool rotatedLook)
        {
            var renderers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)).ToArray();
            var visibility = renderers.Select(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            var terrain = renderers.Where(r => r.GetComponent<SupportSurfaceIdentity>() != null).ToArray();
            var terrainPositions = terrain.Select(r => r.transform.position).ToArray();
            if (rotatedLook)
            {
                coordinator.ApplyLook(new Vector2(150f, 0f), true, 0.02f);
                yield return null; yield return null;
            }
            var startPosition = output.transform.position; var startRotation = output.transform.rotation;
            yield return Toggle(false);
            Assert.That(brain.IsBlending, Is.True);
            bool sawIntermediateRotation = false;
            float previousHeight = 0f;
            float end = Time.time + 1f;
            while (brain.IsBlending && Time.time < end)
            {
                float from = Quaternion.Angle(startRotation, output.transform.rotation);
                float to = Quaternion.Angle(DimensionCameraMath.SideRotation, output.transform.rotation);
                sawIntermediateRotation |= from > 0.1f && to > 0.1f;
                var viewport = output.WorldToViewportPoint(body.transform.position);
                Assert.That(viewport.z, Is.GreaterThan(0f));
                Assert.That(viewport.x, Is.InRange(0.1f, 0.9f));
                Assert.That(viewport.y, Is.InRange(0.1f, 0.9f));
                float height = Mathf.Abs(output.WorldToViewportPoint(body.transform.position + Vector3.up).y
                    - output.WorldToViewportPoint(body.transform.position - Vector3.up).y);
                if (previousHeight > 0f) Assert.That(Mathf.Abs(height / previousHeight - 1f), Is.LessThan(0.08f),
                    "Lens mode selection must not cause a large instantaneous subject-size jump.");
                previousHeight = height;
                yield return null;
            }
            Assert.That(sawIntermediateRotation, Is.True);
            Assert.That(Vector3.Distance(startPosition, output.transform.position), Is.GreaterThan(1f));
            AssertSideAxes(); Assert.That(body.position.x, Is.EqualTo(0f).Within(0.0001f));
            var angles = coordinator.OrbitAngles; coordinator.ApplyLook(Vector2.one * 1000f, true, 1f);
            Assert.That(coordinator.OrbitAngles, Is.EqualTo(angles), "2D look input must be inactive.");
            Keys(Key.D); yield return new WaitForSeconds(0.08f); Keys();
            Assert.That(body.linearVelocity.z, Is.GreaterThan(0f)); Assert.That(body.linearVelocity.x, Is.Zero.Within(0.0001f));
            yield return new WaitForSeconds(0.2f);
            yield return Toggle(); Assert.That(output.orthographic, Is.False);
            Assert.That(Quaternion.Angle(output.transform.rotation, orbit.transform.rotation), Is.LessThan(0.001f));
            CollectionAssert.AreEqual(visibility, renderers.Select(r => r.enabled && r.gameObject.activeInHierarchy).ToArray());
            CollectionAssert.AreEqual(terrainPositions, terrain.Select(r => r.transform.position).ToArray());
        }

        [UnityTest] public IEnumerator SideDeadZonesHoldSmallMotionAndDampEachAxisWithoutFollowingDepth()
        {
            yield return Toggle(); yield return new WaitForSeconds(0.3f); AssertSideAxes();
            motor.enabled = false; body.useGravity = false; body.linearVelocity = Vector3.zero;
            var start = output.transform.position; var player = body.position;
            void Place(Vector3 position) { body.position = position; body.PublishTransform(); }
            Place(player + new Vector3(0f, 0.1f, 0.1f)); yield return new WaitForSeconds(0.25f);
            Assert.That(Vector3.Distance(output.transform.position, start), Is.LessThan(0.005f));
            var composer = side.GetComponent<CinemachinePositionComposer>();
            float horizontalHalfZone = output.orthographicSize * output.aspect * composer.Composition.DeadZone.Size.x;
            float offset = horizontalHalfZone * 2f + 0.5f;
            Place(player + new Vector3(0f, 0.1f, offset)); yield return new WaitForSeconds(0.08f);
            float early = output.transform.position.z - start.z;
            Assert.That(early, Is.GreaterThan(0.001f)); Assert.That(early, Is.LessThan(offset));
            yield return new WaitForSeconds(0.7f);
            Assert.That(output.transform.position.z - start.z, Is.GreaterThan(0.1f));
            Assert.That(output.transform.position.y, Is.EqualTo(start.y).Within(0.005f));
            Place(player + new Vector3(0f, 2f, offset)); yield return new WaitForSeconds(0.7f);
            Assert.That(output.transform.position.y - start.y, Is.GreaterThan(0.2f));
            var beforeDepth = output.transform.position;
            Place(body.position + Vector3.right * 5f); yield return new WaitForSeconds(0.3f);
            Assert.That(output.transform.position.x, Is.EqualTo(start.x).Within(0.0001f));
            Assert.That(output.transform.position.z, Is.EqualTo(beforeDepth.z).Within(0.02f));
            AssertSideAxes(); }

        [UnityTest] public IEnumerator MovementUsesStableTargetBasisDuringBlendAndOppositeInputDecelerates()
        {
            LookAtYaw(0f); // Explicit target right = +X, independent of the scene's default yaw.
            yield return Toggle();
            Keys(Key.D); yield return new WaitForSeconds(0.12f);
            Assert.That(body.linearVelocity.z, Is.GreaterThan(0f));
            // Keep D held while requesting 3D through the real reader.
            Keys(Key.D, Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted));
            for (int i = 0; i < 12 && controller.TransitionState == DimensionTransitionState.Transitioning; i++) yield return new WaitForFixedUpdate();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            Assert.That(body.linearVelocity.x, Is.GreaterThan(0f));
            Assert.That(Mathf.Abs(body.linearVelocity.z), Is.LessThan(0.001f));
            Keys(Key.D); yield return null; yield return null;
            Assert.That(brain.IsBlending, Is.True);
            var basis = coordinator.MovementReference.rotation;
            Assert.That(Vector3.Dot(output.transform.right, coordinator.MovementReference.right), Is.LessThan(0.999f));
            float speedBeforeOpposite = body.linearVelocity.x;
            Keys(Key.A); yield return null; yield return new WaitForFixedUpdate();
            Assert.That(body.linearVelocity.x, Is.GreaterThan(0f));
            Assert.That(body.linearVelocity.x, Is.LessThan(speedBeforeOpposite));
            Keys();
            while (brain.IsBlending)
            {
                Assert.That(Quaternion.Angle(coordinator.MovementReference.rotation, basis), Is.LessThan(0.0001f));
                yield return null;
            }
            coordinator.ApplyLook(new Vector2(100f, 0f), true, 0.02f);
            Assert.That(Quaternion.Angle(coordinator.MovementReference.rotation, basis), Is.GreaterThan(1f));
        }

        [UnityTest] public IEnumerator TwoDInputStaysOnWorldZWhileTheOutputCameraIsStillRotating()
        {
            LookAtYaw(0f);
            yield return Toggle(false);
            Assert.That(brain.IsBlending, Is.True);
            Keys(Key.D); yield return null;
            for (int i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
            Assert.That(body.linearVelocity.z, Is.GreaterThan(1f));
            Assert.That(Mathf.Abs(body.linearVelocity.x), Is.LessThan(0.0001f));
            Keys(Key.A); yield return null;
            for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
            Assert.That(body.linearVelocity.z, Is.LessThan(0f));
            Assert.That(Mathf.Abs(body.linearVelocity.x), Is.LessThan(0.0001f));
            Keys(); yield return FinishBlend();
        }

        [UnityTest, Category("Task017A")] public IEnumerator OppositeRequestsStayBlockedUntilEachRealBlendEnds()
        {
            Assert.That(controller.CooldownSeconds, Is.EqualTo(0.15f));
            for (int cycle = 0; cycle < 4; cycle++)
            {
                yield return Toggle(false);
                long id = controller.LastTransitionId;
                Assert.That(brain.IsBlending, Is.True);
                float end = Time.time + 1.2f;
                while (brain.IsBlending && Time.time < end)
                {
                    Keys(Key.E);
                    Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Cooldown));
                    Assert.That(controller.LastTransitionId, Is.EqualTo(id));
                    Assert.That(controller.CanToggle, Is.False);
                    Keys(); yield return null;
                }
                Assert.That(brain.IsBlending, Is.False);
                Assert.That(controller.CanToggle, Is.True, "No extra fixed wait after the real blend.");
            }
            yield return FinishBlend();
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(output.orthographic, Is.False);
            Assert.That(Quaternion.Angle(output.transform.rotation, orbit.transform.rotation), Is.LessThan(0.001f));
        }

        private void SetBlend(float seconds)
        {
            var tuning = new UnityEditor.SerializedObject(coordinator);
            tuning.FindProperty("blendSeconds").floatValue = seconds;
            tuning.ApplyModifiedPropertiesWithoutUndo();
        }
        [UnityTest, Category("Task017A")] public IEnumerator ShortBlendUnlocksWithoutTheLegacyTimer() => ChangedDuration(0.05f);
        [UnityTest, Category("Task017A")] public IEnumerator LongerInspectorBlendRemainsBlockedForItsActualDuration() => ChangedDuration(0.55f);
        [UnityTest, Category("Task017A")] public IEnumerator ZeroDurationCutHasNoAdditionalWait() => ChangedDuration(0f);
        private IEnumerator ChangedDuration(float duration)
        {
            SetBlend(duration); controller.CooldownSeconds = 10f;
            yield return null;
            Assert.That(brain.DefaultBlend.Time, Is.EqualTo(duration));
            Keys(Key.E); Keys();
            for (int i = 0; i < 16 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded));
            float committedAt = Time.time;
            yield return null; yield return null;
            bool sawBlend = false;
            float end = Time.time + 1.2f;
            while (brain.IsBlending && Time.time < end)
            {
                sawBlend = true;
                Assert.That(brain.ActiveBlend.Duration, Is.EqualTo(duration).Within(0.001f));
                Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Cooldown));
                yield return null;
            }
            if (duration >= 0.35f) Assert.That(sawBlend, Is.True);
            if (duration == 0f) Assert.That(sawBlend, Is.False);
            Assert.That(brain.IsBlending, Is.False);
            Assert.That(controller.CanToggle, Is.True);
            if (duration <= 0.05f) Assert.That(Time.time - committedAt, Is.LessThan(0.15f));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [UnityTest, Category("Task017A")] public IEnumerator BusyPressHeldThroughBlendNeverReplaysAfterReleaseOfGate()
        {
            Keys(Key.E); long id = controller.LastTransitionId; Keys(); Keys(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.AlreadyTransitioning));
            for (int i = 0; i < 16 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                yield return new WaitForFixedUpdate();
            yield return null; yield return null; yield return FinishBlend();
            Assert.That(controller.CanToggle, Is.True);
            yield return new WaitForSeconds(0.2f); Keys(Key.E);
            Assert.That(controller.LastTransitionId, Is.EqualTo(id));
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Keys(); Keys(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted)); Keys();
        }

        [UnityTest, Category("Task017A")] public IEnumerator BlendPressHeldUntilCompletionRequiresAFreshPress()
        {
            yield return Toggle(false); long id = controller.LastTransitionId;
            Keys(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Cooldown));
            yield return FinishBlend(); yield return new WaitForSeconds(0.2f);
            Assert.That(controller.LastTransitionId, Is.EqualTo(id)); Assert.That(controller.CanToggle, Is.True);
            Keys(); Keys(Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.Accepted)); Keys();
        }

        private IEnumerator CommitBeforeCameraUpdate()
        {
            executor.AutomaticPhysicsSteps = false;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep();
            for (int i = 0; i < 16 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
            { yield return new WaitForFixedUpdate(); executor.ProcessPhysicsStep(); }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
        }
        [UnityTest, Category("Task017A")] public IEnumerator CommitAndPrioritySelectionAreBothBlockedBeforeBrainEvaluation()
        {
            yield return CommitBeforeCameraUpdate();
            Assert.That(coordinator.SelectedCamera, Is.SameAs(orbit));
            Assert.That(brain.IsBlending, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Cooldown));
            coordinator.SendMessage("Update");
            Assert.That(coordinator.SelectedCamera, Is.SameAs(side));
            Assert.That(brain.IsBlending, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Cooldown));
            yield return null; yield return null; yield return FinishBlend();
            Assert.That(controller.CanToggle, Is.True);
        }

        [UnityTest, Category("Task017A")] public IEnumerator DisabledBrainImmediatelyReleasesBlendGate() => DisabledPresentation(0);
        [UnityTest, Category("Task017A")] public IEnumerator DisabledCoordinatorImmediatelyReleasesBlendGate() => DisabledPresentation(1);
        [UnityTest, Category("Task017A")] public IEnumerator DisabledTargetCameraImmediatelyReleasesBlendGate() => DisabledPresentation(2);
        [UnityTest, Category("Task017A")] public IEnumerator DisabledOutputCameraImmediatelyReleasesBlendGate() => DisabledPresentation(3);
        private IEnumerator DisabledPresentation(int component)
        {
            yield return Toggle(false); Assert.That(brain.IsBlending, Is.True);
            if (component == 0) brain.enabled = false;
            else if (component == 1) coordinator.enabled = false;
            else if (component == 2) side.enabled = false;
            else output.enabled = false;
            Assert.That(controller.CanToggle, Is.True);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }
        [UnityTest, Category("Task017A")] public IEnumerator InterruptedBlendReleasesGateWithoutWaitingForConfiguredDuration()
        {
            yield return Toggle(false); brain.ActiveBlend = null;
            // The setter changes the root frame; IsBlending reads the evaluated live blend.
            yield return null; yield return null;
            Assert.That(brain.IsBlending, Is.False);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }
        [UnityTest, Category("Task017A")] public IEnumerator ResetBrainReleasesGateAndNextTransitionStillWorks()
        {
            yield return Toggle(false); brain.ResetState();
            yield return null; yield return null;
            Assert.That(brain.IsBlending, Is.False); Assert.That(controller.CanToggle, Is.True);
            yield return null; yield return null;
            yield return Toggle(); Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
        }
        [UnityTest, Category("Task017A")] public IEnumerator DisableBeforeFirstBrainUpdateAndReenableCannotLatchTheGate()
        {
            yield return CommitBeforeCameraUpdate(); brain.enabled = false;
            Assert.That(controller.CanToggle, Is.True);
            yield return null; yield return null;
            brain.enabled = true;
            yield return null; yield return null; yield return FinishBlend();
            Assert.That(controller.CanToggle, Is.True);
        }
        [UnityTest, Category("Task017A")] public IEnumerator DestroyedCoordinatorCannotLeaveAStaleRequestGate()
        {
            yield return Toggle(false); UnityEngine.Object.Destroy(coordinator); yield return null;
            Assert.That(controller.CanToggle, Is.True);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [UnityTest] public IEnumerator ActiveCameraAndVelocityPolicyPreserveBothBoundaryTransitions()
        {
            LookAtYaw(-90f); // This boundary traversal uses A/D along world Z in 3D as well.
            yield return Toggle();
            for (int boundary = 0; boundary < 2; boundary++)
            {
                float center = boundary == 0 ? 0f : 3f;
                string source = boundary == 0 ? "projection.demo.b" : "projection.demo.c";
                string representative = boundary == 0 ? "projection.demo.a" : "projection.demo.b";
                Keys(Key.D);
                for (int i = 0; i < 180 && body.position.z < center - 0.35f; i++) yield return new WaitForFixedUpdate();
                Keys(); for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
                Assert.That(ground.State.SupportSurface.Id, Is.EqualTo(source));
                yield return Toggle();
                Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
                float edge = boundary == 0 ? -1.5f : 1.5f;
                Keys(Key.A);
                for (int i = 0; i < 120 && body.position.z > edge + 0.30f; i++) yield return new WaitForFixedUpdate();
                Keys(); for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
                Assert.That(ground.State.SupportSurface.Id, Is.EqualTo(source));
                yield return Toggle(false);
                Assert.That(executor.CurrentPlan.SourceId, Is.EqualTo(source));
                Assert.That(ground.State.SupportSurface.Id, Is.EqualTo(representative));
                Assert.That(ground.HasCurrentSupportContact(executor.CurrentPlan.TargetSupport), Is.True);
                Assert.That(executor.LastFailure, Is.Null);
                yield return FinishBlend(); AssertSideAxes();
            }
        }

        [UnityTest] public IEnumerator ActiveCameraTracksJumpAndLandingWhileAirToggleIsRejected()
        {
            var selected = coordinator.SelectedCamera; var initialY = body.position.y;
            var initialCameraY = output.transform.position.y; var id = controller.LastTransitionId;
            Keys(Key.Space); yield return null;
            for (int i = 0; i < 8 && body.linearVelocity.y < 1f; i++) yield return new WaitForFixedUpdate();
            Assert.That(body.linearVelocity.y, Is.GreaterThan(1f));
            Keys(Key.Space, Key.E);
            Assert.That(controller.LastRequestResult, Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(controller.LastTransitionId, Is.EqualTo(id));
            Keys(Key.Space); yield return new WaitForSeconds(0.35f);
            Assert.That(body.position.y, Is.GreaterThan(initialY + 0.5f));
            Assert.That(output.transform.position.y, Is.GreaterThan(initialCameraY + 0.1f));
            Keys();
            for (int i = 0; i < 180 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
            Assert.That(ground.IsGrounded, Is.True);
            Assert.That(coordinator.SelectedCamera, Is.SameAs(selected)); Assert.That(brain.IsBlending, Is.False);
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            }

        private Vector2 PlayerScreenCenter() => output.WorldToViewportPoint(body.transform.position);
        private float PlayerScreenHeight() => Mathf.Abs(output.WorldToViewportPoint(body.transform.position + Vector3.up).y
            - output.WorldToViewportPoint(body.transform.position - Vector3.up).y);

        [UnityTest, Category("Task020")] public IEnumerator UncommittedDepthPlacementPreservesFramingInBothDirections()
        {
            coordinator.ApplyLook(new Vector2(150f, 0f), true, 0.02f);
            yield return null; yield return null;
            executor.AutomaticPhysicsSteps = false;
            for (int direction = 0; direction < 2; direction++)
            {
                var originalMode = controller.CurrentDimension;
                var originalCamera = coordinator.SelectedCamera;
                var center = PlayerScreenCenter(); var height = PlayerScreenHeight();
                Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
                executor.ProcessPhysicsStep(); Assert.That(executor.HasAppliedPhysics, Is.True);
                yield return null; yield return null;
                Assert.That(controller.CurrentDimension, Is.EqualTo(originalMode));
                Assert.That(coordinator.SelectedCamera, Is.SameAs(originalCamera));
                Assert.That(brain.IsBlending, Is.False, "No presentation switch before physics commits.");
                Assert.That(Vector2.Distance(PlayerScreenCenter(), center), Is.LessThan(0.01f));
                Assert.That(Mathf.Abs(PlayerScreenHeight() / height - 1f), Is.LessThan(0.03f));
                Assert.That(originalCamera.Follow.position.x, Is.EqualTo(body.transform.position.x).Within(0.0001f));
                for (int i = 0; i < 16 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
                { yield return new WaitForFixedUpdate(); executor.ProcessPhysicsStep(); }
                Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
                yield return null; yield return null; yield return FinishBlend();
                if (direction == 0)
                {
                    AssertSideAxes();
                    Keys(Key.D);
                    for (int i = 0; i < 180 && body.position.z < -0.35f; i++) yield return new WaitForFixedUpdate();
                    Keys(); for (int i = 0; i < 12; i++) yield return new WaitForFixedUpdate();
                    Assert.That(ground.State.SupportSurface.Id, Is.EqualTo("projection.demo.b"));
                }
            }
            Assert.That(controller.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(body.position.x, Is.EqualTo(5f).Within(0.0001f));
        }

        [UnityTest, Category("Task017A")] public IEnumerator FailedPhysicsRestoresCompensatedCameraAndTrackingAnchor() => Interrupted(false);
        [UnityTest, Category("Task017A")] public IEnumerator CancelledPhysicsRestoresCompensatedCameraAndTrackingAnchor() => Interrupted(true);
        private IEnumerator Interrupted(bool cancel)
        {
            executor.AutomaticPhysicsSteps = false;
            var sourceCamera = coordinator.SelectedCamera; var anchor = orbit.Follow.position;
            var position = body.position; var velocity = body.linearVelocity;
            var center = PlayerScreenCenter(); var height = PlayerScreenHeight();
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            executor.ProcessPhysicsStep(); Assert.That(executor.HasAppliedPhysics, Is.True);
            yield return null; yield return null;
            Assert.That(coordinator.SelectedCamera, Is.SameAs(sourceCamera));
            Assert.That(orbit.Follow.position, Is.EqualTo(anchor + Vector3.right * (body.transform.position.x - anchor.x)));
            Assert.That(brain.IsBlending, Is.False);
            Assert.That(Vector2.Distance(PlayerScreenCenter(), center), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs(PlayerScreenHeight() / height - 1f), Is.LessThan(0.03f));
            var targetSupport = executor.CurrentPlan.TargetSupport;
            if (cancel) controller.CancelTransition();
            else { targetSupport.enabled = false; executor.ProcessPhysicsStep(); targetSupport.enabled = true; }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(cancel ? DimensionRequestResult.Cancelled : DimensionRequestResult.ExecutionFailed));
            Assert.That(body.position, Is.EqualTo(position)); Assert.That(body.linearVelocity, Is.EqualTo(velocity));
            Assert.That(coordinator.IsBlockingRequests, Is.False);
            Assert.That(controller.TransitionState, Is.EqualTo(DimensionTransitionState.Ready));
            yield return null; yield return null;
            Assert.That(coordinator.SelectedCamera, Is.SameAs(sourceCamera)); Assert.That(brain.IsBlending, Is.False);
            // Normal tracking resumes after rollback, including tiny contact-settling changes.
            Assert.That(Vector3.Distance(orbit.Follow.position, anchor), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(orbit.Follow.position, body.transform.position), Is.LessThan(0.0001f));
            Assert.That(Vector2.Distance(PlayerScreenCenter(), center), Is.LessThan(0.01f));
            Assert.That(Mathf.Abs(PlayerScreenHeight() / height - 1f), Is.LessThan(0.03f));
            // Rollback resets contact candidates. Retry still requires a real physics contact.
            for (int i = 0; i < 8 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
            Assert.That(ground.IsGrounded, Is.True);
            Assert.That(controller.CanToggle, Is.True);
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [UnityTest] public IEnumerator DisableRestoresOwnedSettingsAndReenableObservesCurrentDimension()
        {
            yield return Toggle(false);
            Assert.That(brain.IsBlending, Is.True);
            coordinator.enabled = false; yield return null;
            coordinator.enabled = true;
            yield return null; yield return null; yield return FinishBlend(); AssertSideAxes();
            var tuning = new UnityEditor.SerializedObject(coordinator);
            tuning.FindProperty("blendSeconds").floatValue = 0.55f;
            tuning.FindProperty("distance").floatValue = 100f;
            tuning.ApplyModifiedPropertiesWithoutUndo();
            yield return null; yield return null;
            Assert.That(brain.DefaultBlend.Time, Is.EqualTo(0.55f));
            Assert.That(orbit.GetComponent<CinemachinePositionComposer>().CameraDistance, Is.EqualTo(10f));
            yield return Toggle(false);
            Assert.That(brain.ActiveBlend.Duration, Is.EqualTo(0.55f));
            yield return FinishBlend();
            tuning.Update(); tuning.FindProperty("blendSeconds").floatValue = 0.35f;
            tuning.FindProperty("distance").floatValue = 7f; tuning.ApplyModifiedPropertiesWithoutUndo();
            yield return null; yield return Toggle(); AssertSideAxes();
            coordinator.enabled = false;
            Assert.That(motor.MovementCamera, Is.SameAs(output.transform));
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Linear, 0.8f);
            coordinator.enabled = true; yield return null; yield return null;
            Assert.That(coordinator.SelectedCamera, Is.SameAs(side));
            Assert.That(motor.MovementCamera, Is.SameAs(coordinator.MovementReference));
            Assert.That(brain.DefaultBlend.Time, Is.EqualTo(0.35f));
            yield return FinishBlend(); AssertSideAxes();
            coordinator.enabled = false;
            Assert.That(brain.DefaultBlend.Time, Is.EqualTo(0.8f));
            }

        [UnityTest, Category("Task021")] public IEnumerator DefaultThreeDViewShowsForwardProgressAndUsesCameraRelativeWasd()
        {
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(coordinator.OrbitAngles.x, 0f)), Is.LessThan(0.0001f));
            Assert.That(coordinator.OrbitAngles.y, Is.EqualTo(18f));
            Assert.That(orbit.GetComponent<CinemachinePositionComposer>().CameraDistance, Is.EqualTo(7f));
            var settings = new UnityEditor.SerializedObject(coordinator);
            Assert.That(settings.FindProperty("returnPolicy").enumValueIndex,
                Is.EqualTo((int)DimensionCameraCoordinator.ThreeDReturnPolicy.KeepLastView));
            var relative = output.transform.position - body.transform.position;
            Assert.That(relative.z, Is.LessThan(-6f)); Assert.That(relative.y, Is.GreaterThan(2f));
            Assert.That(Mathf.Abs(relative.x), Is.LessThan(0.001f));
            var center = output.WorldToViewportPoint(body.transform.position);
            Assert.That(output.WorldToViewportPoint(body.transform.position + Vector3.forward).z, Is.GreaterThan(center.z));
            Assert.That(output.WorldToViewportPoint(body.transform.position + Vector3.right).x, Is.GreaterThan(center.x));
            var keys = new[] { Key.W, Key.S, Key.D, Key.A };
            var expected = new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            for (int direction = 0; direction < keys.Length; direction++)
            {
                Keys(keys[direction]);
                for (int i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
                var velocity = Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up);
                Assert.That(velocity.magnitude, Is.GreaterThan(0.5f));
                Assert.That(Vector3.Dot(velocity.normalized, expected[direction]), Is.GreaterThan(0.99f), keys[direction].ToString());
                Keys(); for (int i = 0; i < 8; i++) yield return new WaitForFixedUpdate();
                Assert.That(ground.IsGrounded, Is.True);
            }
        }

        [UnityTest, Category("Task021")] public IEnumerator KeepLastViewPreservesOrbitAcrossReturnsAndCoordinatorReenable()
        {
            coordinator.ApplyLook(new Vector2(250f, 50f), true, 0.02f);
            var retained = coordinator.OrbitAngles;
            for (int cycle = 0; cycle < 2; cycle++)
            {
                yield return Toggle(); AssertSideAxes();
                ConfigureReturn(DimensionCameraCoordinator.ThreeDReturnPolicy.KeepLastView, 70f, 24f);
                coordinator.ApplyLook(Vector2.one * 1000f, true, 0.02f);
                Assert.That(coordinator.OrbitAngles, Is.EqualTo(retained));
                yield return Toggle();
                Assert.That(coordinator.OrbitAngles, Is.EqualTo(retained));
                Assert.That(Quaternion.Angle(output.transform.rotation, Quaternion.Euler(retained.y, retained.x, 0f)), Is.LessThan(0.001f));
                coordinator.enabled = false; yield return null; coordinator.enabled = true;
                yield return null; yield return null; yield return FinishBlend();
                Assert.That(coordinator.OrbitAngles, Is.EqualTo(retained));
                Assert.That(motor.MovementCamera, Is.SameAs(coordinator.MovementReference));
            }
        }

        [UnityTest, Category("Task021")] public IEnumerator DefaultReturnUsesConfiguredAnglesAndTargetVelocityBeforeTheBlend()
        {
            coordinator.ApplyLook(new Vector2(-375f, 50f), true, 0.02f);
            var retained = coordinator.OrbitAngles;
            yield return Toggle(); AssertSideAxes();
            ConfigureReturn(DimensionCameraCoordinator.ThreeDReturnPolicy.ReturnToDefault, 30f, 20f);
            Keys(Key.D); for (int i = 0; i < 4; i++) yield return new WaitForFixedUpdate();
            executor.AutomaticPhysicsSteps = false;
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            float sourceSpeed = body.linearVelocity.z;
            Assert.That(sourceSpeed, Is.GreaterThan(0.5f));
            executor.ProcessPhysicsStep();
            Assert.That(executor.HasAppliedPhysics, Is.True);
            Assert.That(coordinator.OrbitAngles, Is.EqualTo(retained), "A provisional placement must not reset the retained orbit.");
            yield return null; yield return null;
            Assert.That(coordinator.SelectedCamera, Is.SameAs(side)); Assert.That(brain.IsBlending, Is.False);
            for (int i = 0; i < 16 && controller.TransitionState == DimensionTransitionState.Transitioning; i++)
            { yield return new WaitForFixedUpdate(); executor.ProcessPhysicsStep(); }
            Assert.That(controller.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded), executor.LastFailure);
            var expected = Quaternion.Euler(0f, 30f, 0f) * Vector3.right * sourceSpeed;
            Assert.That(body.linearVelocity.x, Is.EqualTo(expected.x).Within(0.0001f));
            Assert.That(body.linearVelocity.z, Is.EqualTo(expected.z).Within(0.0001f));
            executor.AutomaticPhysicsSteps = true;
            yield return new WaitForFixedUpdate();
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(coordinator.OrbitAngles.x, 30f)), Is.LessThan(0.0001f));
            Assert.That(coordinator.OrbitAngles.y, Is.EqualTo(20f));
            Assert.That(Vector3.Dot(coordinator.MovementReference.right, expected.normalized), Is.GreaterThan(0.99999f));
            Assert.That(Vector3.Dot(Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up).normalized, expected.normalized), Is.GreaterThan(0.99f));
            Keys(); yield return null; yield return null;
            Assert.That(brain.IsBlending, Is.True);
            Assert.That(Quaternion.Angle(orbit.transform.rotation, Quaternion.Euler(20f, 30f, 0f)), Is.LessThan(0.001f));
            Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Cooldown));
            var basis = coordinator.MovementReference.rotation;
            while (brain.IsBlending)
            {
                Assert.That(Quaternion.Angle(coordinator.MovementReference.rotation, basis), Is.LessThan(0.0001f));
                yield return null;
            }
            coordinator.ApplyLook(new Vector2(150f, -20f), true, 0.02f);
            Assert.That(Quaternion.Angle(coordinator.MovementReference.rotation, basis), Is.GreaterThan(1f));
            yield return Toggle(); yield return Toggle();
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(coordinator.OrbitAngles.x, 30f)), Is.LessThan(0.0001f));
            Assert.That(coordinator.OrbitAngles.y, Is.EqualTo(20f));
        }

        [UnityTest, Category("Task021")] public IEnumerator DefaultReturnFailureAndCancellationKeepTheRetainedOrbitAndSideCamera()
        {
            coordinator.ApplyLook(new Vector2(250f, 50f), true, 0.02f);
            var retained = coordinator.OrbitAngles;
            yield return Toggle(); AssertSideAxes();
            ConfigureReturn(DimensionCameraCoordinator.ThreeDReturnPolicy.ReturnToDefault, -40f, 25f);
            executor.AutomaticPhysicsSteps = false;
            foreach (bool cancel in new[] { false, true })
            {
                var position = body.position; var velocity = body.linearVelocity;
                var center = PlayerScreenCenter(); var height = PlayerScreenHeight();
                Assert.That(controller.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
                executor.ProcessPhysicsStep(); Assert.That(executor.HasAppliedPhysics, Is.True);
                yield return null; yield return null;
                Assert.That(coordinator.OrbitAngles, Is.EqualTo(retained));
                var support = executor.CurrentPlan.TargetSupport;
                if (cancel) controller.CancelTransition();
                else { support.enabled = false; executor.ProcessPhysicsStep(); support.enabled = true; }
                Assert.That(controller.LastTransitionResult, Is.EqualTo(cancel ? DimensionRequestResult.Cancelled : DimensionRequestResult.ExecutionFailed));
                Assert.That(body.position, Is.EqualTo(position)); Assert.That(body.linearVelocity, Is.EqualTo(velocity));
                yield return null; yield return null;
                Assert.That(coordinator.OrbitAngles, Is.EqualTo(retained));
                Assert.That(coordinator.SelectedCamera, Is.SameAs(side)); Assert.That(brain.IsBlending, Is.False);
                Assert.That(Vector2.Distance(PlayerScreenCenter(), center), Is.LessThan(0.01f));
                Assert.That(Mathf.Abs(PlayerScreenHeight() / height - 1f), Is.LessThan(0.03f));
                Assert.That(coordinator.IsBlockingRequests, Is.False); AssertSideAxes();
                for (int i = 0; i < 8 && !ground.IsGrounded; i++) yield return new WaitForFixedUpdate();
                Assert.That(controller.CanToggle, Is.True);
            }
        }

        [UnityTearDown] public IEnumerator TearDown()
        {
            if (controller != null) controller.CancelTransition();
            if (keyboard != null) InputSystem.RemoveDevice(keyboard);
            if (mouse != null) InputSystem.RemoveDevice(mouse);
            inputScope?.Dispose();
            if (scene.IsValid() && scene.isLoaded)
            {
                if (SceneManager.sceneCount == 1) SceneManager.CreateScene("Camera tests empty host");
                yield return SceneManager.UnloadSceneAsync(scene);
            }
        }
    }
}
#endif
