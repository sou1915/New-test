using System.Collections.Generic;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The squad list. Sortable, tappable, and dense enough to compare twenty players at a glance,
    /// which is the screen a manager spends most of his time on.
    /// </summary>
    public sealed class SquadScreen : UIScreen
    {
        public override string Title { get { return "Squad"; } }

        private enum SortKey
        {
            Number = 0,
            Name = 1,
            Position = 2,
            Ability = 3,
            Age = 4,
            Condition = 5,
            Rating = 6,
            Value = 7
        }

        private SortKey _sort = SortKey.Position;
        private bool _descending;
        private ScrollView _list;
        private VisualElement _headerRow;
        private readonly List<int> _rows = new List<int>(32);

        protected override void Build()
        {
            _headerRow = BuildHeaderRow();
            Root.Add(_headerRow);

            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        private VisualElement BuildHeaderRow()
        {
            VisualElement row = Widgets.Row(30f);
            row.style.backgroundColor = Theme.Black;

            AddHeader(row, "#", 30f, SortKey.Number);
            AddHeader(row, "Name", 0f, SortKey.Name);
            AddHeader(row, "Pos", 52f, SortKey.Position);
            AddHeader(row, "Age", 36f, SortKey.Age);
            AddHeader(row, "Ability", 62f, SortKey.Ability);
            AddHeader(row, "Cond", 56f, SortKey.Condition);
            AddHeader(row, "Avg", 44f, SortKey.Rating);
            AddHeader(row, "Apps", 44f, SortKey.Number);
            AddHeader(row, "Gls", 40f, SortKey.Number);
            AddHeader(row, "Value", 70f, SortKey.Value);

            return row;
        }

        private void AddHeader(VisualElement row, string label, float width, SortKey key)
        {
            Button button = new Button(() => Sort(key));
            button.text = label;
            button.style.fontSize = Theme.F(Theme.FontTiny);
            button.style.color = Theme.Gold;
            button.style.backgroundColor = Color.clear;
            button.style.height = Theme.S(30);
            button.style.marginLeft = 0;
            button.style.marginRight = 0;
            button.style.unityTextAlign = TextAnchor.MiddleLeft;
            Widgets.SetBorderWidth(button, 0f);

            if (width > 0f) button.style.width = Theme.S(width);
            else button.style.flexGrow = 1f;

            row.Add(button);
        }

        private void Sort(SortKey key)
        {
            if (_sort == key) _descending = !_descending;
            else
            {
                _sort = key;
                _descending = key == SortKey.Ability || key == SortKey.Value || key == SortKey.Rating;
            }
            Refresh();
        }

        public override void Refresh()
        {
            if (Context == null || Context.World == null) return;

            WorldDatabase db = Context.World;
            int club = Context.ClubId;
            if (club < 0) return;

            _rows.Clear();
            List<int> squad = db.Clubs.Squad[club];
            for (int i = 0; i < squad.Count; i++) _rows.Add(squad[i]);

            _rows.Sort(Compare);

            _list.Clear();

            for (int i = 0; i < _rows.Count; i++)
            {
                _list.Add(BuildRow(db, _rows[i], i));
            }
        }

        private int Compare(int a, int b)
        {
            WorldDatabase db = Context.World;
            int result;

            switch (_sort)
            {
                case SortKey.Name:
                    result = string.CompareOrdinal(db.PlayerName(a), db.PlayerName(b));
                    break;
                case SortKey.Position:
                    result = ((int)db.Players.BestPosition(a)).CompareTo((int)db.Players.BestPosition(b));
                    break;
                case SortKey.Ability:
                    result = db.Players.CurrentAbility[a].CompareTo(db.Players.CurrentAbility[b]);
                    break;
                case SortKey.Age:
                    result = db.Players.BirthDate[b].CompareTo(db.Players.BirthDate[a]);
                    break;
                case SortKey.Condition:
                    result = db.Players.Condition[a].CompareTo(db.Players.Condition[b]);
                    break;
                case SortKey.Rating:
                    result = db.Players.AverageRating(a).CompareTo(db.Players.AverageRating(b));
                    break;
                case SortKey.Value:
                    result = db.Players.Value[a].CompareTo(db.Players.Value[b]);
                    break;
                default:
                    result = db.Players.SquadNumber[a].CompareTo(db.Players.SquadNumber[b]);
                    break;
            }

            return _descending ? -result : result;
        }

        private VisualElement BuildRow(WorldDatabase db, int player, int index)
        {
            int captured = player;
            VisualElement row = Widgets.ListRow(index, () => Owner.OpenPlayerProfile(captured));

            AddCell(row, db.Players.SquadNumber[player].ToString(), 30f, Theme.Dim);

            // The name is the link, and it carries the availability colouring.
            Color nameColour = db.Players.IsAvailable(player) ? Theme.White : Theme.Dim;
            Label name = Widgets.Text(db.PlayerName(player), Theme.FontSmall, nameColour);
            name.style.flexGrow = 1f;
            name.style.unityTextAlign = TextAnchor.MiddleLeft;
            row.Add(name);

            if (db.Players.Injury[player] != (byte)InjuryType.None)
            {
                row.Add(Widgets.Badge("INJ", Theme.Negative, Theme.White));
                row.Add(Widgets.Gap(4f));
            }
            else if (db.Players.Suspension[player] > 0)
            {
                row.Add(Widgets.Badge("SUS", Theme.Warning, Theme.Black));
                row.Add(Widgets.Gap(4f));
            }

            Position best = db.Players.BestPosition(player);
            AddCell(row, Positions.Name(best), 52f, Theme.Gold);
            AddCell(row, db.Players.Age(player, db.Today).ToString(), 36f, Theme.Muted);

            // Ability is shown as a five-star-style bar rather than the raw 1-200 number, because
            // exposing the internal scale would make scouting pointless.
            VisualElement ability = new VisualElement();
            ability.style.width = Theme.S(62);
            ability.style.justifyContent = Justify.Center;
            ability.Add(Widgets.Meter(db.Players.CurrentAbility[player] / 200f, Theme.Gold, 52f, 5f));
            row.Add(ability);

            VisualElement condition = new VisualElement();
            condition.style.width = Theme.S(56);
            condition.style.justifyContent = Justify.Center;
            condition.Add(Widgets.Meter(db.Players.Condition[player] / 100f,
                Theme.ValueColour(db.Players.Condition[player]), 46f, 5f));
            row.Add(condition);

            float rating = db.Players.AverageRating(player);
            AddCell(row, rating > 0.1f ? rating.ToString("0.00") : "—", 44f,
                rating >= 7f ? Theme.Positive : rating >= 6.5f ? Theme.White : Theme.Muted);

            AddCell(row, (db.Players.SeasonApps[player] + db.Players.SeasonSubApps[player]).ToString(),
                44f, Theme.Muted);
            AddCell(row, db.Players.SeasonGoals[player].ToString(), 40f, Theme.White);
            AddCell(row, Money.Format(db.Players.Value[player]), 70f, Theme.Muted);

            return row;
        }

        private static void AddCell(VisualElement row, string text, float width, Color colour)
        {
            Label label = Widgets.Text(text, Theme.FontSmall, colour);
            label.style.width = Theme.S(width);
            label.style.unityTextAlign = TextAnchor.MiddleLeft;
            row.Add(label);
        }
    }
}
