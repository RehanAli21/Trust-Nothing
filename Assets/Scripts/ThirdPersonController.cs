using UnityEngine;
using UnityEngine.InputSystem;

namespace TrustNothing
{
    /// <summary>
    /// Third-person, Rigidbody-driven character controller for the hand-built
    /// Character prefab (Rigidbody + CapsuleCollider on the root, an Animator with
    /// "walking"/"running" bool parameters on the child model, and a camera parented
    /// under the model).
    ///
    /// Movement is relative to where the camera looks; the camera is a child of the
    /// body, so turning the body with the look input turns the view with it. Built
    /// on the new Input System with bindings defined in code, so it works with
    /// keyboard + mouse and a gamepad out of the box — just attach it to the
    /// Character root, no asset wiring needed.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Movement (units / second)")]
        [SerializeField] private float walkSpeed = 2.5f;
        [SerializeField] private float runSpeed = 6f;

        [Header("Turning")]
        [Tooltip("Degrees of yaw per pixel of mouse movement.")]
        [SerializeField] private float mouseSensitivity = 0.12f;
        [Tooltip("Degrees of yaw per second at full gamepad stick deflection.")]
        [SerializeField] private float stickTurnSpeed = 180f;

        [Header("Look up/down (pitch)")]
        [SerializeField] private float minPitch = -70f; // looking up
        [SerializeField] private float maxPitch = 70f;  // looking down
        [SerializeField] private bool invertY = false;

        [Header("References (auto-found if left empty)")]
        [SerializeField] private Animator animator;
        [SerializeField] private Transform cameraTransform;

        private Rigidbody _rb;
        private InputAction _moveAction;
        private InputAction _lookMouseAction;
        private InputAction _lookStickAction;
        private InputAction _sprintAction;

        private Vector2 _moveInput;
        private bool _sprinting;
        private float _pendingYaw;
        private float _pitch;
        private Quaternion _cameraBaseRotation;

        private static readonly int WalkingHash = Animator.StringToHash("walking");
        private static readonly int RunningHash = Animator.StringToHash("running");

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.constraints = RigidbodyConstraints.FreezeRotation; // we set yaw ourselves
            _rb.interpolation = RigidbodyInterpolation.Interpolate;

            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (cameraTransform == null)
            {
                var cam = GetComponentInChildren<Camera>();
                if (cam != null) cameraTransform = cam.transform;
            }
            // Pitch is applied relative to the camera's authored local rotation so we
            // don't clobber how the camera was positioned in the prefab.
            if (cameraTransform != null) _cameraBaseRotation = cameraTransform.localRotation;

            BuildInputActions();
        }

        private void BuildInputActions()
        {
            // Move: WASD / arrow keys / gamepad left stick.
            _moveAction = new InputAction("Move", InputActionType.Value, expectedControlType: "Vector2");
            _moveAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _moveAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
            _moveAction.AddBinding("<Gamepad>/leftStick");

            // Look is split so mouse (frame delta) and stick (rate) can be scaled differently.
            _lookMouseAction = new InputAction("LookMouse", InputActionType.Value, expectedControlType: "Vector2");
            _lookMouseAction.AddBinding("<Mouse>/delta");

            _lookStickAction = new InputAction("LookStick", InputActionType.Value, expectedControlType: "Vector2");
            _lookStickAction.AddBinding("<Gamepad>/rightStick");

            // Sprint: hold Left Shift or press the gamepad left stick.
            _sprintAction = new InputAction("Sprint", InputActionType.Button);
            _sprintAction.AddBinding("<Keyboard>/leftShift");
            _sprintAction.AddBinding("<Gamepad>/leftStickPress");
        }

        private void OnEnable()
        {
            _moveAction?.Enable();
            _lookMouseAction?.Enable();
            _lookStickAction?.Enable();
            _sprintAction?.Enable();
        }

        private void OnDisable()
        {
            _moveAction?.Disable();
            _lookMouseAction?.Disable();
            _lookStickAction?.Disable();
            _sprintAction?.Disable();
        }

        private void OnDestroy()
        {
            // Code-created actions must be disposed and cleared, or the Input System
            // keeps them registered after this object is gone, which surfaces as a
            // MissingReferenceException.
            _moveAction?.Dispose();
            _lookMouseAction?.Dispose();
            _lookStickAction?.Dispose();
            _sprintAction?.Dispose();
            _moveAction = _lookMouseAction = _lookStickAction = _sprintAction = null;
        }

        private void Update()
        {
            if (_moveAction == null) return; // actions disposed

            _moveInput = _moveAction.ReadValue<Vector2>();
            _sprinting = _sprintAction.IsPressed();

            Vector2 mouse = _lookMouseAction.ReadValue<Vector2>();
            Vector2 stick = _lookStickAction.ReadValue<Vector2>();

            // Yaw (left/right) is accumulated and applied to the body in FixedUpdate.
            _pendingYaw += mouse.x * mouseSensitivity;
            _pendingYaw += stick.x * stickTurnSpeed * Time.deltaTime;

            // Pitch (up/down) rotates the camera only. Positive euler-X looks down,
            // so moving the mouse/stick up should decrease it.
            float sign = invertY ? -1f : 1f;
            _pitch -= sign * mouse.y * mouseSensitivity;
            _pitch -= sign * stick.y * stickTurnSpeed * Time.deltaTime;
            _pitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
            if (cameraTransform != null)
                cameraTransform.localRotation = _cameraBaseRotation * Quaternion.Euler(_pitch, 0f, 0f);

            UpdateAnimator();
        }

        private void FixedUpdate()
        {
            // Apply accumulated yaw (camera is a child, so it turns with the body).
            if (Mathf.Abs(_pendingYaw) > 0.0001f)
            {
                _rb.MoveRotation(_rb.rotation * Quaternion.Euler(0f, _pendingYaw, 0f));
                _pendingYaw = 0f;
            }

            // Move relative to the direction the camera is facing (flattened to the ground).
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : transform.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : transform.right;
            forward.y = 0f; right.y = 0f;
            forward.Normalize(); right.Normalize();

            Vector3 dir = right * _moveInput.x + forward * _moveInput.y;
            if (dir.sqrMagnitude > 1f) dir.Normalize();

            float speed = _sprinting ? runSpeed : walkSpeed;
            Vector3 target = dir * speed;

            // Set horizontal velocity, leave vertical to gravity.
            Vector3 velocity = _rb.linearVelocity;
            velocity.x = target.x;
            velocity.z = target.z;
            _rb.linearVelocity = velocity;
        }

        private void UpdateAnimator()
        {
            if (animator == null) return;
            bool moving = _moveInput.sqrMagnitude > 0.01f;
            animator.SetBool(RunningHash, moving && _sprinting);
            animator.SetBool(WalkingHash, moving && !_sprinting);
        }
    }
}
