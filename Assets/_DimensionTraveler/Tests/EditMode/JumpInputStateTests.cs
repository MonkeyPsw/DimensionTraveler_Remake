using DimensionTraveler.Input;
using NUnit.Framework;

namespace DimensionTraveler.Tests
{
    public class JumpInputStateTests
    {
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
