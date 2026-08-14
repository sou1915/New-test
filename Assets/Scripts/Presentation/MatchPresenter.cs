using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;

namespace Dugout.Presentation
{
    /// <summary>
    /// Turns the simulation into something to look at.
    ///
    /// The contract with <see cref="MatchEngine"/> runs one way only: this class reads player
    /// positions and drains the event queue, and never writes to the simulation. That is what
    /// allows the match to be rendered at any frame rate, paused, or skipped entirely without the
    /// football changing in the slightest.
    /// </summary>
    public sealed class MatchPresenter : MonoBehaviour
    {
        private MatchEngine _engine;
        private WorldDatabase _db;

        private Transform _root;
        private MatchCameraRig _camera;
        private AudioDirector _audio;

        private readonly List<PlayerView> _homeViews = new List<PlayerView>(18);
        private readonly List<PlayerView> _awayViews = new List<PlayerView>(18);

        private Transform _ball;
        private Transform _ballShadow;

        private Material _bodyMaterial;
        private Material _shadowMaterial;
        private Material _worldMaterial;
        private Mesh _shadowMesh;

        private KitMeshes _homeKit;
        private KitMeshes _awayKit;

        private int _qualityLevel = 1;

        /// <summary>Match seconds elapsed per real second. 0 pauses the simulation entirely.</summary>
        public float SpeedMultiplier = 1f;

        public bool Paused;

        /// <summary>Raised for each event drained this frame, so UI can react without polling.</summary>
        public readonly Signal<MatchEvent> OnEvent = new Signal<MatchEvent>();

        public MatchCameraRig CameraRig { get { return _camera; } }

        public static MatchPresenter Create(Transform parent, MatchEngine engine, int qualityLevel)
        {
            GameObject go = new GameObject("MatchPresenter");
            go.transform.SetParent(parent, false);

            MatchPresenter presenter = go.AddComponent<MatchPresenter>();
            presenter._engine = engine;
            presenter._db = engine.Database;
            presenter._root = go.transform;
            presenter._qualityLevel = qualityLevel;
            presenter.Build();
            return presenter;
        }

        private void Build()
        {
            Shader retro = Shader.Find("Dugout/RetroVertexLit");
            Shader blob = Shader.Find("Dugout/RetroShadowBlob");

            // Falling back keeps the match visible even if a shader failed to compile on a device,
            // which is preferable to an invisible pitch.
            if (retro == null) retro = Shader.Find("Unlit/Color");
            if (blob == null) blob = Shader.Find("Unlit/Color");

            _worldMaterial = new Material(retro);
            _worldMaterial.SetFloat("_SnapResolution", _qualityLevel == 0 ? 96f : _qualityLevel == 1 ? 160f : 240f);
            _worldMaterial.enableInstancing = true;

            _bodyMaterial = new Material(_worldMaterial);
            _shadowMaterial = new Material(blob);

            _shadowMesh = RetroMeshFactory.BuildShadowQuad(0.55f);

            BuildPitch();
            BuildBall();

            _camera = MatchCameraRig.Create(_root, Pitch.Length, Pitch.Width);
            _audio = AudioDirector.Create(_root);

            BuildKits();
            BuildViews();

            _camera.SnapTo(ToWorld(_engine.BallPos, 0f));
        }

        private void BuildPitch()
        {
            AddStatic("Turf", RetroMeshFactory.BuildPitch(Pitch.Length, Pitch.Width,
                _qualityLevel == 0 ? 8 : 14), _worldMaterial);

            AddStatic("Markings", RetroMeshFactory.BuildPitchMarkings(Pitch.Length, Pitch.Width),
                _worldMaterial);

            AddStatic("Stadium", RetroMeshFactory.BuildStadium(Pitch.Length, Pitch.Width, _qualityLevel),
                _worldMaterial);

            // The crowd is one mesh and therefore one draw call, however many people are in it.
            AddStatic("Crowd", RetroMeshFactory.BuildCrowd(Pitch.Length, Pitch.Width, _qualityLevel,
                _engine.Home.ClubId * 31 + _engine.Away.ClubId), _worldMaterial);

            Mesh goalMesh = RetroMeshFactory.BuildGoal(_qualityLevel >= 1);

            GameObject nearGoal = AddStatic("GoalNear", goalMesh, _worldMaterial);
            nearGoal.transform.position = new Vector3(Pitch.HalfWidth, 0f, 0f);
            nearGoal.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            GameObject farGoal = AddStatic("GoalFar", goalMesh, _worldMaterial);
            farGoal.transform.position = new Vector3(Pitch.HalfWidth, 0f, Pitch.Length);
        }

