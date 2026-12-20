using System;
using System.Collections.Generic;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DimensionTraveler.Dimension
{
    public static class DimensionPositionCalculator
    {
        // Receives an approved request. Live grounding/request ownership is revalidated by
        // DimensionController before calculation/application, not recreated here.
        public static DimensionPositionPlan Calculate(DimensionTransition transition, Rigidbody body,
            WorldProjectionGenerator generator)
        {
            var previous = body != null ? body.position : Vector3.zero;
            var target = previous;
            ProjectionSourceData source = default;
            Collider targetSupport = null;
            DimensionPositionPlan Fail(DimensionPositionFailure reason) => new DimensionPositionPlan(
                transition, body, previous, target, source, targetSupport, null, reason);
            if (transition.Id <= 0 || !DimensionTransitionSession.IsMode(transition.From)
                || !DimensionTransitionSession.IsMode(transition.Target) || transition.From == transition.Target)
                return Fail(DimensionPositionFailure.InvalidTransition);
            if (body == null || !body.gameObject.activeInHierarchy || body.isKinematic || !body.detectCollisions)
                return Fail(DimensionPositionFailure.BodyUnavailable);
            if (!Finite(previous)) return Fail(DimensionPositionFailure.InvalidPosition);
            var support = transition.Support;
            if (!support.IsValid || !Available(support.Collider)) return Fail(DimensionPositionFailure.InvalidSupport);
            if (support.IsProjected != (transition.From == DimensionMode.Dimension2D))
                return Fail(DimensionPositionFailure.WrongSupportKind);
            var original = support.SourceCollider;
            if (!Available(original) || support.SourceIdentity == null)
                return Fail(DimensionPositionFailure.SourceUnavailable);
            if (!support.TryGetSourceDepth(out var depth) || !Finite(depth))
                return Fail(DimensionPositionFailure.SourceDepthUnavailable);
            if (transition.From == DimensionMode.Dimension2D && transition.SourceDepth != depth)
                return Fail(DimensionPositionFailure.StalePlan);
            if (BoxProjectionGeometry.ValidateSource(original) != ProjectionGeometryStatus.Valid)
                return Fail(DimensionPositionFailure.UnsupportedTerrain);
            if (generator == null || !generator.isActiveAndEnabled || generator.Mapping == null
                || generator.gameObject.scene.GetPhysicsScene() != body.gameObject.scene.GetPhysicsScene())
                return Fail(DimensionPositionFailure.ProjectionUnavailable);
            if (!generator.Mapping.TryGetSourceData(original, out source) || !source.IsAvailable)
                return Fail(DimensionPositionFailure.SourceUnavailable);
            if (!generator.TryGetProjection(original, out var projection) || !Available(projection)
                || !projection.TryGetComponent<ProjectionColliderLink>(out var link)
                || link.Owner != generator || !link.TryGetSourceData(out var linked)
                || linked.Identity != source.Identity || linked.SourceCollider != original
                || (support.IsProjected && support.Collider != projection))
                return Fail(DimensionPositionFailure.ProjectionUnavailable);
            // Dormant collision filters are permitted. The shape and binding must already exist.
            if (!BoxProjectionGeometry.TryCalculate(original, generator.ProjectionThickness,
                out var expected, out _) || BoxProjectionGeometry.ValidateSource(projection) != ProjectionGeometryStatus.Valid
                || !Close(projection.bounds.center, expected.center) || !Close(projection.bounds.size, expected.size))
                return Fail(DimensionPositionFailure.ProjectionUnavailable);
            if (!TryCalculateTargetPosition(previous, transition.Target, source.SourceDepth, out target))
                return Fail(DimensionPositionFailure.InvalidPosition);
            targetSupport = transition.Target == DimensionMode.Dimension3D ? original : projection;
            if (!TryShapes(body, target - previous, out var shapes))
                return Fail(DimensionPositionFailure.UnsupportedPlayerShape);
            var supported = false;
            foreach (var shape in shapes)
            {
                var tolerance = shape.Collider.contactOffset + targetSupport.contactOffset + 0.001f;
                if (Physics.ComputePenetration(shape.Collider, shape.Position, Quaternion.identity,
                    targetSupport, targetSupport.transform.position, targetSupport.transform.rotation,
                    out _, out var penetration) && penetration > tolerance)
                    return Fail(DimensionPositionFailure.OutsideSupport);
                supported |= SupportsTop(shape, targetSupport.bounds, tolerance);
            }
            if (!supported) return Fail(DimensionPositionFailure.OutsideSupport);
            return new DimensionPositionPlan(transition, body, previous, target, source, targetSupport,
                FindOverlaps(body, shapes, targetSupport), DimensionPositionFailure.None);
        }

        private readonly struct Shape
        {
            public readonly Collider Collider;
            public readonly Vector3 Position, Center, Extents;
            public readonly float Radius;
            public Shape(Collider collider, Vector3 position, Vector3 center, Vector3 extents, float radius)
            { Collider = collider; Position = position; Center = center; Extents = extents; Radius = radius; }
        }

        private static bool TryShapes(Rigidbody body, Vector3 displacement, out List<Shape> shapes)
        {
            shapes = new List<Shape>();
            if (Quaternion.Angle(body.rotation, Quaternion.identity) > 0.0001f) return false;
            // Root transform can be an interpolated render pose. Rebase each shape on the
            // Rigidbody pose, preserving authored child offsets and nonuniform positive scale.
            var shift = body.position - body.transform.position + displacement;
            foreach (var collider in body.GetComponentsInChildren<Collider>())
            {
                if (collider.attachedRigidbody != body || !Available(collider)) continue;
                for (var node = collider.transform; node != null; node = node.parent)
                    if (Quaternion.Angle(node.localRotation, Quaternion.identity) > 0.0001f
                        || !Positive(node.localScale)) return false;
                var scale = collider.transform.lossyScale;
                Vector3 center, extents;
                var radius = 0f;
                if (collider is CapsuleCollider capsule && capsule.direction == 1)
                {
                    radius = capsule.radius * Mathf.Max(scale.x, scale.z);
                    center = capsule.transform.TransformPoint(capsule.center) + shift;
                    extents = new Vector3(radius, Mathf.Max(capsule.height * scale.y * 0.5f, radius), radius);
                }
                else if (collider is SphereCollider sphere)
                {
                    radius = sphere.radius * Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
                    center = sphere.transform.TransformPoint(sphere.center) + shift;
                    extents = Vector3.one * radius;
                }
                else if (collider is BoxCollider box)
                {
                    center = box.transform.TransformPoint(box.center) + shift;
                    extents = Vector3.Scale(box.size, scale) * 0.5f;
                }
                else return false;
                if (!Finite(center) || !Positive(extents) || !Finite(radius)) return false;
                shapes.Add(new Shape(collider, collider.transform.position + shift, center, extents, radius));
            }
            return shapes.Count > 0;
        }

        private static bool SupportsTop(Shape shape, Bounds platform, float tolerance)
        {
            var footY = shape.Center.y - shape.Extents.y;
            if (Mathf.Abs(footY - platform.max.y) > tolerance) return false;
            if (shape.Radius == 0f)
                return shape.Center.x + shape.Extents.x > platform.min.x
                    && shape.Center.x - shape.Extents.x < platform.max.x
                    && shape.Center.z + shape.Extents.z > platform.min.z
                    && shape.Center.z - shape.Extents.z < platform.max.z;
            // Exact lower spherical cap against the rectangle, not a full AABB corner.
            var dx = shape.Center.x - Mathf.Clamp(shape.Center.x, platform.min.x, platform.max.x);
            var dz = shape.Center.z - Mathf.Clamp(shape.Center.z, platform.min.z, platform.max.z);
            var cap = shape.Radius * shape.Radius - dx * dx - dz * dz;
            if (cap <= 0f) return false;
            var vertical = Mathf.Sqrt(cap);
            var normal = new Vector3(dx, vertical, dz) / shape.Radius;
            var contactY = shape.Center.y - (shape.Extents.y - shape.Radius) - vertical;
            return GroundContactRules.IsSupportNormal(normal) && Mathf.Abs(contactY - platform.max.y) <= tolerance;
        }

        private static Collider[] FindOverlaps(Rigidbody body, List<Shape> shapes, Collider targetSupport)
        {
            var overlaps = new HashSet<Collider>();
            var physicsScene = body.gameObject.scene.GetPhysicsScene();
            var hits = new Collider[16];
            foreach (var shape in shapes)
            {
                int count;
                while (true)
                {
                    count = physicsScene.OverlapBox(shape.Center, shape.Extents, hits,
                        Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                    if (count < hits.Length) break;
                    hits = new Collider[hits.Length * 2];
                }
                for (var i = 0; i < count; i++)
                {
                    var other = hits[i];
                    if (other == null || other == targetSupport || other.attachedRigidbody == body) continue;
                    var position = other.attachedRigidbody != null
                        ? other.attachedRigidbody.position + other.transform.position - other.attachedRigidbody.transform.position
                        : other.transform.position;
                    if (Physics.ComputePenetration(shape.Collider, shape.Position, Quaternion.identity,
                        other, position, other.transform.rotation, out _, out var distance) && distance > 0f)
                        overlaps.Add(other);
                }
            }
            var result = new List<Collider>(overlaps);
            result.Sort((a, b) => StringComparer.Ordinal.Compare(
                SupportSurfaceIdentity.GetColliderKey(a), SupportSurfaceIdentity.GetColliderKey(b)));
            return result.ToArray();
        }

        internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool TryCalculateTargetPosition(Vector3 previous, DimensionMode target, float sourceDepth,
            out Vector3 position)
        {
            position = previous;
            if (!Finite(previous) || !Finite(sourceDepth) || !DimensionTransitionSession.IsMode(target)) return false;
            position.x = target == DimensionMode.Dimension3D ? sourceDepth : 0f;
            return Finite(position);
        }
        internal static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        private static bool Positive(Vector3 value) => Finite(value) && value.x > 0f && value.y > 0f && value.z > 0f;
        private static bool Available(Collider collider) => collider != null && collider.enabled
            && collider.gameObject.activeInHierarchy && !collider.isTrigger;
        private static bool Close(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= 1e-10f;
    }
}
