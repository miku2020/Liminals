using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Liminals.Playtest
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    public sealed class PlaytestFirstPersonController : MonoBehaviour
    {
        [SerializeField] private Transform view;
        [SerializeField, Min(0f)] private float moveSpeed = 4f;
        [SerializeField, Min(0f)] private float acceleration = 24f;
        [SerializeField, Min(0f)] private float deceleration = 32f;
        [SerializeField, Min(0f)] private float inputBufferSeconds = 0.1f;
        [SerializeField, Min(0f)] private float groundRecoveryDelay = 0.08f;
        [SerializeField, Min(0f)] private float mouseSensitivity = 0.12f;
        [SerializeField, Range(1f, 89f)] private float maxPitch = 85f;

        private Rigidbody body;
        private Vector2 bufferedMoveInput;
        private Vector2 moveInput;
        private float inputBufferExpiresAt;
        private float pitch;
        private float yaw = 180f;
        private Vector3 lastObservedPosition;
        private Vector3 lastSafePosition;
        private Quaternion lastSafeRotation;
        private float ungroundedTime;
        private int suppressLookFrames;
        private static readonly FieldInfo PortalMainCameraField =
            typeof(Portal).GetField("mainCam", BindingFlags.Instance | BindingFlags.NonPublic);

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.freezeRotation = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            yaw = transform.eulerAngles.y;
            lastObservedPosition = body.position;
            lastSafePosition = body.position;
            lastSafeRotation = transform.rotation;
        }

        private void Start()
        {
            SetPlaytestPortalCameras();
        }

        private void OnEnable()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        private void OnDisable()
        {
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
            Vector2 input = ConsumeMoveInput();
            Vector3 localDirection = new Vector3(input.x, 0f, input.y);
            if (localDirection.sqrMagnitude > 1f)
            {
                localDirection.Normalize();
            }

            Vector3 worldDirection = transform.TransformDirection(localDirection);
            Vector3 desiredPlanarVelocity = worldDirection * moveSpeed;
            Vector3 currentVelocity = body.linearVelocity;
            Vector3 currentPlanarVelocity = new Vector3(currentVelocity.x, 0f, currentVelocity.z);
            float rate = input.sqrMagnitude > 0f ? acceleration : deceleration;
            Vector3 planarVelocity = Vector3.MoveTowards(
                currentPlanarVelocity,
                desiredPlanarVelocity,
                rate * Time.fixedDeltaTime);
            body.linearVelocity = new Vector3(planarVelocity.x, currentVelocity.y, planarVelocity.z);
            GuardGround();
        }

        private void LateUpdate()
        {
            float positionDelta = Vector3.Distance(body.position, lastObservedPosition);
            if (positionDelta > 2f)
            {
                yaw = transform.eulerAngles.y;
                suppressLookFrames = 2;
                ungroundedTime = 0f;
                body.linearVelocity = new Vector3(body.linearVelocity.x, 0f, body.linearVelocity.z);
            }

            lastObservedPosition = body.position;
            if (suppressLookFrames > 0)
            {
                suppressLookFrames--;
            }
        }

        private void ReadMovement()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                moveInput = Vector2.zero;
                return;
            }

            moveInput = new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));

            bool directionWasPressed = false;
            if (keyboard.dKey.wasPressedThisFrame)
            {
                bufferedMoveInput.x = 1f;
                directionWasPressed = true;
            }

            if (keyboard.aKey.wasPressedThisFrame)
            {
                bufferedMoveInput.x = -1f;
                directionWasPressed = true;
            }

            if (keyboard.wKey.wasPressedThisFrame)
            {
                bufferedMoveInput.y = 1f;
                directionWasPressed = true;
            }

            if (keyboard.sKey.wasPressedThisFrame)
            {
                bufferedMoveInput.y = -1f;
                directionWasPressed = true;
            }

            if (directionWasPressed)
            {
                inputBufferExpiresAt = Time.unscaledTime + inputBufferSeconds;
            }
        }

        private Vector2 ConsumeMoveInput()
        {
            Vector2 input = moveInput;
            if (Time.unscaledTime <= inputBufferExpiresAt)
            {
                if (Mathf.Approximately(input.x, 0f))
                {
                    input.x = bufferedMoveInput.x;
                }

                if (Mathf.Approximately(input.y, 0f))
                {
                    input.y = bufferedMoveInput.y;
                }
            }

            bufferedMoveInput = Vector2.zero;
            inputBufferExpiresAt = 0f;
            return input;
        }

        private void GuardGround()
        {
            if (HasGroundBelow())
            {
                ungroundedTime = 0f;
                lastSafePosition = body.position;
                lastSafeRotation = transform.rotation;
                return;
            }

            ungroundedTime += Time.fixedDeltaTime;
            if (ungroundedTime < groundRecoveryDelay)
            {
                return;
            }

            body.position = lastSafePosition;
            body.linearVelocity = Vector3.zero;
            transform.rotation = lastSafeRotation;
            yaw = lastSafeRotation.eulerAngles.y;
            lastObservedPosition = lastSafePosition;
            suppressLookFrames = 2;
            ungroundedTime = 0f;
        }

        private bool HasGroundBelow()
        {
            Vector3 origin = body.position + Vector3.up * 0.1f;
            return Physics.Raycast(
                origin,
                Vector3.down,
                1.25f,
                Physics.AllLayers,
                QueryTriggerInteraction.Ignore);
        }

        private void SetPlaytestPortalCameras()
        {
            Camera mainCamera = GetComponentInChildren<Camera>(true);
            if (mainCamera == null || PortalMainCameraField == null)
            {
                return;
            }

            foreach (Portal portal in FindObjectsByType<Portal>())
            {
                PortalMainCameraField.SetValue(portal, mainCamera);
            }
        }

        private void UpdateLook()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null ||
                Cursor.lockState != CursorLockMode.Locked ||
                suppressLookFrames > 0)
            {
                return;
            }

            Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -maxPitch, maxPitch);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (view != null)
            {
                view.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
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
