using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Collections;
using DimensionTraveler.World;

namespace DimensionTraveler.Grounding
{
    public enum GroundGeometryMode { Original, Projected }

    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class GroundDetector : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float groundProbeDistance = GroundContactRules.DefaultProbeDistance;
        [SerializeField, Range(0.01f, 1f)] private float groundProbeRadiusScale = GroundContactRules.DefaultProbeRadiusScale;
        [SerializeField] private LayerMask groundLayerMask = UnityEngine.Physics.DefaultRaycastLayers;
        [Tooltip("Required support ratio advantage in percentage points; 0.15 means 15 points.")]
        [SerializeField, Range(0f, 1f)] private float supportSwitchHysteresis = SupportSurfaceSelector.DefaultHysteresis;
        [Tooltip("Odd grid resolution 3..9, clipped to the footprint disk. 5 gives 13 samples.")]
        [SerializeField, Range(3, 9)] private int supportSampleResolution = 5;
        [SerializeField] private GroundGeometryMode geometryMode;
        [SerializeField] private WorldProjectionGenerator projectionGenerator;

        public GroundGeometryMode GeometryMode => geometryMode;
        public WorldProjectionGenerator ProjectionGenerator => projectionGenerator;

        // Geometry selection hook for setup/transition owners. Clears observations only;
        // physical collision policy and player repositioning remain the caller's responsibility.
        public void ConfigureGeometry(GroundGeometryMode mode, WorldProjectionGenerator generator = null)
        {
            geometryMode = mode;
            projectionGenerator = generator;
            contacts.Clear();
            retainedSupportCollider = null;
            probe = default;
            preparedFixedTime = double.NegativeInfinity;
            if (body != null) body.WakeUp();
            NotifyGroundedChange();
        }

        private readonly Dictionary<(Collider Self, Collider Ground), ContactSupport> contacts
            = new Dictionary<(Collider, Collider), ContactSupport>();
        private readonly List<(Collider Self, Collider Ground)> expired = new List<(Collider, Collider)>();
        private readonly HashSet<(Collider Self, Collider Ground)> updatedPairs = new HashSet<(Collider, Collider)>();
        private readonly Dictionary<Collider, Vector3> candidateNormals = new Dictionary<Collider, Vector3>();
        private readonly List<SupportSurface> candidates = new List<SupportSurface>();
        private readonly List<Vector3> footprintSamples = new List<Vector3>();
        private RaycastHit[] probeHits = new RaycastHit[16];
        private Rigidbody body;
        private Collider[] ownColliders;
        private GroundProbeResult probe;
        private long physicsStep;
        private double preparedFixedTime = double.NegativeInfinity;
        private bool reportedGrounded;
        private Collider retainedSupportCollider;

        public event Action<bool> GroundedChanged;
        public bool IsGrounded => State.IsGrounded;
        public GroundState State => CalculateState();

        // Observes the existing contact records without selecting a representative, advancing
        // history, updating the probe or emitting events. Casts/sample scores are not contacts.
        public bool HasCurrentSupportContact(Collider collider)
        {
            if (!isActiveAndEnabled || body == null || collider == null
                || !GroundContactRules.AllowsGrounding(body.linearVelocity.y)) return false;
            foreach (var entry in contacts)
                if (entry.Key.Ground == collider && IsCurrentSupport(entry.Key, entry.Value)) return true;
            return false;
        }

        private struct ContactSupport
        {
            public Vector3 SelfPoint;
            public Vector3 GroundPoint;
            public Vector3 GroundNormal;
            public long Step;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            ownColliders = GetComponentsInChildren<Collider>();
        }

        private void OnEnable()
        {
            UnityEngine.Physics.ContactEvent += UpdateContactBatch;
            // Re-enabled sleeping bodies need a fresh collision callback after OnDisable cleared
            // their records; otherwise Stay can remain absent indefinitely.
            if (body != null)
                body.WakeUp();
        }

        private void OnValidate()
        {
            groundProbeDistance = GroundContactRules.SanitizeProbeDistance(groundProbeDistance);
            groundProbeRadiusScale = GroundContactRules.SanitizeProbeRadiusScale(groundProbeRadiusScale);
            supportSwitchHysteresis = SupportSurfaceSelector.SanitizeHysteresis(supportSwitchHysteresis);
            supportSampleResolution = SupportFootprint.SanitizeResolution(supportSampleResolution);
        }

