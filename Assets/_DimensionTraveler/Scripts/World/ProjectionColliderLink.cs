using UnityEngine;

namespace DimensionTraveler.World
{
    // A local route to the owning generator, not another ID or source-data registry.
    [DisallowMultipleComponent]
    public sealed class ProjectionColliderLink : MonoBehaviour
    {
        private WorldProjectionGenerator owner;
        private BoxCollider representation;
        private GameObject ownedObject;
        public WorldProjectionGenerator Owner => owner;
        internal BoxCollider Representation => representation;
        internal GameObject OwnedObject => ownedObject;

        internal void Initialize(WorldProjectionGenerator generator, BoxCollider collider)
        {
            owner = generator;
            representation = collider;
            ownedObject = collider.gameObject;
        }

        public bool TryGetSourceData(out ProjectionSourceData source)
        {
            source = default;
            if (!isActiveAndEnabled || owner == null || !owner.isActiveAndEnabled || representation == null
                || !representation.enabled || representation.isTrigger || owner.Mapping == null
                || !owner.Mapping.TryGetProjectionSources(representation, out var candidates)
                || candidates.Count != 1 || !candidates[0].IsAvailable
                || !owner.TryGetProjection(candidates[0].SourceCollider, out var owned) || owned != representation)
                return false;
            source = candidates[0];
            return true;
        }

        public bool TryGetContactSource(out ProjectionSourceData source)
        {
            source = default;
            return owner != null && owner.CollisionsEnabled && representation != null
                && representation.gameObject.layer == LayerMask.NameToLayer(WorldProjectionGenerator.CollisionLayerName)
                && representation.excludeLayers.value == 0 && TryGetSourceData(out source);
        }
    }
}
