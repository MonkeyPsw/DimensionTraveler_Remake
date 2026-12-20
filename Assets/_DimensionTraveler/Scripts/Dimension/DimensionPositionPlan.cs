using System;
using System.Collections.Generic;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using UnityEngine;

namespace DimensionTraveler.Dimension
{
    public enum DimensionPositionFailure
    {
        None, InvalidTransition, BodyUnavailable, InvalidPosition, InvalidSupport,
        WrongSupportKind, SourceUnavailable, SourceDepthUnavailable, ProjectionUnavailable,
        UnsupportedTerrain, UnsupportedPlayerShape, OutsideSupport, StalePlan,
        AlreadyApplied, ApplyFailed, RestoreFailed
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
        public IReadOnlyList<Collider> OverlappingColliders { get; }
        internal Rigidbody Body { get; }
        internal Quaternion Rotation { get; }
        internal ProjectionSourceData Source { get; }

        internal DimensionPositionPlan(DimensionTransition transition, Rigidbody body, Vector3 previous,
            Vector3 target, ProjectionSourceData source, Collider targetSupport, Collider[] overlaps,
            DimensionPositionFailure reason)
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
            OverlappingColliders = Array.AsReadOnly(overlaps ?? Array.Empty<Collider>());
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