        private void FixedUpdate() => PreparePhysicsStep();

        // Runs before the motor and automatic simulation. The motor also calls this for its
        // explicit physics-stage API. Within automatic FixedUpdate the calls are deduplicated.
        // No physics simulation or jump-grace clock is owned by this component.
        public void PreparePhysicsStep()
        {
            if (!isActiveAndEnabled)
                return;
            if (Time.inFixedTimeStep && preparedFixedTime == Time.fixedTimeAsDouble)
                return;
            // Only commit history from the previous completed physics stage. Reading State in
            // an Enter callback must not let the first callback become the incumbent forever.
            retainedSupportCollider = CalculateState().GroundCollider;
            preparedFixedTime = Time.inFixedTimeStep ? Time.fixedTimeAsDouble : double.NegativeInfinity;
            physicsStep++;
            expired.Clear();
            foreach (var entry in contacts)
                if (!IsCurrentSupport(entry.Key, entry.Value))
                    expired.Add(entry.Key);
            foreach (var key in expired)
                contacts.Remove(key);
            UpdateProbe();
            NotifyGroundedChange();
        }

        public void InvalidateForJump()
        {
            contacts.Clear();
            retainedSupportCollider = null;
            NotifyGroundedChange();
        }

        private void OnCollisionEnter(Collision collision) => UpdateContact(collision);
        private void OnCollisionStay(Collision collision) => UpdateContact(collision);

        private void OnCollisionExit(Collision collision)
        {
            // Exit has no ContactPoints identifying the owned collider. Keep pairs already
            // renewed this step by another owned collider's Stay, and remove older records.
            expired.Clear();
            foreach (var entry in contacts)
                if (entry.Key.Ground == collision.collider && entry.Value.Step < physicsStep)
                    expired.Add(entry.Key);
            foreach (var key in expired)
                contacts.Remove(key);
            UpdateProbe();
            NotifyGroundedChange();
        }

        private void OnDisable()
        {
            UnityEngine.Physics.ContactEvent -= UpdateContactBatch;
            contacts.Clear();
            retainedSupportCollider = null;
            probe = default;
            preparedFixedTime = double.NegativeInfinity;
            NotifyGroundedChange();
        }

        private void UpdateContact(Collision collision)
        {
            if (!isActiveAndEnabled)
                return;
            updatedPairs.Clear();
            for (var i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                var key = (contact.thisCollider, contact.otherCollider);
                if (updatedPairs.Add(key))
                    contacts.Remove(key);
                RecordContact(contact.thisCollider, contact.otherCollider, contact.point, contact.normal);
            }
            UpdateProbe();
            NotifyGroundedChange();
        }

        // Unity publishes this read-only, transform-synchronized batch before individual collision
        // messages. Refresh all real pairs first so Exit(A) cannot expose stale B before Stay(B).
        // OnCollisionStay remains present to request contacts and retain the ordinary message path.
        private void UpdateContactBatch(PhysicsScene scene, NativeArray<ContactPairHeader>.ReadOnly headers)
        {
            if (!isActiveAndEnabled || body == null || scene != gameObject.scene.GetPhysicsScene()) return;
            var id = body.GetEntityId();
            var changed = false;
            updatedPairs.Clear();
            for (var h = 0; h < headers.Length; h++)
            {
                var header = headers[h];
                if (header.bodyEntityId != id && header.otherBodyEntityId != id) continue;
                for (var j = 0; j < header.pairCount; j++)
                {
                    var pair = header.GetContactPair(j);
                    var first = pair.collider;
                    var second = pair.otherCollider;
                    var ownFirst = first != null && first.attachedRigidbody == body;
                    var self = ownFirst ? first : second;
                    var ground = ownFirst ? second : first;
                    if (self == null || ground == null) continue;
                    var key = (self, ground);
                    if (updatedPairs.Add(key)) contacts.Remove(key);
                    changed = true;
                    if (pair.isCollisionExit) continue;
                    for (var k = 0; k < pair.contactCount; k++)
                    {
                        var contact = pair.GetContactPoint(k);
                        RecordContact(self, ground, contact.position, contact.normal * (ownFirst ? 1f : -1f));
                    }
                }
            }
            if (!changed) return;
            UpdateProbe();
            NotifyGroundedChange();
        }

