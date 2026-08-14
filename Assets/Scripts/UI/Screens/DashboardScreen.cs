using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The home screen: next match, form, table position, medical room, results, news and board
    /// confidence, all visible without scrolling on a landscape phone.
    ///
    /// Information density is the point. A management game's home screen that shows three things
    /// and a large photograph is a worse home screen than one that shows twelve things you can act
    /// on, which is why this is laid out as three columns of compact cards.
    /// </summary>
    public sealed class DashboardScreen : UIScreen
    {
        public override string Title { get { return "Home"; } }

        private VisualElement _nextMatchCard;
        private VisualElement _formCard;
        private VisualElement _tableCard;
        private VisualElement _medicalCard;
        private VisualElement _newsCard;
        private VisualElement _boardCard;

        private readonly List<int> _scratch = new List<int>(16);

        protected override void Build()
        {
            ScrollView scroll = Widgets.Scroll();
            Root.Add(scroll);

            VisualElement columns = Widgets.Row();
            columns.style.alignItems = Align.FlexStart;
            scroll.Add(columns);

            VisualElement left = Column(1.1f);
            VisualElement middle = Column(1f);
            VisualElement right = Column(1f);

            columns.Add(left);
            columns.Add(Widgets.Gap(Theme.Gutter));
            columns.Add(middle);
            columns.Add(Widgets.Gap(Theme.Gutter));
            columns.Add(right);

            _nextMatchCard = Widgets.Card("Next Match");
            _formCard = Widgets.Card("Recent Form");
            _tableCard = Widgets.Card("League Position");
            _medicalCard = Widgets.Card("Medical Centre");
            _newsCard = Widgets.Card("News");
            _boardCard = Widgets.Card("Board & Supporters");

            left.Add(_nextMatchCard);
            left.Add(_formCard);
            middle.Add(_tableCard);
            middle.Add(_medicalCard);
            right.Add(_newsCard);
            right.Add(_boardCard);
        }

        private static VisualElement Column(float grow)
        {
            VisualElement column = Widgets.Column();
            column.style.flexGrow = grow;
            column.style.flexBasis = 0f;
            return column;
        }

        public override void Refresh()
        {
            if (Context == null || Context.World == null) return;

            BuildNextMatch();
            BuildForm();
            BuildTable();
            BuildMedical();
            BuildNews();
            BuildBoard();
        }

        private static void ClearBody(VisualElement card)
        {
            // Index 0 is the section heading, which is static.
            while (card.childCount > 1) card.RemoveAt(1);
        }

        private void BuildNextMatch()
        {
            ClearBody(_nextMatchCard);

            WorldDatabase db = Context.World;
            int club = Context.ClubId;
            int index = db.NextFixtureFor(club);

            if (index < 0)
            {
                _nextMatchCard.Add(Widgets.Text("No fixtures scheduled.", Theme.FontBody, Theme.Muted));
                return;
            }

            Fixture f = db.Fixtures[index];
            int opponent = f.Opponent(club);
            bool home = f.IsHomeFor(club);

            VisualElement header = Widgets.Row();
            header.Add(Widgets.LinkLabel(db.ClubName(opponent), Theme.FontLarge,
                () => Owner.OpenClubProfile(opponent), Theme.White));
            _nextMatchCard.Add(header);

            _nextMatchCard.Add(Widgets.Text(
                (home ? "Home" : "Away") + " · " + db.CompetitionName(f.Competition),
                Theme.FontSmall, Theme.Gold));

            _nextMatchCard.Add(Widgets.Text(new GameDate(f.Date).ToLongString(),
                Theme.FontSmall, Theme.Muted));

            _nextMatchCard.Add(Widgets.Divider());

            // Opponent's form and standing, which is what a manager actually wants here.
            VisualElement stats = Widgets.Row();
            stats.Add(Widgets.Stat("Their position", Ordinal(db.LeaguePositionOf(opponent))));
            stats.Add(Widgets.Stat("Reputation", db.Clubs.Reputation[opponent].ToString()));
            _nextMatchCard.Add(stats);

            _nextMatchCard.Add(Widgets.Gap(6f));
            _nextMatchCard.Add(Widgets.FormStrip(db.RecentForm(opponent, 5)));

            if (db.Clubs.AreRivals(club, opponent))
            {
                _nextMatchCard.Add(Widgets.Gap(6f));
                _nextMatchCard.Add(Widgets.Badge("DERBY", Theme.Gold, Theme.Black));
            }
        }

        private void BuildForm()
        {
            ClearBody(_formCard);

            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            _formCard.Add(Widgets.FormStrip(db.RecentForm(club, 6)));
            _formCard.Add(Widgets.Gap(8f));

            db.CollectRecentResults(club, 5, _scratch);

            for (int i = 0; i < _scratch.Count; i++)
            {
                Fixture f = db.Fixtures[_scratch[i]];
                int opponent = f.Opponent(club);
                int mine = f.IsHomeFor(club) ? f.HomeGoals : f.AwayGoals;
                int theirs = f.IsHomeFor(club) ? f.AwayGoals : f.HomeGoals;

                VisualElement row = Widgets.Row(24f);

                Label score = Widgets.Text(mine + "-" + theirs, Theme.FontSmall,
                    mine > theirs ? Theme.Positive : mine == theirs ? Theme.Neutral : Theme.Negative,
                    FontStyle.Bold);
                score.style.width = Theme.S(34);
                row.Add(score);

                row.Add(Widgets.LinkLabel(db.ClubShortName(opponent) + " " + db.ClubName(opponent),
                    Theme.FontSmall, () => Owner.OpenClubProfile(opponent), Theme.Muted));

                _formCard.Add(row);
            }

            if (_scratch.Count == 0)
            {
                _formCard.Add(Widgets.Text("No matches played yet.", Theme.FontSmall, Theme.Dim));
            }
        }

        private void BuildTable()
        {
            ClearBody(_tableCard);

            WorldDatabase db = Context.World;
            int club = Context.ClubId;
            int league = db.LeagueOf(club);
            LeagueStandings table = db.StandingsFor(league);

            if (table == null)
            {
                _tableCard.Add(Widgets.Text("No league data.", Theme.FontSmall, Theme.Dim));
                return;
            }

            _tableCard.Add(Widgets.Text(db.CompetitionName(league), Theme.FontSmall, Theme.Gold));
            _tableCard.Add(Widgets.Gap(4f));

            int position = table.PositionOf(club);

            // Show the club's neighbourhood in the table rather than the whole thing.
            int first = MathX.Clamp(position - 2, 1, MathX.Max(1, table.Size - 4));
            int last = MathX.Min(table.Size, first + 4);

            for (int p = first; p <= last; p++)
            {
                int rowClub = table.ClubAtPosition(p);
                if (rowClub < 0) continue;

                int slot = table.SlotOf(rowClub);
                bool isMine = rowClub == club;

                VisualElement row = Widgets.Row(24f);
                if (isMine) row.style.backgroundColor = Theme.CharcoalLighter;

                Label pos = Widgets.Text(p.ToString(), Theme.FontSmall,
                    isMine ? Theme.Gold : Theme.Muted, FontStyle.Bold);
                pos.style.width = Theme.S(22);
                row.Add(pos);

                Label name = Widgets.LinkLabel(db.ClubName(rowClub), Theme.FontSmall,
                    () => Owner.OpenClubProfile(rowClub), isMine ? Theme.White : Theme.Muted);
                name.style.flexGrow = 1f;
                row.Add(name);

                Label played = Widgets.Text(table.Played[slot].ToString(), Theme.FontSmall, Theme.Dim);
                played.style.width = Theme.S(24);
                played.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(played);

                Label points = Widgets.Text(table.Points[slot].ToString(), Theme.FontSmall,
                    isMine ? Theme.Gold : Theme.White, FontStyle.Bold);
                points.style.width = Theme.S(28);
                points.style.unityTextAlign = TextAnchor.MiddleRight;
                row.Add(points);

                _tableCard.Add(row);
            }
        }

        private void BuildMedical()
        {
            ClearBody(_medicalCard);

            WorldDatabase db = Context.World;
            List<int> squad = db.Clubs.Squad[Context.ClubId];
            int shown = 0;

            for (int i = 0; i < squad.Count && shown < 5; i++)
            {
                int p = squad[i];
                if (db.Players.Injury[p] == (byte)InjuryType.None && db.Players.Suspension[p] == 0) continue;

                VisualElement row = Widgets.Row(26f);

                int player = p;
                Label name = Widgets.LinkLabel(db.PlayerShortName(p), Theme.FontSmall,
                    () => Owner.OpenPlayerProfile(player), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                if (db.Players.Suspension[p] > 0)
                {
                    row.Add(Widgets.Badge("BAN " + db.Players.Suspension[p], Theme.Negative, Theme.White));
                }
                else
                {
                    string detail = Injuries.Name((InjuryType)db.Players.Injury[p]);
                    Label injury = Widgets.Text(detail + " · " + db.Players.InjuryDays[p] + "d",
                        Theme.FontTiny, Theme.Warning);
                    row.Add(injury);
                }

                _medicalCard.Add(row);
                shown++;
            }

            if (shown == 0)
            {
                _medicalCard.Add(Widgets.Text("No injuries or suspensions.", Theme.FontSmall, Theme.Positive));
            }
        }

        private void BuildNews()
        {
            ClearBody(_newsCard);

            NewsSystem news = Context.News;
            if (news == null) return;

            int shown = 0;
            for (int i = 0; i < news.Items.Count && shown < 6; i++)
            {
                NewsItem item = news.Items[i];

                VisualElement row = Widgets.Column();
                row.style.marginBottom = Theme.S(6);

                Label headline = Widgets.Text(item.Headline, Theme.FontSmall,
                    item.Important ? Theme.Gold : Theme.White);
                headline.style.whiteSpace = WhiteSpace.Normal;
                row.Add(headline);

                Label date = Widgets.Text(new GameDate(item.Date).ToDayMonthString(),
                    Theme.FontTiny, Theme.Dim);
                row.Add(date);

                _newsCard.Add(row);
                shown++;
            }

            if (shown == 0)
            {
                _newsCard.Add(Widgets.Text("Nothing to report.", Theme.FontSmall, Theme.Dim));
            }
        }

        private void BuildBoard()
        {
            ClearBody(_boardCard);

            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            _boardCard.Add(Widgets.Text(
                BoardExpectations.Names[db.Clubs.BoardExpectation[club]],
                Theme.FontSmall, Theme.White));

            _boardCard.Add(Widgets.Gap(8f));

            AddConfidence("Board", db.Clubs.BoardConfidence[club]);
            AddConfidence("Supporters", db.Clubs.FanConfidence[club]);

            RelationshipSystem relationships = Context.Relationships;
            if (relationships != null)
            {
                float chemistry = relationships.Chemistry(db, club);
                AddConfidence("Dressing room", MathX.RoundToInt(chemistry * 100f));

                Label mood = Widgets.Text(RelationshipSystem.DescribeChemistry(chemistry),
                    Theme.FontTiny, Theme.Muted);
                mood.style.whiteSpace = WhiteSpace.Normal;
                _boardCard.Add(mood);
            }

            _boardCard.Add(Widgets.Divider());

            VisualElement money = Widgets.Row();
            money.Add(Widgets.Stat("Transfer budget", Money.Format(db.Clubs.TransferBudget[club]), Theme.Gold));
            money.Add(Widgets.Stat("Wage room",
                Money.Format(db.Clubs.WageBudget[club] - db.Clubs.WageSpend[club]),
                db.Clubs.WageSpend[club] > db.Clubs.WageBudget[club] ? Theme.Negative : Theme.White));
            _boardCard.Add(money);
        }

        private void AddConfidence(string label, int value)
        {
            VisualElement row = Widgets.Row(22f);

            Label name = Widgets.Text(label, Theme.FontSmall, Theme.Muted);
            name.style.width = Theme.S(80);
            row.Add(name);

            row.Add(Widgets.Meter(value / 100f, Theme.ValueColour(value), 90f));
            row.Add(Widgets.Gap(6f));
            row.Add(Widgets.Text(value + "%", Theme.FontSmall, Theme.ValueColour(value)));

            _boardCard.Add(row);
        }

        private static string Ordinal(int value)
        {
            if (value <= 0) return "—";
            int lastTwo = value % 100;
            if (lastTwo >= 11 && lastTwo <= 13) return value + "th";
            switch (value % 10)
            {
                case 1: return value + "st";
                case 2: return value + "nd";
                case 3: return value + "rd";
                default: return value + "th";
            }
        }
    }
}
