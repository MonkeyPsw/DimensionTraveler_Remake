using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using DimensionTraveler.Grounding;

namespace DimensionTraveler.World
{
    // Main-thread registration/topology; worker callbacks see only immutable numeric snapshots.
    // One instance belongs to one generator. It does not own grounding, movement or physics steps.
    internal sealed class ProjectionContactFilter : IDisposable
    {
        internal const float GeometryTolerance = 0.00001f;
        private readonly WorldProjectionGenerator owner;
        private readonly Dictionary<Rigidbody, int> players = new Dictionary<Rigidbody, int>();
        private readonly Dictionary<BoxCollider, bool> previousFlags = new Dictionary<BoxCollider, bool>();
        private readonly List<Rigidbody> deadPlayers = new List<Rigidbody>();
        private readonly List<BoxCollider> deadShapes = new List<BoxCollider>();
        private readonly List<Shape> shapes = new List<Shape>();
        private readonly List<Player> actors = new List<Player>();
        private readonly Snapshot emptySnapshot = new Snapshot(default, Array.Empty<Shape>(), Array.Empty<Player>());
        private Snapshot snapshot;
        private bool subscribed;
        private bool disposed;

        private readonly struct Player
        {
            internal readonly EntityId Id;
            internal readonly float Offset;
            internal Player(EntityId id, float offset) { Id = id; Offset = offset; }
        }
        private readonly struct Shape
        {
            internal readonly EntityId Id;
            internal readonly Bounds Bounds;
            internal readonly float Offset;
            internal readonly Bounds[] Neighbors;
            internal Shape(EntityId id, Bounds bounds, float offset, Bounds[] neighbors = null)
            { Id = id; Bounds = bounds; Offset = offset; Neighbors = neighbors; }
        }
        private sealed class Snapshot
        {
            internal readonly PhysicsScene Scene;
            internal readonly Shape[] Shapes;
            internal readonly Player[] Players;
            internal Snapshot(PhysicsScene scene, Shape[] shapes, Player[] players)
            { Scene = scene; Shapes = shapes; Players = players; }
        }
        private sealed class Registration : IDisposable
        {
            private ProjectionContactFilter filter;
            private readonly Rigidbody body;
            internal Registration(ProjectionContactFilter filter, Rigidbody body) { this.filter = filter; this.body = body; }
            public void Dispose()
            {
                var current = filter;
                filter = null;
                current?.Unregister(body);
            }
        }

        internal ProjectionContactFilter(WorldProjectionGenerator owner) { this.owner = owner; snapshot = emptySnapshot; }

        internal IDisposable Register(Rigidbody body)
        {
            if (disposed) throw new ObjectDisposedException(nameof(ProjectionContactFilter));
            if (body == null || body.gameObject.scene.GetPhysicsScene() != owner.gameObject.scene.GetPhysicsScene())
                throw new ArgumentException("Projection player must be in the owner's PhysicsScene.", nameof(body));
            players.TryGetValue(body, out var count);
            players[body] = count + 1;
            Refresh();
            return new Registration(this, body);
        }

        private void Unregister(Rigidbody body)
        {
            if (disposed || !players.TryGetValue(body, out var count)) return;
            if (count == 1) players.Remove(body); else players[body] = count - 1;
            Refresh();
        }

        // Called after generator pruning, refresh, collision policy and ownership changes.
        internal void Refresh()
        {
            if (disposed) return;
            var physicsScene = owner.gameObject.scene.GetPhysicsScene();
            actors.Clear();
            deadPlayers.Clear();
            foreach (var pair in players)
            {
                var body = pair.Key;
                if (body == null) { deadPlayers.Add(body); continue; }
                if (!body.gameObject.activeInHierarchy || !body.detectCollisions
                    || body.gameObject.scene.GetPhysicsScene() != physicsScene) continue;
                var offset = 0f;
                foreach (var collider in body.GetComponentsInChildren<Collider>(true))
                    if (collider.attachedRigidbody == body && collider.enabled && !collider.isTrigger
                        && collider.gameObject.activeInHierarchy)
                        offset = Mathf.Max(offset, collider.contactOffset);
                if (offset > 0f) actors.Add(new Player(body.GetEntityId(), offset));
            }
            foreach (var body in deadPlayers) players.Remove(body);
            shapes.Clear();
            var live = new HashSet<BoxCollider>();
            if (actors.Count > 0 && owner != null && owner.isActiveAndEnabled
                && owner.CollisionsEnabled && owner.GeneratedRoot != null)
                foreach (var link in owner.GeneratedRoot.GetComponentsInChildren<ProjectionColliderLink>(true))
                {
                    if (link.Owner != owner || !link.TryGetContactSource(out _)) continue;
                    var collider = link.Representation;
                    if (collider.attachedRigidbody != null || collider.attachedArticulationBody != null
                        || collider.gameObject.scene.GetPhysicsScene() != physicsScene
                        || Quaternion.Angle(collider.transform.rotation, Quaternion.identity) > .0001f
                        || collider.transform.lossyScale != Vector3.one) continue;
                    live.Add(collider);
                    shapes.Add(new Shape(collider.GetEntityId(), collider.bounds, collider.contactOffset));
                    if (!previousFlags.ContainsKey(collider)) previousFlags.Add(collider, collider.hasModifiableContacts);
                    collider.hasModifiableContacts = true;
                }
            deadShapes.Clear();
            foreach (var pair in previousFlags)
                if (!live.Contains(pair.Key))
                {
                    if (pair.Key != null) pair.Key.hasModifiableContacts = pair.Value;
                    deadShapes.Add(pair.Key);
                }
            foreach (var collider in deadShapes) previousFlags.Remove(collider);

            if (shapes.Count == 0 || actors.Count == 0)
            {
                Volatile.Write(ref snapshot, emptySnapshot);
                Unsubscribe();
                return;
            }
            var old = Volatile.Read(ref snapshot);
            var unchanged = old.Scene == physicsScene && old.Shapes.Length == shapes.Count && old.Players.Length == actors.Count;
            for (var i = 0; unchanged && i < shapes.Count; i++)
                unchanged = old.Shapes[i].Id == shapes[i].Id && old.Shapes[i].Bounds.Equals(shapes[i].Bounds)
                    && old.Shapes[i].Offset.Equals(shapes[i].Offset);
            for (var i = 0; unchanged && i < actors.Count; i++)
                unchanged = old.Players[i].Id == actors[i].Id && old.Players[i].Offset.Equals(actors[i].Offset);
            if (!unchanged)
            {
                var prepared = new Shape[shapes.Count];
                for (var i = 0; i < shapes.Count; i++)
                {
                    var neighbors = new List<Bounds>();
                    for (var j = 0; j < shapes.Count; j++)
                        if (i != j && Math.Abs(shapes[i].Bounds.max.y - shapes[j].Bounds.max.y) <= GeometryTolerance)
                            neighbors.Add(shapes[j].Bounds);
                    prepared[i] = new Shape(shapes[i].Id, shapes[i].Bounds, shapes[i].Offset, neighbors.ToArray());
                }
                Volatile.Write(ref snapshot, new Snapshot(physicsScene, prepared, actors.ToArray()));
            }
            if (!subscribed)
            {
                Physics.ContactModifyEvent += Modify;
                Physics.ContactModifyEventCCD += ModifyCcd;
                subscribed = true;
            }
        }

