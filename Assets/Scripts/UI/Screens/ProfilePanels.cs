using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The player profile, opened from any name anywhere in the game.
    ///
    /// It is an overlay rather than a screen so that tapping a name never loses the manager's
    /// place — he can check a striker's fitness from the middle of a tactics change and come back
    /// to exactly where he was.
    /// </summary>
    public static class PlayerProfilePanel
    {
        public static VisualElement Build(GameContext context, GameUI ui, int player)
        {
            WorldDatabase db = context.World;

            VisualElement panel = Panel();

            panel.Add(BuildHeader(db, ui, player));

            ScrollView body = Widgets.Scroll();
            body.style.flexGrow = 1f;
            panel.Add(body);

            VisualElement columns = Widgets.Row();
            columns.style.alignItems = Align.FlexStart;
            body.Add(columns);

            columns.Add(BuildAttributesColumn(db, player));
            columns.Add(Widgets.Gap(Theme.Gutter));
            columns.Add(BuildProfileColumn(db, player));
            columns.Add(Widgets.Gap(Theme.Gutter));
            columns.Add(BuildCareerColumn(context, ui, player));

            return panel;
        }

        internal static VisualElement Panel()
        {
            VisualElement panel = Widgets.Column();
            panel.style.width = Length.Percent(88f);
            panel.style.height = Length.Percent(90f);
            panel.style.backgroundColor = Theme.Black;
            Widgets.SetBorderRadius(panel, 8f);
            Widgets.SetBorderWidth(panel, 1f);
            Widgets.SetBorderColor(panel, Theme.Gold);
            Widgets.SetPadding(panel, 14f);
            return panel;
        }

        private static VisualElement BuildHeader(WorldDatabase db, GameUI ui, int player)
        {
            VisualElement header = Widgets.Row(Theme.HeaderHeight);

            VisualElement identity = Widgets.Column();
            identity.style.flexGrow = 1f;

            identity.Add(Widgets.Text(db.PlayerName(player), Theme.FontTitle, Theme.White, FontStyle.Bold));

            int club = db.Players.Club[player];
            string clubName = club >= 0 ? db.ClubName(club) : "Free agent";

            VisualElement subtitle = Widgets.Row();
            subtitle.Add(Widgets.Text(
                Positions.FullName(db.Players.BestPosition(player)) + " · "
                + db.Players.Age(player, db.Today) + " · "
                + db.NationName(db.Players.Nation[player]) + " · ",
                Theme.FontSmall, Theme.Muted));

            subtitle.Add(Widgets.LinkLabel(clubName, Theme.FontSmall,
                club >= 0 ? (System.Action)(() => ui.OpenClubProfile(club)) : null, Theme.Gold));

            identity.Add(subtitle);
            header.Add(identity);

            Button close = Widgets.SecondaryButton("Close", ui.PopOverlay);
            close.style.width = Theme.S(90);
            header.Add(close);

            return header;
        }

        private static VisualElement BuildAttributesColumn(WorldDatabase db, int player)
        {
            VisualElement column = Widgets.Column();
            column.style.flexGrow = 1.2f;
            column.style.flexBasis = 0f;

            bool keeper = db.Players.BestPosition(player) == Position.GK;

            column.Add(AttributeGroup(db, player, "Technical", Attr.TechnicalStart, Attr.TechnicalEnd));
            column.Add(AttributeGroup(db, player, "Mental", Attr.MentalStart, Attr.MentalEnd));
            column.Add(AttributeGroup(db, player, "Physical", Attr.PhysicalStart, Attr.PhysicalEnd));

            if (keeper)
            {
                column.Add(AttributeGroup(db, player, "Goalkeeping",
                    Attr.GoalkeepingStart, Attr.GoalkeepingEnd));
            }

            return column;
        }

        private static VisualElement AttributeGroup(WorldDatabase db, int player, string heading,
            int from, int to)
        {
            VisualElement card = Widgets.Card(heading);
            for (int a = from; a < to; a++)
            {
                card.Add(Widgets.AttributeRow(Attr.Name(a), db.Players.GetAttr(player, a)));
            }
            return card;
        }

        private static VisualElement BuildProfileColumn(WorldDatabase db, int player)
        {
            VisualElement column = Widgets.Column();
            column.style.flexGrow = 1f;
            column.style.flexBasis = 0f;

            VisualElement condition = Widgets.Card("Condition");
            AddMeterRow(condition, "Fitness", db.Players.Condition[player]);
            AddMeterRow(condition, "Sharpness", db.Players.Sharpness[player]);
            AddMeterRow(condition, "Morale", db.Players.Morale[player]);
            AddMeterRow(condition, "Form", db.Players.Form[player]);

            if (db.Players.Injury[player] != (byte)InjuryType.None)
            {
                condition.Add(Widgets.Divider());
                condition.Add(Widgets.Text(
                    Injuries.Name((InjuryType)db.Players.Injury[player])
                    + " — " + db.Players.InjuryDays[player] + " days remaining",
                    Theme.FontSmall, Theme.Negative));
            }
            column.Add(condition);

            VisualElement contract = Widgets.Card("Contract");
            AddPair(contract, "Wage", Money.FormatWeekly(db.Players.Wage[player]));
            AddPair(contract, "Expires", new GameDate(db.Players.ContractExpiry[player]).ToShortString());
            AddPair(contract, "Value", Money.Format(db.Players.Value[player]));
            AddPair(contract, "Squad status", db.Players.Status[player] < 6
                ? StatusName((SquadStatus)db.Players.Status[player]) : "—");
            if (db.Players.ReleaseClause[player] > 0)
            {
                AddPair(contract, "Release clause", Money.Format(db.Players.ReleaseClause[player]));
            }
            column.Add(contract);

            VisualElement personality = Widgets.Card("Personality");
            int flags = db.Players.TraitFlags[player];
            int shown = 0;
            for (int i = 0; i < Traits.All.Length && shown < 5; i++)
            {
                if ((flags & (int)Traits.All[i]) == 0) continue;

                personality.Add(Widgets.Text(Traits.Name(Traits.All[i]), Theme.FontSmall, Theme.Gold));
                Label describe = Widgets.Text(Traits.Describe(Traits.All[i]), Theme.FontTiny, Theme.Muted);
                describe.style.whiteSpace = WhiteSpace.Normal;
                describe.style.marginBottom = Theme.S(5);
                personality.Add(describe);
                shown++;
            }
            if (shown == 0) personality.Add(Widgets.Text("Unremarkable.", Theme.FontSmall, Theme.Dim));
            column.Add(personality);

            VisualElement positions = Widgets.Card("Positions");
            for (int p = 0; p < Positions.Count; p++)
            {
                int rating = db.Players.GetPositionRating(player, (Position)p);
                if (rating < 8) continue;
                positions.Add(Widgets.AttributeRow(Positions.FullName((Position)p), rating));
            }
            column.Add(positions);

            return column;
        }

        /// <summary>
        /// Who this player gets on with. Shown on the profile rather than a screen of its own,
        /// because the question a manager asks is always "who will selling him upset?".
        /// </summary>
        private static VisualElement BuildRelationshipsCard(GameContext context, GameUI ui, int player)
        {
            VisualElement card = Widgets.Card("Dressing Room");

            RelationshipSystem relationships = context.Relationships;
            if (relationships == null)
            {
                card.Add(Widgets.Text("No dressing-room data.", Theme.FontSmall, Theme.Dim));
                return card;
            }

            List<int> bonds = new List<int>(12);
            relationships.Collect(player, bonds);

            int shown = 0;
            for (int i = 0; i < bonds.Count && shown < 6; i++)
            {
                Relationship bond = relationships.Get(bonds[i]);

                // Passing acquaintances are noise; only report bonds that mean something.
                if (bond.Strength > -25 && bond.Strength < 30
                    && bond.Kind != (byte)RelationshipKind.Mentor) continue;

                int other = bond.Other(player);
                VisualElement row = Widgets.Row(24f);

                Label name = Widgets.LinkLabel(context.World.PlayerName(other), Theme.FontSmall,
                    () => ui.OpenPlayerProfile(other), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                string label = RelationshipSystem.KindName((RelationshipKind)bond.Kind);
                if (bond.Kind == (byte)RelationshipKind.Mentor)
                {
                    label = bond.A == player ? "Mentors him" : "Mentored by";
                }

                Color colour = bond.Strength >= 30 ? Theme.Positive
                    : bond.Strength <= -25 ? Theme.Negative : Theme.Muted;

                row.Add(Widgets.Text(label, Theme.FontTiny, colour));
                card.Add(row);
                shown++;
            }

            if (shown == 0)
            {
                card.Add(Widgets.Text("No strong bonds either way.", Theme.FontSmall, Theme.Dim));
            }

            return card;
        }

        private static VisualElement BuildCareerColumn(GameContext context, GameUI ui, int player)
        {
            WorldDatabase db = context.World;

            VisualElement column = Widgets.Column();
            column.style.flexGrow = 1f;
            column.style.flexBasis = 0f;

            VisualElement season = Widgets.Card("This Season");
            VisualElement seasonStats = Widgets.Row();
            seasonStats.style.flexWrap = Wrap.Wrap;
            seasonStats.Add(Widgets.Stat("Apps",
                (db.Players.SeasonApps[player] + db.Players.SeasonSubApps[player]).ToString()));
            seasonStats.Add(Widgets.Stat("Goals", db.Players.SeasonGoals[player].ToString(), Theme.Gold));
            seasonStats.Add(Widgets.Stat("Assists", db.Players.SeasonAssists[player].ToString()));
            float rating = db.Players.AverageRating(player);
            seasonStats.Add(Widgets.Stat("Avg", rating > 0.1f ? rating.ToString("0.00") : "—"));
            season.Add(seasonStats);

            VisualElement discipline = Widgets.Row();
            discipline.Add(Widgets.Stat("Yellow", db.Players.SeasonYellow[player].ToString(), Theme.Warning));
            discipline.Add(Widgets.Stat("Red", db.Players.SeasonRed[player].ToString(), Theme.Negative));
            discipline.Add(Widgets.Stat("Minutes", db.Players.SeasonMinutes[player].ToString()));
            season.Add(discipline);
            column.Add(season);

            VisualElement career = Widgets.Card("Career");
            AddPair(career, "Appearances", db.Players.CareerApps[player].ToString());
            AddPair(career, "Goals", db.Players.CareerGoals[player].ToString());
            AddPair(career, "Assists", db.Players.CareerAssists[player].ToString());
            AddPair(career, "Trophies", db.Players.CareerTrophies[player].ToString());
            column.Add(career);

            column.Add(BuildDevelopmentGraph(db, player));
            column.Add(BuildRelationshipsCard(context, ui, player));

            VisualElement history = Widgets.Card("History");
            List<CareerSpell> spells = new List<CareerSpell>(12);
            db.Careers.Collect(db.Players, player, spells);

            if (spells.Count == 0)
            {
                history.Add(Widgets.Text("No completed seasons yet.", Theme.FontSmall, Theme.Dim));
            }

            for (int i = 0; i < spells.Count && i < 8; i++)
            {
                CareerSpell spell = spells[i];
                int spellClub = spell.Club;

                VisualElement row = Widgets.Row(24f);

                Label year = Widgets.Text(spell.SeasonStartYear + "/"
                    + ((spell.SeasonStartYear + 1) % 100).ToString("00"), Theme.FontTiny, Theme.Dim);
                year.style.width = Theme.S(52);
                row.Add(year);

                Label clubLabel = Widgets.LinkLabel(db.ClubShortName(spellClub), Theme.FontSmall,
                    spellClub >= 0 ? (System.Action)(() => ui.OpenClubProfile(spellClub)) : null,
                    Theme.Muted);
                clubLabel.style.flexGrow = 1f;
                row.Add(clubLabel);

                row.Add(Widgets.Text(spell.Apps + " app", Theme.FontTiny, Theme.Muted));
                row.Add(Widgets.Gap(6f));
                row.Add(Widgets.Text(spell.Goals + "g", Theme.FontTiny, Theme.Gold));

                history.Add(row);
            }
            column.Add(history);

            return column;
        }

        /// <summary>
        /// Ability over the player's career, drawn as bars from the archived season records. Real
        /// data rather than decoration: each bar is that season's end-of-year ability.
        /// </summary>
        private static VisualElement BuildDevelopmentGraph(WorldDatabase db, int player)
        {
            VisualElement card = Widgets.Card("Development");

            List<CareerSpell> spells = new List<CareerSpell>(16);
            db.Careers.Collect(db.Players, player, spells);

            if (spells.Count < 2)
            {
                card.Add(Widgets.Text("Not enough history to chart yet.", Theme.FontSmall, Theme.Dim));
                return card;
            }

            VisualElement chart = Widgets.Row();
            chart.style.height = Theme.S(70);
            chart.style.alignItems = Align.FlexEnd;

            int maxAbility = 1;
            for (int i = 0; i < spells.Count; i++)
            {
                if (spells[i].Ability > maxAbility) maxAbility = spells[i].Ability;
            }
            if (db.Players.CurrentAbility[player] > maxAbility) maxAbility = db.Players.CurrentAbility[player];

            // Oldest on the left.
            for (int i = spells.Count - 1; i >= 0; i--)
            {
                chart.Add(Bar(spells[i].Ability / (float)maxAbility, Theme.GoldDim));
            }
            chart.Add(Bar(db.Players.CurrentAbility[player] / (float)maxAbility, Theme.Gold));

            card.Add(chart);
            card.Add(Widgets.Text(spells[spells.Count - 1].SeasonStartYear + " to now",
                Theme.FontTiny, Theme.Dim));
            return card;
        }

        private static VisualElement Bar(float fraction, Color colour)
        {
            VisualElement bar = new VisualElement();
            bar.style.width = Theme.S(12);
            bar.style.marginRight = Theme.S(3);
            bar.style.height = Length.Percent(Mathf.Clamp01(fraction) * 100f);
            bar.style.backgroundColor = colour;
            return bar;
        }

        internal static void AddPair(VisualElement parent, string label, string value)
        {
            VisualElement row = Widgets.Row(22f);

            Label name = Widgets.Text(label, Theme.FontSmall, Theme.Muted);
            name.style.flexGrow = 1f;
            row.Add(name);

            row.Add(Widgets.Text(value, Theme.FontSmall, Theme.White));
            parent.Add(row);
        }

        private static void AddMeterRow(VisualElement parent, string label, int value)
        {
            VisualElement row = Widgets.Row(22f);

            Label name = Widgets.Text(label, Theme.FontSmall, Theme.Muted);
            name.style.width = Theme.S(78);
            row.Add(name);

            row.Add(Widgets.Meter(value / 100f, Theme.ValueColour(value), 80f));
            row.Add(Widgets.Gap(6f));
            row.Add(Widgets.Text(value + "%", Theme.FontTiny, Theme.ValueColour(value)));

            parent.Add(row);
        }

        private static string StatusName(SquadStatus status)
        {
            switch (status)
            {
                case SquadStatus.Star: return "Star player";
                case SquadStatus.Important: return "Important player";
                case SquadStatus.Rotation: return "Rotation";
                case SquadStatus.Squad: return "Squad player";
                case SquadStatus.Fringe: return "Fringe";
                default: return "Youth";
            }
        }
    }

    /// <summary>The club overlay: standing, squad, finances, rivals and honours.</summary>
    public static class ClubProfilePanel
    {
        public static VisualElement Build(GameContext context, GameUI ui, int club)
        {
            WorldDatabase db = context.World;
            VisualElement panel = PlayerProfilePanel.Panel();

            VisualElement header = Widgets.Row(Theme.HeaderHeight);
            VisualElement identity = Widgets.Column();
            identity.style.flexGrow = 1f;
            identity.Add(Widgets.Text(db.ClubName(club), Theme.FontTitle, Theme.White, FontStyle.Bold));
            identity.Add(Widgets.Text(
                db.CompetitionName(db.Clubs.League[club]) + " · "
                + db.NationName(db.Clubs.Nation[club]) + " · founded "
                + db.Clubs.FoundedYear[club], Theme.FontSmall, Theme.Muted));
            header.Add(identity);

            Button close = Widgets.SecondaryButton("Close", ui.PopOverlay);
            close.style.width = Theme.S(90);
            header.Add(close);
            panel.Add(header);

            ScrollView body = Widgets.Scroll();
            panel.Add(body);

            VisualElement columns = Widgets.Row();
            columns.style.alignItems = Align.FlexStart;
            body.Add(columns);

            // Overview
            VisualElement left = Widgets.Column();
            left.style.flexGrow = 1f;
            left.style.flexBasis = 0f;

            VisualElement overview = Widgets.Card("Overview");
            PlayerProfilePanel.AddPair(overview, "League position",
                db.LeaguePositionOf(club).ToString());
            PlayerProfilePanel.AddPair(overview, "Reputation", db.Clubs.Reputation[club].ToString());
            PlayerProfilePanel.AddPair(overview, "Stadium",
                db.Names.Get(db.Clubs.StadiumName[club]) + " (" + db.Clubs.StadiumCapacity[club] + ")");
            PlayerProfilePanel.AddPair(overview, "Manager",
                db.Clubs.ManagerId[club] >= 0 ? db.StaffName(db.Clubs.ManagerId[club]) : "Vacant");
            PlayerProfilePanel.AddPair(overview, "Balance", Money.Format(db.Clubs.Balance[club]));
            PlayerProfilePanel.AddPair(overview, "Transfer budget",
                Money.Format(db.Clubs.TransferBudget[club]));
            left.Add(overview);

            VisualElement facilities = Widgets.Card("Facilities");
            facilities.Add(Widgets.AttributeRow("Training", db.Clubs.TrainingFacilities[club]));
            facilities.Add(Widgets.AttributeRow("Youth", db.Clubs.YouthFacilities[club]));
            facilities.Add(Widgets.AttributeRow("Recruitment", db.Clubs.YouthRecruitment[club]));
            facilities.Add(Widgets.AttributeRow("Scouting", db.Clubs.ScoutingRange[club]));
            left.Add(facilities);

            VisualElement rivals = Widgets.Card("Rivals");
            bool anyRival = false;
            for (int r = 0; r < ClubTable.MaxRivals; r++)
            {
                int rival = db.Clubs.Rivals[club * ClubTable.MaxRivals + r];
                if (rival < 0) continue;
                anyRival = true;
                int captured = rival;
                rivals.Add(Widgets.LinkLabel(db.ClubName(rival), Theme.FontSmall,
                    () => ui.OpenClubProfile(captured), Theme.Gold));
            }
            if (!anyRival) rivals.Add(Widgets.Text("No established rivalries.", Theme.FontSmall, Theme.Dim));
            left.Add(rivals);

            columns.Add(left);
            columns.Add(Widgets.Gap(Theme.Gutter));

            // Squad
            VisualElement right = Widgets.Column();
            right.style.flexGrow = 1.4f;
            right.style.flexBasis = 0f;

            VisualElement squadCard = Widgets.Card("Squad");
            List<int> squad = db.Clubs.Squad[club];
            List<int> ordered = new List<int>(squad);
            ordered.Sort((a, b) => db.Players.CurrentAbility[b].CompareTo(db.Players.CurrentAbility[a]));

            for (int i = 0; i < ordered.Count && i < 24; i++)
            {
                int p = ordered[i];
                VisualElement row = Widgets.Row(24f);

                Label position = Widgets.Text(Positions.Name(db.Players.BestPosition(p)),
                    Theme.FontTiny, Theme.Gold);
                position.style.width = Theme.S(40);
                row.Add(position);

                Label name = Widgets.LinkLabel(db.PlayerName(p), Theme.FontSmall,
                    () => ui.OpenPlayerProfile(p), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(db.Players.Age(p, db.Today).ToString(), Theme.FontTiny, Theme.Muted));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Text(Money.Format(db.Players.Value[p]), Theme.FontTiny, Theme.Muted));

                squadCard.Add(row);
            }
            right.Add(squadCard);

            VisualElement honours = Widgets.Card("Honours");
            int titles = db.History.TitlesWonBy(club);
            honours.Add(Widgets.Text(titles == 0 ? "No honours recorded yet." : titles + " trophies won",
                Theme.FontSmall, titles > 0 ? Theme.Gold : Theme.Dim));
            right.Add(honours);

            columns.Add(right);
            return panel;
        }
    }
}
