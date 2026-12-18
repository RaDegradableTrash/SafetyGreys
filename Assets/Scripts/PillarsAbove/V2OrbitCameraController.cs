using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace PillarsAbove
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class V2OrbitCameraController : MonoBehaviour
    {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        private struct CGPoint
        {
            public double x;
            public double y;
        }

        [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
        private static extern IntPtr CGEventCreate(IntPtr source);

        [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
        private static extern CGPoint CGEventGetLocation(IntPtr eventRef);

        [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
        private static extern void CFRelease(IntPtr cf);

        [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
        private static extern int CGWarpMouseCursorPosition(CGPoint newCursorPosition);
#endif

        [Header("Orbit")]
        [SerializeField] private Vector2 targetHorizontal = Vector2.zero;
        [SerializeField] private float targetHeight = 60f;
        [SerializeField] private float orbitYaw = 42f;
        [SerializeField] private float orbitPitch = 32f;
        [SerializeField, Min(0.1f)] private float orbitDistance = 480f;

        [Header("Input")]
        [SerializeField, Min(0f)] private float orbitSpeed = 13.5f;
        [SerializeField, Min(0f)] private float pitchSpeed = 10f;
        [SerializeField, Min(0f)] private float panSpeed = 0.032f;
        [SerializeField, Min(0f)] private float keyboardMoveSpeed = 65f;
        [SerializeField, Min(1f)] private float fastMoveMultiplier = 3f;
        [SerializeField, Min(0f)] private float keyboardVerticalSpeed = 40f;
        [SerializeField, Min(0f)] private float zoomSpeed = 10f;
        [SerializeField] private Vector2 pitchRange = new Vector2(4f, 74f);
        [SerializeField, Min(0.1f)] private float minimumDistance = 7f;
        [SerializeField, Min(0.1f)] private float maximumDistance = 1200f;
        [SerializeField] private Vector2 verticalRange = new Vector2(-30f, 400f);

        private bool gestureActive;
        private Vector3 lastMousePosition;
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
        private CGPoint savedCursorPosition;
        private bool hasSavedCursorPosition;
#endif

        private void Awake()
        {
            var controlledCamera = GetComponent<Camera>();
            controlledCamera.orthographic = false;
            controlledCamera.fieldOfView = 36f;
            controlledCamera.nearClipPlane = 0.1f;
            controlledCamera.farClipPlane = 2000f;
        }

        private void LateUpdate()
        {
            HandleInput();
            UpdateCameraTransform();
        }

        private void HandleInput()
        {
            if (WorldCommandConsole.IsOpen) { SetGestureCursor(false); return; }
            var position = Input.mousePosition;
            var deltaPixels = gestureActive ? (position - lastMousePosition) * 0.02f : Vector3.zero;
            lastMousePosition = position;
            var panGesture = Input.GetMouseButton(2) && (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
            var rotateGesture = Input.GetMouseButton(2) && !panGesture;
            var active = rotateGesture || panGesture;
            SetGestureCursor(active);
            if (rotateGesture)
            {
                orbitYaw += deltaPixels.x * orbitSpeed;
                orbitPitch = Mathf.Clamp(
                    orbitPitch - deltaPixels.y * pitchSpeed,
                    pitchRange.x,
                    pitchRange.y);
            }
            else if (panGesture)
            {
                var rotation = Quaternion.Euler(0f, orbitYaw, 0f);
                var right = rotation * Vector3.right;
                var forward = rotation * Vector3.forward;
                var scale = Mathf.Max(0.1f, orbitDistance) * panSpeed;
                var delta = (-right * deltaPixels.x - forward * deltaPixels.y) * scale;
                targetHorizontal += new Vector2(delta.x, delta.z);
            }

            // Proportional zoom stays precise nearby and crosses the archipelago quickly.
            orbitDistance = Mathf.Clamp(
                orbitDistance * Mathf.Exp(-Input.mouseScrollDelta.y * zoomSpeed * 0.012f),
                minimumDistance, maximumDistance);
            var horizontal = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            var forwardInput = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
            var vertical = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
            MoveKeyboard(new Vector2(horizontal, forwardInput), vertical,
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift), Time.unscaledDeltaTime);
        }

        // A yaw-only basis keeps WASD horizontal at every camera pitch.
        private void MoveKeyboard(Vector2 input, float vertical, bool fast, float deltaTime)
        {
            if (WorldCommandConsole.IsOpen) return;
            var distanceScale = Mathf.Clamp(orbitDistance / 480f, .15f, 2.5f);
            var speedScale = distanceScale * (fast ? fastMoveMultiplier : 1f) * deltaTime;
            var planar = Vector2.ClampMagnitude(input, 1f);
            var movement = Quaternion.Euler(0, orbitYaw, 0) * new Vector3(planar.x, 0, planar.y);
            targetHorizontal += new Vector2(movement.x, movement.z) * (keyboardMoveSpeed * speedScale);
            targetHeight = Mathf.Clamp(targetHeight + vertical * keyboardVerticalSpeed * speedScale,
                verticalRange.x, verticalRange.y);
        }

        private void UpdateCameraTransform()
        {
            var target = new Vector3(targetHorizontal.x, targetHeight, targetHorizontal.y);
            var rotation = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            transform.position = target + rotation * new Vector3(0f, 0f, -orbitDistance);
            transform.LookAt(target);
        }

        private void SetGestureCursor(bool active)
        {
            if (gestureActive == active) return;
            gestureActive = active;
            if (active)
            {
                EnsureCursorPositionSaved();
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                RestoreCursorPosition(true);
            }
        }

        private void SaveCursorPosition()
        {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            var eventRef = CGEventCreate(IntPtr.Zero);
            if (eventRef == IntPtr.Zero)
            {
                hasSavedCursorPosition = false;
                return;
            }
            savedCursorPosition = CGEventGetLocation(eventRef);
            hasSavedCursorPosition = true;
            CFRelease(eventRef);
#endif
        }

        private void EnsureCursorPositionSaved()
        {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            if (!hasSavedCursorPosition)
            {
                SaveCursorPosition();
            }
#else
            SaveCursorPosition();
#endif
        }

        private void ClearSavedCursorPosition()
        {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            hasSavedCursorPosition = false;
#endif
        }

        private void RestoreCursorPosition(bool clearAfterRestore)
        {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            if (!hasSavedCursorPosition) return;
            CGWarpMouseCursorPosition(savedCursorPosition);
            if (clearAfterRestore)
            {
                hasSavedCursorPosition = false;
            }
#endif
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) SetGestureCursor(false);
        }

        private void OnDisable()
        {
            SetGestureCursor(false);
        }
    }
}
