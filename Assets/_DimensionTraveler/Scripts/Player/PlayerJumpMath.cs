using UnityEngine;

namespace DimensionTraveler.Player
{
    public static class PlayerJumpMath
    {
        public static void SanitizeHeights(ref float maximumHeight, ref float minimumHeight)
        {
            maximumHeight = IsFinite(maximumHeight) ? Mathf.Max(0f, maximumHeight) : 0f;
            minimumHeight = IsFinite(minimumHeight) ? Mathf.Clamp(minimumHeight, 0f, maximumHeight) : 0f;
        }

        public static float CalculateInitialSpeed(float height, float gravityY)
        {
            if (!IsFinite(height) || !IsFinite(gravityY) || height <= 0f || gravityY >= 0f)
                return 0f;
            // Compute in double precision so invalid/extreme Inspector values cannot overflow silently.
            var speed = System.Math.Sqrt(2d * -(double)gravityY * height);
            return speed <= float.MaxValue ? (float)speed : 0f;
        }

        public static Vector3 StartJump(Vector3 velocity, float maximumHeight, float gravityY)
        {
            var speed = CalculateInitialSpeed(maximumHeight, gravityY);
            if (speed > 0f)
                velocity.y = speed;
            return velocity;
        }

        public static Vector3 CutJump(Vector3 velocity, float minimumHeight, float maximumHeight, float gravityY)
        {
            SanitizeHeights(ref maximumHeight, ref minimumHeight);
            if (velocity.y > 0f && CalculateInitialSpeed(maximumHeight, gravityY) > 0f)
                velocity.y = Mathf.Min(velocity.y, CalculateInitialSpeed(minimumHeight, gravityY));
            return velocity;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
