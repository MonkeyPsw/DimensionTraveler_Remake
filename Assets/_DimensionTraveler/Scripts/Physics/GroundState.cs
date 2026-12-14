using UnityEngine;

namespace DimensionTraveler.Grounding
{
    // Value snapshots expose observations, never a writable source of motor/jump permission.
    public readonly struct GroundState
    {
        public bool IsGrounded { get; }
        public Vector3 GroundNormal { get; }
        public Collider GroundCollider { get; }
        public bool IsContactBased { get; }
        public GroundProbeResult Probe { get; }

        internal GroundState(bool isGrounded, Vector3 normal, Collider collider, GroundProbeResult probe)
        {
            IsGrounded = isGrounded;
            GroundNormal = isGrounded ? normal : Vector3.zero;
            GroundCollider = isGrounded ? collider : null;
            IsContactBased = isGrounded;
            Probe = probe;
        }
    }

    public readonly struct GroundProbeResult
    {
        public bool HasCandidate { get; }
        public Collider Collider { get; }
        public Vector3 Point { get; }
        public Vector3 Normal { get; }
        // Clearance of the probe sphere's bottom from the hit, excluding its starting lift.
        // This is diagnostic cast geometry, not a support or capsule separation measurement.
        public float Distance { get; }

        internal GroundProbeResult(RaycastHit hit, float startingLift)
        {
            HasCandidate = true;
            Collider = hit.collider;
            Point = hit.point;
            Normal = hit.normal;
            Distance = Mathf.Max(0f, hit.distance - startingLift);
        }
    }
}
