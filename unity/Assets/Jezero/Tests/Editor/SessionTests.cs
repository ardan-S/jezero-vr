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
        // EnterPlayMode must be yielded directly from each test method: the
        // edit-mode runner ignores it inside a nested coroutine.
        static void OpenPrototypeWithExtraCamera()
        {
            EditorSceneManager.OpenScene("Assets/Jezero/Scenes/Prototype.unity", OpenSceneMode.Single);
            // Reproduce opening Play with an existing default scene camera.
            new GameObject("Unexpected scene camera", typeof(Camera), typeof(AudioListener));
        }
        static ExplorerSession ReadySession()
        {
            var session = Object.FindFirstObjectByType<ExplorerSession>();
            return session != null && session.IsReady ? session : null;
        }
        static void AssertReady(ExplorerSession session)
        {
            Assert.That(Object.FindFirstObjectByType<ExplorerSession>(), Is.Not.Null, "The Prototype scene must bootstrap a visitor session.");
            Assert.That(session, Is.Not.Null, "The initial terrain requests must settle.");
        }

        [UnityTest]
        public IEnumerator TabletopStartsWithOneViewLookingAtTheModel()
        {
            OpenPrototypeWithExtraCamera();
            yield return new EnterPlayMode();
            ExplorerSession session = null;
            for (float startDeadline = Time.realtimeSinceStartup + 45; session == null && Time.realtimeSinceStartup < startDeadline; session = ReadySession())
                yield return null;
            AssertReady(session);
            Assert.That(Camera.allCameras.Count(camera => camera.targetTexture == null), Is.EqualTo(1),
                "The rendered main view must be the camera used for pointer rays.");
            Assert.That(Camera.main, Is.EqualTo(session.ViewCamera));
            Assert.That(Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Count(listener => listener.isActiveAndEnabled), Is.EqualTo(1));

            var table = session.Table;
            var manifest = session.site.manifest;
            Assert.That(manifest.width * table.Scale, Is.EqualTo(table.modelWidth).Within(1e-4f), "The whole site must fit the model width.");
            Assert.That(table.SiteRoot.lossyScale.y, Is.EqualTo(table.SiteRoot.lossyScale.x * TabletopModel.VerticalExaggeration).Within(1e-7f), "Heights must use the stated exaggeration.");
            Assert.That(table.SiteRoot.lossyScale.z, Is.EqualTo(table.SiteRoot.lossyScale.x).Within(1e-7f));
            Vector3 lowest = table.SiteToWorld(new Vector3(0, manifest.elevationMin - manifest.referenceElevation, 0));
            Assert.That(lowest.y, Is.EqualTo(table.TopCentre.y).Within(1e-4f), "The lowest sample must rest on the table top.");
            Vector3 toTable = table.TopCentre - session.ViewCamera.transform.position;
            Assert.That(Vector3.Angle(session.ViewCamera.transform.forward, toTable), Is.LessThan(5), "The start view must look at the table.");

            session.SetMode(3);
            yield return null;
            Assert.That(session.CurrentMode, Is.EqualTo(3));
            var panel = Object.FindFirstObjectByType<VisitorPanel>();
            panel.SetDesktopMode(true);
            Assert.That(panel.GetComponent<Canvas>().enabled, Is.False, "Desktop controls must not be a distant world canvas.");
            Assert.That(panel.GetComponentsInChildren<Collider>(true).All(collider => !collider.enabled), Is.True,
                "The hidden world panel must not intercept desktop input.");
        }

        [UnityTest]
        public IEnumerator RotationKeepsGeometryAndLeaningInLoadsDetail()
        {
            OpenPrototypeWithExtraCamera();
            yield return new EnterPlayMode();
            ExplorerSession session = null;
            for (float startDeadline = Time.realtimeSinceStartup + 45; session == null && Time.realtimeSinceStartup < startDeadline; session = ReadySession())
                yield return null;
            AssertReady(session);
            var table = session.Table;
            var manifest = session.site.manifest;
            Vector3 site = new Vector3(manifest.width / 4, 0, manifest.width / 4);
            Vector3 before = table.SiteToWorld(site);
            float radius = Vector2.Distance(new Vector2(before.x, before.z), new Vector2(table.TopCentre.x, table.TopCentre.z));
            table.Rotate(90);
            Vector3 after = table.SiteToWorld(site);
            Assert.That(after.y, Is.EqualTo(before.y).Within(1e-5f), "Rotation must be about the vertical axis only.");
            Assert.That(Vector2.Distance(new Vector2(after.x, after.z), new Vector2(table.TopCentre.x, table.TopCentre.z)), Is.EqualTo(radius).Within(1e-5f));
            Assert.That(table.WorldToSite(after).x, Is.EqualTo(site.x).Within(1e-3f), "Site coordinates must survive rotation.");

            // Resizing keeps the whole site on the slab with the same exaggeration, within limits.
            float startWidth = table.modelWidth;
            foreach (float requested in new[] { 10f, 0f })
            {
                session.SetModelWidth(requested);
                Assert.That(table.modelWidth, Is.EqualTo(requested > 1 ? TabletopModel.MaxWidth : TabletopModel.MinWidth));
                Assert.That(manifest.width * table.Scale, Is.EqualTo(table.modelWidth).Within(1e-4f));
                Assert.That(table.SiteRoot.lossyScale.y, Is.EqualTo(table.VerticalScale).Within(1e-7f));
                Vector3 floor = table.SiteToWorld(new Vector3(0, manifest.elevationMin - manifest.referenceElevation, 0));
                Assert.That(floor.y, Is.EqualTo(table.TopCentre.y).Within(1e-4f));
            }
            session.SetModelWidth(startWidth);

            // From the starting overview, lean right in over the model.
            session.SetDesktopOrbit(0, 80, .12f);
            float deadline = Time.realtimeSinceStartup + 20;
            while (session.Terrain.LoadedTiles == 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.Terrain.LoadedTiles, Is.GreaterThan(0), "Leaning close must load detailed tiles.");
            Assert.That(session.Terrain.LoadedTiles, Is.LessThan(session.site.tiles.Length), "Detail must stay local to the head.");
            int nearby = session.Terrain.LoadedTiles;

            session.SetDesktopOrbit(0, 50, 3);
            deadline = Time.realtimeSinceStartup + 5;
            while (session.Terrain.LoadedTiles > 0 && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(session.Terrain.LoadedTiles, Is.LessThan(nearby), "Stepping back must release detail.");
        }

        [UnityTearDown]
        public IEnumerator LeavePlayMode()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
        }
    }
}
