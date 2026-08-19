using System.Collections.Generic;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// Training: squad focus, intensity, and per-player overrides.
    ///
    /// Intensity is the honest trade this screen exists to expose. Harder training develops players
    /// faster and drains condition faster, and condition is the biggest term in the injury model —
    /// so the panel on the right shows the squad's current fitness next to the setting, because that
    /// is the number the decision should be made against.
    /// </summary>
    public sealed class TrainingScreen : UIScreen
    {
        public override string Title { get { return "Training"; } }

        private VisualElement _left;
        private ScrollView _players;

        protected override void Build()
        {
            VisualElement columns = Widgets.Row();
            columns.style.flexGrow = 1f;
            columns.style.alignItems = Align.Stretch;
            Root.Add(columns);

            _left = Widgets.Column();
            _left.style.flexGrow = 1f;
            _left.style.flexBasis = 0f;
            columns.Add(_left);

            columns.Add(Widgets.Gap(Theme.Gutter));

            VisualElement right = Widgets.Column();
            right.style.flexGrow = 1.3f;
            right.style.flexBasis = 0f;
            right.Add(Widgets.SectionHeading("Individual Focus"));
            _players = Widgets.Scroll();
            right.Add(_players);
            columns.Add(right);
        }

        public override void Refresh()
        {
            if (Context == null || Context.World == null || Context.ClubId < 0) return;

            BuildControls();
            BuildPlayerList();
        }

        private void BuildControls()
        {
            _left.Clear();

            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            int focus = db.Clubs.TrainingFocus[club] % TrainingFocuses.Count;
            int intensity = Mathf.Clamp(db.Clubs.TrainingIntensity[club], 0, 4);

            VisualElement card = Widgets.Card("Squad Training");

            card.Add(Widgets.Stepper("Focus", TrainingFocuses.Names[focus],
                focus > 0, focus < TrainingFocuses.Count - 1,
                () => SetFocus(focus - 1),
                () => SetFocus(focus + 1)));

            card.Add(Widgets.Stepper("Intensity", TrainingSystem.IntensityNames[intensity],
                intensity > 0, intensity < 4,
                () => SetIntensity(intensity - 1),
                () => SetIntensity(intensity + 1)));

            Label explanation = Widgets.Text(DescribeIntensity(intensity), Theme.FontTiny, Theme.Muted);
            explanation.style.whiteSpace = WhiteSpace.Normal;
            explanation.style.marginTop = Theme.S(6);
            card.Add(explanation);

            _left.Add(card);

            // Squad condition, which is the number the intensity decision should be weighed against.
            VisualElement condition = Widgets.Card("Squad Condition");

            List<int> squad = db.Clubs.Squad[club];
            int total = 0;
            int tired = 0;
            int injured = 0;

            for (int i = 0; i < squad.Count; i++)
            {
                int p = squad[i];
                total += db.Players.Condition[p];
                if (db.Players.Condition[p] < 65) tired++;
                if (db.Players.Injury[p] != (byte)InjuryType.None) injured++;
            }

            float average = squad.Count == 0 ? 0f : (float)total / squad.Count;

            VisualElement stats = Widgets.Row();
            stats.Add(Widgets.Stat("Average fitness", Mathf.RoundToInt(average) + "%",
                Theme.ValueColour(average)));
            stats.Add(Widgets.Stat("Below 65%", tired.ToString(),
                tired > squad.Count / 3 ? Theme.Negative : Theme.White));
            stats.Add(Widgets.Stat("Injured", injured.ToString(),
                injured > 2 ? Theme.Negative : Theme.White));
            condition.Add(stats);

            if (tired > squad.Count / 3 && intensity >= 3)
            {
                condition.Add(Widgets.Gap(6f));
                Label warning = Widgets.Text(
                    "A third of the squad is under 65% fitness and you are training hard. "
                    + "Injury risk scales with fatigue — consider a recovery week.",
                    Theme.FontTiny, Theme.Warning);
                warning.style.whiteSpace = WhiteSpace.Normal;
                condition.Add(warning);
            }

            _left.Add(condition);

            VisualElement facilities = Widgets.Card("Facilities and Coaching");
            facilities.Add(Widgets.AttributeRow("Training ground", db.Clubs.TrainingFacilities[club]));

            int coaches = 0;
            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] != club) continue;
                byte role = db.Staff.Role[s];
                if (role == (byte)StaffRole.Coach || role == (byte)StaffRole.FitnessCoach
                    || role == (byte)StaffRole.GoalkeepingCoach || role == (byte)StaffRole.YouthCoach)
                {
                    coaches++;
                }
            }

            PlayerProfilePanel.AddPair(facilities, "Coaches employed", coaches.ToString());
            facilities.Add(Widgets.Text(
                "Better facilities and more coaches raise how much of each session lands.",
                Theme.FontTiny, Theme.Muted));
            _left.Add(facilities);
        }

        private static string DescribeIntensity(int intensity)
        {
            switch (intensity)
            {
                case 0: return "Very light: almost no development, but the squad stays fresh.";
                case 1: return "Light: slower development, low fatigue and injury risk.";
                case 2: return "Normal: the balanced default.";
                case 3: return "Hard: noticeably faster development at a real fitness cost.";
                default: return "Very hard: fastest development, and the highest injury risk in the game.";
            }
        }

        private void SetFocus(int value)
        {
            int club = Context.ClubId;
            Context.World.Clubs.TrainingFocus[club] =
                (byte)Mathf.Clamp(value, 0, TrainingFocuses.Count - 1);
            Refresh();
        }

        private void SetIntensity(int value)
        {
            int club = Context.ClubId;
            Context.World.Clubs.TrainingIntensity[club] = (byte)Mathf.Clamp(value, 0, 4);
            Refresh();
        }

        private void BuildPlayerList()
        {
            _players.Clear();

            WorldDatabase db = Context.World;
            int club = Context.ClubId;
            List<int> squad = db.Clubs.Squad[club];

            List<int> ordered = new List<int>(squad);
            ordered.Sort((a, b) => db.Players.CurrentAbility[b].CompareTo(db.Players.CurrentAbility[a]));

            for (int i = 0; i < ordered.Count; i++)
            {
                int player = ordered[i];
                VisualElement row = Widgets.ListRow(i);

                Label name = Widgets.LinkLabel(db.PlayerName(player), Theme.FontSmall,
                    () => Owner.OpenPlayerProfile(player), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                // Condition, because it is the reason a manager would give someone a lighter week.
                row.Add(Widgets.Meter(db.Players.Condition[player] / 100f,
                    Theme.ValueColour(db.Players.Condition[player]), 46f, 5f));
                row.Add(Widgets.Gap(8f));

                bool inherits = db.Players.TrainingFocus[player] == PlayerTable.InheritClubTraining;
                int resolved = TrainingSystem.ResolveFocus(db, player, club);

                Button focusButton = new Button(() => CycleIndividualFocus(player));
                focusButton.text = inherits ? "Squad" : TrainingFocuses.Names[resolved];
                focusButton.style.width = Theme.S(140);
                focusButton.style.height = Theme.S(Theme.MinTouchTarget * 0.8f);
                focusButton.style.fontSize = Theme.F(Theme.FontTiny);
                focusButton.style.backgroundColor = inherits ? Theme.CharcoalLighter : Theme.GoldDim;
                focusButton.style.color = inherits ? Theme.Muted : Theme.GoldBright;
                Widgets.SetBorderWidth(focusButton, 0f);
                Widgets.SetBorderRadius(focusButton, 3f);
                row.Add(focusButton);

                _players.Add(row);
            }
        }

        /// <summary>
        /// Cycles a player through "follow the squad" and each individual focus. A cycle button
        /// rather than a dropdown: one tap per change, and no popup covering the list.
        /// </summary>
        private void CycleIndividualFocus(int player)
        {
            byte current = Context.World.Players.TrainingFocus[player];

            byte next;
            if (current == PlayerTable.InheritClubTraining) next = 0;
            else if (current >= TrainingFocuses.Count - 1) next = PlayerTable.InheritClubTraining;
            else next = (byte)(current + 1);

            Context.World.Players.TrainingFocus[player] = next;
            BuildPlayerList();
        }
    }
}
