using System.Collections.Generic;
using DimensionTraveler.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DimensionTraveler.Dimension
{
    [DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
    [DefaultExecutionOrder(90)]
    public sealed class DimensionOverlapExceptions : MonoBehaviour
    {
        private Rigidbody body;
        private readonly Dictionary<(Collider Player, Collider Terrain), long> owned
            = new Dictionary<(Collider, Collider), long>();
        private readonly List<(Collider Player, Collider Terrain)> remove = new List<(Collider, Collider)>();
        private readonly Dictionary<(Collider Player, Collider Terrain), long> suspended
            = new Dictionary<(Collider, Collider), long>();
        private bool? projectedMode;
        private WorldProjectionGenerator generator;
        private bool transactionPending;
        public int OwnedPairCount => owned.Count;
        public bool AutomaticPhysicsSteps { get; set; } = true;
        private void Awake() => body = GetComponent<Rigidbody>();
        private void FixedUpdate() { if (AutomaticPhysicsSteps) ProcessPhysicsStep(); }

        public bool TryRegister(DimensionOverlapPair pair, long requestId, Collider protectedSupport,
            Vector3 displacement)
        {
            var a = pair.Player;
            var b = pair.Terrain;
            if (body == null) body = GetComponent<Rigidbody>();
            if (!isActiveAndEnabled || a == null || b == null || a == b || a.attachedRigidbody != body || b.attachedRigidbody == body
                || b == protectedSupport || !Active(a) || !Active(b)
                || a.gameObject.scene.GetPhysicsScene() != b.gameObject.scene.GetPhysicsScene()
                || !DimensionPositionCalculator.PairOverlaps(a, b, displacement)) return false;
            var key = (a, b);
            if (owned.ContainsKey(key)) return true;
            // Borrowed true state belongs to its existing owner; never reset it later.
            if (Physics.GetIgnoreCollision(a, b)) return true;
            Physics.IgnoreCollision(a, b, true);
            if (!Physics.GetIgnoreCollision(a, b)) return false;
            owned.Add(key, requestId);
            return true;
        }

        internal void CommitMode(bool projected, WorldProjectionGenerator owner)
        { projectedMode = projected; generator = owner; transactionPending = false; }
        internal void BeginTransaction() => transactionPending = true;
        internal void EndRollback() => transactionPending = false;
        public void RollbackRequest(long requestId)
        {
            remove.Clear();
            foreach (var entry in owned) if (entry.Value == requestId) remove.Add(entry.Key);
            ReleaseCollected();
            foreach (var entry in suspended) if (entry.Value == requestId) remove.Add(entry.Key);
            foreach (var pair in remove) suspended.Remove(pair);
            remove.Clear();
        }
        public void ProcessPhysicsStep()
        {
            remove.Clear();
            foreach (var entry in owned)
            {
                var pair = entry.Key;
                if (pair.Player == null || pair.Terrain == null) { remove.Add(pair); continue; }
                // Disabled shapes cannot be queried reliably. Retain ownership and reassert
                // IgnoreCollision before the next simulation when they become active again.
                if (!pair.Player.enabled || !pair.Terrain.enabled || !pair.Player.gameObject.activeInHierarchy
                    || !pair.Terrain.gameObject.activeInHierarchy) continue;
                if (transactionPending)
                {
                    if (!Physics.GetIgnoreCollision(pair.Player, pair.Terrain)) Physics.IgnoreCollision(pair.Player, pair.Terrain, true);
                    continue;
                }
                if (pair.Player.isTrigger || pair.Terrain.isTrigger
                    || (projectedMode.HasValue && !ProjectionPlayerCollisionMode.CanCollideInTarget(pair.Player, pair.Terrain, projectedMode.Value, generator))
                    || !DimensionPositionCalculator.PairOverlaps(pair.Player, pair.Terrain, Vector3.zero))
                { remove.Add(pair); continue; }
                if (!Physics.GetIgnoreCollision(pair.Player, pair.Terrain)) Physics.IgnoreCollision(pair.Player, pair.Terrain, true);
            }
            ReleaseCollected();
        }
        private static bool Active(Collider collider) => collider.enabled && collider.gameObject.activeInHierarchy && !collider.isTrigger;
        private void ReleaseCollected()
        {
            foreach (var pair in remove)
            {
                if (pair.Player != null && pair.Terrain != null) Physics.IgnoreCollision(pair.Player, pair.Terrain, false);
                owned.Remove(pair);
            }
            remove.Clear();
        }
        private void OnDisable()
        {
            suspended.Clear();
            foreach (var entry in owned) suspended.Add(entry.Key, entry.Value);
            remove.Clear();
            foreach (var pair in owned.Keys) remove.Add(pair);
            ReleaseCollected();
        }
        private void OnEnable()
        {
            foreach (var entry in suspended)
            {
                var pair = entry.Key;
                if (pair.Player == null || pair.Terrain == null || pair.Player.isTrigger || pair.Terrain.isTrigger) continue;
                if (!pair.Player.enabled || !pair.Terrain.enabled || !pair.Terrain.gameObject.activeInHierarchy)
                { owned[pair] = entry.Value; continue; }
                if (DimensionPositionCalculator.PairOverlaps(pair.Player, pair.Terrain, Vector3.zero)
                    && !Physics.GetIgnoreCollision(pair.Player, pair.Terrain))
                {
                    Physics.IgnoreCollision(pair.Player, pair.Terrain, true);
                    owned[pair] = entry.Value;
                }
            }
            suspended.Clear();
        }
        private void OnDestroy() => suspended.Clear();
    }
}
