using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>Fixtures and results for the manager's club, with the full calendar.</summary>
    public sealed class FixturesScreen : UIScreen
    {
        public override string Title { get { return "Matches"; } }

        private ScrollView _list;
        private readonly List<int> _scratch = new List<int>(64);

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            if (Context.World == null) return;

            _list.Clear();
            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            db.CollectFixtures(club, 40, true, _scratch);

            VisualElement card = Widgets.Card("Season Calendar");

            for (int i = 0; i < _scratch.Count; i++)
            {
                Fixture f = db.Fixtures[_scratch[i]];
                int opponent = f.Opponent(club);

                VisualElement row = Widgets.ListRow(i, () => Owner.OpenClubProfile(opponent));

                Label date = Widgets.Text(new GameDate(f.Date).ToDayMonthString(),
                    Theme.FontTiny, Theme.Dim);
                date.style.width = Theme.S(56);
                row.Add(date);

                Label venue = Widgets.Text(f.IsHomeFor(club) ? "H" : "A", Theme.FontTiny, Theme.Gold,
                    FontStyle.Bold);
                venue.style.width = Theme.S(18);
                row.Add(venue);

                Label name = Widgets.Text(db.ClubName(opponent), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                Label competition = Widgets.Text(db.CompetitionName(f.Competition), Theme.FontTiny,
                    Theme.Muted);
                competition.style.width = Theme.S(150);
                row.Add(competition);

                if (f.Played)
                {
                    int mine = f.IsHomeFor(club) ? f.HomeGoals : f.AwayGoals;
                    int theirs = f.IsHomeFor(club) ? f.AwayGoals : f.HomeGoals;
                    Label score = Widgets.Text(mine + " - " + theirs, Theme.FontSmall,
                        mine > theirs ? Theme.Positive : mine == theirs ? Theme.Neutral : Theme.Negative,
                        FontStyle.Bold);
                    score.style.width = Theme.S(50);
                    score.style.unityTextAlign = TextAnchor.MiddleRight;
                    row.Add(score);
                }
                else
                {
                    Label pending = Widgets.Text("—", Theme.FontSmall, Theme.Dim);
                    pending.style.width = Theme.S(50);
                    pending.style.unityTextAlign = TextAnchor.MiddleRight;
                    row.Add(pending);
                }

                card.Add(row);
            }

            _list.Add(card);
        }
    }

    /// <summary>The full league table.</summary>
    public sealed class LeagueScreen : UIScreen
    {
        public override string Title { get { return "League"; } }

        private ScrollView _list;

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            if (Context.World == null) return;

            _list.Clear();
            WorldDatabase db = Context.World;
            int club = Context.ClubId;
            int league = db.LeagueOf(club);
            LeagueStandings table = db.StandingsFor(league);

            if (table == null)
            {
                _list.Add(Widgets.Text("No league data available.", Theme.FontBody, Theme.Dim));
                return;
            }

            VisualElement card = Widgets.Card(db.CompetitionName(league));

            VisualElement header = Widgets.Row(26f);
            AddHeaderCell(header, "#", 30f);
            AddHeaderCell(header, "Club", 0f);
            AddHeaderCell(header, "P", 34f);
            AddHeaderCell(header, "W", 34f);
            AddHeaderCell(header, "D", 34f);
            AddHeaderCell(header, "L", 34f);
            AddHeaderCell(header, "GF", 38f);
            AddHeaderCell(header, "GA", 38f);
            AddHeaderCell(header, "GD", 42f);
            AddHeaderCell(header, "Pts", 42f);
            card.Add(header);

            for (int position = 1; position <= table.Size; position++)
            {
                int rowClub = table.ClubAtPosition(position);
                if (rowClub < 0) continue;

                int slot = table.SlotOf(rowClub);
                bool mine = rowClub == club;

                VisualElement row = Widgets.ListRow(position, () => Owner.OpenClubProfile(rowClub));
                if (mine) row.style.backgroundColor = Theme.CharcoalLighter;

                AddCell(row, position.ToString(), 30f, PositionColour(db, league, position, table.Size));

                Label name = Widgets.Text(db.ClubName(rowClub), Theme.FontSmall,
                    mine ? Theme.Gold : Theme.White, mine ? FontStyle.Bold : FontStyle.Normal);
                name.style.flexGrow = 1f;
                row.Add(name);

                AddCell(row, table.Played[slot].ToString(), 34f, Theme.Muted);
                AddCell(row, table.Won[slot].ToString(), 34f, Theme.Muted);
                AddCell(row, table.Drawn[slot].ToString(), 34f, Theme.Muted);
                AddCell(row, table.Lost[slot].ToString(), 34f, Theme.Muted);
                AddCell(row, table.GoalsFor[slot].ToString(), 38f, Theme.Muted);
                AddCell(row, table.GoalsAgainst[slot].ToString(), 38f, Theme.Muted);

                int gd = table.GoalDifference(slot);
                AddCell(row, (gd > 0 ? "+" : "") + gd, 42f,
                    gd > 0 ? Theme.Positive : gd < 0 ? Theme.Negative : Theme.Muted);

                AddCell(row, table.Points[slot].ToString(), 42f, Theme.White);
                card.Add(row);
            }

            _list.Add(card);
        }

        private static Color PositionColour(WorldDatabase db, int league, int position, int size)
        {
            int continental = db.Competitions.ContinentalSlots[league];
            int relegation = db.Competitions.RelegationSlots[league];

            if (position <= continental) return Theme.Positive;
            if (relegation > 0 && position > size - relegation) return Theme.Negative;
            return Theme.Muted;
        }

        private static void AddHeaderCell(VisualElement row, string text, float width)
        {
            Label label = Widgets.Text(text, Theme.FontTiny, Theme.Gold, FontStyle.Bold);
            if (width > 0f) label.style.width = Theme.S(width);
            else label.style.flexGrow = 1f;
            row.Add(label);
        }

        private static void AddCell(VisualElement row, string text, float width, Color colour)
        {
            Label label = Widgets.Text(text, Theme.FontSmall, colour);
            label.style.width = Theme.S(width);
            row.Add(label);
        }
    }

    /// <summary>Transfer activity: the squad's value, listed players and current offers.</summary>
    public sealed class TransfersScreen : UIScreen
    {
        public override string Title { get { return "Transfers"; } }

        private ScrollView _list;

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            if (Context.World == null) return;

            _list.Clear();
            WorldDatabase db = Context.World;
            TransferMarket market = Context.Transfers;
            int club = Context.ClubId;

            VisualElement budget = Widgets.Card("Budget");
            PlayerProfilePanel.AddPair(budget, "Transfer budget",
                Money.Format(db.Clubs.TransferBudget[club]));
            PlayerProfilePanel.AddPair(budget, "Wage budget",
                Money.FormatWeekly(db.Clubs.WageBudget[club]));
            PlayerProfilePanel.AddPair(budget, "Current wage bill",
                Money.FormatWeekly(db.Clubs.WageSpend[club]));
            PlayerProfilePanel.AddPair(budget, "Window",
                Context.Simulation.IsTransferWindowOpen(db.Today) ? "Open" : "Closed");
            _list.Add(budget);

            VisualElement offers = Widgets.Card("Active Negotiations");
            int shown = 0;
            for (int i = 0; i < market.Offers.Count && shown < 12; i++)
            {
                TransferOffer offer = market.Offers[i];
                if (offer.FromClub != club && offer.ToClub != club) continue;

                VisualElement row = Widgets.Row(30f);

                int player = offer.Player;
                Label name = Widgets.LinkLabel(db.PlayerName(player), Theme.FontSmall,
                    () => Owner.OpenPlayerProfile(player), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(Money.Format(offer.Fee), Theme.FontSmall, Theme.Gold));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Badge(offer.State.ToString().ToUpperInvariant(),
                    StateColour(offer.State), Theme.Black));

                offers.Add(row);

                if (!string.IsNullOrEmpty(offer.LastResponse))
                {
                    Label response = Widgets.Text("“" + offer.LastResponse + "”",
                        Theme.FontTiny, Theme.Muted);
                    response.style.whiteSpace = WhiteSpace.Normal;
                    response.style.marginBottom = Theme.S(6);
                    offers.Add(response);
                }

                shown++;
            }

            if (shown == 0)
            {
                offers.Add(Widgets.Text("No active negotiations.", Theme.FontSmall, Theme.Dim));
            }
            _list.Add(offers);

            VisualElement listed = Widgets.Card("Available Elsewhere");
            int listedShown = 0;
            foreach (int player in market.TransferListed)
            {
                if (listedShown >= 15) break;
                if (db.Players.Club[player] == club) continue;

                VisualElement row = Widgets.ListRow(listedShown, () => Owner.OpenPlayerProfile(player));

                Label name = Widgets.Text(db.PlayerName(player), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(Positions.Name(db.Players.BestPosition(player)),
                    Theme.FontTiny, Theme.Gold));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Text(Money.Format(market.AskingPrice(player)), Theme.FontSmall,
                    Theme.Muted));

                listed.Add(row);
                listedShown++;
            }

            if (listedShown == 0)
            {
                listed.Add(Widgets.Text("Nobody is currently listed.", Theme.FontSmall, Theme.Dim));
            }
            _list.Add(listed);
        }

        private static Color StateColour(OfferState state)
        {
            switch (state)
            {
                case OfferState.Accepted: return Theme.Positive;
                case OfferState.Rejected: return Theme.Negative;
                case OfferState.Countered: return Theme.Warning;
                default: return Theme.Neutral;
            }
        }
    }

    /// <summary>Scouting: the club's scouts and the reports they have filed.</summary>
    public sealed class ScoutingScreen : UIScreen
    {
        public override string Title { get { return "Scouting"; } }

        private ScrollView _list;
        private readonly List<int> _shortlist = new List<int>(24);

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            if (Context.World == null) return;

            _list.Clear();
            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            VisualElement scouts = Widgets.Card("Scouting Network");
            int found = 0;

            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] != club) continue;
                if (db.Staff.Role[s] != (byte)StaffRole.Scout) continue;

                VisualElement row = Widgets.Row(30f);

                Label name = Widgets.Text(db.StaffName(s), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text("Ability " + db.Staff.GetAttr(s, StaffAttr.JudgingAbility),
                    Theme.FontTiny, Theme.Muted));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Text("Potential " + db.Staff.GetAttr(s, StaffAttr.JudgingPotential),
                    Theme.FontTiny, Theme.Muted));

                scouts.Add(row);
                found++;

                if (found == 1) BuildReports(db, s);
            }

            if (found == 0)
            {
                scouts.Add(Widgets.Text("No scouts employed.", Theme.FontSmall, Theme.Dim));
            }

            _list.Insert(0, scouts);
        }

        private void BuildReports(WorldDatabase db, int scout)
        {
            VisualElement card = Widgets.Card("Latest Reports");

            ScoutingSystem.Shortlist(db, Context.Rng, scout, Position.ST, 23, 6, _shortlist);

            for (int i = 0; i < _shortlist.Count; i++)
            {
                int player = _shortlist[i];
                ScoutReport report = ScoutingSystem.Produce(db, Context.Rng, scout, player,
                    14 + i * 3);

                VisualElement block = Widgets.Column();
                block.style.marginBottom = Theme.S(8);

                block.Add(Widgets.LinkLabel(db.PlayerName(player), Theme.FontBody,
                    () => Owner.OpenPlayerProfile(player), Theme.White));

                block.Add(Widgets.Text(
                    db.ClubName(db.Players.Club[player]) + " · "
                    + db.Players.Age(player, db.Today) + " · "
                    + Positions.Name(db.Players.BestPosition(player)),
                    Theme.FontTiny, Theme.Gold));

                Label summary = Widgets.Text(report.Summary, Theme.FontSmall, Theme.Muted);
                summary.style.whiteSpace = WhiteSpace.Normal;
                block.Add(summary);

                block.Add(Widgets.Text("Strengths: " + report.Strengths, Theme.FontTiny, Theme.Positive));
                block.Add(Widgets.Text("Verdict: " + report.Verdict, Theme.FontTiny, Theme.Muted));

                VisualElement confidence = Widgets.Row(18f);
                confidence.Add(Widgets.Text("Confidence", Theme.FontTiny, Theme.Dim));
                confidence.Add(Widgets.Gap(6f));
                confidence.Add(Widgets.Meter(report.Confidence, Theme.Gold, 70f, 4f));
                block.Add(confidence);

                card.Add(block);
            }

            _list.Add(card);
        }
    }

    /// <summary>The club: finances, facilities, staff and board expectations.</summary>
    public sealed class ClubScreen : UIScreen
    {
        public override string Title { get { return "Club"; } }

        private ScrollView _list;

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            if (Context.World == null) return;

            _list.Clear();
            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            VisualElement finances = Widgets.Card("Finances");
            PlayerProfilePanel.AddPair(finances, "Balance", Money.Format(db.Clubs.Balance[club]));
            PlayerProfilePanel.AddPair(finances, "Weekly income",
                Money.Format(FinanceSystem.WeeklyIncome(db, club)));
            PlayerProfilePanel.AddPair(finances, "Weekly outgoings",
                Money.Format(FinanceSystem.WeeklyOutgoings(db, club)));

            long profit = FinanceSystem.ProjectedAnnualProfit(db, club);
            VisualElement projected = Widgets.Row(22f);
            Label label = Widgets.Text("Projected annual", Theme.FontSmall, Theme.Muted);
            label.style.flexGrow = 1f;
            projected.Add(label);
            projected.Add(Widgets.Text(Money.Format(profit), Theme.FontSmall,
                profit >= 0 ? Theme.Positive : Theme.Negative));
            finances.Add(projected);
            _list.Add(finances);

            VisualElement facilities = Widgets.Card("Facilities");
            facilities.Add(Widgets.AttributeRow("Training", db.Clubs.TrainingFacilities[club]));
            facilities.Add(Widgets.AttributeRow("Youth facilities", db.Clubs.YouthFacilities[club]));
            facilities.Add(Widgets.AttributeRow("Youth recruitment", db.Clubs.YouthRecruitment[club]));
            facilities.Add(Widgets.AttributeRow("Scouting range", db.Clubs.ScoutingRange[club]));
            _list.Add(facilities);

            VisualElement staff = Widgets.Card("Staff");
            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] != club) continue;

                VisualElement row = Widgets.Row(26f);
                Label role = Widgets.Text(StaffRoles.Names[db.Staff.Role[s]], Theme.FontTiny, Theme.Gold);
                role.style.width = Theme.S(140);
                row.Add(role);

                Label name = Widgets.Text(db.StaffName(s), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(Money.FormatWeekly(db.Staff.Wage[s]), Theme.FontTiny, Theme.Muted));
                staff.Add(row);
            }
            _list.Add(staff);
        }
    }

    /// <summary>The inbox: everything the world has generated, newest first.</summary>
    public sealed class InboxScreen : UIScreen
    {
        public override string Title { get { return "Inbox"; } }

        private ScrollView _list;

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void OnShown()
        {
            base.OnShown();
            if (Context.News != null) Context.News.MarkAllRead();
        }

        public override void Refresh()
        {
            if (Context.News == null) return;

            _list.Clear();
            NewsSystem news = Context.News;

            for (int i = 0; i < news.Items.Count && i < 80; i++)
            {
                NewsItem item = news.Items[i];

                VisualElement card = Widgets.Card();
                card.style.marginBottom = Theme.S(6);

                VisualElement header = Widgets.Row();
                Label headline = Widgets.Text(item.Headline, Theme.FontBody,
                    item.Important ? Theme.Gold : Theme.White, FontStyle.Bold);
                headline.style.flexGrow = 1f;
                headline.style.whiteSpace = WhiteSpace.Normal;
                header.Add(headline);

                header.Add(Widgets.Text(new GameDate(item.Date).ToShortString(),
                    Theme.FontTiny, Theme.Dim));
                card.Add(header);

                Label body = Widgets.Text(item.Body, Theme.FontSmall, Theme.Muted);
                body.style.whiteSpace = WhiteSpace.Normal;
                card.Add(body);

                if (item.Player >= 0)
                {
                    int player = item.Player;
                    card.Add(Widgets.LinkLabel("View " + Context.World.PlayerName(player),
                        Theme.FontTiny, () => Owner.OpenPlayerProfile(player), Theme.Gold));
                }

                _list.Add(card);
            }

            if (news.Items.Count == 0)
            {
                _list.Add(Widgets.Text("Your inbox is empty.", Theme.FontBody, Theme.Dim));
            }
        }
    }

    /// <summary>Global search across players, clubs, staff, competitions and nations.</summary>
    public sealed class SearchScreen : UIScreen
    {
        public override string Title { get { return "Search"; } }

        private TextField _field;
        private ScrollView _results;
        private readonly List<SearchHit> _hits = new List<SearchHit>(64);

        protected override void Build()
        {
            _field = new TextField();
            _field.style.height = Theme.S(Theme.MinTouchTarget);
            _field.style.fontSize = Theme.F(Theme.FontBody);
            _field.style.marginBottom = Theme.S(Theme.Gutter);
            _field.RegisterValueChangedCallback(e => RunSearch(e.newValue));
            Root.Add(_field);

            _results = Widgets.Scroll();
            Root.Add(_results);
        }

        private void RunSearch(string query)
        {
            _results.Clear();
            if (Context.World == null) return;

            Context.World.Search(query, 60, _hits);

            WorldDatabase db = Context.World;

            for (int i = 0; i < _hits.Count; i++)
            {
                SearchHit hit = _hits[i];
                string label;
                string detail;
                System.Action onClick;

                switch (hit.Kind)
                {
                    case SearchHitKind.Player:
                        label = db.PlayerName(hit.Index);
                        detail = Positions.Name(db.Players.BestPosition(hit.Index)) + " · "
                                 + db.ClubName(db.Players.Club[hit.Index]);
                        onClick = () => Owner.OpenPlayerProfile(hit.Index);
                        break;

                    case SearchHitKind.Club:
                        label = db.ClubName(hit.Index);
                        detail = db.CompetitionName(db.Clubs.League[hit.Index]);
                        onClick = () => Owner.OpenClubProfile(hit.Index);
                        break;

                    case SearchHitKind.Staff:
                        label = db.StaffName(hit.Index);
                        detail = StaffRoles.Names[db.Staff.Role[hit.Index]];
                        onClick = null;
                        break;

                    case SearchHitKind.Competition:
                        label = db.CompetitionName(hit.Index);
                        detail = "Competition";
                        onClick = null;
                        break;

                    default:
                        label = db.NationName(hit.Index);
                        detail = "Nation";
                        onClick = null;
                        break;
                }

                VisualElement row = Widgets.ListRow(i, onClick);

                Label name = Widgets.Text(label, Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(detail, Theme.FontTiny, Theme.Muted));
                _results.Add(row);
            }

            if (_hits.Count == 0 && !string.IsNullOrEmpty(query))
            {
                _results.Add(Widgets.Text("No matches.", Theme.FontSmall, Theme.Dim));
            }
        }

        public override void Refresh()
        {
            if (_field != null) RunSearch(_field.value);
        }
    }

    /// <summary>Graphics, audio and save options.</summary>
    public sealed class SettingsScreen : UIScreen
    {
        public override string Title { get { return "Settings"; } }

        private ScrollView _list;

        /// <summary>Raised when the manager changes graphics quality, so the presenter can react.</summary>
        public readonly Signal<int> OnQualityChanged = new Signal<int>();
        public readonly Signal OnSaveRequested = new Signal();

        protected override void Build()
        {
            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            _list.Clear();

            VisualElement graphics = Widgets.Card("Graphics");
            string[] levels = { "Low", "Medium", "High" };

            for (int i = 0; i < levels.Length; i++)
            {
                int level = i;
                bool active = QualitySettings.GetQualityLevel() == i;

                Button button = active
                    ? Widgets.PrimaryButton(levels[i], null)
                    : Widgets.SecondaryButton(levels[i], () =>
                    {
                        QualitySettings.SetQualityLevel(level, true);
                        OnQualityChanged.Raise(level);
                        Refresh();
                    });

                button.style.marginBottom = Theme.S(4);
                graphics.Add(button);
            }

            graphics.Add(Widgets.Text(
                "Lower settings reduce crowd density, stadium detail and model resolution. "
                + "The simulation is identical at every setting.",
                Theme.FontTiny, Theme.Muted));
            _list.Add(graphics);

            VisualElement save = Widgets.Card("Career");
            save.Add(Widgets.PrimaryButton("Save Career", () => OnSaveRequested.Raise()));
            _list.Add(save);

            VisualElement about = Widgets.Card("About");
            PlayerProfilePanel.AddPair(about, "Players", Context.World.Players.Count.ToString());
            PlayerProfilePanel.AddPair(about, "Clubs", Context.World.Clubs.Count.ToString());
            PlayerProfilePanel.AddPair(about, "Competitions", Context.World.Competitions.Count.ToString());
            PlayerProfilePanel.AddPair(about, "Nations", Context.World.Nations.Count.ToString());
            PlayerProfilePanel.AddPair(about, "World memory",
                (Context.World.ApproximateBytes() / (1024 * 1024)) + " MB");
            _list.Add(about);
        }
    }
}
