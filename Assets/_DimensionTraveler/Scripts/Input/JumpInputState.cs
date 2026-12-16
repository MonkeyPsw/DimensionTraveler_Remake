namespace DimensionTraveler.Input
{
    public readonly struct JumpInput
    {
        public bool IsHeld { get; }
        public bool WasPressed { get; }
        public bool WasReleased { get; }
        public double PressedAt { get; }

        public JumpInput(bool isHeld, bool wasPressed, bool wasReleased, double pressedAt = double.NaN)
        {
            IsHeld = isHeld;
            WasPressed = wasPressed;
            WasReleased = wasReleased;
            PressedAt = pressedAt;
        }
    }

    // InputReader collects edges; PlayerMotor owns a separate instance for timed request consumption.
    // No ground or Rigidbody state belongs here.
    public sealed class JumpInputState
    {
        // One nanosecond protects inclusive deadlines from double subtraction round-off, not a physics step of grace.
        internal const double TimeComparisonTolerance = 1e-9d;
        private bool held;
        private bool pressed;
        private bool released;
        private double pressedAt = double.NaN;
        private bool requestPending;
        private bool awaitingFirstPhysicsStep;
        private bool landingDelivery;
        private bool requestReleased;
        private double requestedAt;

        public bool IsHeld => held;

        public void SetHeld(bool value, double gameplayTime = double.NaN)
        {
            if (held == value)
                return;
            held = value;
            if (value)
            {
                pressed = true;
                pressedAt = gameplayTime;
            }
            else
                released = true;
        }

        public JumpInput Consume()
        {
            var input = new JumpInput(held, pressed, released, pressedAt);
            pressed = false;
            released = false;
            return input;
        }

        public void Submit(JumpInput input, double fallbackTime)
        {
            if (input.WasPressed)
            {
                requestPending = true;
                awaitingFirstPhysicsStep = true;
                landingDelivery = false;
                requestedAt = IsFinite(input.PressedAt) ? input.PressedAt : fallbackTime;
                requestReleased = !input.IsHeld;
            }
            else if (requestPending && (input.WasReleased || (held && !input.IsHeld)))
                requestReleased = true;
            held = input.IsHeld;
        }

        public bool HasValidRequest(double now, float bufferTime)
        {
            if (!requestPending)
                return false;
            var duration = SanitizeTimeWindow(bufferTime);
            // Zero disables gameplay buffering, while retaining delivery to the first physics step.
            var valid = IsFinite(now) && IsFinite(requestedAt)
                && (duration == 0f ? awaitingFirstPhysicsStep
                    : landingDelivery || now - requestedAt <= duration + TimeComparisonTolerance);
            if (!valid)
                DiscardRequest();
            return valid;
        }

        public bool TryConsumeRequest(double now, float bufferTime, out bool wasReleased)
        {
            wasReleased = false;
            if (!HasValidRequest(now, bufferTime))
                return false;
            wasReleased = requestReleased;
            DiscardRequest();
            return true;
        }

        public void NotifyLanding(double landedAt, float bufferTime)
        {
            // Qualification occurs at contact time, even when execution is on the following fixed step.
            if (SanitizeTimeWindow(bufferTime) > 0f && HasValidRequest(landedAt, bufferTime))
                landingDelivery = true;
        }

        public void CompletePhysicsStep(double now, float bufferTime)
        {
            awaitingFirstPhysicsStep = false;
            landingDelivery = false;
            HasValidRequest(now, bufferTime);
        }

        public static float SanitizeTimeWindow(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || value < 0f ? 0f : value;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private void DiscardRequest()
        {
            requestPending = false;
            awaitingFirstPhysicsStep = false;
            landingDelivery = false;
            requestReleased = false;
        }

        public void Reset()
        {
            held = false;
            pressed = false;
            released = false;
            pressedAt = double.NaN;
            DiscardRequest();
        }
    }
}
