using DimensionTraveler.Cameras;
using DimensionTraveler.Dimension;
using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    [Category("Task017")]
    public class DimensionCameraMathTests
    {
        [Test]
        public void SideViewHasExactWorldAxesWithoutPitchOrRoll()
        {
            var rotation = DimensionCameraMath.SideRotation;
            Assert.That(Vector3.Distance(rotation * Vector3.right, Vector3.forward), Is.LessThan(0.000001f));
            Assert.That(Vector3.Distance(rotation * Vector3.up, Vector3.up), Is.LessThan(0.000001f));
            Assert.That(Vector3.Distance(rotation * Vector3.forward, Vector3.left), Is.LessThan(0.000001f));
            Assert.That(DimensionCameraMath.SideTarget(new Vector3(123f, 3f, -7f)), Is.EqualTo(new Vector3(0f, 3f, -7f)));
            Assert.That(DimensionCameraMath.SideTarget(new Vector3(-123f, 3f, -7f)), Is.EqualTo(new Vector3(0f, 3f, -7f)));
        }

        [TestCase(2000f, 0f, 110f, 18f)]
        [TestCase(0f, -1000f, 270f, 45f)]
        [TestCase(0f, 1000f, 270f, -10f)]
        public void OrbitWrapsYawAndClampsPitch(float dx, float dy, float yaw, float pitch)
        {
            var result = DimensionCameraMath.Orbit(new Vector2(-90f, 18f), new Vector2(dx, dy), -10f, 45f);
            Assert.That(result.x, Is.EqualTo(yaw).Within(0.0001f));
            Assert.That(result.y, Is.EqualTo(pitch).Within(0.0001f));
        }

        [TestCase(3f, 4f, -90f, 5f)]
        [TestCase(3f, -4f, -90f, -5f)]
        [TestCase(6f, 0f, -90f, 0f)]
        [TestCase(-6f, 0f, -90f, 0f)]
        [TestCase(6f, 0f, 0f, 6f)]
        [TestCase(-6f, 0f, 0f, -6f)]
        [TestCase(0f, 6f, 90f, -6f)]
        [TestCase(30f, 40f, -90f, 6f)]
        [TestCase(0f, 0f, 0f, 0f)]
        [TestCase(6f, 0.0001f, -90f, 0f)]
        public void ThreeDToTwoDPreservesKnownScreenProgressAndNeverGuesses(float x, float z, float yaw, float expectedZ)
        {
            var result = DimensionTransitionVelocity.Reinterpret(new Vector3(x, -2.5f, z),
                DimensionMode.Dimension2D, Quaternion.Euler(18f, yaw, 0f), 6f);
            Assert.That(result.x, Is.Zero);
            Assert.That(result.y, Is.EqualTo(-2.5f));
            Assert.That(result.z, Is.EqualTo(expectedZ).Within(0.00001f));
        }

        [TestCase(6f, 0f, 6f, 0f)]
        [TestCase(-3f, 0f, -3f, 0f)]
        [TestCase(6f, -90f, 0f, 6f)]
        [TestCase(6f, 90f, 0f, -6f)]
        [TestCase(6f, 180f, -6f, 0f)]
        [TestCase(60f, 0f, 6f, 0f)]
        [TestCase(0f, 90f, 0f, 0f)]
        public void TwoDToThreeDUsesTargetHorizontalRightAndKeepsMomentum(float z, float yaw, float expectedX, float expectedZ)
        {
            var result = DimensionTransitionVelocity.Reinterpret(new Vector3(0f, 1.25f, z),
                DimensionMode.Dimension3D, Quaternion.Euler(45f, yaw, 0f), 6f);
            Assert.That(result.x, Is.EqualTo(expectedX).Within(0.00001f));
            Assert.That(result.y, Is.EqualTo(1.25f));
            Assert.That(result.z, Is.EqualTo(expectedZ).Within(0.00001f));
        }

        [Test]
        public void RepeatedConversionsDoNotCreateSpeedAndOppositeInputUsesMotorAcceleration()
        {
            var rotation = Quaternion.Euler(18f, -35f, 0f);
            var velocity = new Vector3(3f, -3f, 4f);
            float previous = 5f;
            for (int i = 0; i < 20; i++)
            {
                velocity = DimensionTransitionVelocity.Reinterpret(velocity,
                    i % 2 == 0 ? DimensionMode.Dimension2D : DimensionMode.Dimension3D, rotation, 6f);
                float speed = new Vector2(velocity.x, velocity.z).magnitude;
                Assert.That(speed, Is.LessThanOrEqualTo(previous + 0.00001f));
                Assert.That(velocity.y, Is.EqualTo(-3f)); previous = speed;
            }
            var converted = DimensionTransitionVelocity.Reinterpret(new Vector3(0f, -3f, 6f),
                DimensionMode.Dimension3D, Quaternion.identity, 6f);
            var afterOppositeInput = PlayerMotorMath.CalculateVelocity(converted, Vector3.left,
                true, 6f, 35f, 45f, 28f, 32f, 0.02f);
            Assert.That(converted.x, Is.EqualTo(6f));
            Assert.That(afterOppositeInput.x, Is.EqualTo(5.3f).Within(0.00001f));
            Assert.That(afterOppositeInput.y, Is.EqualTo(-3f));
        }
    }
}
