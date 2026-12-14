using System;
using System.Collections.Generic;
using UnityEngine;

namespace DimensionTraveler.Grounding
{
    internal static class SupportSurfaceSelector
    {
        internal const float DefaultHysteresis = 0.15f;
        private const float ComparisonTolerance = 0.000001f;

        internal static float SanitizeHysteresis(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? DefaultHysteresis : Mathf.Clamp01(value);
        }

        internal static SupportSurface Select(IReadOnlyList<SupportSurface> candidates,
            Collider previousCollider, float hysteresis)
        {
            var best = default(SupportSurface);
            var previous = default(SupportSurface);
            foreach (var candidate in candidates)
            {
                if (!candidate.IsValid)
                    continue;
                if (!best.IsValid || IsBetter(candidate, best))
                    best = candidate;
                if (candidate.Collider == previousCollider)
                    previous = candidate;
            }
            // Percentage points of the same total footprint sample count, not a relative
            // percentage of the incumbent's score. Equality at the threshold retains it.
            if (previous.IsValid && best.SupportRatio - previous.SupportRatio
                <= SanitizeHysteresis(hysteresis) + ComparisonTolerance)
                return previous;
            return best;
        }

        private static bool IsBetter(SupportSurface candidate, SupportSurface other)
        {
            if (candidate.SupportRatio != other.SupportRatio)
                return candidate.SupportRatio > other.SupportRatio;
            if (candidate.DepthDistance != other.DepthDistance)
                return candidate.DepthDistance < other.DepthDistance;
            var idComparison = StringComparer.Ordinal.Compare(candidate.Id, other.Id);
            return idComparison != 0 ? idComparison < 0
                : StringComparer.Ordinal.Compare(candidate.ColliderKey, other.ColliderKey) < 0;
        }
    }
}
