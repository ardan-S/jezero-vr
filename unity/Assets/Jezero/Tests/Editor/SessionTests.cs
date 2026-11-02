using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jezero.Tests
{
    public class SessionTests
    {
        [UnityTest]
        public IEnumerator PrototypeStartsWithOneViewAndUsableTerrain()
        {
            EditorSceneManager.OpenScene("Assets/Jezero/Scenes/Prototype.unity", OpenSceneMode.Single);
            // Reproduce opening Play with an existing default scene camera.
            new GameObject("Unexpected scene camera", typeof(Camera), typeof(AudioListener));
            yield return new EnterPlayMode();

            float deadline = Time.realtimeSinceStartup + 45;
            ExplorerSession session = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                session = Object.FindFirstObjectByType<ExplorerSession>();
                if (session != null && session.IsReady) break;
                yield return null;
            }
            Assert.That(session, Is.Not.Null, "The Prototype scene must bootstrap a visitor session.");
            Assert.That(session.IsReady, Is.True, "The initial destination must finish loading and fading in.");
            Assert.That(Camera.allCameras.Count(camera => camera.targetTexture == null), Is.EqualTo(1),
                "The rendered main view must be the camera used for pointer rays.");
            Assert.That(Camera.main, Is.EqualTo(session.ViewCamera));
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(listener => listener.isActiveAndEnabled), Is.EqualTo(1));

            var cameraPosition = session.ViewCamera.transform.position;
            Assert.That(Physics.Raycast(cameraPosition + Vector3.up * 10, Vector3.down, out var hit, 30, 1 << 6), Is.True,
                "The starting viewpoint must have terrain beneath it.");
            Assert.That(cameraPosition.y - hit.point.y, Is.InRange(1.5f, 1.9f), "Desktop eye height must be in metres.");
            session.SetMode(3);
            yield return null;
            Assert.That(session.CurrentMode, Is.EqualTo(3));

            var panel = Object.FindFirstObjectByType<VisitorPanel>();
            panel.SetDesktopMode(true);
            Assert.That(panel.GetComponent<Canvas>().enabled, Is.False, "Desktop controls must not be a distant world canvas.");
            Assert.That(panel.GetComponentsInChildren<Collider>(true).All(collider => !collider.enabled), Is.True,
                "The hidden world panel must not intercept desktop terrain clicks.");
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
