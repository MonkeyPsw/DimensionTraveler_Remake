using DimensionTraveler.Input;
using UnityEngine;

namespace DimensionTraveler.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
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

        private Rigidbody body;
        private Vector2 moveInput;
        private bool originalFreezePositionX;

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
        }

        private void OnValidate()
        {
            maximumMoveSpeed = Mathf.Max(0f, maximumMoveSpeed);
            groundAcceleration = Mathf.Max(0f, groundAcceleration);
            groundDeceleration = Mathf.Max(0f, groundDeceleration);
        }

        // Used by an external input provider when no InputReader is assigned.
        public void SetMoveInput(Vector2 input)
        {
            moveInput = input;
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

            body.linearVelocity = PlayerMotorMath.CalculateVelocity(velocity, direction,
                maximumMoveSpeed, groundAcceleration, groundDeceleration, deltaTime);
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
