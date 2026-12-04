using UnityEngine;
using UnityEngine.InputSystem;

namespace Liminals.Playtest
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider), typeof(PlaytestPortableObject))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class PlaytestFirstPersonController : MonoBehaviour
    {
        [SerializeField] private Transform view;
        [SerializeField] private Collider floorCollider;
        [SerializeField, Min(0f)] private float moveSpeed = 4f;
        [SerializeField, Min(0f)] private float acceleration = 24f;
        [SerializeField, Min(0f)] private float deceleration = 32f;
        [SerializeField, Min(0f)] private float mouseSensitivity = 0.12f;
        [SerializeField, Min(1f)] private float maximumMouseDelta = 75f;
        [SerializeField, Range(1f, 89f)] private float maxPitch = 85f;

        private Rigidbody body;
        private CapsuleCollider playerCollider;
        private Camera playerCamera;
        private bool floorCollisionInitiallyIgnored;
        private Vector2 moveInput;
        private Vector2 pressedMoveInput;
        private float pitch;
        private float yaw;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            playerCollider = GetComponent<CapsuleCollider>();
            if (floorCollider == null)
            {
                enabled = false;
                Debug.LogError($"{nameof(PlaytestFirstPersonController)} requires a floor collider.", this);
                return;
            }
            floorCollisionInitiallyIgnored = Physics.GetIgnoreCollision(playerCollider, floorCollider);

            if (view != null)
            {
                playerCamera = view.GetComponent<Camera>();
            }

            if (playerCamera == null)
            {
                playerCamera = GetComponentInChildren<Camera>(true);
                if (playerCamera != null)
                {
                    view = playerCamera.transform;
                }
            }

            if (playerCamera == null)
            {
                enabled = false;
                Debug.LogError(
                    $"{nameof(PlaytestFirstPersonController)} requires a camera below the player.",
                    this);
                return;
            }

            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            yaw = NormalizeYaw(transform.eulerAngles.y);
            pitch = NormalizePitch(playerCamera.transform.localEulerAngles.x);
        }

        private void OnEnable()
        {
            if (playerCollider == null || floorCollider == null || playerCamera == null)
            {
                return;
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void OnDisable()
        {
            RestoreFloorCollision();
            moveInput = Vector2.zero;
            pressedMoveInput = Vector2.zero;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Update()
        {
            ReadMovement();
            UpdateLook();
            HandleCursor();
        }

        private void FixedUpdate()
        {
            RestoreFloorCollision();
            Vector2 input = moveInput;
            if (Mathf.Approximately(input.x, 0f)) input.x = pressedMoveInput.x;
            if (Mathf.Approximately(input.y, 0f)) input.y = pressedMoveInput.y;
            pressedMoveInput = Vector2.zero;
            Vector3 localDirection = new Vector3(input.x, 0f, input.y);
            if (localDirection.sqrMagnitude > 1f)
            {
                localDirection.Normalize();
            }

            Vector3 worldDirection = Quaternion.Euler(0f, yaw, 0f) * localDirection;
            Vector3 desiredPlanarVelocity = worldDirection * moveSpeed;
            Vector3 currentVelocity = body.linearVelocity;
            Vector3 currentPlanarVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            float rate = input.sqrMagnitude > 0f ? acceleration : deceleration;
            Vector3 planarVelocity = Vector3.MoveTowards(
                currentPlanarVelocity,
                desiredPlanarVelocity,
                rate * Time.fixedDeltaTime);
            body.linearVelocity = new Vector3(planarVelocity.x, currentVelocity.y, planarVelocity.z);
        }

        internal void OnTeleported()
        {
            yaw = NormalizeYaw(body.rotation.eulerAngles.y);
            RestoreFloorCollision();
        }

        private void LateUpdate()
        {
            RestoreFloorCollision();
        }

        private void RestoreFloorCollision()
        {
            if (playerCollider != null && floorCollider != null &&
                Physics.GetIgnoreCollision(playerCollider, floorCollider) != floorCollisionInitiallyIgnored)
            {
                Physics.IgnoreCollision(playerCollider, floorCollider, floorCollisionInitiallyIgnored);
            }
        }

        private void ReadMovement()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                moveInput = Vector2.zero;
                pressedMoveInput = Vector2.zero;
                return;
            }

            moveInput = new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
            if (keyboard.dKey.wasPressedThisFrame) pressedMoveInput.x = 1f;
            if (keyboard.aKey.wasPressedThisFrame) pressedMoveInput.x = -1f;
            if (keyboard.wKey.wasPressedThisFrame) pressedMoveInput.y = 1f;
            if (keyboard.sKey.wasPressedThisFrame) pressedMoveInput.y = -1f;
        }

        private void UpdateLook()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null ||
                Cursor.lockState != CursorLockMode.Locked)
            {
                return;
            }

            Vector2 delta = Vector2.ClampMagnitude(
                mouse.delta.ReadValue(),
                maximumMouseDelta) * mouseSensitivity;
            yaw = Mathf.Repeat(yaw + delta.x, 360f);
            pitch = Mathf.Clamp(pitch - delta.y, -maxPitch, maxPitch);
            body.rotation = Quaternion.Euler(0f, yaw, 0f);
            transform.rotation = body.rotation;
            playerCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        private static float NormalizeYaw(float yaw)
        {
            return Mathf.Repeat(yaw, 360f);
        }

        private static float NormalizePitch(float pitch)
        {
            return pitch > 180f ? pitch - 360f : pitch;
        }

        private void HandleCursor()
        {
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
