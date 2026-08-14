using System.Collections;
using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Presentation;
using Dugout.Simulation;
using Dugout.UI;
using UnityEngine;

namespace Dugout.App
{
    /// <summary>
    /// Entry point. Owns the career, wires the interface to the simulation, and runs matches.
    ///
    /// This is the only MonoBehaviour placed in the scene; everything else is created from code at
    /// runtime. That keeps the scene file a single object, which in turn means the project has
    /// almost no binary assets to merge, break, or re-import.
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        [SerializeField] private int targetFrameRate = 60;
        [SerializeField] private int worldSeed = 20260813;

        private GameContext _context;
        private GameUI _ui;
        private SaveManager _saves;

        private MatchEngine _engine;
        private MatchPresenter _presenter;
        private MatchScreen _matchScreen;
        private MatchControl _matchControl;
        private int _liveFixture = -1;

        private GameObject _loadingRoot;

        private void Awake()
        {
            ConfigureDevice();
            _saves = new SaveManager();
        }

        private void Start()
        {
            StartCoroutine(BeginCareer());
        }

        /// <summary>
        /// Android-specific runtime setup. Frame rate is capped rather than left uncapped: an
        /// unlocked frame rate on a phone means a hot device and a flat battery for no visible
        /// benefit, and this game has nothing that needs more than 60.
        /// </summary>
        private void ConfigureDevice()
        {
            Application.targetFrameRate = targetFrameRate;
            QualitySettings.vSyncCount = 0;

            // The manager may sit reading a squad list for minutes at a time.
            Screen.sleepTimeout = SleepTimeout.SystemSetting;

            // Landscape only, both ways round, so the device can be held either way.
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.orientation = ScreenOrientation.AutoRotation;

            // Pick a sensible default quality from the device's memory, which correlates with GPU
            // capability far better than any single reported figure.
            int memory = SystemInfo.systemMemorySize;
            int level = memory >= 6000 ? 2 : memory >= 3000 ? 1 : 0;
            QualitySettings.SetQualityLevel(level, true);
        }

        private IEnumerator BeginCareer()
        {
            ShowLoading("Building the football world");
            yield return null;

            byte[] existing = _saves.LoadBytes(SaveManager.AutoSaveSlot);
            if (existing != null)
            {
                CareerState career;
                RelationshipSystem relationships;
                WorldDatabase loaded = WorldSerializer.Load(existing, out career, out relationships);
                if (loaded != null && career != null)
                {
                    BuildContext(loaded, career);
                    if (relationships != null) _context.Simulation.AdoptRelationships(relationships);
                    FinishLoading();
                    yield break;
                }
            }

            // Generation is not instantaneous on a low-end phone, so it yields between stages and
            // the loading label reports what it is actually doing.
            WorldDatabase world = null;
            string stage = "Starting";

            yield return null;
            world = WorldGenerator.Generate((ulong)worldSeed, (label, fraction) =>
            {
                stage = label;
            });
            UpdateLoading(stage);
            yield return null;

            CareerState fresh = CreateCareer(world);
            BuildContext(world, fresh);

            UpdateLoading("Drawing up the fixtures");
            yield return null;

            SeasonScheduler.BuildSeason(world, _context.Rng);
            _context.Simulation.RecomputeTiers();

            FinishLoading();
        }

        /// <summary>
        /// Starts the manager at a mid-table club in a strong league — a real job with real
        /// expectations, rather than the best team in the world.
        /// </summary>
        private CareerState CreateCareer(WorldDatabase world)
        {
            CareerState career = new CareerState();

            int chosenClub = -1;
            for (int c = 0; c < world.Competitions.Count && chosenClub < 0; c++)
            {
                if (!world.Competitions.IsLeague(c)) continue;
                if (world.Competitions.Tier[c] != 1) continue;
                if (world.Competitions.Reputation[c] < 150) continue;

                List<int> clubs = world.Competitions.Clubs[c];
                if (clubs.Count < 6) continue;

                List<int> ordered = new List<int>(clubs);
                ordered.Sort((a, b) => world.Clubs.Reputation[b].CompareTo(world.Clubs.Reputation[a]));
                chosenClub = ordered[ordered.Count / 2];
            }

            if (chosenClub < 0) chosenClub = 0;

            // The human manager is an ordinary row in the staff table, which is what lets him be
            // sacked, hired, and recorded in the world's history like anyone else.
            int existingManager = world.Clubs.ManagerId[chosenClub];
            if (existingManager >= 0) world.Staff.Club[existingManager] = -1;

            int manager = world.Staff.Add();
            world.Staff.FirstName[manager] = world.Names.Intern("Player");
            world.Staff.LastName[manager] = world.Names.Intern("Manager");
            world.Staff.Nation[manager] = world.Clubs.Nation[chosenClub];
            world.Staff.Role[manager] = (byte)StaffRole.Manager;
            world.Staff.Club[manager] = chosenClub;
            world.Staff.IsHuman[manager] = 1;
            world.Staff.Reputation[manager] = 80;
            world.Staff.BirthDate[manager] = GameDate.FromYmd(world.Today.Year - 40, 4, 12).Day;
            world.Staff.CareerStartDate[manager] = world.Today.Day;
            for (int a = 0; a < StaffAttr.Count; a++) world.Staff.SetAttr(manager, a, 10);

            world.Clubs.ManagerId[chosenClub] = manager;

            career.ManagerStaffId = manager;
            career.ClubId = chosenClub;
            career.CurrentSpellIndex = world.History.OpenManagerSpell(manager, chosenClub, world.Today.Day);
            career.Tactics = new TeamTactics();
            career.Tactics.ApplyPreset(world.Clubs.TacticalIdentity[chosenClub]);

            AutoPickSquad(world, career, chosenClub);
            return career;
        }

