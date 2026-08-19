using System;
using System.Collections.Generic;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>A screen in the management interface.</summary>
    public abstract class UIScreen
    {
        protected GameContext Context;
        protected GameUI Owner;

        public VisualElement Root { get; private set; }
        public abstract string Title { get; }

        public void Attach(GameUI owner, GameContext context)
        {
            Owner = owner;
            Context = context;
            Root = new VisualElement();
            Root.style.flexGrow = 1f;
            Build();
        }

        /// <summary>Builds the screen's static structure once.</summary>
        protected abstract void Build();

        /// <summary>Refreshes displayed values. Called whenever the world changes underneath.</summary>
        public virtual void Refresh() { }

        public virtual void OnShown() { Refresh(); }
        public virtual void OnHidden() { }
    }

    /// <summary>
    /// The management interface: a persistent navigation rail, a screen area, and a profile
    /// overlay that any screen can raise.
    ///
    /// The rail sits on the left rather than along the bottom because the game is landscape-only;
    /// vertical space is the scarce resource and horizontal space is not.
    /// </summary>
    public sealed class GameUI : MonoBehaviour
    {
        private UIDocument _document;
        private PanelSettings _panelSettings;
        private GameContext _context;

        private VisualElement _root;
        private VisualElement _navRail;
        private VisualElement _screenHost;
        private VisualElement _header;
        private Label _headerTitle;
        private Label _headerDate;
        private VisualElement _overlayHost;

        private readonly List<UIScreen> _screens = new List<UIScreen>(12);
        private readonly List<Button> _navButtons = new List<Button>(12);
        private int _activeScreen = -1;

        private readonly Stack<VisualElement> _overlays = new Stack<VisualElement>();

        public GameContext Context { get { return _context; } }

        public static GameUI Create(Transform parent, GameContext context)
        {
            GameObject go = new GameObject("GameUI");
            go.transform.SetParent(parent, false);

            GameUI ui = go.AddComponent<GameUI>();
            ui._context = context;
            ui.BuildDocument();
            ui.BuildChrome();
            ui.RegisterScreens();
            ui.Show(0);

            context.OnDayAdvanced.Add(ui.OnWorldChanged);
            return ui;
        }

        private void BuildDocument()
        {
            Theme.Configure();

            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            _panelSettings.scale = 1f;
            _panelSettings.clearColorValue = Theme.Black;
            _panelSettings.clearColor = true;

            _document = gameObject.AddComponent<UIDocument>();
            _document.panelSettings = _panelSettings;

            _root = _document.rootVisualElement;
            _root.style.flexGrow = 1f;
            _root.style.backgroundColor = Theme.Black;
            Theme.ApplySafeArea(_root);
        }

        private void BuildChrome()
        {
            VisualElement body = Widgets.Row();
            body.style.flexGrow = 1f;
            _root.Add(body);

            _navRail = BuildNavRail();
            body.Add(_navRail);

            VisualElement main = Widgets.Column();
            main.style.flexGrow = 1f;
            body.Add(main);

            _header = BuildHeader();
            main.Add(_header);

            _screenHost = new VisualElement();
            _screenHost.style.flexGrow = 1f;
            _screenHost.style.paddingLeft = Theme.S(Theme.Gutter);
            _screenHost.style.paddingRight = Theme.S(Theme.Gutter);
            _screenHost.style.paddingTop = Theme.S(Theme.Gutter);
            main.Add(_screenHost);

            _overlayHost = new VisualElement();
            _overlayHost.style.position = UnityEngine.UIElements.Position.Absolute;
            _overlayHost.style.left = 0;
            _overlayHost.style.right = 0;
            _overlayHost.style.top = 0;
            _overlayHost.style.bottom = 0;
            _overlayHost.pickingMode = PickingMode.Ignore;
            _root.Add(_overlayHost);
        }

        private VisualElement BuildNavRail()
        {
            VisualElement rail = Widgets.Column();
            rail.style.width = Theme.S(Theme.NavWidth);
            rail.style.backgroundColor = Theme.Charcoal;
            rail.style.borderRightWidth = Theme.S(1);
            rail.style.borderRightColor = Theme.Line;
            rail.style.paddingTop = Theme.S(6);
            return rail;
        }

        private VisualElement BuildHeader()
        {
            VisualElement header = Widgets.Row(Theme.HeaderHeight);
            header.style.backgroundColor = Theme.Charcoal;
            header.style.paddingLeft = Theme.S(14);
            header.style.paddingRight = Theme.S(14);
            header.style.borderBottomWidth = Theme.S(1);
            header.style.borderBottomColor = Theme.Line;

            _headerTitle = Widgets.Text("", Theme.FontLarge, Theme.White, FontStyle.Bold);
            header.Add(_headerTitle);

            header.Add(Widgets.Spacer());

            _headerDate = Widgets.Text("", Theme.FontSmall, Theme.Muted);
            header.Add(_headerDate);

            header.Add(Widgets.Gap(12f));

            Button advance = Widgets.PrimaryButton("Continue", OnContinue);
            advance.style.width = Theme.S(110);
            header.Add(advance);

            return header;
        }

        private void RegisterScreens()
        {
            AddScreen(new DashboardScreen(), "Home");
            AddScreen(new SquadScreen(), "Squad");
            AddScreen(new TacticsScreen(), "Tactics");
            AddScreen(new FixturesScreen(), "Matches");
            AddScreen(new TrainingScreen(), "Training");
            AddScreen(new TransfersScreen(), "Transfers");
            AddScreen(new ScoutingScreen(), "Scouting");
            AddScreen(new StaffScreen(), "Staff");
            AddScreen(new ClubScreen(), "Club");
            AddScreen(new LeagueScreen(), "League");
            AddScreen(new CupsScreen(), "Cups");
            AddScreen(new InboxScreen(), "Inbox");
            AddScreen(new SearchScreen(), "Search");
            AddScreen(new SettingsScreen(), "Settings");
        }

        private void AddScreen(UIScreen screen, string navLabel)
        {
            screen.Attach(this, _context);
            _screens.Add(screen);

            int index = _screens.Count - 1;

            Button button = new Button(() => Show(index));
            button.text = navLabel;
            button.style.height = Theme.S(Theme.MinTouchTarget + 4f);
            button.style.fontSize = Theme.F(Theme.FontSmall);
            button.style.backgroundColor = Color.clear;
            button.style.color = Theme.Muted;
            button.style.marginLeft = Theme.S(4);
            button.style.marginRight = Theme.S(4);
            button.style.marginTop = Theme.S(1);
            button.style.marginBottom = Theme.S(1);
            Widgets.SetBorderWidth(button, 0f);
            Widgets.SetBorderRadius(button, 4f);

            _navButtons.Add(button);
            _navRail.Add(button);
        }

        public void Show(int index)
        {
            if (index < 0 || index >= _screens.Count) return;
            if (_activeScreen == index) return;

            if (_activeScreen >= 0)
            {
                _screens[_activeScreen].OnHidden();
                _screenHost.Remove(_screens[_activeScreen].Root);
                StyleNavButton(_navButtons[_activeScreen], false);
            }

            _activeScreen = index;
            UIScreen screen = _screens[index];
            _screenHost.Add(screen.Root);
            StyleNavButton(_navButtons[index], true);

            _headerTitle.text = screen.Title;
            screen.OnShown();
            RefreshHeader();
        }

        private static void StyleNavButton(Button button, bool active)
        {
            button.style.backgroundColor = active ? Theme.CharcoalLighter : Color.clear;
            button.style.color = active ? Theme.Gold : Theme.Muted;
            button.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
        }

        /// <summary>Navigates by screen type, so screens can link to each other without indices.</summary>
        public void ShowScreen<T>() where T : UIScreen
        {
            for (int i = 0; i < _screens.Count; i++)
            {
                if (_screens[i] is T)
                {
                    Show(i);
                    return;
                }
            }
        }

        public T GetScreen<T>() where T : UIScreen
        {
            for (int i = 0; i < _screens.Count; i++)
            {
                T typed = _screens[i] as T;
                if (typed != null) return typed;
            }
            return null;
        }

        private void OnContinue()
        {
            int fixtureIndex = _context.NextFixtureIndex();

            if (fixtureIndex >= 0 && _context.World.Fixtures[fixtureIndex].Date == _context.Today.Day)
            {
                OnMatchDay(fixtureIndex);
                return;
            }

            _context.AdvanceUntilNextEvent(21);
        }

        /// <summary>Raised when the manager's own fixture comes round; the app layer takes it from here.</summary>
        public readonly Dugout.Core.Signal<int> OnMatchDayReached = new Dugout.Core.Signal<int>();

        private void OnMatchDay(int fixtureIndex)
        {
            OnMatchDayReached.Raise(fixtureIndex);
        }

        private void OnWorldChanged()
        {
            RefreshHeader();
            if (_activeScreen >= 0) _screens[_activeScreen].Refresh();
        }

        private void RefreshHeader()
        {
            _headerDate.text = _context.Today.ToLongString();
        }

        // ---- overlays -----------------------------------------------------------

        /// <summary>
        /// Opens a player profile over whatever is on screen. Any name anywhere in the game routes
        /// here, which is how the requirement that every player be one tap away is actually met.
        /// </summary>
        public void OpenPlayerProfile(int playerId)
        {
            if (playerId < 0) return;
            PushOverlay(PlayerProfilePanel.Build(_context, this, playerId));
        }

        public void OpenClubProfile(int clubId)
        {
            if (clubId < 0) return;
            PushOverlay(ClubProfilePanel.Build(_context, this, clubId));
        }

        public void PushOverlay(VisualElement content)
        {
            VisualElement scrim = new VisualElement();
            scrim.style.position = UnityEngine.UIElements.Position.Absolute;
            scrim.style.left = 0;
            scrim.style.right = 0;
            scrim.style.top = 0;
            scrim.style.bottom = 0;
            scrim.style.backgroundColor = new Color(0f, 0f, 0f, 0.72f);
            scrim.style.alignItems = Align.Center;
            scrim.style.justifyContent = Justify.Center;
            scrim.pickingMode = PickingMode.Position;

            // Tapping outside the panel dismisses it, which is the gesture people expect.
            scrim.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == scrim) PopOverlay();
            });

            scrim.Add(content);
            _overlayHost.Add(scrim);
            _overlayHost.pickingMode = PickingMode.Position;
            _overlays.Push(scrim);
        }

        public void PopOverlay()
        {
            if (_overlays.Count == 0) return;
            VisualElement top = _overlays.Pop();
            _overlayHost.Remove(top);

            if (_overlays.Count == 0) _overlayHost.pickingMode = PickingMode.Ignore;
        }

        private void Update()
        {
            // Android back button closes the top overlay before it closes anything else.
            if (Input.GetKeyDown(KeyCode.Escape) && _overlays.Count > 0)
            {
                PopOverlay();
            }
        }

        private void OnDestroy()
        {
            if (_context != null) _context.OnDayAdvanced.Remove(OnWorldChanged);
            if (_panelSettings != null) Destroy(_panelSettings);
        }
    }
}
