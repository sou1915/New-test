using System.Collections.Generic;
using Dugout.Data;
using Dugout.Presentation;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The match overlay: score, clock, speed controls, camera, and a tactical drawer.
    ///
    /// Everything a manager can do during a match is reachable without leaving it — the tactics
    /// drawer slides over the pitch rather than replacing the screen, so the match keeps running
    /// while instructions are changed, exactly as it would in the dugout.
    /// </summary>
    public sealed class MatchScreen : MonoBehaviour
    {
        private UIDocument _document;
        private PanelSettings _panelSettings;

        private MatchEngine _engine;
        private MatchControl _control;
        private MatchPresenter _presenter;
        private GameContext _context;

        private Label _clock;
        private Label _score;
        private Label _homeName;
        private Label _awayName;
        private Label _cameraLabel;
        private VisualElement _drawer;
        private VisualElement _feed;
        private VisualElement _root;
        private bool _drawerOpen;
        private int _drawerCategory;

        private readonly List<string> _commentary = new List<string>(12);

        /// <summary>Raised when the manager leaves the match, carrying nothing — the result is in the world.</summary>
        public readonly Dugout.Core.Signal OnExit = new Dugout.Core.Signal();

        public static MatchScreen Create(Transform parent, GameContext context, MatchEngine engine,
            MatchPresenter presenter)
        {
            GameObject go = new GameObject("MatchScreen");
            go.transform.SetParent(parent, false);

            MatchScreen screen = go.AddComponent<MatchScreen>();
            screen._context = context;
            screen._engine = engine;
            screen._presenter = presenter;
            screen._control = new MatchControl(engine);
            screen.BuildDocument();
            screen.BuildChrome();

            presenter.OnEvent.Add(screen.OnMatchEvent);
            return screen;
        }

        private void BuildDocument()
        {
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panelSettings.scale = 1f;

            // The match renders behind the HUD, so the panel must not clear the frame.
            _panelSettings.clearColor = false;

            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = _panelSettings;

            _root = _document.rootVisualElement;
            _root.style.flexGrow = 1f;
            _root.pickingMode = PickingMode.Ignore;
            Theme.ApplySafeArea(_root);
        }

        private void BuildChrome()
        {
            _root.Add(BuildScoreboard());
            _root.Add(BuildFeed());
            _root.Add(Widgets.Spacer());
            _root.Add(BuildControlBar());

            _drawer = BuildDrawer();
            _root.Add(_drawer);
        }

        private VisualElement BuildScoreboard()
        {
            VisualElement bar = Widgets.Row(Theme.HeaderHeight);
            bar.style.backgroundColor = new Color(0.043f, 0.047f, 0.055f, 0.92f);
            bar.style.paddingLeft = Theme.S(14);
            bar.style.paddingRight = Theme.S(14);
            bar.pickingMode = PickingMode.Position;

            _homeName = Widgets.Text(_engine.Home.Name, Theme.FontBody, Theme.White, FontStyle.Bold);
            _homeName.style.flexGrow = 1f;
            _homeName.style.unityTextAlign = TextAnchor.MiddleRight;
            bar.Add(_homeName);

            _score = Widgets.Text("0 - 0", Theme.FontTitle, Theme.Gold, FontStyle.Bold);
            _score.style.width = Theme.S(90);
            _score.style.unityTextAlign = TextAnchor.MiddleCenter;
            bar.Add(_score);

            _awayName = Widgets.Text(_engine.Away.Name, Theme.FontBody, Theme.White, FontStyle.Bold);
            _awayName.style.flexGrow = 1f;
            _awayName.style.unityTextAlign = TextAnchor.MiddleLeft;
            bar.Add(_awayName);

            _clock = Widgets.Text("0'", Theme.FontLarge, Theme.White, FontStyle.Bold);
            _clock.style.width = Theme.S(70);
            _clock.style.unityTextAlign = TextAnchor.MiddleRight;
            bar.Add(_clock);

            return bar;
        }

        private VisualElement BuildFeed()
        {
            _feed = Widgets.Column();
            _feed.style.width = Theme.S(280);
            _feed.style.marginTop = Theme.S(8);
            _feed.style.marginLeft = Theme.S(10);
            _feed.pickingMode = PickingMode.Ignore;
            return _feed;
        }

        private VisualElement BuildControlBar()
        {
            VisualElement bar = Widgets.Row(Theme.MinTouchTarget + 12f);
            bar.style.backgroundColor = new Color(0.043f, 0.047f, 0.055f, 0.92f);
            bar.style.paddingLeft = Theme.S(10);
            bar.style.paddingRight = Theme.S(10);
            bar.pickingMode = PickingMode.Position;

            bar.Add(SpeedButton("❚❚", 0f));
            bar.Add(SpeedButton("1x", 1f));
            bar.Add(SpeedButton("2x", 2f));
            bar.Add(SpeedButton("4x", 4f));
            bar.Add(SpeedButton("8x", 8f));

            bar.Add(Widgets.Gap(12f));

            Button camera = Widgets.SecondaryButton("Camera", () =>
            {
                _presenter.CameraRig.Cycle();
                _cameraLabel.text = MatchCameraRig.NameOf(_presenter.CameraRig.Mode);
            });
            camera.style.width = Theme.S(96);
            bar.Add(camera);

            _cameraLabel = Widgets.Text(MatchCameraRig.NameOf(_presenter.CameraRig.Mode),
                Theme.FontTiny, Theme.Muted);
            _cameraLabel.style.width = Theme.S(76);
            _cameraLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            bar.Add(_cameraLabel);

            bar.Add(Widgets.Spacer());

            Button tactics = Widgets.PrimaryButton("Tactics", ToggleDrawer);
            tactics.style.width = Theme.S(110);
            bar.Add(tactics);

            bar.Add(Widgets.Gap(6f));

            Button subs = Widgets.SecondaryButton("Subs", OpenSubstitutions);
            subs.style.width = Theme.S(88);
            bar.Add(subs);

            bar.Add(Widgets.Gap(6f));

            Button stats = Widgets.SecondaryButton("Stats", OpenStats);
            stats.style.width = Theme.S(88);
            bar.Add(stats);

            bar.Add(Widgets.Gap(6f));

            Button exit = Widgets.SecondaryButton("Exit", () => OnExit.Raise());
            exit.style.width = Theme.S(80);
            bar.Add(exit);

            return bar;
        }

        private Button SpeedButton(string label, float multiplier)
        {
            Button button = new Button(() =>
            {
                _presenter.SpeedMultiplier = multiplier;
                _presenter.Paused = multiplier <= 0f;
            });
            button.text = label;
            button.style.width = Theme.S(52);
            button.style.height = Theme.S(Theme.MinTouchTarget);
            button.style.fontSize = Theme.F(Theme.FontSmall);
            button.style.backgroundColor = Theme.CharcoalLight;
            button.style.color = Theme.White;
            button.style.marginLeft = Theme.S(2);
            button.style.marginRight = Theme.S(2);
            Widgets.SetBorderRadius(button, 4f);
            Widgets.SetBorderWidth(button, 0f);
            return button;
        }

        // ---- tactical drawer ----------------------------------------------------

        private VisualElement BuildDrawer()
        {
            VisualElement drawer = Widgets.Column();
            drawer.style.position = UnityEngine.UIElements.Position.Absolute;
            drawer.style.right = 0;
            drawer.style.top = Theme.S(Theme.HeaderHeight);
            drawer.style.bottom = Theme.S(Theme.MinTouchTarget + 12f);
            drawer.style.width = Theme.S(360);
            drawer.style.backgroundColor = new Color(0.043f, 0.047f, 0.055f, 0.96f);
            drawer.style.display = DisplayStyle.None;
            drawer.style.paddingLeft = Theme.S(10);
            drawer.style.paddingRight = Theme.S(10);
            drawer.style.paddingTop = Theme.S(8);
            drawer.pickingMode = PickingMode.Position;
            Widgets.SetBorderWidth(drawer, 1f);
            Widgets.SetBorderColor(drawer, Theme.Gold);
            return drawer;
        }

        private void ToggleDrawer()
        {
            _drawerOpen = !_drawerOpen;
            _drawer.style.display = _drawerOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (_drawerOpen) RefreshDrawer();
        }

        private void RefreshDrawer()
        {
            _drawer.Clear();

            int side = ManagerSide();
            MatchTeam team = _engine.TeamOf(side);

            VisualElement header = Widgets.Row(Theme.MinTouchTarget);
            Label title = Widgets.Text(FormationCatalogue.NameOf(team.Tactics.FormationIndex),
                Theme.FontLarge, Theme.Gold, FontStyle.Bold);
            title.style.flexGrow = 1f;
            header.Add(title);
            header.Add(Widgets.SecondaryButton("Shape", OpenFormationPicker));
            _drawer.Add(header);

            string[] categories = { "Shape", "Defend", "Press", "Possess", "Attack", "Transit", "Set", "Manage" };
            _drawer.Add(Widgets.Tabs(categories, _drawerCategory, index =>
            {
                _drawerCategory = index;
                RefreshDrawer();
            }));

            ScrollView list = Widgets.Scroll();
            _drawer.Add(list);

            int[] options = Tactic.InCategory((TacticCategory)_drawerCategory);
            for (int i = 0; i < options.Length; i++)
            {
                int option = options[i];
                int value = team.Tactics.Get(option);
                int steps = Tactic.StepsOf(option);

                list.Add(Widgets.Stepper(
                    Tactic.NameOf(option),
                    Tactic.LabelOf(option, value),
                    value > 0,
                    value < steps - 1,
                    () => ApplyInstruction(side, option, value - 1),
                    () => ApplyInstruction(side, option, value + 1)));
            }
        }

        /// <summary>
        /// A change here goes through <see cref="MatchControl"/>, which rebuilds the tactical model
        /// and logs to the timeline — so it reaches the pitch on the next tick and shows up in the
        /// post-match analysis.
        /// </summary>
        private void ApplyInstruction(int side, int option, int value)
        {
            _control.ChangeInstruction(side, option, value);
            RefreshDrawer();
            PushCommentary("Instruction: " + Tactic.NameOf(option) + " → "
                           + Tactic.LabelOf(option, value));
        }

        private void OpenFormationPicker()
        {
            int side = ManagerSide();

            VisualElement picker = Widgets.Column();
            picker.style.position = UnityEngine.UIElements.Position.Absolute;
            picker.style.left = 0;
            picker.style.right = 0;
            picker.style.top = 0;
            picker.style.bottom = 0;
            picker.style.backgroundColor = new Color(0f, 0f, 0f, 0.9f);
            picker.pickingMode = PickingMode.Position;
            Widgets.SetPadding(picker, 10f);

            picker.Add(Widgets.Title("Change Shape"));

            ScrollView list = Widgets.Scroll();
            picker.Add(list);

            for (int i = 0; i < FormationCatalogue.Count; i++)
            {
                int index = i;
                VisualElement row = Widgets.ListRow(i, () =>
                {
                    _control.ChangeFormation(side, index);
                    PushCommentary("Shape: " + FormationCatalogue.NameOf(index));
                    _drawer.Remove(picker);
                    RefreshDrawer();
                });
                row.Add(Widgets.Text(FormationCatalogue.NameOf(i), Theme.FontBody, Theme.White));
                list.Add(row);
            }

            picker.Add(Widgets.SecondaryButton("Cancel", () => _drawer.Remove(picker)));
            _drawer.Add(picker);
        }

        private void OpenSubstitutions()
        {
            int side = ManagerSide();
            MatchTeam team = _engine.TeamOf(side);
            WorldDatabase db = _context.World;

            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Theme.S(560);

            // Captured so the callbacks below can dismiss the overlay directly rather than
            // walking back up the element tree to find it.
            VisualElement scrim = null;

            panel.Add(Widgets.Title("Substitutions  ("
                + (team.SubsAllowed - team.SubsUsed) + " remaining)"));

            VisualElement columns = Widgets.Row();
            columns.style.flexGrow = 1f;
            panel.Add(columns);

            VisualElement onPitch = Widgets.Column();
            onPitch.style.flexGrow = 1f;
            onPitch.style.flexBasis = 0f;
            onPitch.Add(Widgets.SectionHeading("On the pitch"));

            ScrollView onList = Widgets.Scroll();
            onPitch.Add(onList);

            VisualElement bench = Widgets.Column();
            bench.style.flexGrow = 1f;
            bench.style.flexBasis = 0f;
            bench.Add(Widgets.SectionHeading("Bench"));

            ScrollView benchList = Widgets.Scroll();
            bench.Add(benchList);

            int selectedOff = -1;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;

                int playerId = p.PlayerId;
                MatchPlayer captured = p;

                VisualElement row = Widgets.ListRow(slot, () =>
                {
                    selectedOff = playerId;
                    PushCommentary("Selected " + db.PlayerShortName(playerId) + " to come off.");
                });

                Label name = Widgets.Text(db.PlayerShortName(playerId), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Meter(captured.Stamina / 100f,
                    Theme.ValueColour(captured.Stamina), 50f, 5f));
                row.Add(Widgets.Gap(6f));
                row.Add(Widgets.Text(captured.Rating.ToString("0.0"), Theme.FontTiny, Theme.Muted));

                onList.Add(row);
            }

            for (int i = 0; i < team.Squad.Count; i++)
            {
                MatchPlayer p = team.Squad[i];
                if (p.OnPitch || p.SentOff) continue;

                int playerId = p.PlayerId;

                VisualElement row = Widgets.ListRow(i, () =>
                {
                    if (selectedOff < 0)
                    {
                        PushCommentary("Pick a player to come off first.");
                        return;
                    }

                    string reason;
                    if (_control.Substitute(side, selectedOff, playerId, out reason))
                    {
                        PushCommentary(db.PlayerShortName(playerId) + " comes on.");
                        if (scrim != null && scrim.parent != null) _root.Remove(scrim);
                    }
                    else
                    {
                        PushCommentary(reason);
                    }
                });

                Label name = Widgets.Text(db.PlayerShortName(playerId), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(Positions.Name(db.Players.BestPosition(playerId)),
                    Theme.FontTiny, Theme.Gold));

                benchList.Add(row);
            }

            columns.Add(onPitch);
            columns.Add(Widgets.Gap(Theme.Gutter));
            columns.Add(bench);

            scrim = Overlay(panel);
            _root.Add(scrim);
        }

        private void OpenStats()
        {
            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Theme.S(620);

            panel.Add(Widgets.Title("Match Statistics"));

            ScrollView body = Widgets.Scroll();
            panel.Add(body);

            MatchStats home = _engine.Home.Stats;
            MatchStats away = _engine.Away.Stats;

            float totalPossession = home.PossessionSeconds + away.PossessionSeconds;
            float homeShare = totalPossession <= 0f ? 50f : home.PossessionSeconds / totalPossession * 100f;

            AddStatRow(body, "Possession", homeShare.ToString("0") + "%",
                (100f - homeShare).ToString("0") + "%");
            AddStatRow(body, "Shots", home.Shots.ToString(), away.Shots.ToString());
            AddStatRow(body, "On target", home.ShotsOnTarget.ToString(), away.ShotsOnTarget.ToString());
            AddStatRow(body, "Expected goals", home.ExpectedGoals.ToString("0.00"),
                away.ExpectedGoals.ToString("0.00"));
            AddStatRow(body, "Big chances", home.BigChances.ToString(), away.BigChances.ToString());
            AddStatRow(body, "Passes", home.Passes.ToString(), away.Passes.ToString());
            AddStatRow(body, "Pass accuracy", (home.PassAccuracy * 100f).ToString("0") + "%",
                (away.PassAccuracy * 100f).ToString("0") + "%");
            AddStatRow(body, "Tackles", home.Tackles.ToString(), away.Tackles.ToString());
            AddStatRow(body, "Interceptions", home.Interceptions.ToString(), away.Interceptions.ToString());
            AddStatRow(body, "Corners", home.Corners.ToString(), away.Corners.ToString());
            AddStatRow(body, "Offsides", home.Offsides.ToString(), away.Offsides.ToString());
            AddStatRow(body, "Fouls", home.Fouls.ToString(), away.Fouls.ToString());
            AddStatRow(body, "Yellow cards", home.YellowCards.ToString(), away.YellowCards.ToString());
            AddStatRow(body, "Distance covered", (home.DistanceCovered / 1000f).ToString("0.0") + "km",
                (away.DistanceCovered / 1000f).ToString("0.0") + "km");

            body.Add(Widgets.Divider());
            body.Add(Widgets.SectionHeading("Tactical Timeline"));

            for (int i = 0; i < _engine.Timeline.Entries.Count; i++)
            {
                TimelineEntry entry = _engine.Timeline.Entries[i];
                string who = entry.Side == 0 ? _engine.Home.Name : _engine.Away.Name;
                body.Add(Widgets.Text(entry.Minute + "'  " + who + " — " + entry.Text,
                    Theme.FontSmall, entry.Side == ManagerSide() ? Theme.Gold : Theme.Muted));
            }

            body.Add(Widgets.Divider());
            body.Add(Widgets.SectionHeading("Referee"));
            body.Add(Widgets.Text(_engine.Referee.Name + " — " + _engine.Referee.Style,
                Theme.FontSmall, Theme.Muted));

            _root.Add(Overlay(panel));
        }

        private static void AddStatRow(VisualElement parent, string label, string home, string away)
        {
            VisualElement row = Widgets.Row(26f);

            Label homeLabel = Widgets.Text(home, Theme.FontSmall, Theme.White, FontStyle.Bold);
            homeLabel.style.width = Theme.S(80);
            homeLabel.style.unityTextAlign = TextAnchor.MiddleRight;
            row.Add(homeLabel);

            Label name = Widgets.Text(label, Theme.FontSmall, Theme.Muted);
            name.style.flexGrow = 1f;
            name.style.unityTextAlign = TextAnchor.MiddleCenter;
            row.Add(name);

            Label awayLabel = Widgets.Text(away, Theme.FontSmall, Theme.White, FontStyle.Bold);
            awayLabel.style.width = Theme.S(80);
            row.Add(awayLabel);

            parent.Add(row);
        }

        private VisualElement Overlay(VisualElement content)
        {
            VisualElement scrim = new VisualElement();
            scrim.style.position = UnityEngine.UIElements.Position.Absolute;
            scrim.style.left = 0;
            scrim.style.right = 0;
            scrim.style.top = 0;
            scrim.style.bottom = 0;
            scrim.style.backgroundColor = new Color(0f, 0f, 0f, 0.8f);
            scrim.style.alignItems = Align.Center;
            scrim.style.justifyContent = Justify.Center;
            scrim.pickingMode = PickingMode.Position;

            scrim.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == scrim) _root.Remove(scrim);
            });

            Button close = Widgets.SecondaryButton("Close", () => _root.Remove(scrim));
            close.style.width = Theme.S(100);
            content.Add(close);

            scrim.Add(content);
            return scrim;
        }

        // ---- live updates -------------------------------------------------------

        private int ManagerSide()
        {
            return _engine.Home.ClubId == _context.ClubId ? 0 : 1;
        }

        private void OnMatchEvent(MatchEvent e)
        {
            switch (e.Kind)
            {
                case MatchEventKind.Goal:
                    PushCommentary(e.Minute + "'  GOAL — "
                                   + (e.Player >= 0 ? _context.World.PlayerShortName(e.Player) : "Own goal"));
                    break;
                case MatchEventKind.YellowCard:
                    PushCommentary(e.Minute + "'  Yellow card — "
                                   + _context.World.PlayerShortName(e.Player));
                    break;
                case MatchEventKind.RedCard:
                    PushCommentary(e.Minute + "'  RED CARD — "
                                   + _context.World.PlayerShortName(e.Player));
                    break;
                case MatchEventKind.Save:
                    PushCommentary(e.Minute + "'  Save — " + _context.World.PlayerShortName(e.Player));
                    break;
                case MatchEventKind.Penalty:
                    PushCommentary(e.Minute + "'  Penalty!");
                    break;
                case MatchEventKind.HalfTime:
                    PushCommentary("Half time.");
                    break;
                case MatchEventKind.FullTime:
                    PushCommentary("Full time.");
                    break;
            }
        }

        private void PushCommentary(string line)
        {
            _commentary.Insert(0, line);
            if (_commentary.Count > 6) _commentary.RemoveAt(_commentary.Count - 1);

            _feed.Clear();
            for (int i = 0; i < _commentary.Count; i++)
            {
                Label label = Widgets.Text(_commentary[i], Theme.FontSmall,
                    i == 0 ? Theme.Gold : Theme.Muted);
                label.style.whiteSpace = WhiteSpace.Normal;
                _feed.Add(label);
            }
        }

        private void Update()
        {
            _score.text = _engine.Home.Score + " - " + _engine.Away.Score;

            int minute = (int)(_engine.Clock / 60f);
            _clock.text = minute + "'";

            if (_engine.Phase == MatchPhase.HalfTime)
            {
                _clock.text = "HT";
            }
            else if (_engine.Phase == MatchPhase.FullTime)
            {
                _clock.text = "FT";
            }
        }

        private void OnDestroy()
        {
            if (_presenter != null) _presenter.OnEvent.Remove(OnMatchEvent);
            if (_panelSettings != null) Destroy(_panelSettings);
        }
    }
}
