using System;
using System.Collections.Generic;
using DimensionTraveler.Grounding;
using UnityEngine;

namespace DimensionTraveler.World
{
    public enum ProjectionSourceStatus
    {
        Valid,
        MissingId,
        NotFound,
        DuplicateId,
        InvalidSource
    }

    /// <summary>
    /// Explicit, small world scope, including inactive sources. No automatic registration or global cache.
    /// Rebuild when the set of source objects changes. Metadata and Collider state are read on each query.
    /// </summary>
    public sealed class ProjectionMapping
    {
        private readonly List<SupportSurfaceIdentity> sources = new List<SupportSurfaceIdentity>();
        private readonly Dictionary<Collider, ProjectionSourceData[]> projections
            = new Dictionary<Collider, ProjectionSourceData[]>();

        public ProjectionMapping(IEnumerable<SupportSurfaceIdentity> sourceIdentities)
        {
            if (sourceIdentities == null)
                throw new ArgumentNullException(nameof(sourceIdentities));
            foreach (var source in sourceIdentities)
                if (source != null && !sources.Contains(source))
                    sources.Add(source);
        }

        public ProjectionSourceStatus GetSourceStatus(string sourceId, out SupportSurfaceIdentity source)
        {
            source = null;
            if (string.IsNullOrWhiteSpace(sourceId))
                return ProjectionSourceStatus.MissingId;
            var id = sourceId.Trim();
            SupportSurfaceIdentity match = null;
            foreach (var candidate in sources)
            {
                if (candidate == null || !StringComparer.Ordinal.Equals(candidate.SurfaceId, id))
                    continue;
                // Even an inactive or malformed duplicate blocks resolution. Never pick the first depth.
                if (match != null)
                    return ProjectionSourceStatus.DuplicateId;
                match = candidate;
            }
            if (match == null)
                return ProjectionSourceStatus.NotFound;
            if (!match.IsProjectionSourceValid)
                return ProjectionSourceStatus.InvalidSource;
            source = match;
            return ProjectionSourceStatus.Valid;
        }

        public bool TryGetSourceDepth(string sourceId, out float depth)
        {
            depth = 0f;
            return GetSourceStatus(sourceId, out var source) == ProjectionSourceStatus.Valid
                && source.TryGetSourceDepth(out depth);
        }

        public bool TryGetSourceColliders(string sourceId, out IReadOnlyList<Collider> colliders)
        {
            colliders = Array.Empty<Collider>();
            if (GetSourceStatus(sourceId, out var source) != ProjectionSourceStatus.Valid)
                return false;
            colliders = Array.AsReadOnly(source.GetSourceColliders());
            return true;
        }

        public bool TryGetSourceData(Collider collider, out ProjectionSourceData data)
        {
            data = default;
            if (collider == null)
                return false;
            var identity = collider.GetComponent<SupportSurfaceIdentity>();
            return identity != null
                && GetSourceStatus(identity.SurfaceId, out var registered) == ProjectionSourceStatus.Valid
                && registered == identity && ProjectionSourceData.TryCreate(identity, collider, out data);
        }

        /// <summary>
        /// Binds an existing representation token only. No Collider is generated or modified.
        /// One representation may name several original Colliders/identities. Replacement is atomic.
        /// </summary>
        public bool TryBindProjection(Collider representation, IEnumerable<Collider> sourceColliders)
        {
            if (representation == null || sourceColliders == null
                || representation.GetComponent<SupportSurfaceIdentity>() != null)
                return false;
            var validated = new List<Collider>();
            foreach (var collider in sourceColliders)
            {
                if (collider == representation || !TryGetSourceData(collider, out _))
                    return false;
                if (!validated.Contains(collider))
                    validated.Add(collider);
            }
            if (validated.Count == 0)
                return false;
            validated.Sort((a, b) =>
            {
                var id = StringComparer.Ordinal.Compare(a.GetComponent<SupportSurfaceIdentity>().SurfaceId,
                    b.GetComponent<SupportSurfaceIdentity>().SurfaceId);
                return id != 0 ? id : StringComparer.Ordinal.Compare(
                    SupportSurfaceIdentity.GetColliderKey(a), SupportSurfaceIdentity.GetColliderKey(b));
            });
            var snapshots = new ProjectionSourceData[validated.Count];
            for (var i = 0; i < validated.Count; i++)
                TryGetSourceData(validated[i], out snapshots[i]);
            projections[representation] = snapshots;
            return true;
        }

        public bool TryGetProjectionSources(Collider representation, out IReadOnlyList<ProjectionSourceData> data)
        {
            data = Array.Empty<ProjectionSourceData>();
            if (representation == null || !projections.TryGetValue(representation, out var snapshots))
                return false;
            var current = new ProjectionSourceData[snapshots.Length];
            for (var i = 0; i < snapshots.Length; i++)
                if (!snapshots[i].IsValid || !TryGetSourceData(snapshots[i].SourceCollider, out current[i])
                    || current[i].Identity != snapshots[i].Identity)
                    return false;
            data = Array.AsReadOnly(current);
            return true;
        }

        public bool UnbindProjection(Collider representation) => !ReferenceEquals(representation, null)
            && projections.Remove(representation);

        // Reverse lookup derives from the same validated bindings, without a second registry.
        public bool TryGetProjections(Collider sourceCollider, out IReadOnlyList<Collider> representations)
        {
            representations = Array.Empty<Collider>();
            if (!TryGetSourceData(sourceCollider, out _))
                return false;
            var found = new List<Collider>();
            foreach (var entry in projections)
            {
                if (!TryGetProjectionSources(entry.Key, out var data))
                    continue;
                foreach (var candidate in data)
                    if (candidate.SourceCollider == sourceCollider)
                    {
                        found.Add(entry.Key);
                        break;
                    }
            }
            if (found.Count == 0)
                return false;
            found.Sort((a, b) => StringComparer.Ordinal.Compare(
                SupportSurfaceIdentity.GetColliderKey(a), SupportSurfaceIdentity.GetColliderKey(b)));
            representations = found.AsReadOnly();
            return true;
        }
    }
}
