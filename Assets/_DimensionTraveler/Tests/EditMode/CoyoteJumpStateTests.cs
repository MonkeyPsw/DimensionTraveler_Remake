using DimensionTraveler.Player;
using NUnit.Framework;

namespace DimensionTraveler.Tests
{
    public class CoyoteJumpStateTests
    {
        [TestCase(123.456d)]
        [TestCase(3600000d)]
        public void InclusiveDeadlineToleratesDoubleTimestampRoundOff(double left)
        {
            var state = new CoyoteJumpState();
            state.ObserveGround(true, left - 1d, false);
            state.ObserveGround(false, left, false);
            var deadline = left + (double)0.05f + (double)0.05f;
            Assert.That(state.CanJump(false, deadline, 0.1f), Is.True);
            Assert.That(state.CanJump(false, deadline + 0.000001d, 0.1f), Is.False);
        }

        private static CoyoteJumpState LeaveFloor()
        {
            var state = new CoyoteJumpState();
            state.ObserveGround(true, 1d, false);
            state.ObserveGround(false, 2d, false);
            return state;
        }

        [TestCase(0.01d, true)]
        [TestCase(0.099d, true)]
        [TestCase(0.1d, true)]
        [TestCase(0.10001d, false)]
        [TestCase(0.12d, false)]
        public void GraceStartsWhenActualGroundIsLost(double elapsed, bool expected)
        {
            Assert.That(LeaveFloor().CanJump(false, 2d + elapsed, 0.1f), Is.EqualTo(expected));
        }

        [Test]
        public void NeverGroundedBodyHasNoCoyoteOpportunity()
        {
            var state = new CoyoteJumpState();
            state.ObserveGround(false, 0d, false);
            Assert.That(state.CanJump(false, 0.01d, 0.1f), Is.False);
        }

        [Test]
        public void NormalJumpConsumesOpportunityBeforeLeavingFloor()
        {
            var state = new CoyoteJumpState();
            state.ObserveGround(true, 1d, false);
            state.Consume();
            state.ObserveGround(false, 1d, true);
            Assert.That(state.CanJump(false, 1.02d, 0.1f), Is.False);
        }

        [Test]
        public void CoyoteJumpCannotReuseConsumedOpportunity()
        {
            var state = LeaveFloor();
            Assert.That(state.CanJump(false, 2.04d, 0.1f), Is.True);
            state.Consume();
            Assert.That(state.CanJump(false, 2.06d, 0.1f), Is.False);
        }

        [Test]
        public void ActualLandingRestoresOpportunity()
        {
            var state = LeaveFloor();
            state.Consume();
            Assert.That(state.ObserveGround(true, 3d, false), Is.True);
            Assert.That(state.CanJump(true, 3d, 0f), Is.True);
            state.ObserveGround(false, 4d, false);
            Assert.That(state.CanJump(false, 4.04d, 0.1f), Is.True);
        }

        [Test]
        public void AirborneUpdatesAndLongerSettingsCannotRecreateExpiredOpportunity()
        {
            var state = LeaveFloor();
            Assert.That(state.CanJump(false, 2.12d, 0.1f), Is.False);
            state.ObserveGround(false, 2.13d, false);
            Assert.That(state.CanJump(false, 2.14d, 1f), Is.False);
        }

        [Test]
        public void UpwardLaunchDoesNotGrantWalkOffGrace()
        {
            var state = new CoyoteJumpState();
            state.ObserveGround(true, 1d, false);
            state.ObserveGround(false, 1.02d, true);
            Assert.That(state.CanJump(false, 1.04d, 0.1f), Is.False);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void DisabledOrInvalidGraceStillAllowsActualGroundJump(float duration)
        {
            var state = new CoyoteJumpState();
            state.ObserveGround(true, 1d, false);
            Assert.That(state.CanJump(true, 1d, duration), Is.True);
            state.ObserveGround(false, 2d, false);
            Assert.That(state.CanJump(false, 2.001d, duration), Is.False);
        }

        [Test]
        public void ResetRequiresActualGroundBeforeAnotherOpportunity()
        {
            var state = LeaveFloor();
            state.Reset();
            Assert.That(state.CanJump(false, 2.01d, 0.1f), Is.False);
        }
    }
}
