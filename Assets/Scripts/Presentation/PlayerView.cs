using Dugout.Simulation;
using UnityEngine;

namespace Dugout.Presentation
{
    /// <summary>
    /// The visual body of one footballer.
    ///
    /// Animation is procedural: limbs are rotated from a phase counter driven by the player's
    /// actual speed. There are no animation clips, no Animator and no skinning, which removes an
    /// entire category of per-frame cost and keeps the movement stiff in exactly the way the era's
    /// games were.
    /// </summary>
    public sealed class PlayerView : MonoBehaviour
    {
        private Transform _root;
        private Transform _torso;
        private Transform _head;
        private Transform _leftArm;
        private Transform _rightArm;
        private Transform _leftLeg;
        private Transform _rightLeg;
        private Transform _shadow;

        private float _runPhase;
        private float _currentSpeed;
        private float _actionTimer;
        private PlayerAction _action;

        /// <summary>Simulation-side player this view is currently showing.</summary>
        public MatchPlayer Source;

        private Vector3 _smoothedPosition;
        private float _smoothedFacing;

        public static PlayerView Create(Transform parent, KitMeshes kit, Material bodyMaterial,
            Material shadowMaterial, Mesh shadowMesh)
        {
            GameObject root = new GameObject("Footballer");
            root.transform.SetParent(parent, false);

            PlayerView view = root.AddComponent<PlayerView>();
            view._root = root.transform;

            view._torso = MakePart(root.transform, "Torso", kit.Torso, bodyMaterial, Vector3.zero);
            view._head = MakePart(view._torso, "Head", kit.Head, bodyMaterial, new Vector3(0f, 0.52f, 0f));
            view._leftArm = MakePart(view._torso, "ArmL", kit.Arm, bodyMaterial, new Vector3(-0.24f, 0.44f, 0f));
            view._rightArm = MakePart(view._torso, "ArmR", kit.Arm, bodyMaterial, new Vector3(0.24f, 0.44f, 0f));
            view._leftLeg = MakePart(root.transform, "LegL", kit.Leg, bodyMaterial, new Vector3(-0.09f, 0.86f, 0f));
            view._rightLeg = MakePart(root.transform, "LegR", kit.Leg, bodyMaterial, new Vector3(0.09f, 0.86f, 0f));

            GameObject shadow = new GameObject("Shadow");
            shadow.transform.SetParent(root.transform, false);
            shadow.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            MeshFilter shadowFilter = shadow.AddComponent<MeshFilter>();
            shadowFilter.sharedMesh = shadowMesh;
            MeshRenderer shadowRenderer = shadow.AddComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = shadowMaterial;
            shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shadowRenderer.receiveShadows = false;
            view._shadow = shadow.transform;

            // The torso sits at hip height; legs hang from it.
            view._torso.localPosition = new Vector3(0f, 0.86f, 0f);

            return view;
        }

        private static Transform MakePart(Transform parent, string name, Mesh mesh,
            Material material, Vector3 localPosition)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;

            MeshFilter filter = part.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            return part.transform;
        }

        public void Bind(MatchPlayer player, Vector3 worldPosition)
        {
            Source = player;
            _smoothedPosition = worldPosition;
            _root.position = worldPosition;
            _runPhase = Random.value * Mathf.PI * 2f;
            gameObject.SetActive(true);
        }

        public void Release()
        {
            Source = null;
            gameObject.SetActive(false);
        }

        public void SetKitMaterial(Material material)
        {
            SetMaterial(_torso, material);
            SetMaterial(_head, material);
            SetMaterial(_leftArm, material);
            SetMaterial(_rightArm, material);
            SetMaterial(_leftLeg, material);
            SetMaterial(_rightLeg, material);
        }

