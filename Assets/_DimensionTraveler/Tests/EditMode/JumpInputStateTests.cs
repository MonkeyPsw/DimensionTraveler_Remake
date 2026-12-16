using DimensionTraveler.Input;
using NUnit.Framework;

namespace DimensionTraveler.Tests
{
    public class JumpInputStateTests
    {
        [Test]
        public void InclusiveBufferDeadlineToleratesTimestampRoundOff()
        {
            var state = new JumpInputState();
            const double pressed = 123.456d;
            state.Submit(new JumpInput(true, true, false, pressed), pressed);
            var deadline = pressed + (double)0.05f + (double)0.05f;
            Assert.That(state.HasValidRequest(deadline, 0.1f), Is.True);
            Assert.That(state.HasValidRequest(deadline + 0.000001d, 0.1f), Is.False);
        }

        [Test]
        public void SettingBufferToZeroAlsoDisablesAnExistingLandingDelivery()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            state.CompletePhysicsStep(1.04d, 0.1f);
            state.NotifyLanding(1.06d, 0.1f);
            Assert.That(state.HasValidRequest(1.08d, 0f), Is.False);
        }

        [TestCase(0.01d)]
        [TestCase(0.02d)]
        [TestCase(0.033d)]
        public void BufferedRequestUsesElapsedGameTimeAcrossDifferentPhysicsIntervals(double step)
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            for (var now = 1d + step; now < 1.1d; now += step)
            {
                Assert.That(state.HasValidRequest(now, 0.1f), Is.True);
                state.CompletePhysicsStep(now, 0.1f);
            }
            Assert.That(state.HasValidRequest(1.10001d, 0.1f), Is.False);
        }

        [Test]
        public void BufferIncludesDeadlineButNotLaterTimes()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            Assert.That(state.HasValidRequest(1d + (double)0.1f, 0.1f), Is.True);
            Assert.That(state.HasValidRequest(1.10001d, 0.1f), Is.False);
        }

        [Test]
        public void ConsumedRequestCannotExecuteTwiceOrRegenerateFromHeldInput()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            Assert.That(state.TryConsumeRequest(1.02d, 0.1f, out _), Is.True);
            Assert.That(state.TryConsumeRequest(1.02d, 0.1f, out _), Is.False);
            state.Submit(new JumpInput(true, false, false), 1.03d);
            Assert.That(state.HasValidRequest(1.04d, 0.1f), Is.False);
        }

        [Test]
        public void ReleasedBufferedRequestRemainsShortEvenAfterWaiting()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            state.Submit(new JumpInput(false, false, true), 1.02d);
            state.CompletePhysicsStep(1.04d, 0.1f);
            Assert.That(state.TryConsumeRequest(1.08d, 0.1f, out var released), Is.True);
            Assert.That(released, Is.True);
        }

        [Test]
        public void InputTimestampSurvivesTransportInsteadOfRestartingBufferOnReceipt()
        {
            var source = new JumpInputState();
            source.SetHeld(true, 1.003d);
            source.SetHeld(false);
            var receiver = new JumpInputState();
            receiver.Submit(source.Consume(), 1.05d);
            Assert.That(receiver.HasValidRequest(1.102d, 0.1f), Is.True);
            Assert.That(receiver.HasValidRequest(1.104d, 0.1f), Is.False);
        }

        [Test]
        public void LandingAtDeadlineDeliversOnceToTheFollowingPhysicsStep()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(false, true, true, 1d), 1d);
            state.CompletePhysicsStep(1.08d, 0.1f);
            state.NotifyLanding(1d + (double)0.1f, 0.1f);
            Assert.That(state.TryConsumeRequest(1.12d, 0.1f, out var released), Is.True);
            Assert.That(released, Is.True);
            Assert.That(state.TryConsumeRequest(1.12d, 0.1f, out _), Is.False);
        }

        [Test]
        public void LandingAfterExpiryCannotRestoreRequest()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            state.NotifyLanding(1.10001d, 0.1f);
            Assert.That(state.TryConsumeRequest(1.12d, 0.1f, out _), Is.False);
        }

        [Test]
        public void LandingDeliveryCannotRemainPendingForExtraPhysicsSteps()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            state.NotifyLanding(1.1d, 0.1f);
            Assert.That(state.HasValidRequest(1.12d, 0.1f), Is.True);
            state.CompletePhysicsStep(1.12d, 0.1f);
            Assert.That(state.HasValidRequest(1.14d, 0.1f), Is.False);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        [TestCase(float.NaN)]
        [TestCase(float.PositiveInfinity)]
        public void DisabledBufferKeepsOnlyFirstPhysicsDelivery(float duration)
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            Assert.That(state.HasValidRequest(1.02d, duration), Is.True);
            state.CompletePhysicsStep(1.02d, duration);
            state.NotifyLanding(1.04d, duration);
            Assert.That(state.HasValidRequest(1.04d, duration), Is.False);
        }

        [Test]
        public void PausedGameClockDoesNotExpireRequest()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            for (var frame = 0; frame < 100; frame++)
            {
                state.CompletePhysicsStep(1.04d, 0.1f);
                Assert.That(state.HasValidRequest(1.04d, 0.1f), Is.True);
            }
            Assert.That(state.HasValidRequest(1.12d, 0.1f), Is.False);
        }

        [Test]
        public void ResetDropsBufferedRequest()
        {
            var state = new JumpInputState();
            state.Submit(new JumpInput(true, true, false, 1d), 1d);
            state.Reset();
            Assert.That(state.HasValidRequest(1.02d, 0.1f), Is.False);
        }

        [Test]
        public void PressAndReleaseBetweenPhysicsStepsAreBothRetained()
        {
            var state = new JumpInputState();
            state.SetHeld(true);
            state.SetHeld(false);
            var input = state.Consume();
            Assert.That(input.WasPressed, Is.True);
            Assert.That(input.WasReleased, Is.True);
            Assert.That(input.IsHeld, Is.False);
        }

        [Test]
        public void ConsumingEdgesDoesNotLoseHeldState()
        {
            var state = new JumpInputState();
            state.SetHeld(true);
            Assert.That(state.Consume().WasPressed, Is.True);
            var next = state.Consume();
            Assert.That(next.IsHeld, Is.True);
            Assert.That(next.WasPressed, Is.False);
            Assert.That(next.WasReleased, Is.False);
        }

        [Test]
        public void RepeatedHeldUpdatesDoNotCreateRepeatedPresses()
        {
            var state = new JumpInputState();
            state.SetHeld(true);
            state.Consume();
            state.SetHeld(true);
            Assert.That(state.Consume().WasPressed, Is.False);
        }

        [Test]
        public void ReleaseIsDeliveredOnlyOnce()
        {
            var state = new JumpInputState();
            state.SetHeld(true);
            state.Consume();
            state.SetHeld(false);
            Assert.That(state.Consume().WasReleased, Is.True);
            Assert.That(state.Consume().WasReleased, Is.False);
        }

        [Test]
        public void ResetClearsHeldAndPendingEdges()
        {
            var state = new JumpInputState();
            state.SetHeld(true);
            state.Reset();
            var input = state.Consume();
            Assert.That(input.IsHeld || input.WasPressed || input.WasReleased, Is.False);
        }

        [Test]
        public void MultipleEdgesKeepFinalHeldState()
        {
            var state = new JumpInputState();
            state.SetHeld(true);
            state.SetHeld(false);
            state.SetHeld(true);
            var input = state.Consume();
            Assert.That(input.IsHeld && input.WasPressed && input.WasReleased, Is.True);
        }
    }
}
