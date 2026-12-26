using System;
using DimensionTraveler.Grounding;
using UnityEngine;

namespace DimensionTraveler.Dimension
{
    // One controller-owned session. The injected clock uses scaled gameplay seconds.
    // Ground snapshots are supplied by the real detector, never by motor jump permission.
    internal sealed class DimensionTransitionSession
    {
        internal const float DefaultCooldown = 0.15f;
        private readonly Func<GroundState> readGround;
        private readonly Func<double> readTime;
        private readonly IDimensionTransitionExecutor executor;
        private long nextId;
        private double cooldownUntil;
        private bool enabled = true;
        private string sourceId;
        private SupportSurfaceIdentity sourceIdentity;
        private Collider sourceCollider;
        private float cooldownSeconds = DefaultCooldown;
        private DimensionRequestResult? pendingAbort;
        internal Func<bool> RequestGate { get; set; }

        public DimensionMode CurrentDimension { get; private set; }
        private DimensionTransitionState state;
        public DimensionTransitionState State
        {
            get
            {
                if (state != DimensionTransitionState.Transitioning && RequestGate != null)
                    state = RequestGate()
                        ? DimensionTransitionState.Cooldown : DimensionTransitionState.Ready;
                return state;
            }
            private set => state = value;
        }
        public DimensionRequestResult LastRequestResult { get; private set; }
        public DimensionRequestResult LastTransitionResult { get; private set; }
        public long LastTransitionId { get; private set; }
        public DimensionTransition? ActiveTransition { get; private set; }
        public float CooldownSeconds
        {
            get => cooldownSeconds;
            set => cooldownSeconds = SanitizeCooldown(value);
        }

        internal DimensionTransitionSession(DimensionMode initial, Func<GroundState> ground,
            Func<double> clock, IDimensionTransitionExecutor transitionExecutor)
        {
            CurrentDimension = IsMode(initial) ? initial : DimensionMode.Dimension3D;
            readGround = ground ?? throw new ArgumentNullException(nameof(ground));
            readTime = clock ?? throw new ArgumentNullException(nameof(clock));
            executor = transitionExecutor;
        }

        internal static bool IsMode(DimensionMode mode) => mode == DimensionMode.Dimension3D
            || mode == DimensionMode.Dimension2D;
        internal static float SanitizeCooldown(float value) => float.IsNaN(value) || float.IsInfinity(value)
            ? DefaultCooldown : Mathf.Max(0f, value);
        private bool ExecutorAvailable => executor != null
            && (!(executor is UnityEngine.Object unityObject) || unityObject != null) && executor.IsAvailable;

        public DimensionRequestResult Evaluate(DimensionMode target) => Evaluate(target, out _, out _);

        private DimensionRequestResult Evaluate(DimensionMode target, out SupportSurface support, out float? depth)
        {
            support = default;
            depth = null;
            if (!enabled) return DimensionRequestResult.ControllerDisabled;
            if (State == DimensionTransitionState.Transitioning) return DimensionRequestResult.AlreadyTransitioning;
            if (State == DimensionTransitionState.Cooldown) return DimensionRequestResult.Cooldown;
            if (!IsMode(target)) return DimensionRequestResult.InvalidTarget;
            if (target == CurrentDimension) return DimensionRequestResult.SameDimension;
            var condition = ValidateGround(target, out support, out depth);
            if (condition != DimensionRequestResult.Accepted) return condition;
            return ExecutorAvailable ? DimensionRequestResult.Accepted : DimensionRequestResult.ExecutorUnavailable;
        }

        private DimensionRequestResult ValidateGround(DimensionMode target, out SupportSurface support,
            out float? depth)
        {
            var ground = readGround();
            support = ground.SupportSurface;
            depth = null;
            if (!ground.IsGrounded) return DimensionRequestResult.NotGrounded;
            var collider = support.Collider;
            var source = support.SourceCollider;
            var identity = support.SourceIdentity;
            if (!support.IsValid || collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy
                || collider.isTrigger || source == null || !source.enabled || !source.gameObject.activeInHierarchy
                || source.isTrigger || identity == null || identity.SurfaceId.Length == 0
                || !identity.OwnsCollider(source))
                return DimensionRequestResult.InvalidSupportSurface;
            if (target == DimensionMode.Dimension3D)
            {
                if (!support.TryGetSourceDepth(out var value) || float.IsNaN(value) || float.IsInfinity(value))
                    return DimensionRequestResult.SourceDepthUnavailable;
                depth = value;
            }
            return DimensionRequestResult.Accepted;
        }

        public DimensionRequestResult RequestToggle() => RequestTransition(CurrentDimension == DimensionMode.Dimension3D
            ? DimensionMode.Dimension2D : DimensionMode.Dimension3D);

