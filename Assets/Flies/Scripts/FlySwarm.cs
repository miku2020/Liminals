using System.Collections.Generic;
using System.Reflection;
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

        private readonly List<FlyState> flies = new List<FlyState>();
        private readonly List<PortalLink> portalLinks = new List<PortalLink>();
        private float spawnTimer;

        public int FlyCount => flies.Count;
        public int MaximumFlyCount => maximumFlyCount;

        private void Awake()
        {
            ResolveFlightArea();
        }

        private void Start()
        {
            DiscoverPortalLinks();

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
            currentFlyCount = flies.Count;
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
            int growth = Mathf.FloorToInt(flies.Count * growthMultiplier + 0.0001f);
            int amount = Mathf.Min(growth, maximumFlyCount - flies.Count);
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

                if (state.HeadingForPortal)
                {
                    if ((state.Transform.position - state.PortalWorldTarget).sqrMagnitude < 0.0625f)
                    {
                        if (CanSendTo(state.Link.Destination) && Random.value < portalPassChance)
                        {
                            TransferToDestination(state);
                            flies.RemoveAt(i);
                            continue;
                        }

                        // The fly touched the portal but turned away; pick a new target next frame.
                        state.HeadingForPortal = false;
                        state.RetargetTimer = 0f;
                    }
                    else
                    {
                        state.Target = transform.InverseTransformPoint(state.PortalWorldTarget);
                    }
                }
                else
                {
                    state.RetargetTimer -= Time.deltaTime;
                    if (state.RetargetTimer <= 0f ||
                        (state.Transform.localPosition - state.Target).sqrMagnitude < 0.0004f)
                    {
                        state.Target = GetSpreadPointInFlightArea(state.Transform.localPosition);
                        float travelTime = flySpeed > 0f
                            ? (state.Target - state.Transform.localPosition).magnitude / flySpeed
                            : 0f;
                        state.RetargetTimer = travelTime + Random.Range(0.7f, 1.3f) * retargetIntervalSeconds;
                        TryHeadForPortal(state);
                    }
                }

                Vector3 current = state.Transform.localPosition;
                Vector3 target = state.Target;
                if (!state.HeadingForPortal)
                {
                    // A fly that just arrived through a portal flies freely until it is inside the area.
                    bool inside = IsInsideFlightArea(current, minimum, maximum);
                    state.Arriving = state.Arriving && !inside;
                    if (!state.Arriving)
                    {
                        current = ClampToFlightArea(current, minimum, maximum);
                    }

                    target = ClampToFlightArea(target, minimum, maximum);
                    state.Target = target;
                }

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

        private bool CanSendTo(FlySwarm destination)
        {
            return destination.flies.Count + 1 < flies.Count &&
                   destination.flies.Count < destination.maximumFlyCount;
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
                return;
            }

            float maxSqrDistance = portalSearchDistance * portalSearchDistance;
            FlySwarm[] swarms = FindObjectsByType<FlySwarm>(FindObjectsSortMode.None);
            foreach (Portal portal in FindObjectsByType<Portal>(FindObjectsSortMode.None))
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

        private void TryHeadForPortal(FlyState state)
        {
            if (portalLinks.Count == 0 || Random.value > portalChance)
            {
                return;
            }

            PortalLink link = portalLinks[Random.Range(0, portalLinks.Count)];
            if (!CanSendTo(link.Destination))
            {
                return;
            }

            state.Link = link;
            state.HeadingForPortal = true;
            state.PortalWorldTarget = link.Entry.TransformPoint(
                new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(-0.5f, 0.5f), 0f));
        }

        private void TransferToDestination(FlyState state)
        {
            PortalLink link = state.Link;
            Vector3 local = link.Entry.InverseTransformPoint(state.Transform.position);
            Vector3 arrival = link.Exit.TransformPoint(new Vector3(-local.x, local.y, 0f)) +
                              link.Exit.forward * 0.4f;
            link.Destination.Receive(state, arrival, link.Exit.forward);
        }

        private void Receive(FlyState state, Vector3 worldPosition, Vector3 outwardDirection)
        {
            state.Transform.SetParent(transform, false);
            state.Transform.position = worldPosition;
            state.Transform.rotation = Quaternion.LookRotation(outwardDirection, Vector3.up);
            state.HeadingForPortal = false;
            state.Arriving = true;
            state.Target = GetRandomPointInFlightArea();
            state.RetargetTimer = retargetIntervalSeconds;
            flies.Add(state);
        }

        private static bool IsInsideFlightArea(Vector3 point, Vector3 minimum, Vector3 maximum)
        {
            return point.x >= minimum.x && point.x <= maximum.x &&
                   point.y >= minimum.y && point.y <= maximum.y &&
                   point.z >= minimum.z && point.z <= maximum.z;
        }

        // Picking the farthest of a few random points sends flies across the whole box instead of dithering near the center.
        private Vector3 GetSpreadPointInFlightArea(Vector3 from)
        {
            Vector3 best = GetRandomPointInFlightArea();
            for (int i = 0; i < 2; i++)
            {
                Vector3 candidate = GetRandomPointInFlightArea();
                if ((candidate - from).sqrMagnitude > (best - from).sqrMagnitude)
                {
                    best = candidate;
                }
            }

            return best;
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

        private sealed class PortalLink
        {
            public Transform Entry;
            public Transform Exit;
            public FlySwarm Destination;
        }

        private sealed class FlyState
        {
            public Transform Transform;
            public Vector3 Target;
            public float RetargetTimer;
            public bool HeadingForPortal;
            public PortalLink Link;
            public bool Arriving;
            public Vector3 PortalWorldTarget;
        }
    }
}