        private void Modify(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs) => Modify(scene, pairs, false);
        private void ModifyCcd(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs) => Modify(scene, pairs, true);

        private void Modify(PhysicsScene scene, NativeArray<ModifiableContactPair> pairs, bool ccd)
        {
            var data = Volatile.Read(ref snapshot);
            if (scene != data.Scene) return;
            foreach (var pair in pairs)
            {
                var playerOffset = -1f;
                foreach (var player in data.Players)
                    if (pair.bodyEntityId == player.Id || pair.otherBodyEntityId == player.Id)
                    { playerOffset = player.Offset; break; }
                if (playerOffset < 0f) continue;
                foreach (var shape in data.Shapes)
                {
                    var first = pair.colliderEntityId == shape.Id;
                    if (!first && pair.otherColliderEntityId != shape.Id) continue;
                    // Normal points from the terrain toward the player; CCD exposes the inverted normal.
                    var sign = (first ? -1f : 1f) * (ccd ? -1f : 1f);
                    for (var i = 0; i < pair.contactCount; i++)
                    {
                        var point = pair.GetPoint(i);
                        var normal = pair.GetNormal(i) * sign;
                        foreach (var neighbor in shape.Neighbors)
                            if (TryCorrectTopNormal(shape.Bounds, neighbor, point, normal,
                                shape.Offset + playerOffset + GeometryTolerance, out var corrected))
                            {
                                pair.SetNormal(i, corrected * sign);
                                break;
                            }
                    }
                    break;
                }
            }
        }

        // Numeric geometry only: never remove an uncertain contact or synthesize ground state.
        internal static bool TryCorrectTopNormal(Bounds shape, Bounds neighbor, Vector3 point,
            Vector3 normal, float tolerance, out Vector3 corrected)
        {
            corrected = normal;
            if (!Finite(point) || !Finite(normal) || float.IsNaN(tolerance) || float.IsInfinity(tolerance)
                || tolerance <= 0f || normal.y < GroundContactRules.MinimumUpwardNormal || Math.Abs(normal.x) > .0001f
                || Math.Abs(normal.z) < .0001f || Math.Abs(point.y - shape.max.y) > tolerance
                || Math.Abs(neighbor.max.y - shape.max.y) > GeometryTolerance
                || point.x <= shape.min.x + GeometryTolerance || point.x >= shape.max.x - GeometryTolerance
                || point.x <= neighbor.min.x + GeometryTolerance || point.x >= neighbor.max.x - GeometryTolerance)
                return false;
            var minEdge = normal.z < 0f && Math.Abs(point.z - shape.min.z) <= tolerance
                && neighbor.min.z < shape.min.z - GeometryTolerance && neighbor.max.z >= shape.min.z;
            var maxEdge = normal.z > 0f && Math.Abs(point.z - shape.max.z) <= tolerance
                && neighbor.max.z > shape.max.z + GeometryTolerance && neighbor.min.z <= shape.max.z;
            if (!minEdge && !maxEdge) return false;
            corrected = Vector3.up;
            return true;
        }

        private static bool Finite(Vector3 value) => !float.IsNaN(value.x) && !float.IsNaN(value.y)
            && !float.IsNaN(value.z) && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);

        private void Unsubscribe()
        {
            if (!subscribed) return;
            Physics.ContactModifyEvent -= Modify;
            Physics.ContactModifyEventCCD -= ModifyCcd;
            subscribed = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Volatile.Write(ref snapshot, emptySnapshot);
            Unsubscribe();
            foreach (var pair in previousFlags) if (pair.Key != null) pair.Key.hasModifiableContacts = pair.Value;
            previousFlags.Clear();
            players.Clear();
        }
    }
}
