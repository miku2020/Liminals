using UnityEngine;

namespace Liminals.Playtest
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class PlaytestPlayerSafety : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float safePointInterval = 0.25f;
        [SerializeField] private float rescueHeight = -2f;
        [SerializeField, Min(0f)] private float groundProbeDistance = 1.35f;

        private Rigidbody body;
        private CapsuleCollider capsule;
        private Vector3 safePosition;
        private Quaternion safeRotation;
        private float nextSafePointTime;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            capsule = GetComponent<CapsuleCollider>();
            safePosition = body.position;
            safeRotation = body.rotation;
            nextSafePointTime = Time.fixedTime + safePointInterval;
        }

        private void FixedUpdate()
        {
            if (body.position.y < rescueHeight)
            {
                body.position = safePosition;
                body.rotation = safeRotation;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                Physics.SyncTransforms();
                return;
            }

            if (Time.fixedTime < nextSafePointTime)
            {
                return;
            }

            nextSafePointTime = Time.fixedTime + safePointInterval;
            Vector3 rayOrigin = capsule.bounds.center;
            if (!Physics.Raycast(
                    rayOrigin,
                    Vector3.down,
                    out RaycastHit hit,
                    groundProbeDistance + capsule.height * 0.5f,
                    Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
            {
                return;
            }

            if (hit.normal.y > 0.8f)
            {
                safePosition = body.position;
                safeRotation = body.rotation;
            }
        }
    }
}
