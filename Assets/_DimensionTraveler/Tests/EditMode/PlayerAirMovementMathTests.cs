using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    public class PlayerAirMovementMathTests
    {
        private static Vector3 Calculate(Vector3 velocity, Vector3 direction, bool grounded,
            float airAcceleration = 28f, float airDeceleration = 32f)
        {
            return PlayerMotorMath.CalculateVelocity(velocity, direction, grounded,
                6f, 35f, 45f, airAcceleration, airDeceleration, 0.02f);
        }

        [TestCase(true, true, 0f, 0.7f)]
        [TestCase(false, true, 0f, 0.56f)]
        [TestCase(true, false, 6f, 5.1f)]
        [TestCase(false, false, 6f, 5.36f)]
        public void StateSelectsGroundOrAirAccelerationAndDeceleration(bool grounded, bool hasInput,
            float speed, float expected)
        {
            var velocity = Calculate(Vector3.forward * speed, hasInput ? Vector3.forward : Vector3.zero, grounded);
            Assert.That(velocity.z, Is.EqualTo(expected).Within(0.0001f));
        }

        [TestCase(true, 5.3f)]
        [TestCase(false, 5.44f)]
        public void ReverseInputUsesCurrentStateAcceleration(bool grounded, float expected)
        {
            Assert.That(Calculate(Vector3.forward * 6f, Vector3.back, grounded).z,
                Is.EqualTo(expected).Within(0.0001f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void GroundAndAirHaveTheSameMaximumSpeedIncludingDiagonalInput(bool grounded)
        {
            var direction = PlayerMotorMath.CalculateDirection(Vector2.one,
                PlayerMovementMode.ThreeD, Quaternion.Euler(40f, 35f, 0f));
            var velocity = Vector3.zero;
            for (var step = 0; step < 30; step++)
            {
                velocity = Calculate(velocity, direction, grounded);
                Assert.That(velocity.magnitude, Is.LessThanOrEqualTo(6.0001f));
            }
            Assert.That(velocity.magnitude, Is.EqualTo(6f).Within(0.0001f));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ExistingOverspeedIsClampedInEitherState(bool grounded)
        {
            var velocity = Calculate(new Vector3(20f, -3f, 20f), Vector3.one, grounded);
            Assert.That(new Vector2(velocity.x, velocity.z).magnitude, Is.EqualTo(6f).Within(0.0001f));
            Assert.That(velocity.y, Is.EqualTo(-3f));
        }

        [TestCase(true, -6f)]
        [TestCase(true, 0f)]
        [TestCase(true, 6f)]
        [TestCase(false, -6f)]
        [TestCase(false, 0f)]
        [TestCase(false, 6f)]
        public void HorizontalUpdatePreservesVerticalVelocity(bool grounded, float y)
        {
            Assert.That(Calculate(new Vector3(2f, y, 3f), Vector3.right, grounded).y, Is.EqualTo(y));
        }

        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        [TestCase(float.NegativeInfinity)]
        public void InvalidAirRatesActAsZeroWithoutProducingInvalidVelocity(float rate)
        {
            var initial = new Vector3(0f, -2f, 1f);
            Assert.That(Calculate(initial, Vector3.forward, false, rate, 32f), Is.EqualTo(initial));
            Assert.That(Calculate(initial, Vector3.zero, false, 28f, rate), Is.EqualTo(initial));
        }

        [Test]
        public void InvalidUnusedAirSettingsDoNotAffectGroundResponse()
        {
            Assert.That(Calculate(Vector3.zero, Vector3.forward, true, float.NaN, float.PositiveInfinity).z,
                Is.EqualTo(0.7f).Within(0.0001f));
        }
    }
}
