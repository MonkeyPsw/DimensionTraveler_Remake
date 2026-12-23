using DimensionTraveler.Input;
using DimensionTraveler.Grounding;
using UnityEngine;

namespace DimensionTraveler.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(GroundDetector))]
    public sealed class PlayerMotor : MonoBehaviour
    {
        [SerializeField] private InputReader inputReader;
        [Tooltip("The active DimensionPhysicsTransition sets the physical movement mode.")]
        [SerializeField] private PlayerMovementMode testMovementMode = PlayerMovementMode.TwoD;
        [Tooltip("Stable target-camera movement basis. Do not use the blending output camera as this reference.")]
        [SerializeField] private Transform movementCamera;
        [SerializeField, Min(0f)] private float maximumMoveSpeed = 6f;
        [SerializeField, Min(0f)] private float groundAcceleration = 35f;
        [SerializeField, Min(0f)] private float groundDeceleration = 45f;
        [SerializeField, Min(0f)] private float airAcceleration = 28f;
        [SerializeField, Min(0f)] private float airDeceleration = 32f;
        [SerializeField, Min(0f)] private float maximumJumpHeight = 2.2f;
        [SerializeField, Min(0f)] private float minimumJumpHeight = 0.9f;
        [SerializeField, Min(0f)] private float coyoteTime = 0.1f;
        [SerializeField, Min(0f)] private float jumpBufferTime = 0.1f;

        private Rigidbody body;
        private GroundDetector groundContact;
        private Vector2 moveInput;
        private bool originalFreezePositionX;
        private readonly JumpInputState jumpInput = new JumpInputState();
        private readonly CoyoteJumpState jumpOpportunity = new CoyoteJumpState();
        private double simulationTime;
        private bool jumpCutRequested;
        private bool jumpInProgress;

        public bool IsGrounded => groundContact != null && groundContact.IsGrounded;
        public float MaximumMoveSpeed => maximumMoveSpeed;
        // A physical transition owns the intervening steps; input/jump buffering remains intact.
        public bool IsTransitionSuspended { get; internal set; }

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
            groundContact = GetComponent<GroundDetector>();
            groundContact.GroundedChanged += OnGroundedChanged;
        }

        private void OnEnable()
        {
            originalFreezePositionX = (body.constraints & RigidbodyConstraints.FreezePositionX) != 0;
            ApplyDepthConstraint();
            simulationTime = Time.fixedTimeAsDouble;
            jumpInput.Reset();
            jumpOpportunity.Reset();
            ObserveGround(simulationTime);
        }

        private void OnDisable()
        {
            SetDepthConstraint(originalFreezePositionX);
            moveInput = Vector2.zero;
            jumpInput.Reset();
            jumpOpportunity.Reset();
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
            coyoteTime = JumpInputState.SanitizeTimeWindow(coyoteTime);
            jumpBufferTime = JumpInputState.SanitizeTimeWindow(jumpBufferTime);
        }

        // Used by an external input provider when no InputReader is assigned.
        public void SetMoveInput(Vector2 input)
        {
            moveInput = input;
        }

        public void SetJumpInput(bool held)
        {
            SubmitJumpInput(new JumpInput(held, held && !jumpInput.IsHeld, !held && jumpInput.IsHeld));
        }

        public void SubmitJumpInput(JumpInput input)
        {
            if (input.WasReleased || (jumpInput.IsHeld && !input.IsHeld))
                jumpCutRequested = true;
            jumpInput.Submit(input, simulationTime);
        }

        private void Update()
        {
            if (inputReader != null)
                SubmitJumpInput(inputReader.ConsumeJumpInput());
        }

        private void FixedUpdate()
        {
            Simulate(inputReader != null ? inputReader.MoveInput : moveInput,
                Time.fixedDeltaTime, Time.fixedTimeAsDouble);
        }

        // Kept separate from Unity's callback for future physics scheduling.
        // Call only at the physics update stage, instead of the automatic FixedUpdate.
        public void Simulate(Vector2 input, float deltaTime)
        {
            Simulate(input, deltaTime, simulationTime + Mathf.Max(0f, deltaTime));
        }

        public void Simulate(Vector2 input, float deltaTime, double gameplayTime)
        {
            if (IsTransitionSuspended) return;
            groundContact.PreparePhysicsStep();
            simulationTime = System.Math.Max(simulationTime, gameplayTime);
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
            var actuallyGrounded = IsGrounded;
            ObserveGround(simulationTime);
            if (actuallyGrounded)
                jumpInProgress = false;

            // Actual ground has priority; grace is considered only when actual ground is absent.
            var canJump = jumpOpportunity.CanJump(actuallyGrounded, simulationTime, coyoteTime);
            var hasRequest = jumpInput.HasValidRequest(simulationTime, jumpBufferTime);
            if (hasRequest && canJump && body.useGravity
                && PlayerJumpMath.CalculateInitialSpeed(maximumJumpHeight, Physics.gravity.y) > 0f
                && jumpInput.TryConsumeRequest(simulationTime, jumpBufferTime, out var requestReleased))
            {
                velocity = PlayerJumpMath.StartJump(velocity, maximumJumpHeight, Physics.gravity.y);
                jumpInProgress = true;
                jumpCutRequested = requestReleased;
                jumpOpportunity.Consume();
                groundContact.InvalidateForJump();
            }

            if (jumpInProgress && jumpCutRequested)
                velocity = PlayerJumpMath.CutJump(velocity, minimumJumpHeight, maximumJumpHeight, Physics.gravity.y);
            jumpCutRequested = false;
            jumpInput.CompletePhysicsStep(simulationTime, jumpBufferTime);
            return velocity;
        }

        private void ObserveGround(double now)
        {
            if (jumpOpportunity.ObserveGround(IsGrounded, now, body.linearVelocity.y > 0.1f))
                jumpInput.NotifyLanding(now, jumpBufferTime);
        }

        private void OnGroundedChanged(bool grounded)
        {
            if (body != null)
                ObserveGround(System.Math.Max(simulationTime, Time.timeAsDouble));
        }

        private void OnDestroy()
        {
            if (groundContact != null)
                groundContact.GroundedChanged -= OnGroundedChanged;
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
