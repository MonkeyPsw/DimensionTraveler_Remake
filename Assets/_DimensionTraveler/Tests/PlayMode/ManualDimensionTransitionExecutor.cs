using System;
using DimensionTraveler.Dimension;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    // Test-only acknowledgement. Performs no movement, collision, or camera work.
    public sealed class ManualDimensionTransitionExecutor : MonoBehaviour, IDimensionTransitionExecutor
    {
        public bool IsAvailable => isActiveAndEnabled;
        public int Starts { get; private set; }
        public int Cancels { get; private set; }
        public DimensionTransition Request { get; private set; }
        public Action<long, DimensionExecutionResult> Completion { get; private set; }
        public void BeginTransition(DimensionTransition transition, Action<long, DimensionExecutionResult> complete)
        {
            Starts++;
            Request = transition;
            Completion = complete;
        }
        public void CancelTransition(long id) => Cancels++;
        public void Finish(DimensionExecutionResult result = DimensionExecutionResult.Succeeded)
            => Completion(Request.Id, result);
    }
}