        private void RecordContact(Collider self, Collider ground, Vector3 point, Vector3 normal)
        {
            if (!GroundContactRules.AllowsGrounding(body.linearVelocity.y) || !IsOwnCollider(self)
                || !GroundContactRules.IsSupportCollider(ground, body, groundLayerMask)
                || Physics.GetIgnoreCollision(self, ground)
                || !IsGeometryCandidate(ground) || !GroundContactRules.IsSupportNormal(normal)) return;
            var key = (self, ground);
            // One valid contact per pair suffices; sampling and platform ranking stay unchanged.
            if (contacts.ContainsKey(key)) return;
            contacts[key] = new ContactSupport
            {
                SelfPoint = ToLocalPoint(self, point),
                GroundPoint = ToLocalPoint(ground, point),
                GroundNormal = Quaternion.Inverse(PhysicsRotation(ground)) * normal,
                Step = physicsStep
            };
        }

        private bool IsOwnCollider(Collider collider)
        {
            return collider != null && collider.attachedRigidbody == body && collider.enabled
                && !collider.isTrigger && collider.gameObject.activeInHierarchy;
        }

        private bool IsCurrentSupport((Collider Self, Collider Ground) pair, ContactSupport support)
        {
            if (!IsOwnCollider(pair.Self)
                || !GroundContactRules.IsSupportCollider(pair.Ground, body, groundLayerMask)
                || Physics.GetIgnoreCollision(pair.Self, pair.Ground)
                || !IsGeometryCandidate(pair.Ground))
                return false;
            var normal = PhysicsRotation(pair.Ground) * support.GroundNormal;
            if (!GroundContactRules.IsSupportNormal(normal))
                return false;
            // Disabled/destroyed colliders need no Exit callback. Teleports and support movement
            // must also invalidate cached contacts before the next callback arrives.
            var separation = ToWorldPoint(pair.Self, support.SelfPoint)
                - ToWorldPoint(pair.Ground, support.GroundPoint);
            var tolerance = pair.Self.contactOffset + pair.Ground.contactOffset + 0.001f;
            if (separation.sqrMagnitude > tolerance * tolerance)
                return false;
            // Stay is not delivered for sleeping bodies. Only preserve those geometrically
            // unchanged pairs; awake records expire when a physics step fails to renew them.
            var otherBody = pair.Ground.attachedRigidbody;
            var sleepingPair = body.IsSleeping() && (otherBody == null || otherBody.IsSleeping());
            return physicsStep - support.Step <= 1 || sleepingPair;
        }

        // Rigidbody poses are authoritative even when visual Transforms are interpolated
        // or have not yet caught up with a direct Rigidbody.position assignment.
        private static Quaternion PhysicsRotation(Collider collider) => collider.attachedRigidbody != null
            ? collider.attachedRigidbody.rotation : collider.transform.rotation;

        private static Vector3 ToLocalPoint(Collider collider, Vector3 point)
        {
            var attachedBody = collider.attachedRigidbody;
            return attachedBody != null
                ? Quaternion.Inverse(attachedBody.rotation) * (point - attachedBody.position)
                : collider.transform.InverseTransformPoint(point);
        }

        private static Vector3 ToWorldPoint(Collider collider, Vector3 point)
        {
            var attachedBody = collider.attachedRigidbody;
            return attachedBody != null ? attachedBody.position + attachedBody.rotation * point
                : collider.transform.TransformPoint(point);
        }

