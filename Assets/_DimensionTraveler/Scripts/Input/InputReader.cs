using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DimensionTraveler.Input
{
    [DisallowMultipleComponent]
    public sealed class InputReader : MonoBehaviour
    {
        [SerializeField] private InputActionAsset inputActions;
        [Tooltip("Toggle request forwarded to DimensionController. Rebind here for playtests.")]
        [SerializeField] private InputAction dimensionToggle = new InputAction("DimensionToggle", InputActionType.Button, "<Keyboard>/e");

        private InputAction moveAction;
        private InputAction jumpAction;
        private InputAction lookAction;
        private InputAction dimensionToggleAction;
        private bool dimensionToggleHeld;
        private readonly JumpInputState jumpInput = new JumpInputState();

        public Vector2 MoveInput { get; private set; }
        public Vector2 LookInput => lookAction == null ? Vector2.zero : lookAction.ReadValue<Vector2>();
        public bool LookIsPointerDelta => lookAction?.activeControl?.device is Pointer;
        public bool JumpHeld => jumpInput.IsHeld;
        public event Action DimensionToggleRequested;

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
            lookAction = inputActions.FindAction("Player/Look", false)?.Clone();
            jumpAction.performed += OnJumpPressed;
            jumpAction.canceled += OnJumpReleased;
            dimensionToggleAction = dimensionToggle.Clone();
            dimensionToggleAction.performed += OnDimensionTogglePressed;
            dimensionToggleAction.canceled += OnDimensionToggleReleased;
        }

        private void OnEnable()
        {
            moveAction?.Enable();
            jumpAction?.Enable();
            lookAction?.Enable();
            dimensionToggleAction?.Enable();
        }

        private void Update()
        {
            MoveInput = moveAction == null ? Vector2.zero : moveAction.ReadValue<Vector2>();
        }

        private void OnDisable()
        {
            moveAction?.Disable();
            jumpAction?.Disable();
            lookAction?.Disable();
            dimensionToggleAction?.Disable();
            dimensionToggleHeld = false;
            MoveInput = Vector2.zero;
            jumpInput.Reset();
        }

        private void OnDestroy()
        {
            if (dimensionToggleAction != null)
            {
                dimensionToggleAction.performed -= OnDimensionTogglePressed;
                dimensionToggleAction.canceled -= OnDimensionToggleReleased;
                dimensionToggleAction.Dispose();
            }
            moveAction?.Dispose();
            lookAction?.Dispose();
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

        private void OnDimensionTogglePressed(InputAction.CallbackContext context)
        {
            if (dimensionToggleHeld) return;
            dimensionToggleHeld = true;
            DimensionToggleRequested?.Invoke();
        }

        private void OnDimensionToggleReleased(InputAction.CallbackContext context) => dimensionToggleHeld = false;

        private void OnJumpReleased(InputAction.CallbackContext context)
        {
            jumpInput.SetHeld(false);
        }
    }
}
