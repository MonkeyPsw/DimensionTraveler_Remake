using UnityEngine;

namespace DimensionTraveler.Grounding
{
    // Value snapshots expose observations, never a writable source of motor/jump permission.
    public readonly struct GroundState
    {
        public SupportSurface SupportSurface { get; }
        public bool IsGrounded => SupportSurface.IsValid;
        public Vector3 GroundNormal => IsGrounded ? SupportSurface.Normal : Vector3.zero;
        public Collider GroundCollider => IsGrounded ? SupportSurface.Collider : null;
        public bool IsContactBased => IsGrounded;
        public GroundProbeResult Probe { get; }

        internal GroundState(SupportSurface supportSurface, GroundProbeResult probe)
        {
            SupportSurface = supportSurface;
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
