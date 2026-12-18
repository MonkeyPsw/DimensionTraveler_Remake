using UnityEngine;
using DimensionTraveler.World;

namespace DimensionTraveler.Grounding
{
    public readonly struct SupportSurface
    {
        private readonly bool contactExists;
        private readonly ProjectionColliderLink projectionLink;
        private readonly ProjectionSourceData projectionSource;
        public bool IsProjected { get; }
        public bool IsValid => contactExists && (!IsProjected || HasValidSourceMapping);
        public Collider Collider { get; }
        public string Id { get; }
        public string ColliderKey { get; }
        public bool HasExplicitId { get; }
        public Vector3 Normal { get; }
        public int SupportedSampleCount { get; }
        public int SampleCount { get; }
        public float SupportRatio => SampleCount > 0 ? (float)SupportedSampleCount / SampleCount : 0f;
        public float DepthDistance { get; }
        public Transform Transform => Collider != null ? Collider.transform : null;
        public bool HasValidSourceMapping => IsProjected && projectionLink != null
            && projectionLink.TryGetContactSource(out var current)
            && current.Identity == projectionSource.Identity
            && current.SourceCollider == projectionSource.SourceCollider && current.SourceId == Id
            && current.SourceDepth.Equals(projectionSource.SourceDepth);
        public Collider SourceCollider => IsProjected
            ? (HasValidSourceMapping ? projectionSource.SourceCollider : null) : Collider;
        public SupportSurfaceIdentity SourceIdentity => IsProjected
            ? (HasValidSourceMapping ? projectionSource.Identity : null)
            : (Collider != null ? Collider.GetComponent<SupportSurfaceIdentity>() : null);

        public bool TryGetSourceDepth(out float depth)
        {
            depth = 0f;
            if (IsProjected)
            {
                if (!HasValidSourceMapping) return false;
                depth = projectionSource.SourceDepth;
                return true;
            }
            var identity = SourceIdentity;
            return identity != null && identity.TryGetSourceDepth(out depth);
        }

        internal SupportSurface(Collider collider, string id, string colliderKey, bool hasExplicitId,
            Vector3 normal, int supportedSamples, int sampleCount, float depthDistance)
        {
            contactExists = collider != null;
            IsProjected = false;
            projectionLink = null;
            projectionSource = default;
            Collider = collider;
            Id = id;
            ColliderKey = colliderKey;
            HasExplicitId = hasExplicitId;
            Normal = normal;
            SampleCount = Mathf.Max(0, sampleCount);
            SupportedSampleCount = Mathf.Clamp(supportedSamples, 0, SampleCount);
            DepthDistance = float.IsNaN(depthDistance) ? float.PositiveInfinity : Mathf.Abs(depthDistance);
        }

        internal SupportSurface(Collider collider, ProjectionColliderLink link, ProjectionSourceData source,
            Vector3 normal, int supportedSamples, int sampleCount, float playerDepth)
            : this(collider, source.SourceId, SupportSurfaceIdentity.GetColliderKey(source.SourceCollider), true,
                normal, supportedSamples, sampleCount, Mathf.Abs(source.SourceCollider.bounds.center.x - playerDepth))
        {
            IsProjected = true;
            projectionLink = link;
            projectionSource = source;
        }
    }
}