        public DimensionRequestResult RequestTransition(DimensionMode target)
        {
            Tick();
            LastRequestResult = Evaluate(target, out var support, out var depth);
            if (LastRequestResult != DimensionRequestResult.Accepted) return LastRequestResult;
            var transition = new DimensionTransition(++nextId, CurrentDimension, target, support, depth);
            ActiveTransition = transition;
            sourceIdentity = support.SourceIdentity;
            sourceCollider = support.SourceCollider;
            sourceId = sourceIdentity.SurfaceId;
            State = DimensionTransitionState.Transitioning;
            LastTransitionId = transition.Id;
            LastTransitionResult = DimensionRequestResult.Accepted;
            try { executor.BeginTransition(transition, Complete); }
            catch (Exception) { Abort(transition.Id, DimensionRequestResult.ExecutionFailed); }
            // A synchronous executor may already have completed or failed before Begin returns.
            return LastTransitionId == transition.Id && LastTransitionResult != DimensionRequestResult.Accepted
                ? LastTransitionResult : DimensionRequestResult.Accepted;
        }

        private void Complete(long id, DimensionExecutionResult result)
        {
            if (!ActiveTransition.HasValue || ActiveTransition.Value.Id != id) return;
            if (pendingAbort.HasValue) return;
            var transition = ActiveTransition.Value;
            if (result != DimensionExecutionResult.Succeeded)
            {
                Abort(id, result == DimensionExecutionResult.Cancelled
                    ? DimensionRequestResult.Cancelled : DimensionRequestResult.ExecutionFailed);
                return;
            }
            var transaction = executor as IDimensionTransitionTransaction;
            var condition = transaction != null ? transaction.ValidateCompletion(transition) : ValidateActiveTransition(id);
            if (condition != DimensionRequestResult.Accepted) { Abort(id, condition); return; }
            if (transaction != null && !transaction.TryCommit(id)) { Abort(id, DimensionRequestResult.ExecutionFailed); return; }
            CurrentDimension = transition.Target;
            ActiveTransition = null;
            LastRequestResult = LastTransitionResult = DimensionRequestResult.Succeeded;
            // A connected camera replaces the timer, including zero-duration cuts.
            cooldownUntil = RequestGate == null ? readTime() + CooldownSeconds : 0d;
            State = RequestGate == null && CooldownSeconds > 0f
                ? DimensionTransitionState.Cooldown : DimensionTransitionState.Ready;
            ClearSupport();
        }

        // Read-only revalidation for an executor's substeps; also used by final completion.
        public DimensionRequestResult ValidateActiveTransition(long id)
        {
            if (!enabled) return DimensionRequestResult.ControllerDisabled;
            if (!ActiveTransition.HasValue || ActiveTransition.Value.Id != id)
                return DimensionRequestResult.StaleTransition;
            var transition = ActiveTransition.Value;
            SupportSurface support = default;
            float? depth = null;
            var condition = ExecutorAvailable ? ValidateGround(transition.Target, out support, out depth)
                : DimensionRequestResult.ExecutorUnavailable;
            // Keep the captured original identity/depth, even if the same contact collider was rebound.
            if (condition == DimensionRequestResult.Accepted)
            {
                if (support.Collider != transition.Support.Collider || support.SourceCollider != sourceCollider
                    || support.SourceIdentity != sourceIdentity || sourceIdentity.SurfaceId != sourceId
                    || depth != transition.SourceDepth)
                    condition = DimensionRequestResult.SupportChanged;
            }
            return condition;
        }

        private void Abort(long id, DimensionRequestResult reason)
        {
            if (!ActiveTransition.HasValue || ActiveTransition.Value.Id != id) return;
            pendingAbort = pendingAbort ?? reason;
            if (executor is IDimensionTransitionTransaction transaction && !transaction.TryRollback(id)) return;
            // Invalidate before invoking external code: cancellation can synchronously call back.
            ActiveTransition = null;
            State = DimensionTransitionState.Ready;
            LastRequestResult = LastTransitionResult = pendingAbort.Value;
            pendingAbort = null;
            ClearSupport();
            try { executor?.CancelTransition(id); }
            catch (Exception) { /* The controller has already recovered; executor cleanup is its responsibility. */ }
        }

        private void ClearSupport() { sourceIdentity = null; sourceCollider = null; sourceId = null; }
        public void CancelTransition()
        {
            if (ActiveTransition.HasValue) Abort(ActiveTransition.Value.Id, DimensionRequestResult.Cancelled);
        }
        public void SetEnabled(bool value)
        {
            enabled = value;
            if (!value) CancelTransition();
        }
        public void Tick()
        {
            if (pendingAbort.HasValue && ActiveTransition.HasValue)
            {
                Abort(ActiveTransition.Value.Id, pendingAbort.Value);
                return;
            }
            if (ActiveTransition.HasValue && !ExecutorAvailable)
                Abort(ActiveTransition.Value.Id, DimensionRequestResult.ExecutorUnavailable);
            if (RequestGate == null && State == DimensionTransitionState.Cooldown && readTime() >= cooldownUntil)
                State = DimensionTransitionState.Ready;
        }
    }
}
