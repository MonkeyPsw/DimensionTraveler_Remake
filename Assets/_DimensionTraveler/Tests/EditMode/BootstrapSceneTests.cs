using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace DimensionTraveler.Tests
{
    public class BootstrapSceneTests
    {
        private const string ScenePath = "Assets/_DimensionTraveler/Scenes/Prototype_Bootstrap.unity";

        [Test]
        public void BootstrapSceneHasOnlyTheRequired3DSetup()
        {
            var scene = SceneManager.GetSceneByPath(ScenePath);
            var openedByTest = !scene.IsValid() || !scene.isLoaded;
            if (openedByTest)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            try
            {
                var roots = scene.GetRootGameObjects();
                CollectionAssert.AreEquivalent(
                    new[] { "Main Camera", "Directional Light", "Test Floor", "Temporary Player" },
                    roots.Select(go => go.name).ToArray());

                var camera = roots.Single(go => go.name == "Main Camera");
                Assert.That(camera.CompareTag("MainCamera"), Is.True);
                Assert.That(camera.GetComponent<Camera>().enabled, Is.True);
                Assert.That(camera.GetComponent<AudioListener>(), Is.Not.Null);
                Assert.That(roots.Single(go => go.name == "Directional Light").GetComponent<Light>().type,
                    Is.EqualTo(LightType.Directional));

                var floor = roots.Single(go => go.name == "Test Floor");
                Assert.That(floor.GetComponent<BoxCollider>().isTrigger, Is.False);
                Assert.That(floor.GetComponent<Rigidbody>(), Is.Null);

                var player = roots.Single(go => go.name == "Temporary Player");
                var body = player.GetComponent<Rigidbody>();
                Assert.That(body, Is.Not.Null);
                Assert.That(body.useGravity, Is.True);
                Assert.That(body.isKinematic, Is.False);
                Assert.That(player.GetComponent<CapsuleCollider>().isTrigger, Is.False);
                foreach (var root in roots)
                {
                    Assert.That(root.GetComponentsInChildren<Collider2D>(true), Is.Empty);
                    foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                        Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject),
                            Is.Zero, transform.name + " has missing scripts.");
                }

                Assert.That(GraphicsSettings.currentRenderPipeline, Is.Not.Null);
                Assert.That(GraphicsSettings.currentRenderPipeline.GetType().Name,
                    Is.EqualTo("UniversalRenderPipelineAsset"));
            }
            finally
            {
                if (openedByTest)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
