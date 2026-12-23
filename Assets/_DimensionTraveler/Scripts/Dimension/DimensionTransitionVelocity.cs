using DimensionTraveler.Player;
using UnityEngine;

namespace DimensionTraveler.Dimension
{
    public interface IDimensionVelocityPolicy
    {
        bool IsAvailable { get; }
        Vector3 ReinterpretVelocity(DimensionTransition transition, Vector3 velocity, float maximumSpeed);
    }

    public static class DimensionTransitionVelocity
    {
        public const float DirectionThreshold = 0.001f;

        // Preserve horizontal speed in a known screen-horizontal direction, never guess a
        // direction from zero/depth-only motion or reverse momentum to match fresh input.
        public static Vector3 Reinterpret(Vector3 velocity, DimensionMode target,
            Quaternion threeDRotation, float maximumSpeed)
        {
            var right = PlayerMotorMath.CalculateDirection(Vector2.right, PlayerMovementMode.ThreeD, threeDRotation);
            var limit = PlayerMotorMath.SanitizeRate(maximumSpeed);
            if (target == DimensionMode.Dimension2D)
            {
                var horizontal = new Vector3(velocity.x, 0f, velocity.z);
                var progress = Vector3.Dot(horizontal, right);
                var speed = Mathf.Abs(progress) <= DirectionThreshold ? 0f
                    : Mathf.Min(horizontal.magnitude, limit) * Mathf.Sign(progress);
                return new Vector3(0f, velocity.y, speed);
            }
            var result = right * Mathf.Clamp(velocity.z, -limit, limit);
            return new Vector3(result.x, velocity.y, result.z);
        }
    }
}
