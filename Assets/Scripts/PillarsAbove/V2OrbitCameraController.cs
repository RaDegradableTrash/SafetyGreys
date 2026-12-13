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
        [SerializeField] private float targetHeight;
        [SerializeField] private float orbitYaw = 42f;
        [SerializeField] private float orbitPitch = 18f;
        [SerializeField, Min(0.1f)] private float orbitDistance = 22f;

        [Header("Input")]
        [SerializeField, Min(0f)] private float orbitSpeed = 13.5f;
        [SerializeField, Min(0f)] private float pitchSpeed = 10f;
        [SerializeField, Min(0f)] private float panSpeed = 0.032f;
        [SerializeField, Min(0f)] private float keyboardVerticalSpeed = 8f;
        [SerializeField, Min(0f)] private float zoomSpeed = 1.5f;
        [SerializeField] private Vector2 pitchRange = new Vector2(4f, 74f);
        [SerializeField, Min(0.1f)] private float minimumDistance = 7f;
        [SerializeField, Min(0.1f)] private float maximumDistance = 50f;
        [SerializeField] private Vector2 verticalRange = new Vector2(-8f, 18f);

        private bool gestureActive;
        private bool wireframeRenderActive;
        private bool previousWireframe;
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
            if (active)
            {
                // Pointer displacement drives dragging without cursor warping.
            }

            orbitDistance = Mathf.Clamp(
                orbitDistance - Input.mouseScrollDelta.y * zoomSpeed,
                minimumDistance,
                maximumDistance);

            if (Input.GetKey(KeyCode.Q)) targetHeight -= Time.deltaTime * keyboardVerticalSpeed;
            if (Input.GetKey(KeyCode.E)) targetHeight += Time.deltaTime * keyboardVerticalSpeed;
            targetHeight = Mathf.Clamp(targetHeight, verticalRange.x, verticalRange.y);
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

        private void OnPreRender()
        {
            if (!Application.isFocused || !Input.GetKey(KeyCode.Tab)) return;
            previousWireframe = GL.wireframe;
            wireframeRenderActive = true;
            GL.wireframe = true;
        }

        private void OnPostRender()
        {
            RestoreWireframe();
        }

        private void RestoreWireframe()
        {
            if (!wireframeRenderActive) return;
            GL.wireframe = previousWireframe;
            wireframeRenderActive = false;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                RestoreWireframe();
                SetGestureCursor(false);
            }
        }

        private void OnDisable()
        {
            RestoreWireframe();
            SetGestureCursor(false);
        }
    }
}
