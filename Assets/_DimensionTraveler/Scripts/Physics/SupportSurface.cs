using UnityEngine;

namespace DimensionTraveler.Grounding
{
    public readonly struct SupportSurface
    {
        public bool IsValid { get; }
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
        // Live metadata lookup; existing contact snapshot and selection values stay unchanged.
        public SupportSurfaceIdentity SourceIdentity => Collider != null
            ? Collider.GetComponent<SupportSurfaceIdentity>() : null;

        internal SupportSurface(Collider collider, string id, string colliderKey, bool hasExplicitId,
            Vector3 normal, int supportedSamples, int sampleCount, float depthDistance)
        {
            IsValid = collider != null;
            Collider = collider;
            Id = id;
            ColliderKey = colliderKey;
            HasExplicitId = hasExplicitId;
            Normal = normal;
            SampleCount = Mathf.Max(0, sampleCount);
            SupportedSampleCount = Mathf.Clamp(supportedSamples, 0, SampleCount);
            DepthDistance = float.IsNaN(depthDistance) ? float.PositiveInfinity : Mathf.Abs(depthDistance);
        }
    }
}