        private static void AutoPickSquad(WorldDatabase world, CareerState career, int club)
        {
            List<int> squad = world.Clubs.Squad[club];
            HashSet<int> used = new HashSet<int>();
            FormationSlot[] slots = career.Tactics.Slots();

            for (int slot = 0; slot < Formation.SlotCount && slot < slots.Length; slot++)
            {
                Position position = slots[slot].Position;
                int best = -1;
                float bestScore = -1f;

                for (int i = 0; i < squad.Count; i++)
                {
                    int player = squad[i];
                    if (used.Contains(player) || !world.Players.IsAvailable(player)) continue;

                    float score = world.Players.EffectiveAbility(player, position);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = player;
                    }
                }

                career.Tactics.Selection[slot] = best;
                if (best >= 0) used.Add(best);
            }

            career.Tactics.BenchCount = 0;
            for (int i = 0; i < squad.Count && career.Tactics.BenchCount < career.Tactics.Bench.Length; i++)
            {
                int player = squad[i];
                if (used.Contains(player) || !world.Players.IsAvailable(player)) continue;
                career.Tactics.Bench[career.Tactics.BenchCount++] = player;
                used.Add(player);
            }
        }

        private void BuildContext(WorldDatabase world, CareerState career)
        {
            _context = new GameContext();
            _context.World = world;
            _context.Career = career;
            _context.Rng = new Rng((ulong)worldSeed ^ 0x5DEECE66DUL);
            _context.Simulation = new WorldSimulation(world, _context.Rng);
            _context.Simulation.PlayerClub = career.ClubId;
            _context.Simulation.Transfers.PlayerClub = career.ClubId;
            _context.Simulation.RecomputeTiers();
        }

        private void FinishLoading()
        {
            HideLoading();

            _ui = GameUI.Create(transform, _context);
            _ui.OnMatchDayReached.Add(StartMatch);

            SettingsScreen settings = _ui.GetScreen<SettingsScreen>();
            if (settings != null)
            {
                settings.OnSaveRequested.Add(SaveNow);
                settings.OnQualityChanged.Add(level =>
                {
                    if (_presenter != null) _presenter.ApplyQuality(level);
                });
            }
        }

        // ---- matches ------------------------------------------------------------

        private void StartMatch(int fixtureIndex)
        {
            if (_engine != null) return;

            Fixture fixture = _context.World.Fixtures[fixtureIndex];
            _liveFixture = fixtureIndex;

            // The world must not resolve this fixture statistically while it is being played.
            _context.Simulation.SuppressedFixture = fixtureIndex;

            bool playingAtHome = fixture.Home == _context.ClubId;
            int opponent = fixture.Opponent(_context.ClubId);

            TeamTactics opponentTactics = BuildAiTactics(opponent);

            _engine = new MatchEngine(_context.World,
                (ulong)(_context.World.Seed + (ulong)fixtureIndex * 7919UL));

            _engine.Setup(fixture.Home, fixture.Away,
                playingAtHome ? _context.Career.Tactics : opponentTactics,
                playingAtHome ? opponentTactics : _context.Career.Tactics);

            _matchControl = new MatchControl(_engine);

            // Dressing-room chemistry is computed here rather than inside the engine, which knows
            // nothing about relationships and only consumes the resulting number.
            RelationshipSystem relationships = _context.Relationships;
            if (relationships != null)
            {
                _engine.SetChemistry(playingAtHome ? 0 : 1,
                    relationships.Chemistry(_context.World, _context.ClubId));
                _engine.SetChemistry(playingAtHome ? 1 : 0,
                    relationships.Chemistry(_context.World, opponent));
            }

            int quality = QualitySettings.GetQualityLevel();
            _presenter = MatchPresenter.Create(transform, _engine, quality);
            _matchScreen = MatchScreen.Create(transform, _context, _engine, _presenter);
            _matchScreen.OnExit.Add(EndMatch);

            if (_ui != null) _ui.gameObject.SetActive(false);
        }

        /// <summary>
        /// Builds a tactic for the AI side from its club's tactical identity and best available
        /// players — the same code path the human uses, so the opposition is never set up by magic.
        /// </summary>
        private TeamTactics BuildAiTactics(int club)
        {
            WorldDatabase world = _context.World;

            TeamTactics tactics = new TeamTactics();
            tactics.ApplyPreset(world.Clubs.TacticalIdentity[club]);

            int manager = world.Clubs.ManagerId[club];
            if (manager >= 0)
            {
                tactics.ChangeFormation(world.Staff.PreferredFormation[manager], false);
            }

            List<int> squad = world.Clubs.Squad[club];
            HashSet<int> used = new HashSet<int>();
            FormationSlot[] slots = tactics.Slots();

            for (int slot = 0; slot < Formation.SlotCount && slot < slots.Length; slot++)
            {
                Position position = slots[slot].Position;
                int best = -1;
                float bestScore = -1f;

                for (int i = 0; i < squad.Count; i++)
                {
                    int player = squad[i];
                    if (used.Contains(player) || !world.Players.IsAvailable(player)) continue;

                    float score = world.Players.EffectiveAbility(player, position);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = player;
                    }
                }

                tactics.Selection[slot] = best;
                if (best >= 0) used.Add(best);
            }

            tactics.BenchCount = 0;
            for (int i = 0; i < squad.Count && tactics.BenchCount < tactics.Bench.Length; i++)
            {
                int player = squad[i];
                if (used.Contains(player) || !world.Players.IsAvailable(player)) continue;
                tactics.Bench[tactics.BenchCount++] = player;
                used.Add(player);
            }

            return tactics;
        }

        private void Update()
        {
            if (_engine == null) return;

            // The opposing manager gets a turn too, but only occasionally — checking every frame
            // would be both wasteful and unrealistically reactive.
            if (Time.frameCount % 300 == 0 && !_engine.IsFinished)
            {
                int aiSide = _engine.Home.ClubId == _context.ClubId ? 1 : 0;
                _matchControl.RunAiManager(aiSide, _context.Rng);
            }

            if (_engine.Phase == MatchPhase.HalfTime)
            {
                _engine.StartSecondHalf();
            }
        }

        private void EndMatch()
        {
            if (_engine == null) return;

            // Commit the result even if the manager left early; the match was played.
            _engine.CommitToWorld();

            QuickResult result = new QuickResult();
            result.HomeGoals = _engine.Home.Score;
            result.AwayGoals = _engine.Away.Score;
            result.HomeShots = _engine.Home.Stats.Shots;
            result.AwayShots = _engine.Away.Stats.Shots;
            result.PenaltyWinner = -1;

            _context.Simulation.SuppressedFixture = -1;
            _context.Simulation.ApplyResult(_liveFixture, result, SimulationTier.Detailed);

            if (_matchScreen != null) Destroy(_matchScreen.gameObject);
            if (_presenter != null) Destroy(_presenter.gameObject);

            _matchScreen = null;
            _presenter = null;
            _engine = null;
            _matchControl = null;
            _liveFixture = -1;

            if (_ui != null)
            {
                _ui.gameObject.SetActive(true);
            }

            _context.AdvanceDay();
            SaveNow();
        }

        // ---- saving --------------------------------------------------------------

        private void SaveNow()
        {
            if (_context == null) return;
            _saves.SaveAsync(SaveManager.AutoSaveSlot, _context.World, _context.Career,
                _context.Relationships);
        }

        private void OnApplicationPause(bool paused)
        {
            // Android can kill a backgrounded app at any moment, so this is the important one.
            if (paused) SaveNow();
        }

        private void OnApplicationQuit()
        {
            SaveNow();
        }

        // ---- loading screen -------------------------------------------------------

        private void ShowLoading(string message)
        {
            Theme.Configure();

            _loadingRoot = new GameObject("Loading");
            _loadingRoot.transform.SetParent(transform, false);

            UnityEngine.UIElements.PanelSettings settings =
                ScriptableObject.CreateInstance<UnityEngine.UIElements.PanelSettings>();
            settings.scaleMode = UnityEngine.UIElements.PanelScaleMode.ConstantPixelSize;
            settings.clearColor = true;
            settings.clearColorValue = Theme.Black;

            UnityEngine.UIElements.UIDocument document =
                _loadingRoot.AddComponent<UnityEngine.UIElements.UIDocument>();
            document.panelSettings = settings;

            UnityEngine.UIElements.VisualElement root = document.rootVisualElement;
            root.style.flexGrow = 1f;
            root.style.backgroundColor = Theme.Black;
            root.style.alignItems = UnityEngine.UIElements.Align.Center;
            root.style.justifyContent = UnityEngine.UIElements.Justify.Center;

            root.Add(Widgets.Text("DUGOUT", Theme.FontDisplay, Theme.Gold, FontStyle.Bold));
            root.Add(Widgets.Text(message, Theme.FontBody, Theme.Muted));
        }

        private void UpdateLoading(string message)
        {
            if (_loadingRoot == null) return;

            UnityEngine.UIElements.UIDocument document =
                _loadingRoot.GetComponent<UnityEngine.UIElements.UIDocument>();
            if (document == null) return;

            UnityEngine.UIElements.VisualElement root = document.rootVisualElement;
            if (root.childCount < 2) return;

            UnityEngine.UIElements.Label label =
                root[1] as UnityEngine.UIElements.Label;
            if (label != null) label.text = message;
        }

        private void HideLoading()
        {
            if (_loadingRoot == null) return;
            Destroy(_loadingRoot);
            _loadingRoot = null;
        }
    }
}
