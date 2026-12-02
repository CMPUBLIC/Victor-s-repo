using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// Gantry camera that orbits the machine in the bay.
    /// RMB-drag or WASD orbits, Q/E raises/lowers the focus point, mouse wheel zooms.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class OrbitCamera : MonoBehaviour
    {
        public bool inputEnabled;
        public bool autoSpin;
        public float autoSpinSpeed = 6f;
        public Vector3 roomMin = new Vector3(-42f, 0.6f, -36f);
        public Vector3 roomMax = new Vector3(42f, 27f, 34f);

        [Header("Sensitivity")]
        public float mouseOrbit = 4f;
        public float keyOrbit = 70f;
        public float zoomStep = 0.12f;
        public float heightSpeed = 0.5f;

        float _yaw = 35f, _pitch = 12f, _dist = 18f;
        float _tYaw = 35f, _tPitch = 12f, _tDist = 18f;
        Vector3 _focus, _tFocus;
        float _minDist = 3f, _maxDist = 40f, _minY, _maxY = 10f;

        public void Frame(Bounds b, bool snap)
        {
            float r = b.extents.magnitude;
            _minDist = Mathf.Max(0.8f, r * 0.45f);
            _maxDist = r * 3.0f;
            _minY = b.min.y + b.size.y * 0.05f;
            _maxY = b.max.y;
            _tFocus = new Vector3(b.center.x, Mathf.Lerp(b.min.y, b.max.y, 0.45f), b.center.z);
            _tDist = r * 1.9f;
            _tPitch = 14f;
            if (snap)
            {
                _focus = _tFocus;
                _dist = _tDist;
                _pitch = _tPitch;
                _yaw = _tYaw;
                Apply();
            }
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (inputEnabled)
            {
                if (Input.GetMouseButton(1))
                {
                    _tYaw += Input.GetAxis("Mouse X") * mouseOrbit;
                    _tPitch -= Input.GetAxis("Mouse Y") * mouseOrbit;
                }
                _tYaw -= (Input.GetKey(KeyCode.A) ? 1 : 0) * keyOrbit * dt;
                _tYaw += (Input.GetKey(KeyCode.D) ? 1 : 0) * keyOrbit * dt;
                _tPitch += (Input.GetKey(KeyCode.W) ? 1 : 0) * keyOrbit * 0.6f * dt;
                _tPitch -= (Input.GetKey(KeyCode.S) ? 1 : 0) * keyOrbit * 0.6f * dt;
                float h = (Input.GetKey(KeyCode.E) ? 1 : 0) - (Input.GetKey(KeyCode.Q) ? 1 : 0);
                _tFocus.y = Mathf.Clamp(_tFocus.y + h * heightSpeed * (_maxY - _minY + 1f) * dt, _minY, _maxY);
                float wheel = Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f) _tDist *= 1f - wheel * zoomStep;
            }
            if (autoSpin) _tYaw += autoSpinSpeed * dt;

            _tPitch = Mathf.Clamp(_tPitch, -10f, 75f);
            _tDist = Mathf.Clamp(_tDist, _minDist, _maxDist);

            float k = 1f - Mathf.Exp(-10f * dt);
            _yaw = Mathf.Lerp(_yaw, _tYaw, k);
            _pitch = Mathf.Lerp(_pitch, _tPitch, k);
            _dist = Mathf.Lerp(_dist, _tDist, k);
            _focus = Vector3.Lerp(_focus, _tFocus, k);
            Apply();
        }

        void Apply()
        {
            Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 pos = _focus - rot * Vector3.forward * _dist;
            Vector3 clamped = new Vector3(
                Mathf.Clamp(pos.x, roomMin.x, roomMax.x),
                Mathf.Clamp(pos.y, roomMin.y, roomMax.y),
                Mathf.Clamp(pos.z, roomMin.z, roomMax.z));
            transform.position = clamped;
            transform.rotation = Quaternion.LookRotation(_focus - clamped, Vector3.up);
        }
    }
}
