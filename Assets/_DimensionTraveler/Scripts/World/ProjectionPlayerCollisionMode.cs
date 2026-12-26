using System.Collections.Generic;
using UnityEngine;

namespace DimensionTraveler.World
{
    // Shared by development setup and actual transitions. Never edits the global layer matrix.
    public static class ProjectionPlayerCollisionMode
    {
        public const int RuntimePriority = 63;
        public sealed class Snapshot
        {
            private readonly List<(Collider Collider, int Include, int Exclude, int Priority)> values
                = new List<(Collider, int, int, int)>();
            internal Snapshot(Rigidbody body)
            {
                foreach (var collider in body.GetComponentsInChildren<Collider>(true))
                    if (collider.attachedRigidbody == body)
                        values.Add((collider, collider.includeLayers.value, collider.excludeLayers.value, collider.layerOverridePriority));
            }
            public void Restore()
            {
                foreach (var value in values)
                    if (value.Collider != null)
                    {
                        value.Collider.includeLayers = value.Include;
                        value.Collider.excludeLayers = value.Exclude;
                        value.Collider.layerOverridePriority = value.Priority;
                    }
            }
        }
        public static Snapshot Capture(Rigidbody body) => new Snapshot(body);
        public static bool Apply(Rigidbody body, bool projected, int priority = WorldProjectionGenerator.CollisionOverridePriority)
        {
            var layer = LayerMask.NameToLayer(WorldProjectionGenerator.CollisionLayerName);
            if (body == null || layer < 0) return false;
            foreach (var collider in body.GetComponentsInChildren<Collider>(true))
                if (collider.attachedRigidbody == body)
                {
                    collider.includeLayers = projected ? 1 << layer : 0;
                    collider.excludeLayers = projected ? ~(1 << layer) : 1 << layer;
                    collider.layerOverridePriority = priority;
                }
            return true;
        }
        public static bool Matches(Rigidbody body, bool projected, int priority = WorldProjectionGenerator.CollisionOverridePriority)
        {
            var layer = LayerMask.NameToLayer(WorldProjectionGenerator.CollisionLayerName);
            if (body == null || layer < 0) return false;
            foreach (var collider in body.GetComponentsInChildren<Collider>(true))
                if (collider.attachedRigidbody == body && (collider.includeLayers.value != (projected ? 1 << layer : 0)
                    || collider.excludeLayers.value != (projected ? ~(1 << layer) : 1 << layer)
                    || collider.layerOverridePriority != priority)) return false;
            return true;
        }
        public static bool IsTargetTerrain(Collider collider, bool projected, WorldProjectionGenerator generator)
        {
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy || collider.isTrigger) return false;
            if (collider.attachedRigidbody != null || collider.attachedArticulationBody != null) return false;
            var link = collider.GetComponent<ProjectionColliderLink>();
            return projected ? link != null && link.Owner == generator && link.TryGetSourceData(out _)
                : link == null && collider.gameObject.layer != LayerMask.NameToLayer(WorldProjectionGenerator.CollisionLayerName);
        }
        public static bool CanCollideInTarget(Collider player, Collider terrain, bool projected, WorldProjectionGenerator generator)
        {
            if (player == null || !IsTargetTerrain(terrain, projected, generator)) return false;
            var layer = LayerMask.NameToLayer(WorldProjectionGenerator.CollisionLayerName);
            if (layer < 0) return false;
            var include = projected ? 1 << layer : 0;
            var exclude = projected ? ~(1 << layer) : 1 << layer;
            var attached = player.attachedRigidbody;
            if (attached != null) { include |= attached.includeLayers.value; exclude |= attached.excludeLayers.value; }
            var baseline = !Physics.GetIgnoreLayerCollision(player.gameObject.layer, terrain.gameObject.layer);
            var a = Decision(baseline, include, exclude, terrain.gameObject.layer);
            var b = Decision(baseline, terrain.includeLayers.value, terrain.excludeLayers.value, player.gameObject.layer);
            if (a == b) return a;
            var aOverrides = (include | exclude) != 0;
            var bOverrides = (terrain.includeLayers.value | terrain.excludeLayers.value) != 0;
            if (!aOverrides) return b;
            if (!bOverrides) return a;
            var aPriority = DecisionPriority(RuntimePriority);
            var bPriority = DecisionPriority(terrain.layerOverridePriority);
            if (aPriority == bPriority) return false;
            return aPriority > bPriority ? a : b;
        }
        // Unity 6000.7.0f1 Windows accepts/getters 64, but native conflict resolution
        // ranks it below 0..63 (verified against actual contacts). Preserve authored values.
        private static int DecisionPriority(int value) => value == 64 ? -1 : value;
        private static bool Decision(bool baseline, int include, int exclude, int layer)
            => (exclude & (1 << layer)) == 0 && (baseline || (include & (1 << layer)) != 0);
    }
}