        private static void SetMaterial(Transform part, Material material)
        {
            if (part == null) return;
            MeshRenderer renderer = part.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

        /// <summary>
        /// Called once per rendered frame with the simulation state. The simulation ticks at 10Hz
        /// and the display runs at 60, so positions are interpolated here rather than in the engine.
        /// </summary>
        public void Sync(Vector3 targetPosition, float targetFacing, float speed,
            PlayerAction action, float deltaTime)
        {
            _currentSpeed = speed;

            // Interpolate towards the simulation position. The rate is high enough that the view
            // never visibly lags, and low enough to smooth the 10Hz steps.
            _smoothedPosition = Vector3.Lerp(_smoothedPosition, targetPosition, 1f - Mathf.Exp(-18f * deltaTime));
            _root.position = _smoothedPosition;

            _smoothedFacing = Mathf.LerpAngle(_smoothedFacing, targetFacing, 1f - Mathf.Exp(-12f * deltaTime));
            _root.rotation = Quaternion.Euler(0f, _smoothedFacing, 0f);

            if (action != _action)
            {
                _action = action;
                _actionTimer = ActionDuration(action);
            }
            else if (_actionTimer > 0f)
            {
                _actionTimer -= deltaTime;
            }

            Animate(deltaTime);
        }

        private static float ActionDuration(PlayerAction action)
        {
            switch (action)
            {
                case PlayerAction.Shoot:
                case PlayerAction.Volley: return 0.45f;
                case PlayerAction.Pass:
                case PlayerAction.LongPass:
                case PlayerAction.Cross:
                case PlayerAction.Clear: return 0.35f;
                case PlayerAction.Tackle:
                case PlayerAction.SlideTackle: return 0.6f;
                case PlayerAction.Header: return 0.5f;
                case PlayerAction.Dive: return 0.8f;
                case PlayerAction.Celebrate: return 3f;
                default: return 0f;
            }
        }

        private void Animate(float deltaTime)
        {
            // Stride frequency scales with speed, so a walking player and a sprinting one read
            // differently without needing two clips.
            float stride = Mathf.Clamp(_currentSpeed * 1.15f, 0f, 12f);
            _runPhase += stride * deltaTime * 2.4f;

            float swing = Mathf.Sin(_runPhase) * Mathf.Clamp01(_currentSpeed / 6f) * 55f;
            float armSwing = -swing * 0.6f;

            _leftLeg.localRotation = Quaternion.Euler(swing, 0f, 0f);
            _rightLeg.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            _leftArm.localRotation = Quaternion.Euler(armSwing, 0f, 12f);
            _rightArm.localRotation = Quaternion.Euler(-armSwing, 0f, -12f);

            // A slight bob sells the stride better than any amount of limb detail.
            float bob = Mathf.Abs(Mathf.Cos(_runPhase)) * Mathf.Clamp01(_currentSpeed / 7f) * 0.06f;
            _torso.localPosition = new Vector3(0f, 0.86f + bob, 0f);
            _torso.localRotation = Quaternion.Euler(Mathf.Clamp(_currentSpeed * 1.6f, 0f, 14f), 0f, 0f);

            if (_actionTimer > 0f) ApplyActionPose();

            // The shadow stays flat on the turf regardless of what the body is doing.
            _shadow.rotation = Quaternion.Euler(0f, 0f, 0f);
            _shadow.position = new Vector3(_smoothedPosition.x, 0.02f, _smoothedPosition.z);
        }

        private void ApplyActionPose()
        {
            float t = Mathf.Clamp01(1f - _actionTimer / Mathf.Max(0.01f, ActionDuration(_action)));

            switch (_action)
            {
                case PlayerAction.Shoot:
                case PlayerAction.Volley:
                case PlayerAction.Clear:
                    // Plant, swing through.
                    _rightLeg.localRotation = Quaternion.Euler(Mathf.Lerp(60f, -70f, t), 0f, 0f);
                    _leftLeg.localRotation = Quaternion.Euler(-10f, 0f, 0f);
                    _torso.localRotation = Quaternion.Euler(Mathf.Lerp(-12f, 16f, t), 0f, 0f);
                    break;

                case PlayerAction.Pass:
                case PlayerAction.LongPass:
                case PlayerAction.Cross:
                    _rightLeg.localRotation = Quaternion.Euler(Mathf.Lerp(35f, -40f, t), 0f, 0f);
                    break;

                case PlayerAction.Tackle:
                    _leftLeg.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -60f, t), 0f, 0f);
                    _torso.localRotation = Quaternion.Euler(22f, 0f, 0f);
                    break;

                case PlayerAction.SlideTackle:
                    _root.rotation = Quaternion.Euler(-65f, _smoothedFacing, 0f);
                    break;

                case PlayerAction.Header:
                    _torso.localRotation = Quaternion.Euler(-28f, 0f, 0f);
                    _head.localRotation = Quaternion.Euler(-20f, 0f, 0f);
                    break;

                case PlayerAction.Dive:
                    _root.rotation = Quaternion.Euler(0f, _smoothedFacing, Mathf.Lerp(0f, 78f, t));
                    _leftArm.localRotation = Quaternion.Euler(-160f, 0f, 0f);
                    _rightArm.localRotation = Quaternion.Euler(-160f, 0f, 0f);
                    break;

                case PlayerAction.Celebrate:
                    _leftArm.localRotation = Quaternion.Euler(-170f, 0f, 20f);
                    _rightArm.localRotation = Quaternion.Euler(-170f, 0f, -20f);
                    break;

                case PlayerAction.Catch:
                    _leftArm.localRotation = Quaternion.Euler(-95f, 0f, 15f);
                    _rightArm.localRotation = Quaternion.Euler(-95f, 0f, -15f);
                    break;
            }
        }
    }

    /// <summary>The four meshes that make up one team's kit, built once per match.</summary>
    public struct KitMeshes
    {
        public Mesh Torso;
        public Mesh Head;
        public Mesh Arm;
        public Mesh Leg;
    }
}
