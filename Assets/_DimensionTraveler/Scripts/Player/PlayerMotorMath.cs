using UnityEngine;

namespace DimensionTraveler.Player
{
    public enum PlayerMovementMode
    {
        TwoD,
        ThreeD
    }

    public static class PlayerMotorMath
    {
        public static Vector3 CalculateDirection(Vector2 input, PlayerMovementMode mode,
            Quaternion cameraRotation)
        {
            // Ignore vertical input before clamping so it cannot slow 2D movement.
            if (mode == PlayerMovementMode.TwoD)
                return Vector3.forward * Mathf.Clamp(input.x, -1f, 1f);

            var right = Vector3.ProjectOnPlane(cameraRotation * Vector3.right, Vector3.up);
            var forward = Vector3.ProjectOnPlane(cameraRotation * Vector3.forward, Vector3.up);

            // A camera looking straight down/up still has a usable horizontal right axis.
            if (forward.sqrMagnitude < 0.000001f)
                forward = Vector3.Cross(right, Vector3.up);
            if (right.sqrMagnitude < 0.000001f)
                right = Vector3.Cross(Vector3.up, forward);

            input = Vector2.ClampMagnitude(input, 1f);
            return Vector3.ClampMagnitude(right.normalized * input.x + forward.normalized * input.y, 1f);
        }

        public static float SanitizeRate(float rate)
        {
            return float.IsNaN(rate) || float.IsInfinity(rate) ? 0f : Mathf.Max(0f, rate);
        }

        public static Vector3 CalculateVelocity(Vector3 currentVelocity, Vector3 direction, bool isGrounded,
            float maximumMoveSpeed, float groundAcceleration, float groundDeceleration,
            float airAcceleration, float airDeceleration, float deltaTime)
        {
            var acceleration = SanitizeRate(isGrounded ? groundAcceleration : airAcceleration);
            var deceleration = SanitizeRate(isGrounded ? groundDeceleration : airDeceleration);
            return CalculateVelocity(currentVelocity, direction, maximumMoveSpeed, acceleration, deceleration, deltaTime);
        }

        public static Vector3 CalculateVelocity(Vector3 currentVelocity, Vector3 direction,
            float maximumMoveSpeed, float acceleration, float deceleration, float deltaTime)
        {
            var maximumSpeed = Mathf.Max(0f, maximumMoveSpeed);
            direction.y = 0f;
            direction = Vector3.ClampMagnitude(direction, 1f);
            var currentHorizontal = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            var rate = direction.sqrMagnitude > 0f ? acceleration : deceleration;
            var horizontal = Vector3.MoveTowards(currentHorizontal, direction * maximumSpeed,
                Mathf.Max(0f, rate) * Mathf.Max(0f, deltaTime));
            horizontal = Vector3.ClampMagnitude(horizontal, maximumSpeed);
            return new Vector3(horizontal.x, currentVelocity.y, horizontal.z);
        }
    }
}
