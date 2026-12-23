using UnityEngine;

namespace DimensionTraveler.Cameras
{
    public static class DimensionCameraMath
    {
        public static Quaternion SideRotation => Quaternion.Euler(0f, -90f, 0f);
        public static Vector3 SideTarget(Vector3 playerPosition) => new Vector3(0f, playerPosition.y, playerPosition.z);
        public static Vector2 Orbit(Vector2 angles, Vector2 delta, float minimumPitch, float maximumPitch)
        {
            return new Vector2(Mathf.Repeat(angles.x + delta.x, 360f),
                Mathf.Clamp(angles.y - delta.y, minimumPitch, maximumPitch));
        }
    }
}
