using System;
using System.Collections.Generic;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using UnityEngine;

namespace DimensionTraveler.Dimension
{
    public readonly struct DimensionOverlapPair
    {
        public Collider Player { get; }
        public Collider Terrain { get; }
        internal DimensionOverlapPair(Collider player, Collider terrain) { Player = player; Terrain = terrain; }
    }
    public enum DimensionPositionFailure
    {
        None, InvalidTransition, BodyUnavailable, InvalidPosition, InvalidSupport,
        WrongSupportKind, SourceUnavailable, SourceDepthUnavailable, ProjectionUnavailable,
        UnsupportedTerrain, UnsupportedPlayerShape, OutsideSupport, StalePlan,
        AlreadyApplied, ApplyFailed, RestoreFailed
    }

    // One allowed original/target pair, captured at the planned landing footprint. Sharing an
    // Identity alone does not make every Collider on that object a transition support target.
    public readonly struct DimensionSupportTarget
    {
        public ProjectionSourceData Source { get; }
        public Collider Collider { get; }
        internal DimensionSupportTarget(ProjectionSourceData source, Collider collider)
        { Source = source; Collider = collider; }
    }

    // A short-lived calculation, never permission to commit a game dimension.
    public readonly struct DimensionPositionPlan
    {
        private readonly bool calculated;
        private readonly DimensionPositionFailure failure;
        public bool Success => calculated && failure == DimensionPositionFailure.None;
        public DimensionPositionFailure Failure => calculated ? failure : DimensionPositionFailure.InvalidTransition;
        public DimensionTransition Transition { get; }
        public DimensionMode From => Transition.From;
        public DimensionMode Target => Transition.Target;
        public long TransitionId => Transition.Id;
        public Vector3 PreviousPosition { get; }
        public Vector3 TargetPosition { get; }
        public string SourceId => Source.SourceId;
        public Collider SourceCollider => Source.SourceCollider;
        public float SourceDepth => Source.SourceDepth;
        public SupportSurface Support => Transition.Support;
        public Collider TargetSupport { get; }
        public IReadOnlyList<DimensionSupportTarget> TargetSupports { get; }
        public IReadOnlyList<Collider> OverlappingColliders { get; }
        public IReadOnlyList<DimensionOverlapPair> OverlapPairs { get; }
        internal Rigidbody Body { get; }
        internal Quaternion Rotation { get; }
        internal ProjectionSourceData Source { get; }

        internal DimensionPositionPlan(DimensionTransition transition, Rigidbody body, Vector3 previous,
            Vector3 target, ProjectionSourceData source, Collider targetSupport, Collider[] overlaps,
            DimensionPositionFailure reason, DimensionOverlapPair[] pairs = null,
            DimensionSupportTarget[] targetSupports = null)
        {
            calculated = true;
            failure = reason;
            Transition = transition;
            Body = body;
            Rotation = body != null ? body.rotation : Quaternion.identity;
            PreviousPosition = previous;
            TargetPosition = target;
            Source = source;
            TargetSupport = targetSupport;
            TargetSupports = Array.AsReadOnly(targetSupports ?? Array.Empty<DimensionSupportTarget>());
            OverlappingColliders = Array.AsReadOnly(overlaps ?? Array.Empty<Collider>());
            OverlapPairs = Array.AsReadOnly(pairs ?? Array.Empty<DimensionOverlapPair>());
        }
    }

    public readonly struct DimensionPositionApplyResult
    {
        public bool PositionApplied { get; }
        public bool Restored { get; }
        public DimensionPositionFailure Failure { get; }
        public long TransitionId { get; }
        public IReadOnlyList<Collider> OverlappingColliders { get; }
        internal DimensionPositionApplyResult(long id, bool applied, bool restored,
            DimensionPositionFailure failure, IReadOnlyList<Collider> overlaps = null)
        {
            TransitionId = id;
            PositionApplied = applied;
            Restored = restored;
            Failure = failure;
            OverlappingColliders = overlaps ?? Array.AsReadOnly(Array.Empty<Collider>());
        }
    }
}
