using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Liminals.Flies
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FlySwarm : MonoBehaviour
    {
        private const int HeadingForPortal = 1;
        private const int Arriving = 2;

        [Header("Flight Area")]
        [SerializeField, Tooltip("This trigger's center and size define the flies' flight area.")]
        private BoxCollider flightArea;

        [Header("Fly Appearance")]
        [SerializeField, Tooltip("Optional fly prefab. Its first mesh is rendered as a procedural GPU instance.")]
        private GameObject flyPrefab;
        [SerializeField, Min(0.01f)] private float flySize = 0.08f;
        [SerializeField] private Color flyColor = new Color(0.03f, 0.03f, 0.03f, 1f);

        [Header("Population")]
        [SerializeField, Min(0)] private int initialFlyCount = 12;
        [SerializeField, Min(0.05f), Tooltip("Seconds between population increases.")]
        private float spawnIntervalSeconds = 4f;
        [SerializeField, Min(0f), Tooltip("Each interval adds current flies x this multiplier, rounded down. 0.2 needs 5 flies to add 1.")]
        private float growthMultiplier = 0.2f;
        [SerializeField, Min(1)] private int maximumFlyCount = 50;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float flySpeed = 1.5f;
        [SerializeField, Min(0.05f)] private float retargetIntervalSeconds = 0.75f;

        [Header("Portal Expansion")]
        [SerializeField, Range(0f, 1f), Tooltip("Chance on each retarget that a fly heads for a nearby portal. Portals and their destination swarms are found automatically.")]
        private float portalChance = 0.3f;
        [SerializeField, Range(0f, 1f), Tooltip("Chance that a fly reaching a portal actually goes through instead of turning away.")]
        private float portalPassChance = 0.5f;
        [SerializeField, Min(0f), Tooltip("Portals closer than this to the flight area are used.")]
        private float portalSearchDistance = 2.5f;

        [Header("Debug")]
        [SerializeField, Tooltip("Updated automatically; shows the current number of flies.")]
        private int currentFlyCount;

        private readonly List<PortalLink> portalLinks = new List<PortalLink>();
        private NativeArray<FlyPosition> positions;
        private NativeArray<FlyControl> controls;
        private NativeArray<FlyTarget> gpuTargets;
        private ComputeBuffer positionBuffer;
        private ComputeBuffer targetBuffer;
        private ComputeShader movementCompute;
        private Material renderMaterial;
        private Mesh flyMesh;
        private Matrix4x4 meshLocal;
        private Matrix4x4 meshNormal;
        private float spawnTimer;
        private int flyCount;
        private int moveKernel;
        private int dataVersion;
        private int readbackVersion;
        private int readbackCount;
        private bool readbackPending;
        private bool runtimeReady;
        private bool started;

        private static readonly int PositionBufferId = Shader.PropertyToID("_FlyPositions");
        private static readonly int TargetBufferId = Shader.PropertyToID("_FlyTargets");
        private static readonly int DeltaTimeId = Shader.PropertyToID("_DeltaTime");
        private static readonly int SpeedId = Shader.PropertyToID("_Speed");
        private static readonly int CountId = Shader.PropertyToID("_Count");
        private static readonly int SwarmLocalToWorldId = Shader.PropertyToID("_SwarmLocalToWorld");
        private static readonly int MeshLocalId = Shader.PropertyToID("_MeshLocal");
        private static readonly int MeshNormalId = Shader.PropertyToID("_MeshNormal");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public int FlyCount => flyCount;
        public int MaximumFlyCount => maximumFlyCount;

        private void Awake()
        {
            ResolveFlightArea();
        }

        private void Start()
        {
            started = true;
            DiscoverPortalLinks();
            if (!InitializeRuntime())
            {
                enabled = false;
                return;
            }

            int initialCount = Mathf.Min(initialFlyCount, maximumFlyCount);
            for (int i = 0; i < initialCount; i++)
            {
                SpawnFly();
            }

            spawnTimer = spawnIntervalSeconds;
            currentFlyCount = flyCount;
        }

        private void OnEnable()
        {
            if (!Application.isPlaying || !started || runtimeReady)
            {
                return;
            }

            int countToRestore = Mathf.Min(flyCount, maximumFlyCount);
            flyCount = 0;
            if (!InitializeRuntime())
            {
                return;
            }

            for (int i = 0; i < countToRestore; i++)
            {
                SpawnFly();
            }
        }

        private void Update()
        {
            if (!runtimeReady || flightArea == null)
            {
                return;
            }

            spawnTimer -= Time.deltaTime;
            while (spawnTimer <= 0f)
            {
                SpawnFlyBatch();
                spawnTimer += Mathf.Max(0.05f, spawnIntervalSeconds);
            }

            ProcessPortalArrivals();
            ScheduleControlUpdates();
            ResolvePortalRequests();
            UploadTargetsAndDispatch();
            RequestPositionReadback();
            currentFlyCount = flyCount;
        }

        private void LateUpdate()
        {
            if (!runtimeReady || flyCount == 0)
            {
                return;
            }

            renderMaterial.SetMatrix(SwarmLocalToWorldId, transform.localToWorldMatrix);
            renderMaterial.SetColor(ColorId, flyColor);

            Bounds renderBounds = flightArea.bounds;
            renderBounds.Expand(4f + flySize * 3f);
            Graphics.DrawMeshInstancedProcedural(
                flyMesh,
                0,
                renderMaterial,
                renderBounds,
                flyCount,
                castShadows: UnityEngine.Rendering.ShadowCastingMode.Off,
                receiveShadows: false);
        }

        private void OnValidate()
        {
            ResolveFlightArea();
            initialFlyCount = Mathf.Max(0, initialFlyCount);
            maximumFlyCount = Mathf.Max(1, maximumFlyCount);
            growthMultiplier = Mathf.Max(0f, growthMultiplier);
            flySize = Mathf.Max(0.01f, flySize);
            flySpeed = Mathf.Max(0f, flySpeed);
            retargetIntervalSeconds = Mathf.Max(0.05f, retargetIntervalSeconds);
            spawnIntervalSeconds = Mathf.Max(0.05f, spawnIntervalSeconds);
        }

        private void OnDisable()
        {
            DisposeRuntime();
        }

        private void OnDestroy()
        {
            DisposeRuntime();
        }

        public void SpawnFly()
        {
            if (flyCount >= maximumFlyCount)
            {
                return;
            }

            if (!Application.isPlaying)
            {
                return;
            }

            ResolveFlightArea();
            if (flightArea == null)
            {
                return;
            }

            if (!runtimeReady && !InitializeRuntime())
            {
                return;
            }

            float3 spawnPoint = GetRandomPointInFlightArea();
            float3 target = GetRandomPointInFlightArea();
            float3 direction = target - spawnPoint;

            positions[flyCount] = new FlyPosition
            {
                Position = spawnPoint,
                Direction = math.lengthsq(direction) > 0.0001f ? math.normalize(direction) : new float3(0f, 0f, 1f)
            };
            controls[flyCount] = new FlyControl
            {
                Target = target,
                Timer = UnityEngine.Random.Range(0.5f, 1f) * retargetIntervalSeconds,
                RandomState = (uint)UnityEngine.Random.Range(1, int.MaxValue),
                PortalLinkIndex = -1,
                PortalRequest = -1
            };

            positionBuffer.SetData(positions, flyCount, flyCount, 1);
            flyCount++;
            dataVersion++;
        }

        [ContextMenu("Reset Swarm")]
        public void ResetSwarm()
        {
            ClearFlies();

            if (!Application.isPlaying)
            {
                return;
            }

            if (!runtimeReady && !InitializeRuntime())
            {
                return;
            }

            int initialCount = Mathf.Min(initialFlyCount, maximumFlyCount);
            for (int i = 0; i < initialCount; i++)
            {
                SpawnFly();
            }

            spawnTimer = spawnIntervalSeconds;
            currentFlyCount = flyCount;
        }

        private bool InitializeRuntime()
        {
            if (runtimeReady)
            {
                return true;
            }

            if (!SystemInfo.supportsComputeShaders)
            {
                Debug.LogError($"{nameof(FlySwarm)} requires a GPU with compute shader support.", this);
                return false;
            }

            Shader renderShader = Resources.Load<Shader>("FlySwarmRender");
            ComputeShader computeTemplate = Resources.Load<ComputeShader>("FlySwarmMovement");
            if (renderShader == null || computeTemplate == null)
            {
                Debug.LogError(
                    $"{nameof(FlySwarm)} could not load the FlySwarm compute/render shaders from Resources.",
                    this);
                return false;
            }

            if (!ResolveVisual(renderShader))
            {
                return false;
            }

            int capacity = Mathf.Max(1, maximumFlyCount);
            positions = new NativeArray<FlyPosition>(capacity, Allocator.Persistent);
            controls = new NativeArray<FlyControl>(capacity, Allocator.Persistent);
            gpuTargets = new NativeArray<FlyTarget>(capacity, Allocator.Persistent);
            positionBuffer = new ComputeBuffer(
                capacity,
                Marshal.SizeOf<FlyPosition>(),
                ComputeBufferType.Structured);
            targetBuffer = new ComputeBuffer(
                capacity,
                Marshal.SizeOf<FlyTarget>(),
                ComputeBufferType.Structured);
            movementCompute = Instantiate(computeTemplate);
            moveKernel = movementCompute.FindKernel("MoveFlies");
            renderMaterial.SetBuffer(PositionBufferId, positionBuffer);

            movementCompute.SetBuffer(moveKernel, PositionBufferId, positionBuffer);
            movementCompute.SetBuffer(moveKernel, TargetBufferId, targetBuffer);
            runtimeReady = true;
            return true;
        }

        private bool ResolveVisual(Shader renderShader)
        {
            Matrix4x4 customMeshLocal = Matrix4x4.identity;
            Mesh visualMesh = null;

            if (flyPrefab != null)
            {
                MeshFilter filter = flyPrefab.GetComponentInChildren<MeshFilter>(true);
                if (filter != null && filter.sharedMesh != null)
                {
                    visualMesh = filter.sharedMesh;
                    customMeshLocal = flyPrefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                }
                else
                {
                    Debug.LogWarning(
                        $"{nameof(FlySwarm)} prefab '{flyPrefab.name}' has no MeshFilter; using the default sphere.",
                        this);
                }
            }

            if (visualMesh == null)
            {
                visualMesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
                if (visualMesh == null)
                {
                    Debug.LogError($"{nameof(FlySwarm)} could not load the built-in sphere mesh.", this);
                    return false;
                }

                customMeshLocal = Matrix4x4.Scale(new Vector3(flySize, flySize * 0.65f, flySize * 1.25f));
            }

            flyMesh = visualMesh;
            meshLocal = customMeshLocal;
            meshNormal = customMeshLocal.inverse.transpose;
            renderMaterial = new Material(renderShader)
            {
                name = $"{name} Fly Material",
                hideFlags = HideFlags.HideAndDontSave
            };
            renderMaterial.SetMatrix(MeshLocalId, meshLocal);
            renderMaterial.SetMatrix(MeshNormalId, meshNormal);
            renderMaterial.SetColor(ColorId, flyColor);
            return true;
        }

        private void ScheduleControlUpdates()
        {
            if (flyCount == 0)
            {
                return;
            }

            float3 minimum = flightArea.center - flightArea.size * 0.5f;
            float3 maximum = flightArea.center + flightArea.size * 0.5f;
            var job = new UpdateControlsJob
            {
                Positions = positions,
                Controls = controls,
                Minimum = minimum,
                Maximum = maximum,
                DeltaTime = Time.deltaTime,
                RetargetInterval = retargetIntervalSeconds,
                Speed = flySpeed,
                PortalChance = portalChance,
                PortalLinkCount = portalLinks.Count
            };
            job.Schedule(flyCount, 32).Complete();
        }

        private void ResolvePortalRequests()
        {
            if (portalLinks.Count == 0)
            {
                return;
            }

            for (int i = 0; i < flyCount; i++)
            {
                FlyControl control = controls[i];
                int linkIndex = control.PortalRequest;
                control.PortalRequest = -1;

                if (linkIndex >= 0 &&
                    linkIndex < portalLinks.Count &&
                    CanSendTo(portalLinks[linkIndex].Destination))
                {
                    control.PortalLinkIndex = linkIndex;
                    control.Flags |= HeadingForPortal;
                    control.Target = GetPortalLocalTarget(portalLinks[linkIndex]);
                }

                controls[i] = control;
            }
        }

        private void UploadTargetsAndDispatch()
        {
            if (flyCount == 0)
            {
                return;
            }

            for (int i = 0; i < flyCount; i++)
            {
                gpuTargets[i] = new FlyTarget { Target = controls[i].Target };
            }

            targetBuffer.SetData(gpuTargets, 0, 0, flyCount);
            movementCompute.SetFloat(DeltaTimeId, Time.deltaTime);
            movementCompute.SetFloat(SpeedId, flySpeed);
            movementCompute.SetInt(CountId, flyCount);
            int groups = (flyCount + 63) / 64;
            movementCompute.Dispatch(moveKernel, groups, 1, 1);
        }

        private void ProcessPortalArrivals()
        {
            for (int i = flyCount - 1; i >= 0; i--)
            {
                FlyControl control = controls[i];
                if ((control.Flags & HeadingForPortal) == 0)
                {
                    continue;
                }

                if (math.lengthsq(positions[i].Position - control.Target) >= 0.0625f)
                {
                    continue;
                }

                int linkIndex = control.PortalLinkIndex;
                if (linkIndex < 0 || linkIndex >= portalLinks.Count)
                {
                    control.Flags &= ~HeadingForPortal;
                    control.PortalLinkIndex = -1;
                    control.Timer = 0f;
                    controls[i] = control;
                    continue;
                }

                PortalLink link = portalLinks[linkIndex];
                if (CanSendTo(link.Destination) && UnityEngine.Random.value < portalPassChance)
                {
                    TransferToDestination(i, link);
                    continue;
                }

                control.Flags &= ~HeadingForPortal;
                control.PortalLinkIndex = -1;
                control.Timer = 0f;
                controls[i] = control;
            }
        }

        private void RequestPositionReadback()
        {
            if (flyCount == 0 || readbackPending)
            {
                return;
            }

            readbackPending = true;
            readbackCount = flyCount;
            readbackVersion = dataVersion;
            AsyncGPUReadback.Request(
                positionBuffer,
                readbackCount * Marshal.SizeOf<FlyPosition>(),
                0,
                OnPositionsReadback);
        }

        private void OnPositionsReadback(AsyncGPUReadbackRequest request)
        {
            readbackPending = false;
            if (!runtimeReady || !positions.IsCreated || request.hasError)
            {
                if (request.hasError)
                {
                    Debug.LogError($"{nameof(FlySwarm)} could not read fly positions from the GPU.", this);
                }

                return;
            }

            if (readbackVersion != dataVersion || readbackCount > flyCount)
            {
                return;
            }

            NativeArray<FlyPosition> readback = request.GetData<FlyPosition>(0);
            NativeArray<FlyPosition>.Copy(readback, 0, positions, 0, readbackCount);
        }

        private void TransferToDestination(int index, PortalLink link)
        {
            FlyPosition state = positions[index];
            Vector3 worldPosition = transform.TransformPoint((Vector3)state.Position);
            Vector3 localAtEntry = link.Entry.InverseTransformPoint(worldPosition);
            Vector3 arrival = link.Exit.TransformPoint(new Vector3(-localAtEntry.x, localAtEntry.y, 0f)) +
                              link.Exit.forward * 0.4f;

            if (link.Destination.Receive(arrival, link.Exit.forward))
            {
                RemoveFlyAt(index);
            }
        }

        private bool Receive(Vector3 worldPosition, Vector3 outwardDirection)
        {
            if ((!runtimeReady && !InitializeRuntime()) || flyCount >= maximumFlyCount)
            {
                return false;
            }

            float3 localPosition = transform.InverseTransformPoint(worldPosition);
            float3 localDirection = transform.InverseTransformDirection(outwardDirection);
            positions[flyCount] = new FlyPosition
            {
                Position = localPosition,
                Direction = math.normalize(localDirection)
            };
            controls[flyCount] = new FlyControl
            {
                Target = GetRandomPointInFlightArea(),
                Timer = retargetIntervalSeconds,
                RandomState = (uint)UnityEngine.Random.Range(1, int.MaxValue),
                Flags = Arriving,
                PortalLinkIndex = -1,
                PortalRequest = -1
            };

            positionBuffer.SetData(positions, flyCount, flyCount, 1);
            flyCount++;
            dataVersion++;
            return true;
        }

        private void RemoveFlyAt(int index)
        {
            int last = flyCount - 1;
            if (index != last)
            {
                positions[index] = positions[last];
                controls[index] = controls[last];
                positionBuffer.SetData(positions, index, index, 1);
                targetBuffer.SetData(gpuTargets, index, index, 1);
            }

            flyCount--;
            dataVersion++;
        }

        private void SpawnFlyBatch()
        {
            int growth = Mathf.FloorToInt(flyCount * growthMultiplier + 0.0001f);
            int amount = Mathf.Min(growth, maximumFlyCount - flyCount);
            for (int i = 0; i < amount; i++)
            {
                SpawnFly();
            }
        }

        private bool CanSendTo(FlySwarm destination)
        {
            return destination != null &&
                   destination.runtimeReady &&
                   destination.flyCount + 1 < flyCount &&
                   destination.flyCount < destination.maximumFlyCount;
        }

        private void DiscoverPortalLinks()
        {
            portalLinks.Clear();
            if (flightArea == null)
            {
                return;
            }

            FieldInfo linkedField = typeof(Portal).GetField("linked", BindingFlags.Instance | BindingFlags.NonPublic);
            if (linkedField == null)
            {
                Debug.LogWarning($"{nameof(FlySwarm)} could not find Portal.linked.", this);
                return;
            }

            float maxSqrDistance = portalSearchDistance * portalSearchDistance;
            FlySwarm[] swarms = FindObjectsByType<FlySwarm>();
            foreach (Portal portal in FindObjectsByType<Portal>())
            {
                Portal exit = linkedField.GetValue(portal) as Portal;
                if (exit == null ||
                    flightArea.bounds.SqrDistance(portal.transform.position) > maxSqrDistance)
                {
                    continue;
                }

                FlySwarm destination = null;
                float best = maxSqrDistance;
                foreach (FlySwarm swarm in swarms)
                {
                    if (swarm == this || swarm.flightArea == null)
                    {
                        continue;
                    }

                    float sqrDistance = swarm.flightArea.bounds.SqrDistance(exit.transform.position);
                    if (sqrDistance <= best)
                    {
                        best = sqrDistance;
                        destination = swarm;
                    }
                }

                if (destination != null)
                {
                    portalLinks.Add(new PortalLink
                    {
                        Entry = portal.transform,
                        Exit = exit.transform,
                        Destination = destination
                    });
                }
            }
        }

        private float3 GetPortalLocalTarget(PortalLink link)
        {
            Vector3 worldTarget = link.Entry.TransformPoint(
                new Vector3(
                    UnityEngine.Random.Range(-0.5f, 0.5f),
                    UnityEngine.Random.Range(-0.5f, 0.5f),
                    0f));
            return transform.InverseTransformPoint(worldTarget);
        }

        private float3 GetRandomPointInFlightArea()
        {
            Vector3 halfSize = flightArea.size * 0.5f;
            Vector3 offset = new Vector3(
                UnityEngine.Random.Range(-halfSize.x, halfSize.x),
                UnityEngine.Random.Range(-halfSize.y, halfSize.y),
                UnityEngine.Random.Range(-halfSize.z, halfSize.z));
            return flightArea.center + offset;
        }

        private void ClearFlies()
        {
            flyCount = 0;
            currentFlyCount = 0;
            dataVersion++;
        }

        private void ResolveFlightArea()
        {
            if (flightArea == null)
            {
                flightArea = GetComponent<BoxCollider>();
            }

            if (flightArea != null)
            {
                flightArea.isTrigger = true;
            }
        }

        private void DisposeRuntime()
        {
            runtimeReady = false;
            if (readbackPending)
            {
                AsyncGPUReadback.WaitAllRequests();
            }

            positionBuffer?.Dispose();
            targetBuffer?.Dispose();

            if (positions.IsCreated)
            {
                positions.Dispose();
            }

            if (controls.IsCreated)
            {
                controls.Dispose();
            }

            if (gpuTargets.IsCreated)
            {
                gpuTargets.Dispose();
            }

            if (movementCompute != null)
            {
                Destroy(movementCompute);
            }

            if (renderMaterial != null)
            {
                Destroy(renderMaterial);
            }

            positionBuffer = null;
            targetBuffer = null;
            movementCompute = null;
            renderMaterial = null;
            readbackPending = false;
        }

        [BurstCompile]
        private struct UpdateControlsJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<FlyPosition> Positions;
            public NativeArray<FlyControl> Controls;
            public float3 Minimum;
            public float3 Maximum;
            public float DeltaTime;
            public float RetargetInterval;
            public float Speed;
            public float PortalChance;
            public int PortalLinkCount;

            public void Execute(int index)
            {
                FlyControl control = Controls[index];
                control.Timer -= DeltaTime;
                control.PortalRequest = -1;

                if ((control.Flags & HeadingForPortal) == 0)
                {
                    float3 position = Positions[index].Position;
                    bool inside = IsInside(position, Minimum, Maximum);
                    if (inside)
                    {
                        control.Flags &= ~Arriving;
                    }

                    if (control.Timer <= 0f ||
                        math.lengthsq(position - control.Target) < 0.0004f)
                    {
                        var random = new Unity.Mathematics.Random(control.RandomState);
                        control.Target = GetSpreadTarget(position, Minimum, Maximum, ref random);
                        float travelTime = Speed > 0f
                            ? math.distance(control.Target, position) / Speed
                            : 0f;
                        control.Timer = travelTime + random.NextFloat(0.7f, 1.3f) * RetargetInterval;

                        if (PortalLinkCount > 0 && random.NextFloat() < PortalChance)
                        {
                            control.PortalRequest = random.NextInt(0, PortalLinkCount);
                        }

                        control.RandomState = random.state;
                    }
                }

                Controls[index] = control;
            }

            private static float3 GetSpreadTarget(
                float3 from,
                float3 minimum,
                float3 maximum,
                ref Unity.Mathematics.Random random)
            {
                float3 best = random.NextFloat3(minimum, maximum);
                float bestDistance = math.lengthsq(best - from);
                for (int i = 0; i < 2; i++)
                {
                    float3 candidate = random.NextFloat3(minimum, maximum);
                    float distance = math.lengthsq(candidate - from);
                    if (distance > bestDistance)
                    {
                        best = candidate;
                        bestDistance = distance;
                    }
                }

                return best;
            }

            private static bool IsInside(float3 point, float3 minimum, float3 maximum)
            {
                return math.all(point >= minimum) && math.all(point <= maximum);
            }
        }

        private sealed class PortalLink
        {
            public Transform Entry;
            public Transform Exit;
            public FlySwarm Destination;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FlyPosition
        {
            public float3 Position;
            public float3 Direction;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FlyControl
        {
            public float3 Target;
            public float Timer;
            public uint RandomState;
            public int Flags;
            public int PortalLinkIndex;
            public int PortalRequest;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FlyTarget
        {
            public float3 Target;
            public float Padding;
        }
    }
}
