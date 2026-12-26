using System;
using DimensionTraveler.World;
using UnityEngine;

namespace DimensionTraveler.Dimension
{
    // Position substep only. Its owner must roll back on cancellation/failure/disable.
    // Call Apply/Rollback at a physics boundary, after Motor and before simulation;
    // manual PhysicsScene users must replace the automatic Motor stage, as with Motor.Simulate.
    public sealed class DimensionPositionPlacement
    {
        private readonly DimensionController controller;
        private readonly WorldProjectionGenerator generator;
        private readonly Rigidbody body;
        private long lastAppliedId;
        private BodySnapshot? snapshot;
        public long? AppliedTransitionId => snapshot.HasValue ? (long?)lastAppliedId : null;

        private readonly struct BodySnapshot
        {
            public readonly Vector3 Position, Velocity, AngularVelocity;
            public readonly Quaternion Rotation;
            public readonly RigidbodyConstraints Constraints;
            public readonly bool Sleeping;
            public BodySnapshot(Rigidbody body)
            {
                Position = body.position;
                Rotation = body.rotation;
                Velocity = body.linearVelocity;
                AngularVelocity = body.angularVelocity;
                Constraints = body.constraints;
                Sleeping = body.IsSleeping();
            }
        }

        public DimensionPositionPlacement(DimensionController controller, WorldProjectionGenerator generator)
        {
            this.controller = controller;
            this.generator = generator;
            body = controller != null ? controller.GetComponent<Rigidbody>() : null;
        }

        public DimensionPositionPlan CalculateActive()
        {
            var transition = controller != null ? controller.ActiveTransition : null;
            if (!transition.HasValue || controller.ValidateActiveTransition(transition.Value.Id) != DimensionRequestResult.Accepted)
                return default;
            return DimensionPositionCalculator.Calculate(transition.Value, body, generator);
        }

        public DimensionPositionApplyResult ApplyAtPhysicsStep(DimensionPositionPlan plan)
        {
            DimensionPositionApplyResult Fail(DimensionPositionFailure failure) => new DimensionPositionApplyResult(
                plan.TransitionId, false, false, failure);
            if (body == null || !body.gameObject.activeInHierarchy) return Fail(DimensionPositionFailure.BodyUnavailable);
            if (!plan.Success) return Fail(plan.Failure);
            if (snapshot.HasValue || plan.TransitionId <= lastAppliedId) return Fail(DimensionPositionFailure.AlreadyApplied);
            if (controller == null || controller.ValidateActiveTransition(plan.TransitionId) != DimensionRequestResult.Accepted)
                return Fail(DimensionPositionFailure.InvalidTransition);
            if (plan.Body != body || body.position != plan.PreviousPosition || body.rotation != plan.Rotation)
                return Fail(DimensionPositionFailure.StalePlan);
            var current = CalculateActive();
            if (!current.Success) return Fail(current.Failure);
            if (current.Source.Identity != plan.Source.Identity || current.SourceCollider != plan.SourceCollider
                || current.SourceId != plan.SourceId || current.SourceDepth != plan.SourceDepth
                || current.TargetSupport != plan.TargetSupport || current.TargetPosition != plan.TargetPosition)
                return Fail(DimensionPositionFailure.StalePlan);
            if (!DimensionPositionCalculator.Finite(body.linearVelocity)
                || !DimensionPositionCalculator.Finite(body.angularVelocity)) return Fail(DimensionPositionFailure.InvalidPosition);
            snapshot = new BodySnapshot(body);
            lastAppliedId = plan.TransitionId;
            try
            {
                Teleport(current.TargetPosition, snapshot.Value);
                if (!body.position.Equals(current.TargetPosition) || !body.linearVelocity.Equals(snapshot.Value.Velocity)
                    || !body.angularVelocity.Equals(snapshot.Value.AngularVelocity)
                    || body.constraints != snapshot.Value.Constraints)
                    throw new InvalidOperationException("Position substep verification failed.");
                return new DimensionPositionApplyResult(plan.TransitionId, true, false,
                    DimensionPositionFailure.None, current.OverlappingColliders);
            }
            catch (Exception)
            {
                var restored = RollbackAtPhysicsStep(plan.TransitionId);
                return new DimensionPositionApplyResult(plan.TransitionId, false, restored.Restored,
                    restored.Restored ? DimensionPositionFailure.ApplyFailed : DimensionPositionFailure.RestoreFailed);
            }
        }

        public DimensionPositionApplyResult RollbackAtPhysicsStep(long id)
        {
            if (!snapshot.HasValue || id != lastAppliedId)
                return new DimensionPositionApplyResult(id, false, false, DimensionPositionFailure.InvalidTransition);
            if (body == null || body.isKinematic)
                return new DimensionPositionApplyResult(id, false, false, DimensionPositionFailure.RestoreFailed);
            try
            {
                var saved = snapshot.Value;
                Teleport(saved.Position, saved);
                if (!body.position.Equals(saved.Position) || !body.linearVelocity.Equals(saved.Velocity)
                    || !body.angularVelocity.Equals(saved.AngularVelocity) || body.rotation != saved.Rotation)
                    return new DimensionPositionApplyResult(id, false, false, DimensionPositionFailure.RestoreFailed);
                if (saved.Sleeping) body.Sleep();
                snapshot = null;
                return new DimensionPositionApplyResult(id, false, true, DimensionPositionFailure.None);
            }
            catch (Exception)
            {
                return new DimensionPositionApplyResult(id, false, false, DimensionPositionFailure.RestoreFailed);
            }
        }

        internal bool CommitAtPhysicsStep(long id)
        {
            if (!snapshot.HasValue || id != lastAppliedId) return false;
            snapshot = null;
            return true;
        }

        private void Teleport(Vector3 position, BodySnapshot saved)
        {
            // Release/re-anchor only the depth constraint. MovePosition is continuous movement;
            // dimension alignment is a teleport of the native Rigidbody pose.
            body.constraints = saved.Constraints & ~RigidbodyConstraints.FreezePositionX;
            try
            {
                body.position = position;
                body.rotation = saved.Rotation;
                // Unity 6000.7 constraint changes read the published Transform pose. Publish
                // native pose first or restoring FreezePositionX can restore the old depth.
                body.PublishTransform();
            }
            finally { body.constraints = saved.Constraints; }
            body.linearVelocity = saved.Velocity;
            body.angularVelocity = saved.AngularVelocity;
        }
    }
}
