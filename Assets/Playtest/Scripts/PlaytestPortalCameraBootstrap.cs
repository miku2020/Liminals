using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Liminals.Playtest
{
    internal static class PlaytestPortalCameraBootstrap
    {
        private static readonly FieldInfo MainCameraField =
            typeof(Portal).GetField("mainCam", BindingFlags.Instance | BindingFlags.NonPublic);

        private static Camera lastCamera;
        private static Portal[] portals;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            if (MainCameraField == null)
            {
                Debug.LogError("Playtest portal camera setup could not find the portal camera field.");
                return;
            }
            lastCamera = null;
            portals = null;
            RenderPipelineManager.beginCameraRendering -= SetPortalCameras;
            RenderPipelineManager.beginCameraRendering += SetPortalCameras;
            SceneManager.sceneLoaded -= ClearCache;
            SceneManager.sceneLoaded += ClearCache;
            SceneManager.sceneUnloaded -= ClearCache;
            SceneManager.sceneUnloaded += ClearCache;
        }

        private static void ClearCache(Scene scene, LoadSceneMode mode)
        {
            lastCamera = null;
            portals = null;
        }

        private static void ClearCache(Scene scene)
        {
            lastCamera = null;
            portals = null;
        }

        private static void SetPortalCameras(ScriptableRenderContext context, Camera camera)
        {
            if (camera == null ||
                camera != Camera.main ||
                SceneManager.GetActiveScene().name != "Playtest")
            {
                return;
            }

            if (ReferenceEquals(lastCamera, camera) && portals != null)
            {
                return;
            }

            portals = Object.FindObjectsByType<Portal>();
            foreach (Portal portal in portals)
            {
                if (portal != null)
                {
                    MainCameraField.SetValue(portal, camera);
                }
            }

            lastCamera = camera;
        }
    }
}
