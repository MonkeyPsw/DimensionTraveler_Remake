using UnityEngine;
using UnityEngine.InputSystem;

namespace DimensionTraveler.Input
{
    [DisallowMultipleComponent]
    public sealed class InputReader : MonoBehaviour
    {
        [SerializeField] private InputActionAsset inputActions;

        private InputAction moveAction;

        public Vector2 MoveInput { get; private set; }

        private void Awake()
        {
            if (inputActions == null)
            {
                Debug.LogError("InputReader requires an Input Actions asset with Player/Move.", this);
                enabled = false;
                return;
            }

            // Own only this action's lifecycle; never enable/disable the shared project asset.
            moveAction = inputActions.FindAction("Player/Move", true).Clone();
        }

        private void OnEnable()
        {
            moveAction?.Enable();
        }

        private void Update()
        {
            MoveInput = moveAction == null ? Vector2.zero : moveAction.ReadValue<Vector2>();
        }

        private void OnDisable()
        {
            moveAction?.Disable();
            MoveInput = Vector2.zero;
        }

        private void OnDestroy()
        {
            moveAction?.Dispose();
        }
    }
}
