using System.Collections.Generic;
using UnityEngine;

namespace Liminals.Flies
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class FlySwarm : MonoBehaviour
    {
        [Header("Flight Area")]
        [SerializeField, Tooltip("This trigger's center and size define the flies' flight area.")]
        private BoxCollider flightArea;

        [Header("Fly Appearance")]
        [SerializeField, Tooltip("Optional custom fly prefab. A visible primitive is generated when empty.")]
        private GameObject flyPrefab;
        [SerializeField, Min(0.01f)] private float flySize = 0.08f;
        [SerializeField] private Color flyColor = new Color(0.03f, 0.03f, 0.03f, 1f);

        [Header("Population")]
        [SerializeField, Min(0)] private int initialFlyCount = 12;
        [SerializeField, Min(0.05f), Tooltip("Seconds between population increases.")]
        private float spawnIntervalSeconds = 4f;
        [SerializeField, Min(1), Tooltip("Number of flies added at each interval.")]
        private int fliesAddedPerInterval = 2;
        [SerializeField, Min(1)] private int maximumFlyCount = 50;

        [Header("Movement")]
        [SerializeField, Min(0f)] private float flySpeed = 1.5f;
        [SerializeField, Min(0.05f)] private float retargetIntervalSeconds = 0.75f;

        private readonly List<FlyState> flies = new List<FlyState>();
        private float spawnTimer;

        public int FlyCount => flies.Count;

        private void Awake()
        {
            ResolveFlightArea();
        }

        private void Start()
        {
            for (int i = 0; i < Mathf.Min(initialFlyCount, maximumFlyCount); i++)
            {
                SpawnFly();
            }

            spawnTimer = spawnIntervalSeconds;
        }

        private void Update()
        {
            if (flightArea == null)
            {
                return;
            }

            spawnTimer -= Time.deltaTime;
            while (spawnTimer <= 0f)
            {
                SpawnFlyBatch();
                spawnTimer += Mathf.Max(0.05f, spawnIntervalSeconds);
            }

            MoveFlies();
        }

        private void OnValidate()
        {
            ResolveFlightArea();
            initialFlyCount = Mathf.Max(0, initialFlyCount);
            maximumFlyCount = Mathf.Max(1, maximumFlyCount);
            fliesAddedPerInterval = Mathf.Max(1, fliesAddedPerInterval);
            flySize = Mathf.Max(0.01f, flySize);
            flySpeed = Mathf.Max(0f, flySpeed);
            retargetIntervalSeconds = Mathf.Max(0.05f, retargetIntervalSeconds);
            spawnIntervalSeconds = Mathf.Max(0.05f, spawnIntervalSeconds);
        }

        public void SpawnFly()
        {
            if (flies.Count >= maximumFlyCount)
            {
                return;
            }

            ResolveFlightArea();
            if (flightArea == null)
            {
                return;
            }

            GameObject flyObject;
            if (flyPrefab != null)
            {
                flyObject = Instantiate(flyPrefab, transform, false);
            }
            else
            {
                flyObject = CreatePrimitiveFly();
            }

            flyObject.name = $"Fly {flies.Count + 1}";
            flyObject.transform.SetParent(transform, false);
            Vector3 spawnPoint = GetRandomPointInFlightArea();
            flyObject.transform.localPosition = spawnPoint;

            FlyState state = new FlyState
            {
                Transform = flyObject.transform,
                Target = GetRandomPointInFlightArea(),
                RetargetTimer = Random.Range(0.5f, 1f) * retargetIntervalSeconds
            };
            flies.Add(state);
        }

        [ContextMenu("Reset Swarm")]
        public void ResetSwarm()
        {
            ClearFlies();

            for (int i = 0; i < Mathf.Min(initialFlyCount, maximumFlyCount); i++)
            {
                SpawnFly();
            }

            spawnTimer = spawnIntervalSeconds;
        }

        private void SpawnFlyBatch()
        {
            int amount = Mathf.Min(fliesAddedPerInterval, maximumFlyCount - flies.Count);
            for (int i = 0; i < amount; i++)
            {
                SpawnFly();
            }
        }

        private void MoveFlies()
        {
            Vector3 minimum = flightArea.center - flightArea.size * 0.5f;
            Vector3 maximum = flightArea.center + flightArea.size * 0.5f;

            for (int i = flies.Count - 1; i >= 0; i--)
            {
                FlyState state = flies[i];
                if (state.Transform == null)
                {
                    flies.RemoveAt(i);
                    continue;
                }

                state.RetargetTimer -= Time.deltaTime;
                if (state.RetargetTimer <= 0f ||
                    (state.Transform.localPosition - state.Target).sqrMagnitude < 0.0004f)
                {
                    state.Target = GetRandomPointInFlightArea();
                    state.RetargetTimer = Random.Range(0.7f, 1.3f) * retargetIntervalSeconds;
                }

                Vector3 current = ClampToFlightArea(state.Transform.localPosition, minimum, maximum);
                Vector3 target = ClampToFlightArea(state.Target, minimum, maximum);
                state.Target = target;
                state.Transform.localPosition = Vector3.MoveTowards(
                    current,
                    target,
                    flySpeed * Time.deltaTime);

                Vector3 direction = target - current;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    state.Transform.localRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
                }
            }
        }

        private Vector3 GetRandomPointInFlightArea()
        {
            Vector3 halfSize = flightArea.size * 0.5f;
            Vector3 offset = new Vector3(
                Random.Range(-halfSize.x, halfSize.x),
                Random.Range(-halfSize.y, halfSize.y),
                Random.Range(-halfSize.z, halfSize.z));
            return flightArea.center + offset;
        }

        private static Vector3 ClampToFlightArea(Vector3 point, Vector3 minimum, Vector3 maximum)
        {
            return new Vector3(
                Mathf.Clamp(point.x, minimum.x, maximum.x),
                Mathf.Clamp(point.y, minimum.y, maximum.y),
                Mathf.Clamp(point.z, minimum.z, maximum.z));
        }

        private GameObject CreatePrimitiveFly()
        {
            GameObject root = new GameObject("Fly");
            root.transform.SetParent(transform, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(flySize, flySize * 0.65f, flySize * 1.25f);

            Collider primitiveCollider = body.GetComponent<Collider>();
            if (primitiveCollider != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(primitiveCollider);
                }
                else
                {
                    DestroyImmediate(primitiveCollider);
                }
            }

            Renderer renderer = body.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = flyColor;
            }

            return root;
        }

        private void ClearFlies()
        {
            for (int i = flies.Count - 1; i >= 0; i--)
            {
                if (flies[i].Transform != null)
                {
                    if (Application.isPlaying)
                    {
                        Destroy(flies[i].Transform.gameObject);
                    }
                    else
                    {
                        DestroyImmediate(flies[i].Transform.gameObject);
                    }
                }
            }

            flies.Clear();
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

        private sealed class FlyState
        {
            public Transform Transform;
            public Vector3 Target;
            public float RetargetTimer;
        }
    }
}
