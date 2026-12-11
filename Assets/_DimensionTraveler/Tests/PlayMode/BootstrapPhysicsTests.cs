using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DimensionTraveler.Tests
{
    public class BootstrapPhysicsTests
    {
        [UnityTest]
        public IEnumerator TemporaryPlayerFallsAndRestsOnThe3DFloor()
        {
            const string scenePath = "Assets/_DimensionTraveler/Scenes/Prototype_Bootstrap.unity";
            yield return SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);

            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var player = roots.Single(go => go.name == "Temporary Player");
            var body = player.GetComponent<Rigidbody>();
            var capsule = player.GetComponent<CapsuleCollider>();
            var floor = roots.Single(go => go.name == "Test Floor").GetComponent<BoxCollider>();
            var initialPosition = body.position;
            Assert.That(initialPosition.y, Is.GreaterThan(floor.bounds.max.y + 1.5f));

            for (var step = 0; step < 100; step++)
                yield return new WaitForFixedUpdate();
            yield return null;

            Assert.That(body.position.y, Is.LessThan(initialPosition.y - 0.5f), "Gravity must move the body.");
            Assert.That(capsule.bounds.min.y, Is.EqualTo(floor.bounds.max.y).Within(0.05f),
                "The capsule should rest on top of the floor rather than pass through it.");
            Assert.That(body.linearVelocity.magnitude, Is.LessThan(0.1f));
            Assert.That(body.position.x, Is.EqualTo(initialPosition.x).Within(0.02f));
            Assert.That(body.position.z, Is.EqualTo(initialPosition.z).Within(0.02f));
        }
    }
}
