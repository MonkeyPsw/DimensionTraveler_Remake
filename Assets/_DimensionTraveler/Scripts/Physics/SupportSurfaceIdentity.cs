using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DimensionTraveler.Grounding
{
    // Metadata belongs to this GameObject, not an ancestor. Its Colliders share the logical ID;
    // ColliderKey still distinguishes the individual physical shapes.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class SupportSurfaceIdentity : MonoBehaviour
    {
        [Tooltip("Stable logical ID, compared ordinally. Assign unique IDs to different terrain objects.")]
        [SerializeField] private string surfaceId;

        public string SurfaceId => string.IsNullOrWhiteSpace(surfaceId) ? string.Empty : surfaceId.Trim();

        internal static string GetColliderKey(Collider collider)
        {
            var nodes = new List<string>();
            for (var node = collider.transform; node != null; node = node.parent)
                nodes.Add(node.GetSiblingIndex().ToString("D8", CultureInfo.InvariantCulture)
                    + ":" + Uri.EscapeDataString(node.name));
            nodes.Reverse();
            var scene = collider.gameObject.scene;
            var sceneKey = string.IsNullOrEmpty(scene.path) ? scene.name : scene.path;
            var colliders = collider.GetComponents<Collider>();
            var index = Array.IndexOf(colliders, collider);
            return sceneKey + "/" + string.Join("/", nodes)
                + "/collider:" + index.ToString("D8", CultureInfo.InvariantCulture);
        }

        internal static SupportSurface Describe(Collider collider, Vector3 normal, int supportedSamples,
            int sampleCount, float playerDepth)
        {
            var metadata = collider.GetComponent<SupportSurfaceIdentity>();
            var explicitId = metadata != null ? metadata.SurfaceId : string.Empty;
            var key = GetColliderKey(collider);
            var hasExplicitId = explicitId.Length > 0;
            // Missing IDs do not remove real grounding. Duplicate declared IDs are ordered by
            // the serialized scene/hierarchy/component key, never by instance ID or callback order.
            return new SupportSurface(collider, hasExplicitId ? explicitId : "hierarchy:" + key,
                key, hasExplicitId, normal, supportedSamples, sampleCount,
                Mathf.Abs(collider.bounds.center.x - playerDepth));
        }
    }
}
