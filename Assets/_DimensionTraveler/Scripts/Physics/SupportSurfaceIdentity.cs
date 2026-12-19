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

        [Tooltip("Opt in after authoring the support depth reference point. Missing depth never falls back to Collider bounds.")]
        [SerializeField] private bool hasProjectionDepth;
        [Tooltip("Local point on the intended support depth. Its transformed world X is the source depth, even on rotated terrain.")]
        [SerializeField] private Vector3 projectionDepthLocalPoint;

        public string SurfaceId => string.IsNullOrWhiteSpace(surfaceId) ? string.Empty : surfaceId.Trim();

        public GameObject SourceObject => gameObject;

        // Only Colliders on this object belong to this identity, matching Task 008 grounding.
        // Read live components so additions/removals cannot leave a stale cached list.
        public Collider[] GetSourceColliders() => GetComponents<Collider>();

        public bool OwnsCollider(Collider collider) => collider != null && collider.gameObject == gameObject;

        public bool TryGetSourceDepth(out float depth)
        {
            depth = 0f;
            if (!hasProjectionDepth)
                return false;
            var worldPoint = transform.TransformPoint(projectionDepthLocalPoint);
            if (!IsFinite(worldPoint.x) || !IsFinite(worldPoint.y) || !IsFinite(worldPoint.z))
                return false;
            depth = worldPoint.x;
            return true;
        }

        // Structural validity is independent of enabled/active physical terrain and ID uniqueness.
        // ProjectionMapping checks uniqueness within its explicitly supplied world scope.
        public bool IsProjectionSourceValid => SurfaceId.Length > 0
            && TryGetSourceDepth(out _) && GetSourceColliders().Length > 0;

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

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
