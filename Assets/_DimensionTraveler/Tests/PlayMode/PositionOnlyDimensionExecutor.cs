using System;
using DimensionTraveler.Dimension;
using DimensionTraveler.World;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    // Isolated test adapter. Intentionally never reports full transition success.
    [DefaultExecutionOrder(100)]
    public sealed class PositionOnlyDimensionExecutor : MonoBehaviour, IDimensionTransitionExecutor
    {
        public bool IsAvailable => isActiveAndEnabled;
        public bool AutoApply;
        public DimensionPositionPlacement Placement { get; private set; }
        public DimensionPositionPlan Plan { get; private set; }
        public DimensionPositionApplyResult LastApply { get; private set; }
        public DimensionPositionApplyResult LastRestore { get; private set; }
        public Action<long, DimensionExecutionResult> Completion { get; private set; }
        public long RequestId { get; private set; }
        public void Configure(DimensionController controller, WorldProjectionGenerator generator)
            => Placement = new DimensionPositionPlacement(controller, generator);
        public void BeginTransition(DimensionTransition transition, Action<long, DimensionExecutionResult> complete)
        {
            RequestId = transition.Id;
            Completion = complete;
            Plan = Placement.CalculateActive();
            if (!Plan.Success) Completion(RequestId, DimensionExecutionResult.Failed);
        }
        private void FixedUpdate()
        {
            if (AutoApply && Plan.Success && !Placement.AppliedTransitionId.HasValue) ApplyPendingAtPhysicsStep();
        }
        public DimensionPositionApplyResult ApplyPendingAtPhysicsStep()
        {
            LastApply = Placement.ApplyAtPhysicsStep(Plan);
            if (!LastApply.PositionApplied) Completion(RequestId, DimensionExecutionResult.Failed);
            return LastApply;
        }
        public void CancelTransition(long id)
        {
            if (id != RequestId) return;
            if (Placement.AppliedTransitionId == id) LastRestore = Placement.RollbackAtPhysicsStep(id);
            Plan = default;
        }
        public void FailAfterPlacement() => Completion(RequestId, DimensionExecutionResult.Failed);
        private void OnDisable()
        {
            if (Placement == null || Completion == null) return;
            CancelTransition(RequestId);
            Completion(RequestId, DimensionExecutionResult.Cancelled);
        }
    }
}
