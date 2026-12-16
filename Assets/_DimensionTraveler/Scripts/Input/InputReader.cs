using UnityEngine;
using UnityEngine.InputSystem;

namespace DimensionTraveler.Input
{
    [DisallowMultipleComponent]
    public sealed class InputReader : MonoBehaviour
    {
        [SerializeField] private InputActionAsset inputActions;

        private InputAction moveAction;
        private InputAction jumpAction;
        private readonly JumpInputState jumpInput = new JumpInputState();

        public Vector2 MoveInput { get; private set; }
        public bool JumpHeld => jumpInput.IsHeld;

        public JumpInput ConsumeJumpInput()
        {
            return jumpInput.Consume();
        }

        private void Awake()
        {
            if (inputActions == null)
            {
                Debug.LogError("InputReader requires an Input Actions asset with Player/Move and Player/Jump.", this);
                enabled = false;
                return;
            }

            // Own only this action's lifecycle; never enable/disable the shared project asset.
            moveAction = inputActions.FindAction("Player/Move", true).Clone();
            jumpAction = inputActions.FindAction("Player/Jump", true).Clone();
            jumpAction.performed += OnJumpPressed;
            jumpAction.canceled += OnJumpReleased;
        }

        private void OnEnable()
        {
            moveAction?.Enable();
            jumpAction?.Enable();
        }

        private void Update()
        {
            MoveInput = moveAction == null ? Vector2.zero : moveAction.ReadValue<Vector2>();
        }

        private void OnDisable()
        {
            moveAction?.Disable();
            jumpAction?.Disable();
            MoveInput = Vector2.zero;
            jumpInput.Reset();
        }

        private void OnDestroy()
        {
            moveAction?.Dispose();
            if (jumpAction != null)
            {
                jumpAction.performed -= OnJumpPressed;
                jumpAction.canceled -= OnJumpReleased;
                jumpAction.Dispose();
            }
        }

        private void OnJumpPressed(InputAction.CallbackContext context)
        {
            jumpInput.SetHeld(true, Time.timeAsDouble);
        }

        private void OnJumpReleased(InputAction.CallbackContext context)
        {
            jumpInput.SetHeld(false);
        }
    }
}
