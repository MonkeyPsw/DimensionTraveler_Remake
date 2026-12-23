using System;
using System.Reflection;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class DimensionControllerTests
    {
        private GameObject floor;
        private BoxCollider collider;
        private SupportSurfaceIdentity identity;
        private GroundState ground;
        private double now;
        private Executor executor;
        private DimensionTransitionSession session;

        private sealed class Executor : IDimensionTransitionExecutor
        {
            public bool IsAvailable { get; set; } = true;
            public int Starts, Cancels;
            public bool ThrowBegin, ThrowCancel;
            public DimensionExecutionResult? Immediate;
            public Action<long, DimensionExecutionResult> Complete;
            public DimensionTransition Request;
            public void BeginTransition(DimensionTransition request, Action<long, DimensionExecutionResult> complete)
            {
                Starts++;
                Request = request;
                Complete = complete;
                if (ThrowBegin) throw new InvalidOperationException("Test begin failure");
                if (Immediate.HasValue) complete(request.Id, Immediate.Value);
            }
            public void CancelTransition(long id)
            {
                Cancels++;
                // Reentrant completion must not resurrect a cancelled transition.
                Complete?.Invoke(id, DimensionExecutionResult.Succeeded);
                if (ThrowCancel) throw new InvalidOperationException("Test cancel failure");
            }
            public void Finish(DimensionExecutionResult result = DimensionExecutionResult.Succeeded)
                => Complete(Request.Id, result);
        }

        [SetUp]
        public void SetUp()
        {
            floor = new GameObject("Dimension source");
            collider = floor.AddComponent<BoxCollider>();
            identity = floor.AddComponent<SupportSurfaceIdentity>();
            Field("surfaceId", "source");
            Field("hasProjectionDepth", true);
            Field("projectionDepthLocalPoint", new Vector3(-7f, 0f, 0f));
            RefreshGround();
            now = 10d;
            executor = new Executor();
            Create();
        }
        [TearDown] public void TearDown() => Object.DestroyImmediate(floor);
        private void Field(string name, object value) => typeof(SupportSurfaceIdentity)
            .GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(identity, value);
        private void RefreshGround() => ground = new GroundState(
            SupportSurfaceIdentity.Describe(collider, Vector3.up, 13, 13, 0f), default);
        private void Create(DimensionMode initial = DimensionMode.Dimension3D)
            => session = new DimensionTransitionSession(initial, () => ground, () => now, executor);

        [Test]
        public void InitialStateAndQueriesAreReadOnly()
        {
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.CooldownSeconds, Is.EqualTo(0.15f));
            Assert.That(session.ActiveTransition, Is.Null);
            Assert.That(session.LastRequestResult, Is.EqualTo(DimensionRequestResult.None));
            for (var i = 0; i < 3; i++) Assert.That(session.Evaluate(DimensionMode.Dimension2D), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(session.LastRequestResult, Is.EqualTo(DimensionRequestResult.None));
            Assert.That(executor.Starts, Is.Zero);
            Create(DimensionMode.Dimension2D);
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
        }

        [Test]
        public void ApprovalCapturesSupportButCommitsOnlyAfterSuccess()
        {
            Create(DimensionMode.Dimension2D);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(executor.Request.From, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(executor.Request.Target, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(executor.Request.SourceDepth, Is.EqualTo(-7f));
            Assert.That(executor.Request.Support.SourceCollider, Is.SameAs(collider));
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Transitioning));
            executor.Finish();
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Cooldown));
            Assert.That(session.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Succeeded));
            Assert.That(session.ActiveTransition, Is.Null);
        }

        [Test]
        public void AirAndCoyoteJumpOpportunityNeverAuthorizeTransition()
        {
            var coyote = new CoyoteJumpState();
            coyote.ObserveGround(true, now, false);
            ground = default;
            coyote.ObserveGround(false, now, false);
            Assert.That(coyote.CanJump(false, now + 0.05d, 0.1f), Is.True);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.NotGrounded));
            Assert.That(executor.Starts, Is.Zero);
        }

        [TestCase("missing")]
        [TestCase("blank")]
        [TestCase("disabledCollider")]
        [TestCase("inactive")]
        [TestCase("trigger")]
        [TestCase("destroyedCollider")]
        public void InvalidSourceOrContactCannotUseCachedGroundSnapshot(string change)
        {
            switch (change)
            {
                case "missing": Object.DestroyImmediate(identity); break;
                case "blank": Field("surfaceId", " "); break;
                case "disabledCollider": collider.enabled = false; break;
                case "inactive": floor.SetActive(false); break;
                case "trigger": collider.isTrigger = true; break;
                case "destroyedCollider": Object.DestroyImmediate(floor); break;
            }
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.InvalidSupportSurface));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [Test]
        public void OnlyReturnTo3DRequiresAuthoredDepth()
        {
            Field("hasProjectionDepth", false);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(executor.Request.SourceDepth, Is.Null);
            session.CancelTransition();
            Create(DimensionMode.Dimension2D);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.SourceDepthUnavailable));
        }

        [Test]
        public void SameOrInvalidTargetNeverStartsExecution()
        {
            Assert.That(session.RequestTransition(DimensionMode.Dimension3D), Is.EqualTo(DimensionRequestResult.SameDimension));
            Assert.That(session.RequestTransition((DimensionMode)99), Is.EqualTo(DimensionRequestResult.InvalidTarget));
            Assert.That(executor.Starts, Is.Zero);
        }

        [Test]
        public void TransitioningRejectsDuplicatesAndCooldownStartsAtCompletion()
        {
            session.RequestToggle();
            var id = session.ActiveTransition.Value.Id;
            now += 100;
            session.Tick();
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.AlreadyTransitioning));
            Assert.That(session.ActiveTransition.Value.Id, Is.EqualTo(id));
            Assert.That(executor.Starts, Is.EqualTo(1));
            executor.Finish();
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Cooldown));
            now += 0.149;
            session.Tick();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Cooldown));
            now += 0.002;
            // Queries do not advance cooldown or replay the rejected request.
            Assert.That(session.Evaluate(DimensionMode.Dimension3D), Is.EqualTo(DimensionRequestResult.Cooldown));
            session.Tick();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(executor.Starts, Is.EqualTo(1));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [TestCase(DimensionExecutionResult.Failed, DimensionRequestResult.ExecutionFailed)]
        [TestCase(DimensionExecutionResult.Cancelled, DimensionRequestResult.Cancelled)]
        public void FailedExecutionRetainsDimensionAndImmediatelyAllowsRetry(DimensionExecutionResult result, DimensionRequestResult expected)
        {
            session.RequestToggle();
            executor.Finish(result);
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.LastTransitionResult, Is.EqualTo(expected));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [Test]
        public void DuplicateAndOldCompletionsCannotCommitOrExtendCooldown()
        {
            session.RequestToggle();
            var oldId = executor.Request.Id;
            var oldComplete = executor.Complete;
            executor.Finish();
            now += 0.1;
            oldComplete(oldId, DimensionExecutionResult.Succeeded);
            oldComplete(oldId, DimensionExecutionResult.Failed);
            now += 0.06;
            session.Tick();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            session.RequestToggle();
            var current = session.ActiveTransition.Value.Id;
            Assert.That(current, Is.GreaterThan(oldId));
            oldComplete(oldId, DimensionExecutionResult.Succeeded);
            Assert.That(session.ActiveTransition.Value.Id, Is.EqualTo(current));
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            executor.Finish();
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
        }

        [TestCase("air", DimensionRequestResult.NotGrounded)]
        [TestCase("collider", DimensionRequestResult.InvalidSupportSurface)]
        [TestCase("identity", DimensionRequestResult.InvalidSupportSurface)]
        [TestCase("id", DimensionRequestResult.SupportChanged)]
        [TestCase("depth", DimensionRequestResult.SupportChanged)]
        [TestCase("executor", DimensionRequestResult.ExecutorUnavailable)]
        public void SuccessRevalidatesLiveConditions(string change, DimensionRequestResult expected)
        {
            Create(DimensionMode.Dimension2D);
            session.RequestToggle();
            switch (change)
            {
                case "air": ground = default; break;
                case "collider": Object.DestroyImmediate(floor); break;
                case "identity": Object.DestroyImmediate(identity); break;
                case "id": Field("surfaceId", "changed"); break;
                case "depth": Field("projectionDepthLocalPoint", Vector3.right * 8f); break;
                case "executor": executor.IsAvailable = false; break;
            }
            executor.Finish();
            Assert.That(session.LastTransitionResult, Is.EqualTo(expected));
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension2D));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
        }

        [Test]
        public void DisabledExecutorAndControllerCancelWithoutWaitingForCompletion()
        {
            session.RequestToggle();
            executor.IsAvailable = false;
            session.Tick();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.LastTransitionResult, Is.EqualTo(DimensionRequestResult.ExecutorUnavailable));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.ExecutorUnavailable));
            executor.IsAvailable = true;
            session.RequestToggle();
            session.SetEnabled(false);
            executor.Finish();
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.ControllerDisabled));
            session.SetEnabled(true);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [Test]
        public void ExecutorExceptionsRecoverEvenIfCancellationThrows()
        {
            executor.ThrowBegin = executor.ThrowCancel = true;
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.ExecutionFailed));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            executor.ThrowBegin = executor.ThrowCancel = false;
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [Test]
        public void NoExecutorNeverPretendsToCompletePhysicalWork()
        {
            session = new DimensionTransitionSession((DimensionMode)99, () => ground, () => now, null);
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.ExecutorUnavailable));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.ActiveTransition, Is.Null);
        }

        [Test]
        public void ANewValidSupportCannotCompleteAnOldSupportsRequest()
        {
            session.RequestToggle();
            var other = new GameObject("Other support");
            try
            {
                var otherCollider = other.AddComponent<BoxCollider>();
                var otherIdentity = other.AddComponent<SupportSurfaceIdentity>();
                typeof(SupportSurfaceIdentity).GetField("surfaceId", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(otherIdentity, "other");
                ground = new GroundState(SupportSurfaceIdentity.Describe(otherCollider, Vector3.up, 13, 13, 0f), default);
                executor.Finish();
                Assert.That(session.LastTransitionResult, Is.EqualTo(DimensionRequestResult.SupportChanged));
                Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
                Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            }
            finally { Object.DestroyImmediate(other); }
        }

        [TestCase(DimensionExecutionResult.Succeeded, DimensionRequestResult.Succeeded)]
        [TestCase(DimensionExecutionResult.Failed, DimensionRequestResult.ExecutionFailed)]
        public void SynchronousExecutorResultIsReturned(DimensionExecutionResult execution, DimensionRequestResult expected)
        {
            executor.Immediate = execution;
            Assert.That(session.RequestToggle(), Is.EqualTo(expected));
            Assert.That(session.ActiveTransition, Is.Null);
        }

        [TestCase(-1f, 0f)]
        [TestCase(0f, 0f)]
        [TestCase(2f, 2f)]
        [TestCase(float.NaN, 0.15f)]
        [TestCase(float.PositiveInfinity, 0.15f)]
        [TestCase(float.NegativeInfinity, 0.15f)]
        public void CooldownSettingsAreSanitized(float input, float expected)
        {
            session.CooldownSeconds = input;
            Assert.That(session.CooldownSeconds, Is.EqualTo(expected));
            session.RequestToggle();
            executor.Finish();
            Assert.That(session.State, Is.EqualTo(expected == 0 ? DimensionTransitionState.Ready : DimensionTransitionState.Cooldown));
        }

        [Test, Category("Task017A")]
        public void LiveGateReplacesTimerAndQueriesSeeReleaseWithoutATick()
        {
            bool busy = false;
            session.CooldownSeconds = 10f;
            session.RequestGate = () => busy;
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            busy = true;
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.AlreadyTransitioning));
            executor.Finish();
            now += 100d;
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Cooldown));
            busy = false;
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.Evaluate(DimensionMode.Dimension3D), Is.EqualTo(DimensionRequestResult.Accepted));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [Test, Category("Task017A")]
        public void CutOrUnavailableCameraAddsNoFixedWait()
        {
            session.CooldownSeconds = 10f;
            session.RequestGate = () => false;
            session.RequestToggle(); executor.Finish();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }

        [TestCase(false), TestCase(true), Category("Task017A")]
        public void FailedOrCancelledExecutionDoesNotStartPresentationCooldown(bool cancel)
        {
            session.RequestGate = () => false;
            session.RequestToggle();
            if (cancel) session.CancelTransition();
            else executor.Finish(DimensionExecutionResult.Failed);
            Assert.That(session.CurrentDimension, Is.EqualTo(DimensionMode.Dimension3D));
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
        }
    }
}
