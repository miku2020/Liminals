using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Liminals.Playtest
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Portal))]
    public sealed class PlaytestPortalInjection : MonoBehaviour
    {
        [SerializeField, Min(1f)] private float farClipPlane = 60f;

        private static Mesh portalSurfaceMesh;

        private readonly List<RendererState> hiddenRenderers = new List<RendererState>();
        private Camera portalCamera;
        private Portal portal;
        private MeshRenderer portalRenderer;
        private Transform roomsRoot;

        private void Awake()
        {
            portal = GetComponent<Portal>();
            portalCamera = GetComponentInChildren<Camera>(true);
            portalRenderer = GetComponentInChildren<MeshRenderer>(true);
            if (portalCamera == null)
            {
                enabled = false;
                Debug.LogError(
                    $"{nameof(PlaytestPortalInjection)} requires a portal camera.",
                    this);
                return;
            }

            MeshFilter meshFilter = portalRenderer.GetComponent<MeshFilter>();
            if (meshFilter == null)
            {
                enabled = false;
                Debug.LogError(
                    $"{nameof(PlaytestPortalInjection)} requires a portal mesh filter.",
                    this);
                return;
            }

            meshFilter.sharedMesh = GetPortalSurfaceMesh();
            roomsRoot = FindRoomsRoot(transform);
            ConfigurePortalRendering();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            RestoreRenderers();
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            ConfigurePortalRendering();

            if (camera != portalCamera || roomsRoot == null)
            {
                return;
            }

            Portal linked = portal.GetLinked();
            Transform visibleRoom = linked != null ? linked.transform.parent : null;
            if (visibleRoom == null)
            {
                Debug.LogError(
                    $"Playtest portal '{name}' has no linked room.",
                    this);
                return;
            }

            HideOtherRooms(visibleRoom);
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == portalCamera)
            {
                RestoreRenderers();
            }
        }

        private void ConfigurePortalRendering()
        {
            if (portalCamera == null || portalRenderer == null)
            {
                return;
            }

            portalCamera.enabled = false;
            portalCamera.tag = "Untagged";
            portalCamera.farClipPlane = farClipPlane;
            portalCamera.clearFlags = CameraClearFlags.SolidColor;
            portalCamera.backgroundColor = RenderSettings.fogColor;
            portalRenderer.shadowCastingMode = ShadowCastingMode.Off;
            portalRenderer.receiveShadows = false;
        }

        private void HideOtherRooms(Transform visibleRoom)
        {
            Renderer[] renderers = roomsRoot.GetComponentsInChildren<Renderer>(true);
            hiddenRenderers.Clear();

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null ||
                    renderer.transform.IsChildOf(visibleRoom))
                {
                    continue;
                }

                hiddenRenderers.Add(new RendererState(renderer, renderer.enabled));
                renderer.enabled = false;
            }
        }

        private void RestoreRenderers()
        {
            foreach (RendererState rendererState in hiddenRenderers)
            {
                if (rendererState.Renderer != null)
                {
                    rendererState.Renderer.enabled = rendererState.Enabled;
                }
            }

            hiddenRenderers.Clear();
        }

        private static Transform FindRoomsRoot(Transform origin)
        {
            Transform current = origin;
            while (current != null)
            {
                if (current.name == "Rooms")
                {
                    return current;
                }

                current = current.parent;
            }

            return null;
        }

        private static Mesh GetPortalSurfaceMesh()
        {
            if (portalSurfaceMesh != null)
            {
                return portalSurfaceMesh;
            }

            portalSurfaceMesh = new Mesh
            {
                name = "Playtest Portal Surface"
            };
            portalSurfaceMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.5f),
                new Vector3(0.5f, -0.5f, -0.5f),
                new Vector3(0.5f, 0.5f, -0.5f),
                new Vector3(-0.5f, 0.5f, -0.5f),
                new Vector3(-0.5f, -0.5f, 0.5f),
                new Vector3(0.5f, -0.5f, 0.5f),
                new Vector3(0.5f, 0.5f, 0.5f),
                new Vector3(-0.5f, 0.5f, 0.5f)
            };
            portalSurfaceMesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7
            };
            portalSurfaceMesh.bounds = new Bounds(Vector3.zero, Vector3.one);
            portalSurfaceMesh.UploadMeshData(false);
            return portalSurfaceMesh;
        }

        private readonly struct RendererState
        {
            public RendererState(Renderer renderer, bool enabled)
            {
                Renderer = renderer;
                Enabled = enabled;
            }

            public Renderer Renderer { get; }
            public bool Enabled { get; }
        }
    }
}
