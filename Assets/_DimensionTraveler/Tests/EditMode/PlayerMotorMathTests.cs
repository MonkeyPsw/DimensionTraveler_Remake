using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    public class PlayerMotorMathTests
    {
        [TestCase(-1f, 0f, -1f)]
        [TestCase(1f, 0f, 1f)]
        [TestCase(1f, 1f, 1f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(0.25f, -1f, 0.25f)]
        public void TwoDUsesOnlyHorizontalInputAlongWorldZ(float x, float y, float expectedZ)
        {
            var direction = PlayerMotorMath.CalculateDirection(new Vector2(x, y),
                PlayerMovementMode.TwoD, Quaternion.Euler(30f, 45f, 15f));
            Assert.That(direction.x, Is.Zero);
            Assert.That(direction.y, Is.Zero);
            Assert.That(direction.z, Is.EqualTo(expectedZ).Within(0.0001f));
        }

        [TestCase(0f, 1f, 0f, 1f, 0f)]
        [TestCase(0f, 0f, 1f, 0f, 1f)]
        [TestCase(90f, 1f, 0f, 0f, -1f)]
        [TestCase(90f, 0f, 1f, 1f, 0f)]
        public void ThreeDFollowsCameraRightAndForward(float yaw, float x, float y,
            float expectedX, float expectedZ)
        {
            var direction = PlayerMotorMath.CalculateDirection(new Vector2(x, y),
                PlayerMovementMode.ThreeD, Quaternion.Euler(35f, yaw, 0f));
            Assert.That(direction.x, Is.EqualTo(expectedX).Within(0.0001f));
            Assert.That(direction.y, Is.Zero);
            Assert.That(direction.z, Is.EqualTo(expectedZ).Within(0.0001f));
        }

        [TestCase(35f, 0f)]
        [TestCase(35f, 25f)]
        [TestCase(90f, 0f)]
        public void TiltedCameraAndDiagonalInputStayHorizontalAndWithinUnitSpeed(float pitch, float roll)
        {
            var direction = PlayerMotorMath.CalculateDirection(Vector2.one,
                PlayerMovementMode.ThreeD, Quaternion.Euler(pitch, 55f, roll));
            Assert.That(direction.y, Is.Zero);
            Assert.That(direction.magnitude, Is.GreaterThan(0f).And.LessThanOrEqualTo(1.0001f));
        }

        [Test]
        public void ThreeDDiagonalIsNormalized()
        {
            var direction = PlayerMotorMath.CalculateDirection(Vector2.one,
                PlayerMovementMode.ThreeD, Quaternion.identity);
            Assert.That(direction.x, Is.EqualTo(1f / Mathf.Sqrt(2f)).Within(0.0001f));
            Assert.That(direction.z, Is.EqualTo(1f / Mathf.Sqrt(2f)).Within(0.0001f));
            Assert.That(direction.magnitude, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void AnalogInputBelowUnitLengthIsPreserved()
        {
            var direction = PlayerMotorMath.CalculateDirection(new Vector2(0.3f, 0.4f),
                PlayerMovementMode.ThreeD, Quaternion.Euler(40f, 0f, 0f));
            Assert.That(direction.magnitude, Is.EqualTo(0.5f).Within(0.0001f));
        }

        [Test]
        public void AccelerationUsesMetresPerSecondSquaredAndDeltaTime()
        {
            var velocity = PlayerMotorMath.CalculateVelocity(Vector3.zero, Vector3.forward, 6f, 35f, 45f, 0.02f);
            Assert.That(velocity.z, Is.EqualTo(0.7f).Within(0.0001f));
        }

        [Test]
        public void ReleasedInputUsesDecelerationAndStopsWithoutOvershooting()
        {
            var velocity = PlayerMotorMath.CalculateVelocity(Vector3.forward * 6f, Vector3.zero, 6f, 35f, 45f, 0.02f);
            Assert.That(velocity.z, Is.EqualTo(5.1f).Within(0.0001f));
            velocity = PlayerMotorMath.CalculateVelocity(velocity, Vector3.zero, 6f, 35f, 45f, 1f);
            Assert.That(velocity, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ReversingDirectionUsesAcceleration()
        {
            var velocity = PlayerMotorMath.CalculateVelocity(Vector3.forward * 6f, Vector3.back, 6f, 35f, 45f, 0.02f);
            Assert.That(velocity.z, Is.EqualTo(5.3f).Within(0.0001f));
        }

        [TestCase(-8f)]
        [TestCase(0f)]
        [TestCase(5f)]
        public void VerticalVelocityIsPreserved(float verticalVelocity)
        {
            var velocity = PlayerMotorMath.CalculateVelocity(new Vector3(2f, verticalVelocity, 3f),
                Vector3.forward, 6f, 35f, 45f, 0.02f);
            Assert.That(velocity.y, Is.EqualTo(verticalVelocity));
        }

        [Test]
        public void MaximumSpeedAlsoClampsExistingOverspeed()
        {
            var velocity = PlayerMotorMath.CalculateVelocity(new Vector3(20f, -4f, 20f), Vector3.one, 6f, 35f, 45f, 0.02f);
            Assert.That(new Vector2(velocity.x, velocity.z).magnitude, Is.EqualTo(6f).Within(0.0001f));
            Assert.That(velocity.y, Is.EqualTo(-4f));
        }
    }
}
