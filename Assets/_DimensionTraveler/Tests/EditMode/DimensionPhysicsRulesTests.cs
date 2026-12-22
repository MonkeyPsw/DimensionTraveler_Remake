using System;
using System.Collections.Generic;
using DimensionTraveler.Dimension;
using DimensionTraveler.Grounding;
using DimensionTraveler.World;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DimensionTraveler.Tests
{
    public class DimensionPhysicsRulesTests
    {
        private readonly List<GameObject> objects = new List<GameObject>();
        private Rigidbody body;
        private CapsuleCollider player;
        private BoxCollider terrain, support;
        private DimensionOverlapExceptions exceptions;
        private GameObject New(string name)
        { var go = new GameObject(name); objects.Add(go); return go; }
        [SetUp] public void SetUp()
        {
            var actor = New("Pair actor"); actor.transform.position = new Vector3(0f, 1f, 15000f);
            player = actor.AddComponent<CapsuleCollider>(); player.height = 2f;
            body = actor.AddComponent<Rigidbody>(); body.useGravity = false;
            exceptions = actor.AddComponent<DimensionOverlapExceptions>();
            terrain = New("Overlap terrain").AddComponent<BoxCollider>(); terrain.transform.position = actor.transform.position;
            support = New("Protected support").AddComponent<BoxCollider>(); support.transform.position = actor.transform.position;
            Physics.SyncTransforms();
        }
        [TearDown] public void TearDown()
        {
            exceptions.RollbackRequest(1); exceptions.RollbackRequest(2);
            for (var i = objects.Count - 1; i >= 0; i--) if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }
        private DimensionOverlapPair Pair => new DimensionOverlapPair(player, terrain);

        [TestCase(false)]
        [TestCase(true)]
        public void SharedPlayerFiltersCoverCompoundShapesAndRestoreAuthoredValues(bool projected)
        {
            var child = New("Child"); child.transform.SetParent(body.transform, false);
            var extra = child.AddComponent<SphereCollider>();
            player.includeLayers = 1 << 3; player.excludeLayers = 1 << 4; player.layerOverridePriority = 7;
            extra.excludeLayers = 1 << 6;
            var snapshot = ProjectionPlayerCollisionMode.Capture(body);
            Assert.That(ProjectionPlayerCollisionMode.Apply(body, projected), Is.True);
            Assert.That(ProjectionPlayerCollisionMode.Matches(body, projected), Is.True);
            Assert.That(extra.excludeLayers.value, Is.EqualTo(player.excludeLayers.value));
            snapshot.Restore();
            Assert.That(player.includeLayers.value, Is.EqualTo(1 << 3));
            Assert.That(player.excludeLayers.value, Is.EqualTo(1 << 4));
            Assert.That(player.layerOverridePriority, Is.EqualTo(7));
            Assert.That(extra.excludeLayers.value, Is.EqualTo(1 << 6));
        }
        [Test] public void PairOwnershipIsUniqueAndBorrowedIgnoresAreNeverReset()
        {
            Assert.That(exceptions.TryRegister(Pair, 1, support, Vector3.zero), Is.True);
            Assert.That(exceptions.TryRegister(Pair, 2, support, Vector3.zero), Is.True);
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
            exceptions.RollbackRequest(2);
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.True);
            exceptions.RollbackRequest(1);
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.False);
            Physics.IgnoreCollision(player, terrain, true);
            Assert.That(exceptions.TryRegister(Pair, 1, support, Vector3.zero), Is.True);
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            exceptions.RollbackRequest(1);
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.True);
        }
        [TestCase("trigger")]
        [TestCase("disabled")]
        [TestCase("inactive")]
        [TestCase("protected")]
        [TestCase("null")]
        public void InvalidOrProtectedPairsAreNeverIgnored(string change)
        {
            if (change == "trigger") terrain.isTrigger = true;
            if (change == "disabled") terrain.enabled = false;
            if (change == "inactive") terrain.gameObject.SetActive(false);
            var pair = change == "null" ? default : Pair;
            Assert.That(exceptions.TryRegister(pair, 1, change == "protected" ? terrain : support, Vector3.zero), Is.False);
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
        }
        [Test] public void BoundsCandidateOutsideCapsuleDoesNotCreateAnException()
        {
            terrain.size = Vector3.one * 0.02f;
            terrain.transform.position = player.transform.position + new Vector3(0.45f, 0f, 0.45f);
            Physics.SyncTransforms();
            Assert.That(player.bounds.Intersects(terrain.bounds), Is.True);
            Assert.That(exceptions.TryRegister(Pair, 1, support, Vector3.zero), Is.False);
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.False);
        }
        [Test] public void PartialRegistrationFailureRollsBackOnlyNewRequestPairs()
        {
            var old = new DimensionOverlapPair(player, support);
            Assert.That(exceptions.TryRegister(old, 1, null, Vector3.zero), Is.True);
            Assert.That(exceptions.TryRegister(Pair, 2, null, Vector3.zero), Is.True);
            Assert.That(exceptions.TryRegister(default, 2, null, Vector3.zero), Is.False);
            exceptions.RollbackRequest(2);
            Assert.That(Physics.GetIgnoreCollision(player, support), Is.True);
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.False);
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
        }
        [Test] public void SeparationUsesShapePenetrationAndRestoresOnlyOwnedState()
        {
            exceptions.TryRegister(Pair, 1, support, Vector3.zero);
            exceptions.ProcessPhysicsStep();
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
            body.position += Vector3.forward * 3f; body.PublishTransform();
            exceptions.ProcessPhysicsStep();
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.False);
        }
        [Test] public void DisabledAndReenabledShapeRetainsOwnershipAndReassertsIgnore()
        {
            exceptions.TryRegister(Pair, 1, support, Vector3.zero);
            terrain.enabled = false; exceptions.ProcessPhysicsStep();
            Assert.That(exceptions.OwnedPairCount, Is.EqualTo(1));
            terrain.enabled = true; Physics.SyncTransforms(); exceptions.ProcessPhysicsStep();
            Assert.That(Physics.GetIgnoreCollision(player, terrain), Is.True);
            Object.DestroyImmediate(terrain.gameObject); exceptions.ProcessPhysicsStep();
            Assert.That(exceptions.OwnedPairCount, Is.Zero);
        }

        private sealed class Transaction : IDimensionTransitionExecutor, IDimensionTransitionTransaction
        {
            public bool IsAvailable => true;
            public bool RestoreAvailable;
            public void BeginTransition(DimensionTransition request, Action<long, DimensionExecutionResult> complete) { }
            public void CancelTransition(long id) { }
            public bool TryRollback(long id) => RestoreAvailable;
            public bool TryCommit(long id) => true;
            public DimensionRequestResult ValidateCompletion(DimensionTransition request) => DimensionRequestResult.Accepted;
        }
        [Test] public void ControllerDoesNotExposeReadyBeforePhysicalRollbackFinishes()
        {
            var identity = terrain.gameObject.AddComponent<SupportSurfaceIdentity>();
            typeof(SupportSurfaceIdentity).GetField("surfaceId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .SetValue(identity, "support");
            var ground = new GroundState(SupportSurfaceIdentity.Describe(terrain, Vector3.up, 13, 13, 0f), default);
            var transaction = new Transaction();
            var session = new DimensionTransitionSession(DimensionMode.Dimension3D, () => ground, () => 0d, transaction);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.Accepted));
            session.CancelTransition();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Transitioning));
            Assert.That(session.ActiveTransition.HasValue, Is.True);
            Assert.That(session.RequestToggle(), Is.EqualTo(DimensionRequestResult.AlreadyTransitioning));
            transaction.RestoreAvailable = true; session.Tick();
            Assert.That(session.State, Is.EqualTo(DimensionTransitionState.Ready));
            Assert.That(session.LastTransitionResult, Is.EqualTo(DimensionRequestResult.Cancelled));
        }
    }
}
