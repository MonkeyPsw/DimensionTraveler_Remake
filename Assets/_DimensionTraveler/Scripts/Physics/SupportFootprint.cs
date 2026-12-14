using System.Collections.Generic;
using UnityEngine;

namespace DimensionTraveler.Grounding
{
    internal static class SupportFootprint
    {
        internal static int SanitizeResolution(int value)
        {
            var resolution = Mathf.Clamp(value, 3, 9);
            return resolution % 2 == 0 ? resolution + 1 : resolution;
        }

        // A symmetric odd grid clipped to the unit disk represents the horizontal footprint.
        // Default 5x5 gives 13 equal-weight samples; it is an estimate, not contact area.
        internal static float BuildSamples(Bounds bounds, float radiusScale, int resolution,
            float downwardDistance, List<Vector3> points)
        {
            points.Clear();
            resolution = SanitizeResolution(resolution);
            var scale = GroundContactRules.SanitizeProbeRadiusScale(radiusScale);
            var lift = Mathf.Max(bounds.extents.x, bounds.extents.z) * 1.2f + 0.04f;
            // Rotation avoids an entire grid row crossing an axis-aligned seam at once.
            var cosine = Mathf.Cos(Mathf.PI / 8f);
            var sine = Mathf.Sin(Mathf.PI / 8f);
            for (var x = 0; x < resolution; x++)
            for (var z = 0; z < resolution; z++)
            {
                var unitX = 2f * x / (resolution - 1) - 1f;
                var unitZ = 2f * z / (resolution - 1) - 1f;
                if (unitX * unitX + unitZ * unitZ > 1.000001f)
                    continue;
                var rotatedX = cosine * unitX - sine * unitZ;
                var rotatedZ = sine * unitX + cosine * unitZ;
                points.Add(new Vector3(bounds.center.x + rotatedX * bounds.extents.x * scale,
                    bounds.min.y + lift, bounds.center.z + rotatedZ * bounds.extents.z * scale));
            }
            return lift + GroundContactRules.SanitizeProbeDistance(downwardDistance);
        }

        internal static int CountSupportedSamples(Collider candidate, IReadOnlyList<Vector3> samples,
            float rayDistance)
        {
            var count = 0;
            foreach (var origin in samples)
            {
                // Each actual-contact candidate is queried separately, including coincident ones.
                // A first scene hit can neither hide another candidate nor introduce a new one.
                if (candidate.Raycast(new Ray(origin, Vector3.down), out var hit, rayDistance)
                    && GroundContactRules.IsSupportNormal(hit.normal))
                    count++;
            }
            return count;
        }
    }
}
