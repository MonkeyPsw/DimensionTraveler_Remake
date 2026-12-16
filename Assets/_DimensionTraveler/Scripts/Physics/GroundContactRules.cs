using UnityEngine;

namespace DimensionTraveler.Grounding
{
    public static class GroundContactRules
    {
        public const float MinimumUpwardNormal = 0.65f;
        public const float MaximumGroundedUpwardSpeed = 0.1f;
        public const float DefaultProbeDistance = 0.08f;
        public const float DefaultProbeRadiusScale = 0.9f;

        public static bool IsSupportNormal(Vector3 normal)
        {
            return IsFinite(normal.x) && IsFinite(normal.y) && IsFinite(normal.z)
                && normal.y >= MinimumUpwardNormal;
        }

        public static bool AllowsGrounding(float upwardSpeed)
        {
            return IsFinite(upwardSpeed) && upwardSpeed <= MaximumGroundedUpwardSpeed;
        }

        public static bool IsSupportCollider(Collider candidate, Rigidbody owner, LayerMask mask)
        {
            return candidate != null && owner != null && candidate.enabled
                && candidate.gameObject.activeInHierarchy && !candidate.isTrigger
                && candidate.attachedRigidbody != owner
                && !candidate.transform.IsChildOf(owner.transform)
                && (mask.value & (1 << candidate.gameObject.layer)) != 0;
        }

        public static float SanitizeProbeDistance(float value)
        {
            return IsFinite(value) ? Mathf.Max(0f, value) : DefaultProbeDistance;
        }

        public static float SanitizeProbeRadiusScale(float value)
        {
            return IsFinite(value) ? Mathf.Clamp(value, 0.01f, 1f) : DefaultProbeRadiusScale;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
