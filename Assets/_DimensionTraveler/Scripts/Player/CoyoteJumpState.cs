using DimensionTraveler.Input;

namespace DimensionTraveler.Player
{
    // Jump eligibility only. The caller supplies actual ground facts and scaled gameplay time.
    public sealed class CoyoteJumpState
    {
        private bool wasGrounded;
        private bool opportunityAvailable;
        private double leftGroundAt = double.NegativeInfinity;

        public bool ObserveGround(bool actuallyGrounded, double now, bool rising)
        {
            var landed = actuallyGrounded && !wasGrounded;
            if (actuallyGrounded && !wasGrounded)
            {
                opportunityAvailable = true;
                leftGroundAt = double.NegativeInfinity;
            }
            else if (!actuallyGrounded && wasGrounded)
            {
                // Walking/falling off an edge grants grace; a jump or upward launch does not.
                if (opportunityAvailable && !rising)
                    leftGroundAt = now;
                else
                    Consume();
            }
            wasGrounded = actuallyGrounded;
            return landed;
        }

        public bool CanJump(bool actuallyGrounded, double now, float coyoteTime)
        {
            if (!opportunityAvailable)
                return false;
            if (actuallyGrounded)
                return true;
            var duration = JumpInputState.SanitizeTimeWindow(coyoteTime);
            var valid = duration > 0f && !double.IsNaN(now) && !double.IsInfinity(now)
                && !double.IsInfinity(leftGroundAt) && !double.IsNaN(leftGroundAt)
                && now >= leftGroundAt - JumpInputState.TimeComparisonTolerance
                && now - leftGroundAt <= duration + JumpInputState.TimeComparisonTolerance;
            if (!valid)
                Consume();
            return valid;
        }

        public void Consume()
        {
            opportunityAvailable = false;
            leftGroundAt = double.NegativeInfinity;
        }

        public void Reset()
        {
            wasGrounded = false;
            Consume();
        }
    }
}
