using System;
using System.Collections.Generic;
using DimensionTraveler.Grounding;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DimensionTraveler.World
{
    [ExecuteAlways]
    [DefaultExecutionOrder(-200)]
    [DisallowMultipleComponent]
    public sealed class WorldProjectionGenerator : MonoBehaviour
    {
        public const string CollisionLayerName = "WorldProjection";
        public const int CollisionOverridePriority = 64;
        private const int DormantLayer = 2; // Ignore Raycast: preserves existing default grounding probes.

        [SerializeField] private SupportSurfaceIdentity[] sourceIdentities = Array.Empty<SupportSurfaceIdentity>();
        [SerializeField] private float projectionThickness = 1f;
        [SerializeField] private bool drawGizmos = true;
        [SerializeField, TextArea(2, 8)] private string lastReport;

        private readonly Dictionary<Collider, ProjectionColliderLink> generated
            = new Dictionary<Collider, ProjectionColliderLink>();
        private readonly List<Collider> removed = new List<Collider>();
        private Transform generatedRoot;
        private bool collisionsEnabled;
        private ProjectionContactFilter contactFilter;
        private int collisionUsers;
        private bool collisionsBeforeUsers;

        private sealed class CollisionLease : IDisposable
        {
            private WorldProjectionGenerator owner;
            internal CollisionLease(WorldProjectionGenerator value) { owner = value; }
            public void Dispose()
            {
                var previous = owner;
                owner = null;
                if (previous != null && --previous.collisionUsers == 0)
                    previous.SetProjectionCollisionsEnabled(previous.collisionsBeforeUsers);
            }
        }

        // Keep representations usable for other 2D players when one player returns to 3D.
        internal IDisposable AcquireProjectionCollisions()
        {
            if (collisionUsers == 0) collisionsBeforeUsers = collisionsEnabled;
            if (!SetProjectionCollisionsEnabled(true)) throw new InvalidOperationException("Projection collisions unavailable.");
            collisionUsers++;
            return new CollisionLease(this);
        }

        // Registration is scoped to this generator and released by its player setup/transition owner.
        internal IDisposable RegisterProjectionPlayer(Rigidbody body)
        {
            if (contactFilter == null) contactFilter = new ProjectionContactFilter(this);
            return contactFilter.Register(body);
        }

        public ProjectionMapping Mapping { get; private set; }
        public int GeneratedCount => generated.Count;
        public Transform GeneratedRoot => generatedRoot;
        public float ProjectionThickness => projectionThickness;
        public bool CollisionsEnabled => collisionsEnabled;
        public string LastReport => lastReport;

        public void SetSources(IEnumerable<SupportSurfaceIdentity> sources)
        {
            if (sources == null) throw new ArgumentNullException(nameof(sources));
            sourceIdentities = new List<SupportSurfaceIdentity>(sources).ToArray();
        }

        public bool TrySetThickness(float thickness)
        {
            if (!BoxProjectionGeometry.IsValidThickness(thickness)) return false;
            projectionThickness = thickness;
            return true;
        }

        private void OnEnable()
        {
            collisionsEnabled = collisionUsers > 0;
            if (Application.IsPlaying(gameObject)) RefreshProjections();
        }

        private void FixedUpdate()
        {
            if (Application.IsPlaying(gameObject)) PruneInvalidSources();
        }

        private void OnDisable() => ClearProjections();
        private void OnDestroy()
        {
            ClearProjections();
            contactFilter?.Dispose();
        }

        /// <summary>Explicit authoring refresh, not continuous geometry tracking. Keeps unchanged shapes.</summary>
        public bool RefreshProjections()
        {
            if (!isActiveAndEnabled || !BoxProjectionGeometry.IsValidThickness(projectionThickness)
                || LayerMask.NameToLayer(CollisionLayerName) < 0)
            {
                lastReport = "Refresh rejected: inactive owner, InvalidThickness or missing WorldProjection layer.";
                ClearProjections();
                return false;
            }
            foreach (var record in generated.Values)
                if (!ReferenceEquals(record, null)) Mapping?.UnbindProjection(record.Representation);
            Mapping = new ProjectionMapping(sourceIdentities ?? Array.Empty<SupportSurfaceIdentity>());
            var wanted = new HashSet<Collider>();
            var seen = new HashSet<SupportSurfaceIdentity>();
            var diagnostics = new List<string>();
            foreach (var identity in sourceIdentities ?? Array.Empty<SupportSurfaceIdentity>())
            {
                if (identity == null)
                {
                    diagnostics.Add("Missing source identity.");
                    continue;
                }
                if (!seen.Add(identity)) continue;
                var sourceStatus = Mapping.GetSourceStatus(identity.SurfaceId, out _);
                if (sourceStatus != ProjectionSourceStatus.Valid)
                {
                    diagnostics.Add(identity.name + ": " + sourceStatus);
                    continue;
                }
                foreach (var source in identity.GetSourceColliders())
                {
                    if (!Mapping.TryGetSourceData(source, out var data))
                    {
                        diagnostics.Add(identity.SurfaceId + ": unavailable source Collider.");
                        continue;
                    }
                    if (!BoxProjectionGeometry.TryCalculate(source, projectionThickness, out var bounds, out var status))
                    {
                        diagnostics.Add(identity.SurfaceId + "/" + source.GetType().Name + ": " + status);
                        continue;
                    }
                    if (!data.IsAvailable)
                    {
                        diagnostics.Add(identity.SurfaceId + ": inactive or disabled source Collider.");
                        continue;
                    }
                    var created = false;
                    if (!generated.TryGetValue(source, out var record) || record == null || record.Representation == null)
                    {
                        RemoveProjection(source);
                        EnsureRoot();
                        var go = new GameObject("Projected_" + identity.SurfaceId + "_" + generated.Count);
                        go.SetActive(false);
                        go.hideFlags = HideFlags.DontSave;
                        go.transform.SetParent(generatedRoot, false);
                        var shape = go.AddComponent<BoxCollider>();
                        record = go.AddComponent<ProjectionColliderLink>();
                        record.Initialize(this, shape);
                        generated[source] = record;
                        created = true;
                    }
                    var representation = record.Representation;
                    ApplyBounds(representation, bounds);
                    ApplyCollisionPolicy(representation);
                    if (!Mapping.TryBindProjection(representation, new[] { source }))
                    {
                        diagnostics.Add(identity.SurfaceId + ": mapping rejected.");
                        continue;
                    }
                    wanted.Add(source);
                    if (created) representation.gameObject.SetActive(true);
                }
            }
            removed.Clear();
            foreach (var entry in generated)
                if (!wanted.Contains(entry.Key)) removed.Add(entry.Key);
            foreach (var source in removed) RemoveProjection(source);
            lastReport = "Generated: " + generated.Count + ". "
                + (diagnostics.Count == 0 ? "All registered sources accepted." : string.Join("\n", diagnostics));
            contactFilter?.Refresh();
            return diagnostics.Count == 0;
        }

        // Only existing owned bindings are inspected. No scene search or automatic geometry update.
        // Called before automatic physics; manual PhysicsScene users call this before their simulation.
        public void PruneInvalidSources()
        {
            removed.Clear();
            foreach (var entry in generated)
                if (entry.Key == null || entry.Value == null || !entry.Value.isActiveAndEnabled
                    || entry.Value.Representation == null || !entry.Value.Representation.enabled
                    || entry.Value.Representation.isTrigger || Mapping == null
                    || !Mapping.TryGetProjectionSources(entry.Value.Representation, out var data) || data.Count != 1
                    || !data[0].IsAvailable
                    || BoxProjectionGeometry.ValidateSource(entry.Key) != ProjectionGeometryStatus.Valid)
                    removed.Add(entry.Key);
            foreach (var source in removed) RemoveProjection(source);
            contactFilter?.Refresh();
        }

        public bool TryGetProjection(Collider source, out BoxCollider representation)
        {
            representation = null;
            if (source == null || !generated.TryGetValue(source, out var found) || found == null
                || found.Representation == null || Mapping == null
                || !Mapping.TryGetProjectionSources(found.Representation, out var data)
                || data.Count != 1 || !data[0].IsAvailable)
                return false;
            representation = found.Representation;
            return true;
        }

        public bool SetProjectionCollisionsEnabled(bool enabled)
        {
            if (!enabled && collisionUsers > 0) return false;
            if (enabled && (!isActiveAndEnabled || LayerMask.NameToLayer(CollisionLayerName) < 0))
                return false;
            PruneInvalidSources();
            collisionsEnabled = enabled;
            foreach (var record in generated.Values)
                if (record != null && record.Representation != null) ApplyCollisionPolicy(record.Representation);
            contactFilter?.Refresh();
            return true;
        }

        public bool RemoveProjection(Collider source)
        {
            if (ReferenceEquals(source, null) || !generated.TryGetValue(source, out var record))
                return false;
            generated.Remove(source);
            if (!ReferenceEquals(record, null))
            {
                Mapping?.UnbindProjection(record.Representation);
                if (record.OwnedObject != null) DestroyOwnedObject(record.OwnedObject);
            }
            contactFilter?.Refresh();
            return true;
        }

        public void ClearProjections()
        {
            foreach (var record in generated.Values)
            {
                if (ReferenceEquals(record, null)) continue;
                Mapping?.UnbindProjection(record.Representation);
                if (record.OwnedObject != null) DestroyOwnedObject(record.OwnedObject);
            }
            generated.Clear();
            if (generatedRoot != null) DestroyOwnedObject(generatedRoot.gameObject);
            generatedRoot = null;
            collisionsEnabled = false;
            contactFilter?.Refresh();
        }

        private void EnsureRoot()
        {
            if (generatedRoot != null) return;
            var go = new GameObject("ProjectedGeometry_" + name);
            go.hideFlags = HideFlags.DontSave;
            SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            generatedRoot = go.transform; // Independent world identity pose, never a child of the source/owner.
        }

        private static void ApplyBounds(BoxCollider collider, Bounds bounds)
        {
            // Generated root/shape poses are owned; source poses and Collider properties are read only.
            var pose = collider.transform;
            if (pose.position != bounds.center) pose.position = bounds.center;
            if (pose.rotation != Quaternion.identity) pose.rotation = Quaternion.identity;
            if (pose.localScale != Vector3.one) pose.localScale = Vector3.one;
            if (collider.center != Vector3.zero) collider.center = Vector3.zero;
            if (collider.size != bounds.size) collider.size = bounds.size;
        }

        private void ApplyCollisionPolicy(BoxCollider collider)
        {
            var layer = collisionsEnabled ? LayerMask.NameToLayer(CollisionLayerName) : DormantLayer;
            var exclude = collisionsEnabled ? 0 : ~0;
            if (collider.gameObject.layer != layer) collider.gameObject.layer = layer;
            if (collider.includeLayers.value != 0) collider.includeLayers = 0;
            if (collider.excludeLayers.value != exclude) collider.excludeLayers = exclude;
            if (collider.layerOverridePriority != CollisionOverridePriority)
                collider.layerOverridePriority = CollisionOverridePriority;
        }

        private static void DestroyOwnedObject(GameObject go)
        {
            // Detach foreign children rather than deleting objects owned by another system.
            while (go.transform.childCount > 0) go.transform.GetChild(0).SetParent(null, true);
            go.SetActive(false); // Immediate physical removal, even when Destroy waits until end of frame.
            go.transform.SetParent(null, true);
            if (Application.IsPlaying(go)) Destroy(go);
            else DestroyImmediate(go);
        }

        [ContextMenu("Projection/Refresh")]
        private void RefreshFromInspector() => RefreshProjections();
        [ContextMenu("Projection/Clear")]
        private void ClearFromInspector() => ClearProjections();
        [ContextMenu("Projection/Enable collisions (development)")]
        private void EnableCollisionsFromInspector() => SetProjectionCollisionsEnabled(true);
        [ContextMenu("Projection/Disable collisions")]
        private void DisableCollisionsFromInspector() => SetProjectionCollisionsEnabled(false);

        private void OnDrawGizmos()
        {
            if (!drawGizmos) return;
            Gizmos.color = new Color(0f, 0.8f, 1f, 0.5f);
            var plane = new Bounds(Vector3.zero, new Vector3(0f, 2f, 2f));
            foreach (var pair in generated)
            {
                if (pair.Value == null || pair.Value.Representation == null) continue;
                var bounds = pair.Value.Representation.bounds;
                plane.Encapsulate(bounds.min);
                plane.Encapsulate(bounds.max);
                Gizmos.DrawWireCube(bounds.center, bounds.size);
                if (pair.Key != null) Gizmos.DrawLine(pair.Key.bounds.center, bounds.center);
#if UNITY_EDITOR
                if (Mapping != null && Mapping.TryGetProjectionSources(pair.Value.Representation, out var data) && data.Count > 0)
                    UnityEditor.Handles.Label(bounds.center + Vector3.up * bounds.extents.y,
                        data[0].SourceId + "  depth X=" + data[0].SourceDepth.ToString("F2"));
#endif
            }
            Gizmos.color = new Color(0f, 0.8f, 1f, 0.25f);
            Gizmos.DrawWireCube(new Vector3(0f, plane.center.y, plane.center.z),
                new Vector3(0f, plane.size.y, plane.size.z));
        }
    }
}
