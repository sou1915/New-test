using Dugout.Simulation;
using UnityEngine;

namespace Dugout.Presentation
{
    public enum CameraMode
    {
        Broadcast = 0,
        Classic = 1,
        Tactical = 2,
        Wide = 3,
        Close = 4,
        Goalkeeper = 5,
        Custom = 6
    }

    /// <summary>
    /// The match cameras.
    ///
    /// The default is Tactical rather than Broadcast: this is a management game, and the manager
    /// needs to see the shape of both teams at once — a pretty broadcast angle that hides the back
    /// four defeats the purpose of watching at all.
    /// </summary>
    public sealed class MatchCameraRig : MonoBehaviour
    {
        private Camera _camera;
        private Vector3 _lookTarget;
        private Vector3 _velocity;

        public CameraMode Mode = CameraMode.Tactical;

        /// <summary>Custom mode parameters, exposed to the settings screen.</summary>
        public float CustomHeight = 42f;
        public float CustomDistance = 34f;
        public float CustomPitchAngle = 52f;
        public float CustomZoom = 1f;

        private float _pitchLength;
        private float _pitchWidth;

        public static MatchCameraRig Create(Transform parent, float pitchLength, float pitchWidth)
        {
            GameObject go = new GameObject("MatchCamera");
            go.transform.SetParent(parent, false);

            MatchCameraRig rig = go.AddComponent<MatchCameraRig>();
            rig._pitchLength = pitchLength;
            rig._pitchWidth = pitchWidth;

            Camera camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 1f);
            camera.nearClipPlane = 0.5f;

            // A short far plane plus distance fog is how the era hid its draw distance, and it
            // saves real work on a tile-based mobile GPU.
            camera.farClipPlane = 260f;
            camera.fieldOfView = 42f;
            camera.allowHDR = false;
            camera.allowMSAA = false;

            rig._camera = camera;
            rig._lookTarget = new Vector3(pitchWidth * 0.5f, 0f, pitchLength * 0.5f);
            return rig;
        }

        public Camera Camera { get { return _camera; } }

        /// <summary>
        /// Follows the ball with a lag, and biases towards the middle of the pitch so the camera
        /// does not swing wildly on every clearance.
        /// </summary>
        public void Follow(Vector3 ballPosition, float deltaTime)
        {
            Vector3 centre = new Vector3(_pitchWidth * 0.5f, 0f, _pitchLength * 0.5f);
            Vector3 desiredLook = Vector3.Lerp(centre, ballPosition, LookBias());

            _lookTarget = Vector3.SmoothDamp(_lookTarget, desiredLook, ref _velocity, SmoothTime(), 60f, deltaTime);

            Vector3 position;
            Quaternion rotation;
            Compose(_lookTarget, out position, out rotation);

            transform.position = position;
            transform.rotation = rotation;
        }

        private float LookBias()
        {
            switch (Mode)
            {
                case CameraMode.Tactical: return 0.55f;
                case CameraMode.Wide: return 0.35f;
                case CameraMode.Close: return 0.95f;
                case CameraMode.Goalkeeper: return 0.75f;
                case CameraMode.Classic: return 0.8f;
                case CameraMode.Custom: return 0.7f;
                default: return 0.85f;
            }
        }

        private float SmoothTime()
        {
            switch (Mode)
            {
                case CameraMode.Close: return 0.18f;
                case CameraMode.Tactical: return 0.55f;
                case CameraMode.Wide: return 0.7f;
                default: return 0.35f;
            }
        }

        private void Compose(Vector3 look, out Vector3 position, out Quaternion rotation)
        {
            float height;
            float distance;
            float angle;

            switch (Mode)
            {
                case CameraMode.Broadcast:
                    height = 26f; distance = 30f; angle = 38f;
                    break;

                case CameraMode.Classic:
                    // The high, near-side angle the era's games shipped with.
                    height = 30f; distance = 24f; angle = 50f;
                    break;

                case CameraMode.Tactical:
                    // High and central: the whole shape of both teams stays on screen.
                    height = 52f; distance = 30f; angle = 62f;
                    break;

                case CameraMode.Wide:
                    height = 46f; distance = 52f; angle = 44f;
                    break;

                case CameraMode.Close:
                    height = 14f; distance = 18f; angle = 30f;
                    break;

                case CameraMode.Goalkeeper:
                    height = 12f; distance = 34f; angle = 20f;
                    break;

                default:
                    height = CustomHeight / Mathf.Max(0.4f, CustomZoom);
                    distance = CustomDistance / Mathf.Max(0.4f, CustomZoom);
                    angle = CustomPitchAngle;
                    break;
            }

            // Sit on the near touchline side, looking across the pitch.
            Vector3 offset = new Vector3(0f, height, -distance);
            position = look + offset;

            // Keep the camera inside sensible bounds so it never ends up behind the stands.
            position.x = Mathf.Clamp(position.x, -20f, _pitchWidth + 20f);
            position.z = Mathf.Clamp(position.z, -70f, _pitchLength + 70f);

            rotation = Quaternion.Euler(angle, 0f, 0f);
        }

        public void SnapTo(Vector3 ballPosition)
        {
            _lookTarget = ballPosition;
            _velocity = Vector3.zero;
            Vector3 position;
            Quaternion rotation;
            Compose(_lookTarget, out position, out rotation);
            transform.position = position;
            transform.rotation = rotation;
        }

        public void Cycle()
        {
            int next = ((int)Mode + 1) % 7;
            Mode = (CameraMode)next;
        }

        public static string NameOf(CameraMode mode)
        {
            switch (mode)
            {
                case CameraMode.Broadcast: return "Broadcast";
                case CameraMode.Classic: return "Classic";
                case CameraMode.Tactical: return "Tactical";
                case CameraMode.Wide: return "Wide";
                case CameraMode.Close: return "Close";
                case CameraMode.Goalkeeper: return "Goalkeeper";
                default: return "Custom";
            }
        }
    }
}
