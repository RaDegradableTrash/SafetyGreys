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
        [SerializeField, Min(0f)] private float keyboardMoveSpeed = 390f;
        private Vector2 planarVelocity, planarAcceleration;
        private float zoomTarget, zoomVelocity;
        [SerializeField, Min(1f)] private float fastMoveMultiplier = 3f;
        [SerializeField, Min(0f)] private float keyboardVerticalSpeed = 40f;
        [SerializeField, Min(0f)] private float zoomSpeed = 10f;
        private readonly Collider[] cameraOverlaps = new Collider[32];
        private readonly RaycastHit[] cameraGroundHits = new RaycastHit[32];
        private PillarGridGenerator cameraWorld;
        private WaterGridGenerator cameraWater;
        public float ResolvedDistance { get; private set; }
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
            controlledCamera.farClipPlane = 8000f;
            zoomTarget = orbitDistance;
            if (Application.isPlaying && FindAnyObjectByType<AmbientBirdFlock>() == null)
                new GameObject("World seabird flock").AddComponent<AmbientBirdFlock>();
        }

        private void LateUpdate()
        {
            HandleInput();
            UpdateCameraTransform();
        }

        private void HandleInput()
        {
            if (WorldCommandConsole.IsOpen) { planarVelocity = planarAcceleration = Vector2.zero; zoomTarget = orbitDistance; zoomVelocity = 0; SetGestureCursor(false); return; }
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
                orbitPitch = Mathf.Repeat(orbitPitch - deltaPixels.y * pitchSpeed + 180f, 360f) - 180f;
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
            SmoothZoom(Input.mouseScrollDelta.y, Time.unscaledDeltaTime);
            var horizontal = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            var forwardInput = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
            var vertical = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
            MoveKeyboard(new Vector2(horizontal, forwardInput), vertical,
                Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift), Time.unscaledDeltaTime);
        }

        private void SmoothZoom(float scroll, float deltaTime)
        {
            zoomTarget = Mathf.Clamp(zoomTarget * Mathf.Exp(-scroll * zoomSpeed * .012f), minimumDistance, maximumDistance);
            orbitDistance = Mathf.SmoothDamp(orbitDistance, zoomTarget, ref zoomVelocity, .20f, Mathf.Infinity, deltaTime);
        }

        // A yaw-only basis keeps WASD horizontal at every camera pitch.
        private void MoveKeyboard(Vector2 input, float vertical, bool fast, float deltaTime)
        {
            if (WorldCommandConsole.IsOpen) return;
            var distanceScale = Mathf.Clamp(orbitDistance / 480f, .15f, 2.5f);
            var speedScale = distanceScale * (fast ? fastMoveMultiplier : 1f);
            var planar = Vector2.ClampMagnitude(input, 1f);
            var movement = Quaternion.Euler(0, orbitYaw, 0) * new Vector3(planar.x, 0, planar.y);
            var desired = new Vector2(movement.x, movement.z) * (keyboardMoveSpeed * speedScale);
            var previousVelocity = planarVelocity;
            planarVelocity = Vector2.SmoothDamp(planarVelocity, desired, ref planarAcceleration, .22f, Mathf.Infinity, deltaTime);
            targetHorizontal += (previousVelocity + planarVelocity) * (.5f * deltaTime);
            targetHeight = Mathf.Clamp(targetHeight + vertical * keyboardVerticalSpeed * speedScale * deltaTime,
                verticalRange.x, verticalRange.y);
        }

        private void UpdateCameraTransform()
        {
            var target = new Vector3(targetHorizontal.x, targetHeight, targetHorizontal.y);
            var rotation = Quaternion.Euler(orbitPitch, orbitYaw, 0f);
            if (cameraWorld == null) cameraWorld = FindAnyObjectByType<PillarGridGenerator>();
            var seaCeiling = cameraWorld != null ? cameraWorld.transform.TransformPoint(Vector3.up * cameraWorld.WaterHeight).y + 18f : 18f;
            var direction = rotation * Vector3.back;
            // orbitDistance is the player's request. Collision resolution never overwrites it.
            var resolved = orbitDistance;
            if (!CameraPositionClear(target + direction * resolved, seaCeiling))
            {
                var found = false;
                for (var step = 1; step <= 1024; step++)
                {
                    var nearer = orbitDistance - step * 2f;
                    if (nearer >= minimumDistance && CameraPositionClear(target + direction * nearer, seaCeiling))
                    { resolved = nearer; found = true; break; }
                    var farther = orbitDistance + step * 2f;
                    if (CameraPositionClear(target + direction * farther, seaCeiling))
                    { resolved = farther; found = true; break; }
                }
                if (!found)
                {
                    var safeHeight = seaCeiling;
                    foreach (var obstacle in FindObjectsByType<Collider>(FindObjectsSortMode.None))
                    {
                        if (obstacle.isTrigger) continue;
                        var surface = obstacle.GetComponent<GeneratedGridClickSurface>();
                        if (surface != null && !surface.IsPillarSurface) continue;
                        safeHeight = Mathf.Max(safeHeight, obstacle.bounds.max.y);
                    }
                    targetHeight = safeHeight + minimumDistance + 2f;
                    target.y = targetHeight;
                    resolved = minimumDistance;
                }
            }
            ResolvedDistance = resolved;
            transform.SetPositionAndRotation(target + direction * resolved, rotation);
        }

        private bool CameraPositionClear(Vector3 point, float seaCeiling)
        {
            if (cameraWater == null && cameraWorld != null) cameraWater = cameraWorld.GetComponent<WaterGridGenerator>();
            var waterFloor = cameraWater != null ? cameraWater.SampleRenderedSurfaceHeight(new Vector2(point.x,point.z),Time.time)+3f : seaCeiling;
            if (point.y < waterFloor) return false;
            var count = Physics.OverlapSphereNonAlloc(point, .7f, cameraOverlaps, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var surface = cameraOverlaps[i].GetComponent<GeneratedGridClickSurface>();
                if (surface != null && !surface.IsPillarSurface) continue;
                return false;
            }
            // Non-convex terrain meshes do not reliably report an enclosed sphere.
            count = Physics.RaycastNonAlloc(point + Vector3.up * 2000f, Vector3.down, cameraGroundHits, 2000f, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var surface = cameraGroundHits[i].collider.GetComponent<GeneratedGridClickSurface>();
                if (surface != null && surface.IsPillarSurface) return false;
            }
            return true;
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
