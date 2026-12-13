using DimensionTraveler.Input;
using UnityEngine;

namespace DimensionTraveler.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(TemporaryGroundContact))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private InputReader inputReader;
        [Tooltip("Temporary test mode. A future Dimension Controller can set MovementMode.")]
        [SerializeField] private PlayerMovementMode testMovementMode = PlayerMovementMode.TwoD;
        [Tooltip("Explicit movement reference; may later be the target camera's final orientation.")]
        [SerializeField] private Transform movementCamera;
        [SerializeField, Min(0f)] private float maximumMoveSpeed = 6f;
        [SerializeField, Min(0f)] private float groundAcceleration = 35f;
        [SerializeField, Min(0f)] private float groundDeceleration = 45f;
        [SerializeField, Min(0f)] private float airAcceleration = 28f;
        [SerializeField, Min(0f)] private float airDeceleration = 32f;
        [SerializeField, Min(0f)] private float maximumJumpHeight = 2.2f;
        [SerializeField, Min(0f)] private float minimumJumpHeight = 0.9f;

        private Rigidbody body;
        private TemporaryGroundContact groundContact;
        private Vector2 moveInput;
        private bool originalFreezePositionX;
        private bool jumpHeld;
        private bool jumpRequested;
        private bool jumpCutRequested;
        private bool jumpInProgress;

        public bool IsGrounded => groundContact != null && groundContact.IsGrounded
            && body.linearVelocity.y <= 0.1f;

        public PlayerMovementMode MovementMode
        {
            get => testMovementMode;
            set => testMovementMode = value;
        }

        public Transform MovementCamera
        {
            get => movementCamera;
            set => movementCamera = value;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            groundContact = GetComponent<TemporaryGroundContact>();
        }

        private void OnEnable()
        {
            originalFreezePositionX = (body.constraints & RigidbodyConstraints.FreezePositionX) != 0;
            ApplyDepthConstraint();
        }

        private void OnDisable()
        {
            SetDepthConstraint(originalFreezePositionX);
            moveInput = Vector2.zero;
            jumpHeld = false;
            jumpRequested = false;
            jumpCutRequested = false;
            jumpInProgress = false;
        }

        private void OnValidate()
        {
            maximumMoveSpeed = Mathf.Max(0f, maximumMoveSpeed);
            groundAcceleration = Mathf.Max(0f, groundAcceleration);
            groundDeceleration = Mathf.Max(0f, groundDeceleration);
            airAcceleration = PlayerMotorMath.SanitizeRate(airAcceleration);
            airDeceleration = PlayerMotorMath.SanitizeRate(airDeceleration);
            PlayerJumpMath.SanitizeHeights(ref maximumJumpHeight, ref minimumJumpHeight);
        }

        // Used by an external input provider when no InputReader is assigned.
        public void SetMoveInput(Vector2 input)
        {
            moveInput = input;
        }

        public void SetJumpInput(bool held)
        {
            SubmitJumpInput(new JumpInput(held, held && !jumpHeld, !held && jumpHeld));
        }

        public void SubmitJumpInput(JumpInput input)
        {
            // Check eligibility when the input arrives, not after a later landing.
            if (input.WasPressed && IsGrounded)
                jumpRequested = true;
            if (input.WasReleased || (jumpHeld && !input.IsHeld))
                jumpCutRequested = true;
            jumpHeld = input.IsHeld;
        }

        private void Update()
        {
            if (inputReader != null)
                SubmitJumpInput(inputReader.ConsumeJumpInput());
        }

        private void FixedUpdate()
        {
            Simulate(inputReader != null ? inputReader.MoveInput : moveInput, Time.fixedDeltaTime);
        }

        // Kept separate from Unity's callback for future physics scheduling.
        // Call only at the physics update stage, instead of the automatic FixedUpdate.
        public void Simulate(Vector2 input, float deltaTime)
        {
            ApplyDepthConstraint();
            var direction = testMovementMode == PlayerMovementMode.ThreeD && movementCamera == null
                ? Vector3.zero
                : PlayerMotorMath.CalculateDirection(input, testMovementMode,
                    movementCamera != null ? movementCamera.rotation : Quaternion.identity);
            var velocity = body.linearVelocity;
            if (testMovementMode == PlayerMovementMode.TwoD)
                velocity.x = 0f;

            // Launch clears ground contacts before choosing this step's horizontal rates.
            // Missing contacts (including landing before its callback) conservatively use air rates.
            velocity = ApplyJump(velocity);
            body.linearVelocity = PlayerMotorMath.CalculateVelocity(velocity, direction, IsGrounded,
                maximumMoveSpeed, groundAcceleration, groundDeceleration,
                airAcceleration, airDeceleration, deltaTime);
        }

        private Vector3 ApplyJump(Vector3 velocity)
        {
            if (IsGrounded)
                jumpInProgress = false;

            if (jumpRequested && IsGrounded && body.useGravity
                && PlayerJumpMath.CalculateInitialSpeed(maximumJumpHeight, Physics.gravity.y) > 0f)
            {
                velocity = PlayerJumpMath.StartJump(velocity, maximumJumpHeight, Physics.gravity.y);
                jumpInProgress = true;
                // A release before a fresh press must not shorten the new jump.
                // A complete tap ending released must still cut on this same step.
                jumpCutRequested = !jumpHeld;
                groundContact.ClearOnJump();
            }
            // Requests live for one physics step only, including requests that cannot execute.
            jumpRequested = false;

            if (jumpInProgress && jumpCutRequested)
                velocity = PlayerJumpMath.CutJump(velocity, minimumJumpHeight, maximumJumpHeight, Physics.gravity.y);
            jumpCutRequested = false;
            return velocity;
        }

        private void ApplyDepthConstraint()
        {
            // FreezePositionX anchors the current physical depth on each entry into 2D.
            // Preserve all unrelated position/rotation constraints.
            SetDepthConstraint(testMovementMode == PlayerMovementMode.TwoD);
        }

        private void SetDepthConstraint(bool freeze)
        {
            var constraints = freeze
                ? body.constraints | RigidbodyConstraints.FreezePositionX
                : body.constraints & ~RigidbodyConstraints.FreezePositionX;
            if (body.constraints != constraints)
                body.constraints = constraints;
        }
    }
}
