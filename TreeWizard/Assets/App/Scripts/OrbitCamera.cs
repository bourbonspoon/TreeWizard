using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace TreeWizard.App
{
    /// <summary>
    /// Viewport camera: left or right drag orbits, middle drag pans, scroll zooms, F frames the tree.
    /// Drags that start over the UI are left to the UI.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class OrbitCamera : MonoBehaviour
    {
        public UIDocument ui;
        public Vector3 target = new Vector3(0f, 3f, 0f);
        public float distance = 14f;
        public float yaw = 30f;
        public float pitch = 10f;

        [SerializeField] float orbitSpeed = 0.25f;
        [SerializeField] float zoomSpeed = 0.0015f;
        [SerializeField] Vector2 pitchLimits = new Vector2(-10f, 85f);
        [SerializeField] Vector2 distanceLimits = new Vector2(1f, 200f);

        enum Drag { None, Orbit, Pan }
        Drag _drag;
        Camera _camera;
        VisualElement _sidebar;
        Bounds _framed;
        bool _fit, _atRoots;
        public float GroundRise { get; set; }
        public bool Turning { get; set; }

        // The UI uses panel coordinates, which can differ from screen pixels
        // on a scaled display. Reserve the actual visible sidebar fraction.
        void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = new Color(0.72f, 0.77f, 0.76f);
        }

        void FitViewport()
        {
            if (_sidebar == null || _sidebar.panel == null)
                _sidebar = ui != null ? ui.rootVisualElement?.Q("sidebar") : null;
            if (_sidebar?.panel == null) return;
            float width = _sidebar.panel.visualTree.worldBound.width;
            float edge = _sidebar.worldBound.xMax;
            if (!(width > 0 && edge > 0)) return;
            float left = Mathf.Min(edge / width, 0.9f);
            if (Mathf.Abs(left - _camera.rect.x) > 0.0001f)
                _camera.rect = new Rect(left, 0f, 1f - left, 1f);
        }

        public void Frame(Bounds bounds, bool roots = false)
        {
            target = bounds.center;
            _framed = bounds;
            _atRoots = roots;
            _fit = true;
        }

        // Fit in both axes after layout. A portrait window can be limited by
        // crown width even if its vertical field of view would fit the tree.
        float FitDistance()
        {
            float tan = Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float aspect = Mathf.Max(0.1f, _camera.aspect);
            var e = _framed.extents;
            // A downhill root can sit well below the flat design's bounds.
            if (_atRoots) e.y += e.x * Mathf.Abs(GroundRise);
            float angle = ViewPitch() * Mathf.Deg2Rad;
            float vertical = Mathf.Abs(Mathf.Cos(angle));
            float depth = Mathf.Abs(Mathf.Sin(angle));
            float radius = Mathf.Max(e.x, e.z);
            float byHeight = e.y * (vertical / tan + depth) + radius * (depth / tan + vertical);
            float byWidth = radius * Mathf.Sqrt(1f + 1f / (tan * tan * aspect * aspect)) + e.y * depth;
            return Mathf.Clamp(Mathf.Max(byHeight, byWidth) * 1.1f, distanceLimits.x, distanceLimits.y);
        }

        void LateUpdate()
        {
            FitViewport();
            if (_fit) distance = FitDistance();
            if (Turning && _drag == Drag.None)
                yaw = Mathf.Repeat(yaw + 12f * Time.unscaledDeltaTime, 360f);
            var mouse = Mouse.current;
            if (mouse != null)
                HandleMouse(mouse);
            Apply();
        }

        void HandleMouse(Mouse mouse)
        {
            var position = mouse.position.ReadValue();
            if (_drag == Drag.None && !IsOverUi(position))
            {
                if (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)
                    _drag = Drag.Orbit;
                else if (mouse.middleButton.wasPressedThisFrame)
                    _drag = Drag.Pan;

                var scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f)
                {
                    _fit = false;
                    distance = Mathf.Clamp(distance * Mathf.Exp(-scroll * zoomSpeed), distanceLimits.x, distanceLimits.y);
                }
                if (_drag != Drag.None) _fit = false;
            }

            var delta = mouse.delta.ReadValue();
            switch (_drag)
            {
                case Drag.Orbit:
                    yaw += delta.x * orbitSpeed;
                    pitch = Mathf.Clamp(pitch - delta.y * orbitSpeed, pitchLimits.x, pitchLimits.y);
                    if (!mouse.leftButton.isPressed && !mouse.rightButton.isPressed)
                        _drag = Drag.None;
                    break;
                case Drag.Pan:
                    var scale = distance * 0.0015f;
                    target -= (transform.right * delta.x + transform.up * delta.y) * scale;
                    if (!mouse.middleButton.isPressed)
                        _drag = Drag.None;
                    break;
            }
        }

        float ViewPitch()
        {
            // Keep the pivot in view when circling to the uphill side.
            float horizon = Mathf.Atan(-GroundRise * Mathf.Sin(yaw * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
            return GroundRise == 0f ? pitch : Mathf.Max(pitch, horizon + 2f);
        }

        void Apply()
        {
            var rotation = Quaternion.Euler(ViewPitch(), yaw, 0f);
            var position = target + rotation * Vector3.back * distance;
            position.y = Mathf.Max(position.y, position.x * GroundRise + _camera.nearClipPlane + 0.02f);
            transform.SetPositionAndRotation(position, rotation);
        }

        bool IsOverUi(Vector2 screenPosition)
        {
            var panel = ui != null ? ui.rootVisualElement?.panel : null;
            if (panel == null)
                return false;
            var panelPosition = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPosition.x, Screen.height - screenPosition.y));
            return panel.Pick(panelPosition) != null;
        }
    }
}