        private GameObject AddStatic(string name, Mesh mesh, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(_root, false);

            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            // Everything in this list is immovable, so let Unity batch it.
            go.isStatic = true;
            return go;
        }

        private void BuildBall()
        {
            GameObject ball = new GameObject("Ball");
            ball.transform.SetParent(_root, false);

            MeshFilter filter = ball.AddComponent<MeshFilter>();
            filter.sharedMesh = RetroMeshFactory.BuildBall(0.11f, _qualityLevel == 0 ? 6 : 10);

            MeshRenderer renderer = ball.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _worldMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _ball = ball.transform;

            GameObject shadow = new GameObject("BallShadow");
            shadow.transform.SetParent(_root, false);
            shadow.AddComponent<MeshFilter>().sharedMesh = RetroMeshFactory.BuildShadowQuad(0.22f);
            MeshRenderer shadowRenderer = shadow.AddComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = _shadowMaterial;
            shadowRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ballShadow = shadow.transform;
        }

        private void BuildKits()
        {
            _homeKit = BuildKit(_engine.Home.ClubId, false);
            _awayKit = BuildKit(_engine.Away.ClubId, true);
        }

        private KitMeshes BuildKit(int club, bool useSecondary)
        {
            int packed = useSecondary
                ? _db.Clubs.SecondaryColour[club]
                : _db.Clubs.PrimaryColour[club];

            Color32 shirt = Unpack(packed);
            Color32 shorts = Unpack(_db.Clubs.ShortsColour[club]);
            Color32 skin = new Color32(214, 172, 132, 255);
            Color32 hair = new Color32(46, 34, 26, 255);
            Color32 sock = shirt;
            Color32 boot = new Color32(24, 24, 26, 255);

            KitMeshes kit = new KitMeshes();
            kit.Torso = RetroMeshFactory.BuildTorso(shirt, skin);
            kit.Head = RetroMeshFactory.BuildHead(skin, hair);
            kit.Arm = RetroMeshFactory.BuildArm(shirt, skin);
            kit.Leg = RetroMeshFactory.BuildLeg(shorts, sock, boot);
            return kit;
        }

        private static Color32 Unpack(int rgb)
        {
            return new Color32(
                (byte)((rgb >> 16) & 0xFF),
                (byte)((rgb >> 8) & 0xFF),
                (byte)(rgb & 0xFF),
                255);
        }

        private void BuildViews()
        {
            // Pooled: substitutions swap which simulation player a view is bound to rather than
            // creating and destroying GameObjects mid-match.
            for (int i = 0; i < Formation.SlotCount; i++)
            {
                _homeViews.Add(PlayerView.Create(_root, _homeKit, _bodyMaterial, _shadowMaterial, _shadowMesh));
                _awayViews.Add(PlayerView.Create(_root, _awayKit, _bodyMaterial, _shadowMaterial, _shadowMesh));
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (!Paused && SpeedMultiplier > 0f)
            {
                _engine.Advance(dt * SpeedMultiplier);
            }

            SyncTeam(_engine.Home, _homeViews, dt);
            SyncTeam(_engine.Away, _awayViews, dt);
            SyncBall(dt);

            _camera.Follow(ToWorld(_engine.BallPos, 0f), dt);

            DrainEvents();
            _audio.Tick(_engine, dt);
        }

        private void SyncTeam(MatchTeam team, List<PlayerView> views, float dt)
        {
            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                PlayerView view = views[slot];
                MatchPlayer player = team.OnPitch[slot];

                if (player == null || !player.OnPitch)
                {
                    if (view.Source != null) view.Release();
                    continue;
                }

                if (view.Source != player)
                {
                    view.Bind(player, ToWorld(player.Pos, 0f));
                }

                // The simulation works in maths convention (Y forward, angle from +X); Unity wants
                // degrees about the world up axis.
                float facingDegrees = 90f - player.Facing * MathX.Rad2Deg;

                view.Sync(ToWorld(player.Pos, 0f), facingDegrees, player.Velocity.Length,
                    player.Action, dt);
            }
        }

