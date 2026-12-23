using DimensionTraveler.Grounding;
using DimensionTraveler.Input;
using UnityEngine;

namespace DimensionTraveler.Dimension
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(GroundDetector))]
    public sealed class DimensionController : MonoBehaviour
    {
        [SerializeField] private DimensionMode initialDimension = DimensionMode.Dimension3D;
        [Tooltip("Fallback for controllers without a camera request gate. A connected camera replaces this timer.")]
        [SerializeField, Min(0f)] private float cooldownSeconds = DimensionTransitionSession.DefaultCooldown;
        [SerializeField] private InputReader inputReader;
        [Tooltip("IDimensionTransitionExecutor. Defaults to DimensionPhysicsTransition on this player when present.")]
        [SerializeField] private MonoBehaviour transitionExecutor;
        private GroundDetector groundDetector;
        private DimensionTransitionSession session;
        private InputReader subscribedReader;
        private IDimensionTransitionRequestGate requestGate;
        internal void SetRequestGate(IDimensionTransitionRequestGate gate)
        {
            requestGate = gate;
            if (session != null) session.RequestGate = ReadRequestGate;
        }
        private bool ReadRequestGate() => requestGate != null
            && (!(requestGate is Object unityObject) || unityObject != null) && requestGate.IsBlockingRequests;

        public DimensionMode CurrentDimension => session != null ? session.CurrentDimension : initialDimension;
        public DimensionTransitionState TransitionState => session?.State ?? DimensionTransitionState.Ready;
        public DimensionRequestResult LastRequestResult => session?.LastRequestResult ?? DimensionRequestResult.None;
        public DimensionRequestResult LastTransitionResult => session?.LastTransitionResult ?? DimensionRequestResult.None;
        public long LastTransitionId => session?.LastTransitionId ?? 0;
        public DimensionTransition? ActiveTransition => session?.ActiveTransition;
        public bool CanToggle => EvaluateTransition(CurrentDimension == DimensionMode.Dimension3D
            ? DimensionMode.Dimension2D : DimensionMode.Dimension3D) == DimensionRequestResult.Accepted;
        public float CooldownSeconds
        {
            get => cooldownSeconds;
            set
            {
                cooldownSeconds = DimensionTransitionSession.SanitizeCooldown(value);
                if (session != null) session.CooldownSeconds = cooldownSeconds;
            }
        }

        private void Awake()
        {
            groundDetector = GetComponent<GroundDetector>();
            if (inputReader == null) inputReader = GetComponent<InputReader>();
            if (transitionExecutor == null) transitionExecutor = GetComponent<DimensionPhysicsTransition>();
            session = new DimensionTransitionSession(initialDimension,
                () => groundDetector != null && groundDetector.isActiveAndEnabled ? groundDetector.State : default,
                () => Time.timeAsDouble, transitionExecutor as IDimensionTransitionExecutor);
            session.CooldownSeconds = cooldownSeconds;
            if (requestGate != null) session.RequestGate = ReadRequestGate;
            session.SetEnabled(isActiveAndEnabled);
        }
        private void OnEnable()
        {
            session?.SetEnabled(true);
            subscribedReader = inputReader;
            if (subscribedReader != null) subscribedReader.DimensionToggleRequested += OnToggleRequested;
        }
        private void OnDisable()
        {
            if (subscribedReader != null) subscribedReader.DimensionToggleRequested -= OnToggleRequested;
            subscribedReader = null;
            session?.SetEnabled(false);
        }
        private void Update() => session?.Tick();
        private void OnValidate()
        {
            if (!DimensionTransitionSession.IsMode(initialDimension)) initialDimension = DimensionMode.Dimension3D;
            CooldownSeconds = cooldownSeconds;
        }
        private void OnToggleRequested() => RequestToggle();
        public DimensionRequestResult EvaluateTransition(DimensionMode target) => isActiveAndEnabled && session != null
            ? session.Evaluate(target) : DimensionRequestResult.ControllerDisabled;
        public DimensionRequestResult RequestToggle() => session != null
            ? session.RequestToggle() : DimensionRequestResult.ControllerDisabled;
        public DimensionRequestResult RequestTransition(DimensionMode target) => session != null
            ? session.RequestTransition(target) : DimensionRequestResult.ControllerDisabled;
        public void CancelTransition() => session?.CancelTransition();
        public DimensionRequestResult ValidateActiveTransition(long id) => session != null
            ? session.ValidateActiveTransition(id) : DimensionRequestResult.ControllerDisabled;
    }
}
