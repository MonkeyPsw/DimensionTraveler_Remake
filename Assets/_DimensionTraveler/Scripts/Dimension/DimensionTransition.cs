using System;
using DimensionTraveler.Grounding;

namespace DimensionTraveler.Dimension
{
    // Optional presentation gate. It reports live state; it never queues a request.
    public interface IDimensionTransitionRequestGate
    {
        bool IsBlockingRequests { get; }
    }

    public enum DimensionMode { Dimension3D, Dimension2D }
    public enum DimensionTransitionState { Ready, Transitioning, Cooldown }

    public enum DimensionRequestResult
    {
        None, Accepted, NotGrounded, InvalidSupportSurface, SourceDepthUnavailable,
        AlreadyTransitioning, Cooldown, SameDimension, ExecutionFailed, Cancelled,
        ExecutorUnavailable, ControllerDisabled, InvalidTarget, SupportChanged, Succeeded, StaleTransition
    }

    public enum DimensionExecutionResult { Succeeded, Failed, Cancelled }

    public readonly struct DimensionTransition
    {
        public long Id { get; }
        public DimensionMode From { get; }
        public DimensionMode Target { get; }
        public SupportSurface Support { get; }
        public float? SourceDepth { get; }

        internal DimensionTransition(long id, DimensionMode from, DimensionMode target,
            SupportSurface support, float? sourceDepth)
        {
            Id = id;
            From = from;
            Target = target;
            Support = support;
            SourceDepth = sourceDepth;
        }
    }

    // Implementations report once on Unity's main thread, including failure/cancellation.
    // Cancel must release any work owned by this request. Late callbacks are safe to ignore.
    public interface IDimensionTransitionExecutor
    {
        bool IsAvailable { get; }
        void BeginTransition(DimensionTransition transition, Action<long, DimensionExecutionResult> complete);
        void CancelTransition(long transitionId);
    }

    // Optional physical transaction contract. Legacy/test executors retain the original
    // same-contact completion rule. Rollback must finish before the session leaves Transitioning.
    public interface IDimensionTransitionTransaction
    {
        DimensionRequestResult ValidateCompletion(DimensionTransition transition);
        bool TryCommit(long transitionId);
        bool TryRollback(long transitionId);
    }
}