        private void SyncBall(float dt)
        {
            Vector3 target = ToWorld(_engine.BallPos, _engine.BallHeight);
            _ball.position = Vector3.Lerp(_ball.position, target, 1f - Mathf.Exp(-24f * dt));

            // Rolling spin, proportional to speed and perpendicular to travel.
            float speed = _engine.BallVelocity.Length;
            if (speed > 0.1f)
            {
                Vector3 axis = new Vector3(_engine.BallVelocity.Y, 0f, -_engine.BallVelocity.X).normalized;
                _ball.Rotate(axis, speed * 90f * dt, Space.World);
            }

            _ballShadow.position = new Vector3(_ball.position.x, 0.015f, _ball.position.z);

            // The shadow shrinks as the ball rises, which is the only height cue a flat blob gives.
            float scale = Mathf.Clamp(1f - _engine.BallHeight * 0.08f, 0.35f, 1f);
            _ballShadow.localScale = new Vector3(scale, 1f, scale);
        }

        /// <summary>
        /// Simulation space is X across, Y along the pitch. Unity's is X across, Z along, Y up.
        /// This is the only place the two conventions meet.
        /// </summary>
        public static Vector3 ToWorld(Vec2 simulation, float height)
        {
            return new Vector3(simulation.X, height, simulation.Y);
        }

        private void DrainEvents()
        {
            MatchEvent e;
            int guard = 0;

            while (_engine.Events.TryPop(out e) && guard++ < 64)
            {
                OnEvent.Raise(e);
                _audio.HandleEvent(e);

                if (e.Kind == MatchEventKind.Goal) CelebrateGoal(e);
            }
        }

        private void CelebrateGoal(MatchEvent e)
        {
            List<PlayerView> views = e.Side == 0 ? _homeViews : _awayViews;
            for (int i = 0; i < views.Count; i++)
            {
                if (views[i].Source == null) continue;
                views[i].Source.Action = PlayerAction.Celebrate;
            }
        }

        /// <summary>Rebuilds materials and static geometry after a graphics-quality change.</summary>
        public void ApplyQuality(int qualityLevel)
        {
            if (_qualityLevel == qualityLevel) return;
            _qualityLevel = qualityLevel;

            _worldMaterial.SetFloat("_SnapResolution",
                qualityLevel == 0 ? 96f : qualityLevel == 1 ? 160f : 240f);
        }

        private void OnDestroy()
        {
            // Meshes and materials are created at runtime, so they are not owned by any scene and
            // will leak unless explicitly destroyed.
            DestroyIfPresent(_bodyMaterial);
            DestroyIfPresent(_shadowMaterial);
            DestroyIfPresent(_worldMaterial);
            DestroyIfPresent(_shadowMesh);
            DestroyKit(_homeKit);
            DestroyKit(_awayKit);
        }

        private static void DestroyKit(KitMeshes kit)
        {
            DestroyIfPresent(kit.Torso);
            DestroyIfPresent(kit.Head);
            DestroyIfPresent(kit.Arm);
            DestroyIfPresent(kit.Leg);
        }

        private static void DestroyIfPresent(Object asset)
        {
            if (asset != null) Destroy(asset);
        }
    }
}
