using DimensionTraveler.Grounding;
using UnityEngine;

namespace DimensionTraveler.World
{
    /// <summary>A read-only snapshot for one original Collider. No physical shape is created.</summary>
    public readonly struct ProjectionSourceData
    {
        public string SourceId { get; }
        public SupportSurfaceIdentity Identity { get; }
        public Collider SourceCollider { get; }
        public GameObject SourceObject => Identity != null ? Identity.SourceObject : null;
        public float SourceDepth { get; }
        // World X=0; projection removes X and preserves world Y/Z.
        public Plane ProjectionPlane => new Plane(Vector3.right, Vector3.zero);

        // ID/depth edits invalidate old snapshots. Query the mapping again to obtain current data.
        public bool IsValid => Identity != null && Identity.SurfaceId == SourceId
            && Identity.OwnsCollider(SourceCollider)
            && Identity.TryGetSourceDepth(out var currentDepth) && currentDepth.Equals(SourceDepth);

        public bool IsAvailable => IsValid && SourceCollider.enabled
            && SourceCollider.gameObject.activeInHierarchy && !SourceCollider.isTrigger;

        private ProjectionSourceData(SupportSurfaceIdentity identity, Collider collider, float depth)
        {
            SourceId = identity.SurfaceId;
            Identity = identity;
            SourceCollider = collider;
            SourceDepth = depth;
        }

        /// <summary>Checks local ownership/metadata. World-scope uniqueness belongs to ProjectionMapping.</summary>
        public static bool TryCreate(SupportSurfaceIdentity identity, Collider collider,
            out ProjectionSourceData data)
        {
            data = default;
            if (identity == null || identity.SurfaceId.Length == 0 || !identity.OwnsCollider(collider)
                || !identity.TryGetSourceDepth(out var depth))
                return false;
            data = new ProjectionSourceData(identity, collider, depth);
            return true;
        }
    }
}
