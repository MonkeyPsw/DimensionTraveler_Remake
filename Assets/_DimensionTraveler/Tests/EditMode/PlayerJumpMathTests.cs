using DimensionTraveler.Player;
using NUnit.Framework;
using UnityEngine;

namespace DimensionTraveler.Tests
{
    public class PlayerJumpMathTests
    {
        [Test]
        public void DefaultMaximumHeightProducesExpectedLaunchSpeed()
        {
            Assert.That(PlayerJumpMath.CalculateInitialSpeed(2.2f, -9.81f), Is.EqualTo(6.57f).Within(0.01f));
        }

        [TestCase(0f, -9.81f)]
        [TestCase(-1f, -9.81f)]
        [TestCase(float.NaN, -9.81f)]
        [TestCase(float.PositiveInfinity, -9.81f)]
        [TestCase(2.2f, 0f)]
        [TestCase(2.2f, 9.81f)]
        [TestCase(2.2f, float.NaN)]
        [TestCase(2.2f, float.NegativeInfinity)]
        public void InvalidHeightOrGravityCannotLaunch(float height, float gravityY)
        {
            Assert.That(PlayerJumpMath.CalculateInitialSpeed(height, gravityY), Is.Zero);
            var velocity = new Vector3(3f, -2f, 4f);
            Assert.That(PlayerJumpMath.StartJump(velocity, height, gravityY), Is.EqualTo(velocity));
        }

        [Test]
        public void JumpStartChangesOnlyVerticalVelocity()
        {
            var velocity = PlayerJumpMath.StartJump(new Vector3(3f, -2f, -4f), 2.2f, -9.81f);
            Assert.That(velocity.x, Is.EqualTo(3f));
            Assert.That(velocity.z, Is.EqualTo(-4f));
            Assert.That(velocity.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 2.2f)).Within(0.0001f));
        }

        [Test]
        public void EarlyReleaseCapsRemainingRiseSpeedAndKeepsHorizontalVelocity()
        {
            var velocity = PlayerJumpMath.CutJump(new Vector3(-3f, 6.57f, 4f), 0.9f, 2.2f, -9.81f);
            Assert.That(velocity.x, Is.EqualTo(-3f));
            Assert.That(velocity.z, Is.EqualTo(4f));
            Assert.That(velocity.y, Is.EqualTo(Mathf.Sqrt(2f * 9.81f * 0.9f)).Within(0.0001f));
        }

        [TestCase(-5f)]
        [TestCase(0f)]
        [TestCase(2f)]
        public void ReleaseNeverAddsUpwardSpeedOrChangesFallingVelocity(float y)
        {
            Assert.That(PlayerJumpMath.CutJump(new Vector3(2f, y, 3f), 0.9f, 2.2f, -9.81f).y, Is.EqualTo(y));
        }

        [TestCase(-1f, 0.9f, 0f, 0f)]
        [TestCase(2.2f, -1f, 2.2f, 0f)]
        [TestCase(2.2f, 4f, 2.2f, 2.2f)]
        [TestCase(float.NaN, 0.9f, 0f, 0f)]
        [TestCase(2.2f, float.PositiveInfinity, 2.2f, 0f)]
        public void InvalidSettingsAreSanitized(float maximum, float minimum, float expectedMaximum, float expectedMinimum)
        {
            PlayerJumpMath.SanitizeHeights(ref maximum, ref minimum);
            Assert.That(maximum, Is.EqualTo(expectedMaximum));
            Assert.That(minimum, Is.EqualTo(expectedMinimum));
        }

        [Test]
        public void ZeroMinimumHeightCanCutRiseToZero()
        {
            Assert.That(PlayerJumpMath.CutJump(Vector3.up * 5f, 0f, 2.2f, -9.81f).y, Is.Zero);
        }
    }
}
