namespace DimensionTraveler.Input
{
    public readonly struct JumpInput
    {
        public bool IsHeld { get; }
        public bool WasPressed { get; }
        public bool WasReleased { get; }

        public JumpInput(bool isHeld, bool wasPressed, bool wasReleased)
        {
            IsHeld = isHeld;
            WasPressed = wasPressed;
            WasReleased = wasReleased;
        }
    }

    // One-consumer edge transport between input updates and the next physics step.
    // Ground eligibility and request expiry belong to PlayerMotor.
    public sealed class JumpInputState
    {
        private bool held;
        private bool pressed;
        private bool released;

        public bool IsHeld => held;

        public void SetHeld(bool value)
        {
            if (held == value)
                return;
            held = value;
            if (value)
                pressed = true;
            else
                released = true;
        }

        public JumpInput Consume()
        {
            var input = new JumpInput(held, pressed, released);
            pressed = false;
            released = false;
            return input;
        }

        public void Reset()
        {
            held = false;
            pressed = false;
            released = false;
        }
    }
}
