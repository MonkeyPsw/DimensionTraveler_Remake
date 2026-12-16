using UnityEngine;

namespace DimensionTraveler.World
{
    public enum ProjectionGeometryStatus
    {
        Valid,
        MissingCollider,
        UnsupportedCollider,
        Trigger,
        DynamicBody,
        RotatedTransform,
        InvalidScale,
        InvalidGeometry,
        InvalidThickness
    }

    public static class BoxProjectionGeometry
    {
        // Keep the native float half extent normal; subnormal thickness can become a zero-sized box.
        private const float MinimumThickness = 2.3509887e-38f;
        public static bool IsValidThickness(float value) => IsFinite(value) && value >= MinimumThickness;

        public static ProjectionGeometryStatus ValidateSource(Collider source)
        {
            if (source == null) return ProjectionGeometryStatus.MissingCollider;
            if (!(source is BoxCollider box)) return ProjectionGeometryStatus.UnsupportedCollider;
            if (box.isTrigger) return ProjectionGeometryStatus.Trigger;
            if (box.attachedRigidbody != null || box.attachedArticulationBody != null)
                return ProjectionGeometryStatus.DynamicBody;
            // Reject rotated ancestors too: a net identity rotation can still conceal hierarchy shear.
            for (var node = box.transform; node != null; node = node.parent)
            {
                if (Quaternion.Angle(node.localRotation, Quaternion.identity) > 0.0001f)
                    return ProjectionGeometryStatus.RotatedTransform;
                if (!IsPositiveFinite(node.localScale)) return ProjectionGeometryStatus.InvalidScale;
            }
            return IsFinite(box.center) && IsPositiveFinite(box.size)
                ? ProjectionGeometryStatus.Valid : ProjectionGeometryStatus.InvalidGeometry;
        }

        // Uses authored geometry rather than Collider.bounds, which is empty on disabled objects.
        // With the supported unrotated, positive-scale hierarchy this is the exact world AABB.
        public static bool TryCalculate(Collider source, float thickness, out Bounds projectedBounds,
            out ProjectionGeometryStatus status)
        {
            projectedBounds = default;
            status = IsValidThickness(thickness) ? ValidateSource(source) : ProjectionGeometryStatus.InvalidThickness;
            if (status != ProjectionGeometryStatus.Valid)
                return false;
            var box = (BoxCollider)source;
            var center = box.transform.TransformPoint(box.center);
            var size = Vector3.Scale(box.size, box.transform.lossyScale);
            var world = new Bounds(center, size);
            if (!IsFinite(center) || !IsPositiveFinite(size) || !IsFinite(world.min) || !IsFinite(world.max))
            {
                status = ProjectionGeometryStatus.InvalidGeometry;
                return false;
            }
            projectedBounds = new Bounds(new Vector3(0f, center.y, center.z),
                new Vector3(thickness, size.y, size.z));
            if (!IsFinite(projectedBounds.min) || !IsFinite(projectedBounds.max))
            {
                status = ProjectionGeometryStatus.InvalidGeometry;
                projectedBounds = default;
                return false;
            }
            return true;
        }

        private static bool IsPositiveFinite(Vector3 value) => IsFinite(value)
            && value.x > 0f && value.y > 0f && value.z > 0f;
        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
