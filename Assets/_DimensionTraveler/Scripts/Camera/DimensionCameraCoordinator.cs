using DimensionTraveler.Dimension;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using Unity.Cinemachine;
using UnityEngine;

namespace DimensionTraveler.Cameras
{
    // Presentation observes the committed dimension and reports its live request gate.
    [DisallowMultipleComponent, DefaultExecutionOrder(-50)]
    public sealed class DimensionCameraCoordinator : MonoBehaviour, IDimensionVelocityPolicy, IDimensionTransitionRequestGate
    {
        [SerializeField] private DimensionController controller;
        [SerializeField] private PlayerMotor motor;
        [SerializeField] private InputReader inputReader;
        [SerializeField] private Transform playerTarget;
        [SerializeField] private CinemachineBrain brain;
        [SerializeField] private CinemachineCamera threeDCamera;
        [SerializeField] private CinemachineCamera twoDCamera;
        [SerializeField] private Transform threeDFollowTarget;
        [SerializeField] private Transform twoDFollowTarget;
        [SerializeField] private Transform movementReference;
        [SerializeField, Min(0f)] private float blendSeconds = 0.35f;
        [SerializeField] private float yaw = -90f;
        [SerializeField] private float pitch = 18f;
        [SerializeField] private float minimumPitch = -10f;
        [SerializeField] private float maximumPitch = 45f;
        [SerializeField, Min(0f)] private float pointerSensitivity = 0.12f;
        [SerializeField, Min(0f)] private float stickDegreesPerSecond = 120f;
        [SerializeField, Min(0.1f)] private float distance = 7f;
        [SerializeField, Min(0.1f)] private float minimumDistance = 4f;
        [SerializeField, Min(0.1f)] private float maximumDistance = 10f;
        private CinemachineCamera selected;
        private Transform previousMovementReference;
        private CinemachineBlendDefinition previousBlend;
        private int previousThreeDPriority, previousTwoDPriority;
        private bool ownsSettings;
        private bool awaitingBrainUpdate;

        public bool IsAvailable => isActiveAndEnabled && ownsSettings;
        public CinemachineCamera SelectedCamera => selected;
        public Transform MovementReference => movementReference;
        public Vector2 OrbitAngles => new Vector2(yaw, pitch);
        public bool IsBlending => brain != null && brain.IsBlending;
        public float BlendSeconds => blendSeconds;
        public bool IsBlockingRequests
        {
            get
            {
                if (!IsAvailable || controller == null || brain == null || !brain.isActiveAndEnabled) return false;
                if (brain.OutputCamera != null && !brain.OutputCamera.isActiveAndEnabled) return false;
                var target = controller.CurrentDimension == DimensionMode.Dimension2D ? twoDCamera : threeDCamera;
                if (target == null || !target.isActiveAndEnabled || !brain.IsValidChannel(target)) return false;
                // Cover commit -> priority selection -> the Brain's first evaluation without a timer.
                return selected != target || awaitingBrainUpdate || brain.IsBlending;
            }
        }
        private void OnBrainUpdated(CinemachineBrain updatedBrain)
        {
            if (updatedBrain == brain) awaitingBrainUpdate = false;
        }

        private void OnEnable()
        {
            if (controller == null || motor == null || playerTarget == null || brain == null
                || threeDCamera == null || twoDCamera == null || threeDFollowTarget == null
                || twoDFollowTarget == null || movementReference == null) return;
            previousMovementReference = motor.MovementCamera;
            previousBlend = brain.DefaultBlend;
            previousThreeDPriority = threeDCamera.Priority;
            previousTwoDPriority = twoDCamera.Priority;
            ownsSettings = true;
            controller.SetRequestGate(this);
            CinemachineCore.CameraUpdatedEvent.AddListener(OnBrainUpdated);
            motor.MovementCamera = movementReference;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendSeconds);
            UpdateOrientation();
            SynchronizeCamera();
        }

        private void OnValidate()
        {
            minimumPitch = Mathf.Clamp(minimumPitch, -80f, 80f);
            maximumPitch = Mathf.Clamp(maximumPitch, minimumPitch, 80f);
            pitch = Mathf.Clamp(pitch, minimumPitch, maximumPitch);
            minimumDistance = Mathf.Max(0.1f, minimumDistance);
            maximumDistance = Mathf.Max(minimumDistance, maximumDistance);
            distance = Mathf.Clamp(distance, minimumDistance, maximumDistance);
            blendSeconds = Mathf.Max(0f, blendSeconds);
        }

