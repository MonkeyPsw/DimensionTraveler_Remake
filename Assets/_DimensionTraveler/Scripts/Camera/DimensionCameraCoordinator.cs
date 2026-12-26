using DimensionTraveler.Dimension;
using DimensionTraveler.Input;
using DimensionTraveler.Player;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Serialization;

namespace DimensionTraveler.Cameras
{
    // Presentation observes the committed dimension and reports its live request gate.
    [DisallowMultipleComponent, DefaultExecutionOrder(-50)]
    public sealed class DimensionCameraCoordinator : MonoBehaviour, IDimensionVelocityPolicy, IDimensionTransitionRequestGate
    {
        public enum ThreeDReturnPolicy { KeepLastView, ReturnToDefault }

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
        [Tooltip("Initial 3D yaw. Zero looks along world +Z from the -Z side of the player.")]
        [SerializeField, FormerlySerializedAs("yaw")] private float defaultYaw = 0f;
        [SerializeField, FormerlySerializedAs("pitch")] private float defaultPitch = 18f;
        [Tooltip("Keep the last orbit, or return to the default angles after a successful 2D to 3D transition.")]
        [SerializeField] private ThreeDReturnPolicy returnPolicy = ThreeDReturnPolicy.KeepLastView;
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
        private DimensionPhysicsTransition physicsTransition;
        private bool compensatingPhysicalDepth;
        private float yaw, pitch;
        private bool orbitInitialized;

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
            physicsTransition = controller.GetComponent<DimensionPhysicsTransition>();
            compensatingPhysicalDepth = false;
            if (!orbitInitialized) { ApplyDefaultOrbit(); orbitInitialized = true; }
            controller.SetRequestGate(this);
            CinemachineCore.CameraUpdatedEvent.AddListener(OnBrainUpdated);
            motor.MovementCamera = movementReference;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, blendSeconds);
            UpdateOrientation();
            SynchronizePhysicalDepth();
            SynchronizeCamera();
        }

        private void OnValidate()
        {
            minimumPitch = Mathf.Clamp(minimumPitch, -80f, 80f);
            maximumPitch = Mathf.Clamp(maximumPitch, minimumPitch, 80f);
            defaultPitch = Mathf.Clamp(defaultPitch, minimumPitch, maximumPitch);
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
            SynchronizeReturnOrientation();
            if (inputReader != null) ApplyLook(inputReader.LookInput, inputReader.LookIsPointerDelta, Time.unscaledDeltaTime);
            UpdateOrientation();
            SynchronizePhysicalDepth();
            SynchronizeCamera();
        }

        private void FixedUpdate()
        {
            // Also cover consecutive physics steps before the next rendered frame.
            // This component runs before PlayerMotor, so resumed movement uses the target yaw.
            if (IsAvailable) SynchronizeReturnOrientation();
        }

        private void ApplyDefaultOrbit()
        {
            yaw = defaultYaw;
            pitch = Mathf.Clamp(defaultPitch, minimumPitch, maximumPitch);
        }

        private void SynchronizeReturnOrientation()
        {
            if (returnPolicy != ThreeDReturnPolicy.ReturnToDefault || selected != twoDCamera
                || controller.CurrentDimension != DimensionMode.Dimension3D) return;
            // Observe the committed dimension only; failures and cancellations retain the orbit.
            ApplyDefaultOrbit();
            UpdateOrientation();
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
            WarpSelectedDepthToPlayer();
            // Reset only the incoming shot at its committed landing pose. The outgoing anchor
            // keeps its Y/Z framing; depth follows physical placement before it is committed.
            RefreshActiveTarget();
            target.PreviousStateIsValid = false;
            threeDCamera.Priority = target == threeDCamera ? 20 : 10;
            twoDCamera.Priority = target == twoDCamera ? 20 : 10;
            selected = target;
            awaitingBrainUpdate = true;
        }

        private void LateUpdate()
        {
            if (!IsAvailable) return;
            // Interpolation publishes the rendered pose before LateUpdate. Match that pose
            // before the Brain evaluates the shot, as well as the Update selection boundary.
            SynchronizePhysicalDepth();
            RefreshActiveTarget();
        }

        private void SynchronizePhysicalDepth()
        {
            bool applied = controller.ActiveTransition.HasValue && physicsTransition != null
                && physicsTransition.HasAppliedPhysics;
            // One final observation after commit/rollback aligns with the actual restored pose.
            // Ordinary 3D movement still uses the existing tracking/damping path.
            if (applied || compensatingPhysicalDepth) WarpSelectedDepthToPlayer();
            compensatingPhysicalDepth = applied;
        }

        private void WarpSelectedDepthToPlayer()
        {
            if (selected == null || selected.Follow == null) return;
            var shift = Vector3.right * (playerTarget.position.x - selected.Follow.position.x);
            if (shift.x == 0f) return;
            selected.Follow.position += shift;
            selected.OnTargetObjectWarped(selected.Follow, shift);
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
            // The executor captures this intent during placement. Preview the incoming yaw
            // without resetting the retained orbit before physics has actually succeeded.
            var rotation = transition.Target == DimensionMode.Dimension3D && returnPolicy == ThreeDReturnPolicy.ReturnToDefault
                ? Quaternion.Euler(0f, defaultYaw, 0f) : movementReference.rotation;
            return DimensionTransitionVelocity.Reinterpret(velocity, transition.Target, rotation, maximumSpeed);
        }

        private void OnDisable()
        {
            if (!ownsSettings) return;
            CinemachineCore.CameraUpdatedEvent.RemoveListener(OnBrainUpdated);
            awaitingBrainUpdate = false;
            compensatingPhysicalDepth = false;
            if (motor != null && motor.MovementCamera == movementReference) motor.MovementCamera = previousMovementReference;
            if (brain != null) brain.DefaultBlend = previousBlend;
            if (threeDCamera != null) threeDCamera.Priority = previousThreeDPriority;
            if (twoDCamera != null) twoDCamera.Priority = previousTwoDPriority;
            ownsSettings = false; selected = null;
        }
    }
}
