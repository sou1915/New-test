using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// Every cup the club is in: the group table while the group phase is running, the surviving
    /// field once it becomes a knockout, and the fixtures either way.
    ///
    /// The group table is rendered by the same code as a league table because a group *is* a small
    /// league — same standings type, same ordering, same tie-breaks.
    /// </summary>
    public sealed class CupsScreen : UIScreen
    {
        public override string Title { get { return "Cups"; } }

        private ScrollView _list;
        private readonly List<int> _competitions = new List<int>(8);
        private readonly List<int> _fixtures = new List<int>(16);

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

            db.CollectCompetitions(club, _competitions);

            bool any = false;
            for (int i = 0; i < _competitions.Count; i++)
            {
                int c = _competitions[i];
                if (!db.Competitions.IsKnockout(c)) continue;

                any = true;
                _list.Add(BuildCupCard(db, c, club));
            }

            if (!any)
            {
                _list.Add(Widgets.Text("The club is not in a cup competition.", Theme.FontBody, Theme.Dim));
            }
        }

        private VisualElement BuildCupCard(WorldDatabase db, int competition, int club)
        {
            CupState cup = db.CupFor(competition);
            VisualElement card = Widgets.Card(db.CompetitionName(competition));

            VisualElement header = Widgets.Row(24f);
            header.Add(Widgets.Text(cup == null ? "Not started" : cup.RoundName(), Theme.FontSmall,
                Theme.Gold, FontStyle.Bold));
            header.Add(Widgets.Spacer());

            if (cup != null)
            {
                string status = StatusFor(db, cup, club);
                header.Add(Widgets.Text(status, Theme.FontTiny,
                    cup.Winner == club ? Theme.Gold
                        : cup.Remaining.Contains(club) ? Theme.Positive : Theme.Negative));
            }

            card.Add(header);

            if (cup != null && cup.HasGroups)
            {
                LeagueStandings group = cup.GroupTableFor(club);
                if (group != null)
                {
                    int index = cup.GroupOf(club);
                    card.Add(Widgets.Gap(6f));
                    card.Add(Widgets.SectionHeading("Group " + CupState.GroupLabel(index)));
                    card.Add(BuildGroupTable(db, group, club, cup.QualifyPerGroup));
                }
            }

            if (cup != null && !cup.InGroupPhase && cup.Remaining.Count > 1)
            {
                card.Add(Widgets.Gap(6f));
                card.Add(Widgets.SectionHeading("Still In — " + cup.Remaining.Count + " clubs"));
                card.Add(BuildRemaining(db, cup, club));
            }

            card.Add(Widgets.Gap(6f));
            card.Add(Widgets.SectionHeading("Fixtures"));
            card.Add(BuildFixtures(db, competition, club));

            return card;
        }

        private static string StatusFor(WorldDatabase db, CupState cup, int club)
        {
            if (cup.Winner == club) return "Winners";
            if (cup.Winner >= 0) return "Won by " + db.ClubName(cup.Winner);
            if (cup.InGroupPhase)
            {
                LeagueStandings group = cup.GroupTableFor(club);
                if (group == null) return "Not involved";
                int position = group.PositionOf(club);
                return position <= cup.QualifyPerGroup ? "Qualifying position" : "Outside qualification";
            }
            return cup.Remaining.Contains(club) ? "Through" : "Eliminated";
        }

        private VisualElement BuildGroupTable(WorldDatabase db, LeagueStandings table, int club,
            int qualify)
        {
            VisualElement wrapper = Widgets.Column();

            VisualElement header = Widgets.Row(24f);
            AddHeaderCell(header, "#", 26f);
            AddHeaderCell(header, "Club", 0f);
            AddHeaderCell(header, "P", 30f);
            AddHeaderCell(header, "W", 30f);
            AddHeaderCell(header, "D", 30f);
            AddHeaderCell(header, "L", 30f);
            AddHeaderCell(header, "GD", 40f);
            AddHeaderCell(header, "Pts", 40f);
            wrapper.Add(header);

            for (int position = 1; position <= table.Size; position++)
            {
                int rowClub = table.ClubAtPosition(position);
                if (rowClub < 0) continue;

                int slot = table.SlotOf(rowClub);
                bool mine = rowClub == club;

                VisualElement row = Widgets.ListRow(position, () => Owner.OpenClubProfile(rowClub));
                if (mine) row.style.backgroundColor = Theme.CharcoalLighter;

                AddCell(row, position.ToString(), 26f,
                    position <= qualify ? Theme.Positive : Theme.Muted);

                Label name = Widgets.Text(db.ClubName(rowClub), Theme.FontSmall,
                    mine ? Theme.Gold : Theme.White, mine ? FontStyle.Bold : FontStyle.Normal);
                name.style.flexGrow = 1f;
                row.Add(name);

                AddCell(row, table.Played[slot].ToString(), 30f, Theme.Muted);
                AddCell(row, table.Won[slot].ToString(), 30f, Theme.Muted);
                AddCell(row, table.Drawn[slot].ToString(), 30f, Theme.Muted);
                AddCell(row, table.Lost[slot].ToString(), 30f, Theme.Muted);

                int gd = table.GoalDifference(slot);
                AddCell(row, (gd > 0 ? "+" : "") + gd, 40f,
                    gd > 0 ? Theme.Positive : gd < 0 ? Theme.Negative : Theme.Muted);

                AddCell(row, table.Points[slot].ToString(), 40f, Theme.White);
                wrapper.Add(row);
            }

            return wrapper;
        }

        private VisualElement BuildRemaining(WorldDatabase db, CupState cup, int club)
        {
            VisualElement wrapper = Widgets.Column();

            for (int i = 0; i < cup.Remaining.Count; i++)
            {
                int rowClub = cup.Remaining[i];
                bool mine = rowClub == club;

                VisualElement row = Widgets.ListRow(i, () => Owner.OpenClubProfile(rowClub));
                if (mine) row.style.backgroundColor = Theme.CharcoalLighter;

                Label name = Widgets.Text(db.ClubName(rowClub), Theme.FontSmall,
                    mine ? Theme.Gold : Theme.White, mine ? FontStyle.Bold : FontStyle.Normal);
                name.style.flexGrow = 1f;
                row.Add(name);

                Label nation = Widgets.Text(db.NationName(db.Clubs.Nation[rowClub]), Theme.FontTiny,
                    Theme.Dim);
                nation.style.width = Theme.S(120);
                row.Add(nation);

                wrapper.Add(row);
            }

            return wrapper;
        }

        private VisualElement BuildFixtures(WorldDatabase db, int competition, int club)
        {
            VisualElement wrapper = Widgets.Column();

            _fixtures.Clear();
            for (int i = 0; i < db.Fixtures.Count && _fixtures.Count < 12; i++)
            {
                Fixture f = db.Fixtures[i];
                if (f.Competition != competition || !f.InvolvesClub(club)) continue;
                _fixtures.Add(i);
            }

            if (_fixtures.Count == 0)
            {
                wrapper.Add(Widgets.Text("No fixtures scheduled yet.", Theme.FontSmall, Theme.Dim));
                return wrapper;
            }

            CupState cup = db.CupFor(competition);

            for (int i = 0; i < _fixtures.Count; i++)
            {
                Fixture f = db.Fixtures[_fixtures[i]];
                int opponent = f.Opponent(club);

                VisualElement row = Widgets.ListRow(i, () => Owner.OpenClubProfile(opponent));

                Label date = Widgets.Text(new GameDate(f.Date).ToDayMonthString(), Theme.FontTiny,
                    Theme.Dim);
                date.style.width = Theme.S(56);
                row.Add(date);

                Label round = Widgets.Text(RoundLabel(cup, f.Round), Theme.FontTiny, Theme.Muted);
                round.style.width = Theme.S(90);
                row.Add(round);

                Label venue = Widgets.Text(f.IsHomeFor(club) ? "H" : "A", Theme.FontTiny, Theme.Gold,
                    FontStyle.Bold);
                venue.style.width = Theme.S(18);
                row.Add(venue);

                Label name = Widgets.Text(db.ClubName(opponent), Theme.FontSmall, Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                if (f.Played)
                {
                    int mine = f.IsHomeFor(club) ? f.HomeGoals : f.AwayGoals;
                    int theirs = f.IsHomeFor(club) ? f.AwayGoals : f.HomeGoals;

                    string text = mine + " - " + theirs;
                    if (f.PenaltyWinner >= 0) text += f.PenaltyWinner == club ? " (p)" : " (P)";

                    Label score = Widgets.Text(text, Theme.FontSmall,
                        mine > theirs ? Theme.Positive
                            : mine == theirs ? Theme.Neutral : Theme.Negative,
                        FontStyle.Bold);
                    score.style.width = Theme.S(62);
                    score.style.unityTextAlign = TextAnchor.MiddleRight;
                    row.Add(score);
                }
                else
                {
                    Label pending = Widgets.Text("—", Theme.FontSmall, Theme.Dim);
                    pending.style.width = Theme.S(62);
                    pending.style.unityTextAlign = TextAnchor.MiddleRight;
                    row.Add(pending);
                }

                wrapper.Add(row);
            }

            return wrapper;
        }

        /// <summary>"MD3" during a group phase, otherwise the knockout round's name.</summary>
        private static string RoundLabel(CupState cup, int round)
        {
            if (cup == null) return "Round " + round;
            if (cup.IsGroupFixture(round)) return "Matchday " + round;

            int fromEnd = cup.TotalRounds - round;
            if (fromEnd == 0) return "Final";
            if (fromEnd == 1) return "Semi-Final";
            if (fromEnd == 2) return "Quarter-Final";
            if (fromEnd == 3) return "Round of 16";
            return "Round " + (round - cup.GroupRounds);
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
}
