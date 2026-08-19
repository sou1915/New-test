using System.Collections.Generic;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The backroom staff, and the market for replacing them.
    ///
    /// Staff were already driving training quality, scouting accuracy and youth development before
    /// this screen existed — the manager just could not see or change any of it. Each row shows the
    /// attributes that actually matter for that person's job, rather than all eighteen.
    /// </summary>
    public sealed class StaffScreen : UIScreen
    {
        public override string Title { get { return "Staff"; } }

        private ScrollView _list;
        private Label _summary;
        private readonly List<int> _candidates = new List<int>(32);

        protected override void Build()
        {
            _summary = Widgets.Text("", Theme.FontSmall, Theme.Muted);
            _summary.style.marginBottom = Theme.S(8);
            Root.Add(_summary);

            _list = Widgets.Scroll();
            Root.Add(_list);
        }

        public override void Refresh()
        {
            if (Context == null || Context.World == null || Context.ClubId < 0) return;

            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            long bill = StaffMarket.StaffWageBill(db, club);
            _summary.text = "Staff wage bill " + Money.FormatWeekly(bill)
                            + "  ·  club balance " + Money.Format(db.Clubs.Balance[club]);

            _list.Clear();

            for (int r = 0; r < StaffRoles.Count; r++)
            {
                StaffRole role = (StaffRole)r;
                if (role == StaffRole.Manager) continue; // the manager is the player

                _list.Add(BuildRoleCard(db, club, role));
            }
        }

        private VisualElement BuildRoleCard(WorldDatabase db, int club, StaffRole role)
        {
            VisualElement card = Widgets.Card(StaffRoles.Names[(int)role]);

            bool anyEmployed = false;

            for (int s = 0; s < db.Staff.Count; s++)
            {
                if (db.Staff.Club[s] != club || db.Staff.Role[s] != (byte)role) continue;
                anyEmployed = true;
                card.Add(BuildEmployedRow(db, club, s, role));
            }

            if (!anyEmployed)
            {
                card.Add(Widgets.Text("Nobody employed in this role.", Theme.FontSmall, Theme.Dim));
            }

            Button hire = Widgets.SecondaryButton("Find " + StaffRoles.Names[(int)role],
                () => OpenCandidates(role));
            hire.style.marginTop = Theme.S(6);
            card.Add(hire);

            return card;
        }

        private VisualElement BuildEmployedRow(WorldDatabase db, int club, int staff, StaffRole role)
        {
            VisualElement row = Widgets.Row(Theme.RowHeight);

            VisualElement identity = Widgets.Column();
            identity.style.flexGrow = 1f;
            identity.Add(Widgets.Text(db.StaffName(staff), Theme.FontSmall, Theme.White));
            identity.Add(Widgets.Text(
                db.Staff.Age(staff, db.Today) + " · " + db.NationName(db.Staff.Nation[staff])
                + " · " + Money.FormatWeekly(db.Staff.Wage[staff]),
                Theme.FontTiny, Theme.Muted));
            row.Add(identity);

            // Only the attributes that matter for this job.
            int[] keys = StaffMarket.KeyAttributesFor(role);
            for (int i = 0; i < keys.Length && i < 4; i++)
            {
                row.Add(MiniAttribute(StaffAttr.Names[keys[i]], db.Staff.GetAttr(staff, keys[i])));
            }

            Button dismiss = new Button(() => Dismiss(staff, club));
            dismiss.text = "Dismiss";
            dismiss.style.width = Theme.S(88);
            dismiss.style.height = Theme.S(Theme.MinTouchTarget * 0.8f);
            dismiss.style.fontSize = Theme.F(Theme.FontTiny);
            dismiss.style.backgroundColor = Theme.CharcoalLighter;
            dismiss.style.color = Theme.Negative;
            Widgets.SetBorderWidth(dismiss, 0f);
            Widgets.SetBorderRadius(dismiss, 3f);
            row.Add(dismiss);

            return row;
        }

        private static VisualElement MiniAttribute(string name, int value)
        {
            VisualElement column = Widgets.Column();
            column.style.width = Theme.S(74);
            column.style.alignItems = Align.Center;

            Label number = Widgets.Text(value.ToString(), Theme.FontSmall,
                Theme.AttributeColour(value), FontStyle.Bold);
            column.Add(number);

            Label label = Widgets.Text(Abbreviate(name), Theme.FontTiny, Theme.Dim);
            column.Add(label);

            return column;
        }

        private static string Abbreviate(string name)
        {
            if (name.Length <= 11) return name;
            return name.Substring(0, 10) + ".";
        }

        private void Dismiss(int staff, int club)
        {
            string reason;
            long payoff;

            if (StaffMarket.Dismiss(Context.World, staff, club, out reason, out payoff))
            {
                Context.News.BoardMessage(club, "Staff change",
                    Context.World.StaffName(staff) + " has left the club. Contract paid off at "
                    + Money.Format(payoff) + ".", false);
                Refresh();
            }
            else
            {
                ShowMessage("Cannot dismiss", reason);
            }
        }

        private void OpenCandidates(StaffRole role)
        {
            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            StaffMarket.Candidates(db, club, role, 25, _candidates);

            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(70f);

            panel.Add(Widgets.Title(StaffRoles.Names[(int)role] + " candidates"));
            panel.Add(Widgets.Text(
                "Wages shown are what each would want here. Better-regarded staff will not join a "
                + "club far below their standing.", Theme.FontTiny, Theme.Muted));
            panel.Add(Widgets.Gap(8f));

            ScrollView list = Widgets.Scroll();
            panel.Add(list);

            int[] keys = StaffMarket.KeyAttributesFor(role);

            for (int i = 0; i < _candidates.Count; i++)
            {
                int candidate = _candidates[i];
                VisualElement row = Widgets.ListRow(i);

                VisualElement identity = Widgets.Column();
                identity.style.flexGrow = 1f;
                identity.Add(Widgets.Text(db.StaffName(candidate), Theme.FontSmall, Theme.White));

                string employer = db.Staff.Club[candidate] >= 0
                    ? db.ClubName(db.Staff.Club[candidate])
                    : "Unemployed";
                identity.Add(Widgets.Text(
                    db.Staff.Age(candidate, db.Today) + " · " + employer
                    + " · wants " + Money.FormatWeekly(StaffMarket.WageDemand(db, candidate, club)),
                    Theme.FontTiny, Theme.Muted));
                row.Add(identity);

                for (int k = 0; k < keys.Length && k < 3; k++)
                {
                    row.Add(MiniAttribute(StaffAttr.Names[keys[k]], db.Staff.GetAttr(candidate, keys[k])));
                }

                Button offer = Widgets.PrimaryButton("Offer", () => Hire(candidate, club, role));
                offer.style.width = Theme.S(84);
                offer.style.height = Theme.S(Theme.MinTouchTarget * 0.8f);
                row.Add(offer);

                list.Add(row);
            }

            if (_candidates.Count == 0)
            {
                list.Add(Widgets.Text("No suitable candidates available.", Theme.FontSmall, Theme.Dim));
            }

            panel.Add(Widgets.Gap(8f));
            panel.Add(Widgets.SecondaryButton("Close", Owner.PopOverlay));
            Owner.PushOverlay(panel);
        }

        private void Hire(int staff, int club, StaffRole role)
        {
            string reason;

            if (StaffMarket.Hire(Context.World, Context.Rng, staff, club, out reason))
            {
                Context.News.BoardMessage(club, "New " + StaffRoles.Names[(int)role].ToLowerInvariant(),
                    Context.World.StaffName(staff) + " has joined the club.", false);
                Owner.PopOverlay();
                Refresh();
            }
            else
            {
                ShowMessage("Offer declined", reason);
            }
        }

        private void ShowMessage(string title, string body)
        {
            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(46f);
            panel.style.height = Length.Auto();

            panel.Add(Widgets.Title(title));
            panel.Add(Widgets.Gap(6f));

            Label message = Widgets.Text(body, Theme.FontBody, Theme.Muted);
            message.style.whiteSpace = WhiteSpace.Normal;
            panel.Add(message);

            panel.Add(Widgets.Gap(12f));
            panel.Add(Widgets.PrimaryButton("Close", Owner.PopOverlay));
            Owner.PushOverlay(panel);
        }
    }
}