        private GroundState CalculateState()
        {
            if (!isActiveAndEnabled || body == null)
                return default;
            candidateNormals.Clear();
            candidates.Clear();
            if (GroundContactRules.AllowsGrounding(body.linearVelocity.y))
            {
                foreach (var entry in contacts)
                    if (IsCurrentSupport(entry.Key, entry.Value))
                    {
                        var normal = PhysicsRotation(entry.Key.Ground) * entry.Value.GroundNormal;
                        if (!candidateNormals.TryGetValue(entry.Key.Ground, out var previousNormal)
                            || normal.y > previousNormal.y
                            || (normal.y == previousNormal.y && (normal.x < previousNormal.x
                                || (normal.x == previousNormal.x && normal.z < previousNormal.z))))
                            candidateNormals[entry.Key.Ground] = normal;
                    }
            }
            if (candidateNormals.Count == 0)
                return new GroundState(default, probe);
            footprintSamples.Clear();
            var rayDistance = 0f;
            if (TryGetOwnBounds(out var bounds))
                rayDistance = SupportFootprint.BuildSamples(bounds, groundProbeRadiusScale,
                    supportSampleResolution, groundProbeDistance, footprintSamples);
            foreach (var candidate in candidateNormals)
            {
                var supported = SupportFootprint.CountSupportedSamples(candidate.Key, footprintSamples, rayDistance);
                if (geometryMode == GroundGeometryMode.Projected)
                {
                    var link = candidate.Key.GetComponent<ProjectionColliderLink>();
                    if (link != null && link.TryGetContactSource(out var source))
                        candidates.Add(new SupportSurface(candidate.Key, link, source, candidate.Value,
                            supported, footprintSamples.Count, body.position.x));
                }
                else
                    candidates.Add(SupportSurfaceIdentity.Describe(candidate.Key, candidate.Value,
                        supported, footprintSamples.Count, body.position.x));
            }
            return new GroundState(SupportSurfaceSelector.Select(candidates, retainedSupportCollider,
                supportSwitchHysteresis), probe);
        }

        private bool TryGetOwnBounds(out Bounds bounds)
        {
            var hasBounds = false;
            bounds = new Bounds();
            foreach (var collider in ownColliders)
            {
                if (!IsOwnCollider(collider))
                    continue;
                if (!hasBounds)
                    bounds = collider.bounds;
                else
                    bounds.Encapsulate(collider.bounds);
                hasBounds = true;
            }
            return hasBounds;
        }

        private void UpdateProbe()
        {
            probe = default;
            var distance = GroundContactRules.SanitizeProbeDistance(groundProbeDistance);
            if (distance <= 0f || body == null || !TryGetOwnBounds(out var bounds))
                return;
            var radius = Mathf.Min(bounds.extents.x, bounds.extents.z)
                * GroundContactRules.SanitizeProbeRadiusScale(groundProbeRadiusScale);
            if (radius <= 0f || float.IsInfinity(radius) || float.IsNaN(radius))
                return;
            const float lift = 0.04f;
            var origin = new Vector3(bounds.center.x, bounds.min.y + radius + lift, bounds.center.z);
            var scene = gameObject.scene.GetPhysicsScene();
            int count;
            // A full buffer may hide the floor behind ignored self hits. Grow and repeat,
            // rather than interpreting an arbitrary truncated hit list as complete.
            while (true)
            {
                count = scene.SphereCast(origin, radius, Vector3.down, probeHits,
                    distance + lift, groundLayerMask, QueryTriggerInteraction.Ignore);
                if (count < probeHits.Length)
                    break;
                Array.Resize(ref probeHits, probeHits.Length * 2);
            }
            var nearest = float.PositiveInfinity;
            for (var i = 0; i < count; i++)
            {
                var hit = probeHits[i];
                // Initial overlaps have synthetic normals, so they are not ground candidates.
                if (hit.distance <= 0f || hit.distance >= nearest
                    || !GroundContactRules.IsSupportCollider(hit.collider, body, groundLayerMask)
                    || !IsGeometryCandidate(hit.collider)
                    || !GroundContactRules.IsSupportNormal(hit.normal))
                    continue;
                nearest = hit.distance;
                probe = new GroundProbeResult(hit, lift);
            }
        }

        private void NotifyGroundedChange()
        {
            var grounded = IsGrounded;
            if (reportedGrounded == grounded)
                return;
            reportedGrounded = grounded;
            GroundedChanged?.Invoke(grounded);
        }

        private bool IsGeometryCandidate(Collider collider)
        {
            if (collider == null) return false;
            var link = collider.GetComponent<ProjectionColliderLink>();
            if (geometryMode == GroundGeometryMode.Original) return link == null;
            return geometryMode == GroundGeometryMode.Projected && projectionGenerator != null
                && link != null && link.Owner == projectionGenerator && link.TryGetContactSource(out _);
        }

        private void OnDrawGizmosSelected()
        {
            if (!Application.isPlaying)
                return;
            var support = State.SupportSurface;
            if (!support.IsValid)
                return;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(support.Collider.bounds.center, support.Collider.bounds.size);
        }
    }
}
