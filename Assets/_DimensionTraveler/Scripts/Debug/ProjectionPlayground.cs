using DimensionTraveler.Grounding;
using UnityEngine;

namespace DimensionTraveler.World
{
    // Static development-scene setup only. Does not move the player or implement dimension transitions.
    [DefaultExecutionOrder(-150)]
    [DisallowMultipleComponent]
    public sealed class ProjectionPlayground : MonoBehaviour
    {
        [SerializeField] private GroundDetector groundDetector;
        [SerializeField] private WorldProjectionGenerator projectionGenerator;
        [SerializeField] private bool projectedTestMode = true;
        [SerializeField] private bool correctInternalContacts = true;
        public bool CorrectInternalContacts { get => correctInternalContacts; set => correctInternalContacts = value; }
        private System.IDisposable contactRegistration;
        private ProjectionPlayerCollisionMode.Snapshot filters;
        private GroundGeometryMode previousMode;
        private WorldProjectionGenerator previousGenerator;
        private bool previousCollisions;
        private bool applied;

        public void Configure(GroundDetector detector, WorldProjectionGenerator generator, bool projected)
        {
            RestoreSetup();
            groundDetector = detector;
            projectionGenerator = generator;
            projectedTestMode = projected;
        }

        private void OnEnable()
        {
            if (Application.IsPlaying(gameObject) && groundDetector != null && projectionGenerator != null)
                ApplySetup();
        }
        private void OnDisable() => RestoreSetup();
        private void OnDestroy() => RestoreSetup();

        public bool ApplySetup()
        {
            if (!Application.IsPlaying(gameObject) || groundDetector == null || projectionGenerator == null)
                return false;
            var layer = LayerMask.NameToLayer(WorldProjectionGenerator.CollisionLayerName);
            var body = groundDetector.GetComponent<Rigidbody>();
            if (layer < 0 || body == null) return false;
            RestoreSetup();
            previousMode = groundDetector.GeometryMode;
            previousGenerator = groundDetector.ProjectionGenerator;
            previousCollisions = projectionGenerator.CollisionsEnabled;
            filters = ProjectionPlayerCollisionMode.Capture(body);
            ProjectionPlayerCollisionMode.Apply(body, projectedTestMode);
            applied = true;
            projectionGenerator.RefreshProjections();
            projectionGenerator.SetProjectionCollisionsEnabled(projectedTestMode);
            groundDetector.ConfigureGeometry(projectedTestMode ? GroundGeometryMode.Projected : GroundGeometryMode.Original,
                projectedTestMode ? projectionGenerator : null);
            if (projectedTestMode && correctInternalContacts)
                contactRegistration = projectionGenerator.RegisterProjectionPlayer(body);
            body.WakeUp();
            return true;
        }

        public void RestoreSetup()
        {
            if (!applied) return;
            contactRegistration?.Dispose();
            contactRegistration = null;
            filters?.Restore();
            filters = null;
            if (projectionGenerator != null) projectionGenerator.SetProjectionCollisionsEnabled(previousCollisions);
            if (groundDetector != null) groundDetector.ConfigureGeometry(previousMode, previousGenerator);
            applied = false;
        }

        private void OnDrawGizmos()
        {
            if (!Application.IsPlaying(gameObject) || groundDetector == null) return;
#if UNITY_EDITOR
            var support = groundDetector.State.SupportSurface;
            var depth = support.TryGetSourceDepth(out var x) ? x.ToString("F2") : "none";
            UnityEditor.Handles.Label(groundDetector.transform.position + Vector3.up * 1.5f,
                "Grounded=" + groundDetector.IsGrounded + "  source=" + (support.IsValid ? support.Id : "none")
                + "  original X=" + depth);
#endif
        }
    }
}