        private void Update()
        {
            if (!IsAvailable) return;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, Mathf.Max(0f, blendSeconds));
            if (inputReader != null) ApplyLook(inputReader.LookInput, inputReader.LookIsPointerDelta, Time.unscaledDeltaTime);
            UpdateOrientation();
            SynchronizeCamera();
        }

        public void ApplyLook(Vector2 input, bool pointerDelta, float deltaTime)
        {
            if (!IsAvailable || controller.CurrentDimension != DimensionMode.Dimension3D
                || controller.TransitionState == DimensionTransitionState.Transitioning) return;
            var scale = pointerDelta ? pointerSensitivity : stickDegreesPerSecond * Mathf.Max(0f, deltaTime);
            var angles = DimensionCameraMath.Orbit(new Vector2(yaw, pitch), input * scale, minimumPitch, maximumPitch);
            yaw = angles.x; pitch = angles.y;
            UpdateOrientation();
        }

        private void UpdateOrientation()
        {
            movementReference.rotation = Quaternion.Euler(0f, yaw, 0f);
            threeDCamera.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            twoDCamera.transform.rotation = DimensionCameraMath.SideRotation;
            var composer = threeDCamera.GetComponent<CinemachinePositionComposer>();
            if (composer != null)
            {
                composer.CameraDistance = Mathf.Clamp(distance, minimumDistance, maximumDistance);
                threeDCamera.Lens.OrthographicSize = composer.CameraDistance
                    * Mathf.Tan(threeDCamera.Lens.FieldOfView * 0.5f * Mathf.Deg2Rad);
            }
            var sideComposer = twoDCamera.GetComponent<CinemachinePositionComposer>();
            if (sideComposer != null)
                twoDCamera.Lens.FieldOfView = 2f * Mathf.Atan(twoDCamera.Lens.OrthographicSize
                    / Mathf.Max(0.01f, sideComposer.CameraDistance)) * Mathf.Rad2Deg;
        }

        private void SynchronizeCamera()
        {
            var target = controller.CurrentDimension == DimensionMode.Dimension2D ? twoDCamera : threeDCamera;
            if (selected == target) return;
            if (selected != null && selected.Follow != null)
            {
                // The committed depth teleport changes the subject's coordinate frame.
                // Move the outgoing shot with it before blending, so the subject does not
                // become huge/off-screen while the camera travels between depth planes.
                // An outgoing side anchor may carry this offset while 3D is active; every
                // incoming/active 2D shot is explicitly restored to the X=0 plane below.
                var shift = Vector3.right * (playerTarget.position.x - selected.Follow.position.x);
                selected.Follow.position += shift;
                selected.OnTargetObjectWarped(selected.Follow, shift);
            }
            // Reset only the incoming shot at its committed landing pose. The outgoing anchor
            // stays still, including during an uncommitted teleport or a failed transaction.
            RefreshActiveTarget();
            target.PreviousStateIsValid = false;
            threeDCamera.Priority = target == threeDCamera ? 20 : 10;
            twoDCamera.Priority = target == twoDCamera ? 20 : 10;
            selected = target;
            awaitingBrainUpdate = true;
        }

        private void LateUpdate()
        {
            if (IsAvailable) RefreshActiveTarget();
        }

        private void RefreshActiveTarget()
        {
            if (controller.TransitionState == DimensionTransitionState.Transitioning) return;
            if (controller.CurrentDimension == DimensionMode.Dimension2D)
                twoDFollowTarget.position = DimensionCameraMath.SideTarget(playerTarget.position);
            else threeDFollowTarget.position = playerTarget.position;
        }

        public Vector3 ReinterpretVelocity(DimensionTransition transition, Vector3 velocity, float maximumSpeed)
        {
            return DimensionTransitionVelocity.Reinterpret(velocity, transition.Target, movementReference.rotation, maximumSpeed);
        }

        private void OnDisable()
        {
            if (!ownsSettings) return;
            CinemachineCore.CameraUpdatedEvent.RemoveListener(OnBrainUpdated);
            awaitingBrainUpdate = false;
            if (motor != null && motor.MovementCamera == movementReference) motor.MovementCamera = previousMovementReference;
            if (brain != null) brain.DefaultBlend = previousBlend;
            if (threeDCamera != null) threeDCamera.Priority = previousThreeDPriority;
            if (twoDCamera != null) twoDCamera.Priority = previousTwoDPriority;
            ownsSettings = false; selected = null;
        }
    }
}
