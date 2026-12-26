using System;
using DimensionTraveler.Grounding;
using DimensionTraveler.Player;
using DimensionTraveler.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DimensionTraveler.Dimension
{
    [DisallowMultipleComponent, DefaultExecutionOrder(100)]
    [RequireComponent(typeof(DimensionController), typeof(PlayerMotor), typeof(DimensionOverlapExceptions))]
    public sealed class DimensionPhysicsTransition : MonoBehaviour, IDimensionTransitionExecutor, IDimensionTransitionTransaction
    {
        [SerializeField] private WorldProjectionGenerator projectionGenerator;
        [SerializeField, Min(1)] private int contactWaitSteps = 8;
        [Tooltip("Optional presentation-owned movement reference. Unassigned keeps the Task 016 axis policy.")]
        [SerializeField] private MonoBehaviour velocityPolicy;
        private DimensionController controller;
        private Rigidbody body;
        private GroundDetector detector;
        private PlayerMotor motor;
        private DimensionOverlapExceptions exceptions;
        private DimensionPositionPlacement placement;
        private IDisposable collisionLease, contactRegistration;
        private ProjectionPlayerCollisionMode.Snapshot previousFilters;
        private GroundGeometryMode previousGeometry;
        private WorldProjectionGenerator previousGenerator;
        private PlayerMovementMode previousMovement;
        private RigidbodyConstraints expectedConstraints;
        private DimensionTransition? pending;
        private DimensionPositionPlan plan;
        private Action<long, DimensionExecutionResult> completion;
        private bool applied, initialized, createdRegistration;
        private Vector3? velocityOnCommit;
        private MonoBehaviour velocityOwner;
        private int waitingSteps;
        public bool AutomaticPhysicsSteps { get; set; } = true;
        public bool IsAvailable => isActiveAndEnabled && initialized && projectionGenerator != null
            && projectionGenerator.isActiveAndEnabled;
        public string LastFailure { get; private set; }
        public DimensionPositionPlan CurrentPlan => plan;
        public bool HasAppliedPhysics => applied;

        private void Awake()
        {
            controller = GetComponent<DimensionController>();
            body = GetComponent<Rigidbody>();
            detector = GetComponent<GroundDetector>();
            motor = GetComponent<PlayerMotor>();
            exceptions = GetComponent<DimensionOverlapExceptions>();
            placement = new DimensionPositionPlacement(controller, projectionGenerator);
        }
        private void OnEnable()
        {
            if (initialized || projectionGenerator == null || body == null) return;
            if (!projectionGenerator.isActiveAndEnabled
                || projectionGenerator.gameObject.scene.GetPhysicsScene() != body.gameObject.scene.GetPhysicsScene())
            { LastFailure = "Projection owner must be active in the player's PhysicsScene."; return; }
            if (controller.CurrentDimension == DimensionMode.Dimension2D && Mathf.Abs(body.position.x) > 0.0001f)
            { LastFailure = "Initial 2D spawn must be on X=0."; return; }
            try
            {
                if (projectionGenerator.Mapping == null && !projectionGenerator.RefreshProjections()) return;
                collisionLease = projectionGenerator.AcquireProjectionCollisions();
                var projected = controller.CurrentDimension == DimensionMode.Dimension2D;
                if (!ProjectionPlayerCollisionMode.Apply(body, projected, ProjectionPlayerCollisionMode.RuntimePriority)) throw new InvalidOperationException("Missing projection layer.");
                detector.ConfigureGeometry(projected ? GroundGeometryMode.Projected : GroundGeometryMode.Original,
                    projected ? projectionGenerator : null);
                motor.MovementMode = projected ? PlayerMovementMode.TwoD : PlayerMovementMode.ThreeD;
                ApplyDepthConstraint(projected);
                if (projected) contactRegistration = projectionGenerator.RegisterProjectionPlayer(body);
                exceptions.CommitMode(projected, projectionGenerator);
                initialized = true;
            }
            catch (Exception error)
            {
                LastFailure = error.Message;
                contactRegistration?.Dispose(); contactRegistration = null;
                collisionLease?.Dispose(); collisionLease = null;
            }
        }

        public void BeginTransition(DimensionTransition transition, Action<long, DimensionExecutionResult> complete)
        {
            if (!IsAvailable || pending.HasValue) throw new InvalidOperationException("Physical executor is unavailable or busy.");
            pending = transition;
            completion = complete;
            applied = false;
            waitingSteps = 0;
            LastFailure = null;
            velocityOnCommit = null; velocityOwner = null;
        }
        private void FixedUpdate() { if (AutomaticPhysicsSteps) ProcessPhysicsStep(); }
        public void ProcessPhysicsStep()
        {
            if (!pending.HasValue) return;
            var request = pending.Value;
            if (!applied)
            {
                try
                {
                    plan = placement.CalculateActive();
                    if (!plan.Success) throw new InvalidOperationException("Position calculation: " + plan.Failure);
                    previousFilters = ProjectionPlayerCollisionMode.Capture(body);
                    previousGeometry = detector.GeometryMode;
                    previousGenerator = detector.ProjectionGenerator;
                    previousMovement = motor.MovementMode;
                    motor.IsTransitionSuspended = true;
                    exceptions.BeginTransaction();
                    foreach (var pair in plan.OverlapPairs)
                    {
                        if (!ProjectionPlayerCollisionMode.CanCollideInTarget(pair.Player, pair.Terrain,
                            request.Target == DimensionMode.Dimension2D, projectionGenerator)) continue;
                        if (!exceptions.TryRegister(pair, request.Id, plan.TargetSupport, plan.TargetPosition - body.position))
                            throw new InvalidOperationException("Overlap pair registration failed.");
                    }
                    var result = placement.ApplyAtPhysicsStep(plan);
                    if (!result.PositionApplied) throw new InvalidOperationException("Position application: " + result.Failure);
                    applied = true;
                    if (velocityPolicy != null && velocityPolicy.isActiveAndEnabled
                        && velocityPolicy is IDimensionVelocityPolicy policy && policy.IsAvailable)
                    {
                        var converted = policy.ReinterpretVelocity(request, body.linearVelocity, motor.MaximumMoveSpeed);
                        if (!DimensionPositionCalculator.Finite(converted)) throw new InvalidOperationException("Invalid transition velocity.");
                        velocityOnCommit = converted; velocityOwner = velocityPolicy;
                    }
                    var projected = request.Target == DimensionMode.Dimension2D;
                    if (!projectionGenerator.SetProjectionCollisionsEnabled(true)
                        || !ProjectionPlayerCollisionMode.Apply(body, projected, ProjectionPlayerCollisionMode.RuntimePriority))
                        throw new InvalidOperationException("Collision mode application failed.");
                    motor.MovementMode = projected ? PlayerMovementMode.TwoD : PlayerMovementMode.ThreeD;
                    ApplyDepthConstraint(projected);
                    expectedConstraints = body.constraints;
                    if (projected && contactRegistration == null)
                    {
                        contactRegistration = projectionGenerator.RegisterProjectionPlayer(body);
                        createdRegistration = true;
                    }
                    detector.ConfigureGeometry(projected ? GroundGeometryMode.Projected : GroundGeometryMode.Original,
                        projected ? projectionGenerator : null);
                    body.WakeUp();
                    // The next actual simulation must supply new target-mode contacts.
                    return;
                }
                catch (Exception error) { Fail(error.Message); return; }
            }
            if (!IsAvailable || !plan.Source.IsAvailable || plan.TargetSupport == null || !plan.TargetSupport.enabled)
            { Fail("Target geometry or executor became unavailable."); return; }
            var validation = ValidateCompletion(request);
            if (validation == DimensionRequestResult.Accepted)
            {
                completion(request.Id, DimensionExecutionResult.Succeeded);
                return;
            }
            if (++waitingSteps >= Mathf.Max(1, contactWaitSteps)) Fail("Target physics/contact validation: " + validation);
        }

        private void ApplyDepthConstraint(bool projected)
        {
            body.PublishTransform();
            body.constraints = projected ? body.constraints | RigidbodyConstraints.FreezePositionX
                : body.constraints & ~RigidbodyConstraints.FreezePositionX;
            if (projected)
            {
                var velocity = body.linearVelocity;
                velocity.x = 0f; // Interim axis constraint only; final speed/direction policy belongs to Task 017.
                body.linearVelocity = velocity;
            }
        }
        public DimensionRequestResult ValidateCompletion(DimensionTransition transition)
        {
            if (!pending.HasValue || pending.Value.Id != transition.Id || !applied
                || !controller.ActiveTransition.HasValue || controller.ActiveTransition.Value.Id != transition.Id
                || plan.TransitionId != transition.Id || pending.Value.From != transition.From
                || pending.Value.Target != transition.Target)
                return DimensionRequestResult.StaleTransition;
            if (!IsAvailable || !plan.Source.IsAvailable || !projectionGenerator.CollisionsEnabled)
                return DimensionRequestResult.ExecutorUnavailable;
            var projected = transition.Target == DimensionMode.Dimension2D;
            if (body == null || body.isKinematic || !body.detectCollisions
                || !DimensionPositionCalculator.Finite(body.position)
                || !DimensionPositionCalculator.Finite(body.linearVelocity)
                || !DimensionPositionCalculator.Finite(body.angularVelocity)
                || body.constraints != expectedConstraints
                || !ProjectionPlayerCollisionMode.Matches(body, projected, ProjectionPlayerCollisionMode.RuntimePriority)
                || motor.MovementMode != (projected ? PlayerMovementMode.TwoD : PlayerMovementMode.ThreeD)
                || detector.GeometryMode != (projected ? GroundGeometryMode.Projected : GroundGeometryMode.Original)
                || (projected && (detector.ProjectionGenerator != projectionGenerator || Mathf.Abs(body.position.x) > 0.0001f))
                || (!projected && Mathf.Abs(body.position.x - plan.SourceDepth) > 0.0001f)
                || ((body.constraints & RigidbodyConstraints.FreezePositionX) != 0) != projected)
                return DimensionRequestResult.ExecutionFailed;
            var ground = detector.State;
            if (!ground.IsGrounded) return DimensionRequestResult.NotGrounded;
            // Keep the anchor valid, even if a different planned Collider on the same original
            // object supplies contact. A representative selected from another platform is fine;
            // actual support exclusively outside this captured plan is still SupportChanged.
            if (!MatchesTarget(new DimensionSupportTarget(plan.Source, plan.TargetSupport), projected))
                return DimensionRequestResult.SupportChanged;
            var targetContact = false;
            foreach (var target in plan.TargetSupports)
                if (MatchesTarget(target, projected) && detector.HasCurrentSupportContact(target.Collider))
                { targetContact = true; break; }
            if (!targetContact) return DimensionRequestResult.SupportChanged;
            foreach (var pair in plan.OverlapPairs)
                if (pair.Player != null && pair.Terrain != null
                    && ProjectionPlayerCollisionMode.CanCollideInTarget(pair.Player, pair.Terrain, projected, projectionGenerator)
                    && DimensionPositionCalculator.PairOverlaps(pair.Player, pair.Terrain, Vector3.zero)
                    && !Physics.GetIgnoreCollision(pair.Player, pair.Terrain)) return DimensionRequestResult.ExecutionFailed;
            return DimensionRequestResult.Accepted;
        }

        private bool MatchesTarget(DimensionSupportTarget target, bool projected)
        {
            var source = target.Source;
            if (!source.IsAvailable || source.Identity != plan.Source.Identity || source.SourceId != plan.SourceId
                || source.SourceDepth != plan.SourceDepth || target.Collider == null || !target.Collider.enabled
                || !target.Collider.gameObject.activeInHierarchy || target.Collider.isTrigger
                || projectionGenerator.Mapping == null
                || !projectionGenerator.Mapping.TryGetSourceData(source.SourceCollider, out var current)
                || current.Identity != source.Identity || current.SourceId != source.SourceId
                || current.SourceDepth != source.SourceDepth
                || !projectionGenerator.TryGetProjection(source.SourceCollider, out var representation)
                || !representation.TryGetComponent<ProjectionColliderLink>(out var link)
                || link.Owner != projectionGenerator || !link.TryGetContactSource(out var linked)
                || linked.SourceCollider != source.SourceCollider || linked.Identity != source.Identity
                || linked.SourceId != source.SourceId || linked.SourceDepth != source.SourceDepth) return false;
            return target.Collider == (projected ? (Collider)representation : source.SourceCollider);
        }
        public bool TryCommit(long id)
        {
            if (!pending.HasValue || pending.Value.Id != id || !placement.CommitAtPhysicsStep(id)) return false;
            // New 3D X velocity must not move the body away from its verified source depth
            // during contact validation. Commit horizontal intent once, retaining current Y
            // after actual gravity/contact resolution. Rollback keeps the original snapshot.
            if (velocityOnCommit.HasValue && velocityOwner != null && velocityOwner.isActiveAndEnabled
                && velocityOwner is IDimensionVelocityPolicy policy && policy.IsAvailable)
            {
                var velocity = velocityOnCommit.Value;
                body.linearVelocity = new Vector3(velocity.x, body.linearVelocity.y, velocity.z);
            }
            velocityOnCommit = null; velocityOwner = null;
            var projected = pending.Value.Target == DimensionMode.Dimension2D;
            if (!projected) { contactRegistration?.Dispose(); contactRegistration = null; }
            createdRegistration = false;
            exceptions.CommitMode(projected, projectionGenerator);
            previousFilters = null;
            pending = null;
            completion = null;
            applied = false;
            motor.IsTransitionSuspended = false;
            return true;
        }
        private void Fail(string reason)
        {
            LastFailure = reason;
            var id = pending.Value.Id;
            completion(id, DimensionExecutionResult.Failed); // Session calls TryRollback before exposing Ready.
        }
        public bool TryRollback(long id)
        {
            if (!pending.HasValue || pending.Value.Id != id) return true;
            if (placement.AppliedTransitionId == id && !placement.RollbackAtPhysicsStep(id).Restored)
            {
                if (body != null) { LastFailure = "Rigidbody rollback incomplete."; return false; }
            }
            previousFilters?.Restore();
            if (previousFilters != null)
            {
                motor.MovementMode = previousMovement;
                detector.ConfigureGeometry(previousGeometry, previousGenerator);
            }
            exceptions.RollbackRequest(id);
            exceptions.EndRollback();
            if (createdRegistration) { contactRegistration?.Dispose(); contactRegistration = null; }
            createdRegistration = false;
            previousFilters = null;
            pending = null;
            completion = null;
            applied = false;
            if (motor != null) motor.IsTransitionSuspended = false;
            velocityOnCommit = null; velocityOwner = null;
            return true;
        }
        public void CancelTransition(long id) => TryRollback(id);
        private void OnDisable()
        {
            if (pending.HasValue) controller.CancelTransition();
        }
        private void OnDestroy()
        {
            contactRegistration?.Dispose();
            collisionLease?.Dispose();
        }
    }
}
