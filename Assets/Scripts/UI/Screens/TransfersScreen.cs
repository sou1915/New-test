using System.Collections.Generic;
using Dugout.Data;
using Dugout.Simulation;
using UnityEngine;
using UnityEngine.UIElements;

namespace Dugout.UI
{
    /// <summary>
    /// The transfer market, from the manager's side of the desk.
    ///
    /// The simulation already supported instalments, bonuses, sell-on clauses, release clauses and
    /// loans; this screen is what lets the manager actually use any of it. A deal is two separate
    /// negotiations — a fee with the club and terms with the player — and the interface keeps them
    /// visibly separate, because that is where most transfers really fall apart.
    /// </summary>
    public sealed class TransfersScreen : UIScreen
    {
        public override string Title { get { return "Transfers"; } }

        private static readonly string[] TabLabels = { "Targets", "My Offers", "Incoming", "Squad" };

        private int _tab;
        private VisualElement _tabBar;
        private ScrollView _body;

        // Search filters.
        private Position _filterPosition = Position.ST;
        private int _filterMaxAge = 32;
        private int _filterMinAbility = 100;

        private readonly List<int> _targets = new List<int>(40);
        private readonly List<TransferOffer> _offers = new List<TransferOffer>(16);

        protected override void Build()
        {
            _tabBar = Widgets.Tabs(TabLabels, _tab, index =>
            {
                _tab = index;
                Refresh();
            });
            Root.Add(_tabBar);

            _body = Widgets.Scroll();
            Root.Add(_body);
        }

        public override void Refresh()
        {
            if (Context == null || Context.World == null || Context.ClubId < 0) return;

            RebuildTabBar();
            _body.Clear();
            _body.Add(BuildBudgetCard());

            switch (_tab)
            {
                case 0: BuildTargets(); break;
                case 1: BuildOutgoing(); break;
                case 2: BuildIncoming(); break;
                default: BuildSquadListing(); break;
            }
        }

        private void RebuildTabBar()
        {
            int index = Root.IndexOf(_tabBar);
            Root.Remove(_tabBar);
            _tabBar = Widgets.Tabs(TabLabels, _tab, i =>
            {
                _tab = i;
                Refresh();
            });
            Root.Insert(index, _tabBar);
        }

        private VisualElement BuildBudgetCard()
        {
            WorldDatabase db = Context.World;
            int club = Context.ClubId;

            VisualElement card = Widgets.Card();

            VisualElement row = Widgets.Row();
            row.Add(Widgets.Stat("Transfer budget", Money.Format(db.Clubs.TransferBudget[club]),
                Theme.Gold));
            row.Add(Widgets.Stat("Wage budget", Money.FormatWeekly(db.Clubs.WageBudget[club])));

            int room = db.Clubs.WageBudget[club] - db.Clubs.WageSpend[club];
            row.Add(Widgets.Stat("Wage room", Money.FormatWeekly(room),
                room < 0 ? Theme.Negative : Theme.Positive));

            bool open = Context.Simulation.IsTransferWindowOpen(db.Today);
            row.Add(Widgets.Stat("Window", open ? "Open" : "Closed",
                open ? Theme.Positive : Theme.Dim));

            card.Add(row);

            if (!open)
            {
                card.Add(Widgets.Text(
                    "Offers can be prepared while the window is shut, but nothing will complete "
                    + "until it reopens.", Theme.FontTiny, Theme.Muted));
            }

            return card;
        }

        // ---- targets ------------------------------------------------------------

        private void BuildTargets()
        {
            WorldDatabase db = Context.World;
            TransferMarket market = Context.Transfers;

            VisualElement filters = Widgets.Card("Search");

            filters.Add(Widgets.Stepper("Position", Positions.FullName(_filterPosition),
                (int)_filterPosition > 0, (int)_filterPosition < Positions.Count - 1,
                () => { _filterPosition = (Position)((int)_filterPosition - 1); Refresh(); },
                () => { _filterPosition = (Position)((int)_filterPosition + 1); Refresh(); }));

            filters.Add(Widgets.Stepper("Maximum age", _filterMaxAge.ToString(),
                _filterMaxAge > 16, _filterMaxAge < 40,
                () => { _filterMaxAge--; Refresh(); },
                () => { _filterMaxAge++; Refresh(); }));

            filters.Add(Widgets.Stepper("Minimum ability", _filterMinAbility.ToString(),
                _filterMinAbility > 20, _filterMinAbility < 190,
                () => { _filterMinAbility -= 10; Refresh(); },
                () => { _filterMinAbility += 10; Refresh(); }));

            _body.Add(filters);

            long budget = db.Clubs.TransferBudget[Context.ClubId];
            market.FindTargets(_filterPosition, _filterMaxAge, budget, _filterMinAbility, 30, _targets);

            VisualElement results = Widgets.Card("Affordable Targets");

            if (_targets.Count == 0)
            {
                results.Add(Widgets.Text(
                    "Nobody matches those filters within your budget.", Theme.FontSmall, Theme.Dim));
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                results.Add(BuildTargetRow(db, market, _targets[i], i));
            }

            _body.Add(results);

            if (market.Shortlist.Count > 0)
            {
                VisualElement shortlist = Widgets.Card("Shortlist");
                for (int i = 0; i < market.Shortlist.Count; i++)
                {
                    shortlist.Add(BuildTargetRow(db, market, market.Shortlist[i], i));
                }
                _body.Add(shortlist);
            }
        }

        private VisualElement BuildTargetRow(WorldDatabase db, TransferMarket market, int player, int index)
        {
            VisualElement row = Widgets.ListRow(index);

            Label name = Widgets.LinkLabel(db.PlayerName(player), Theme.FontSmall,
                () => Owner.OpenPlayerProfile(player), Theme.White);
            name.style.flexGrow = 1f;
            row.Add(name);

            Label detail = Widgets.Text(
                db.Players.Age(player, db.Today) + " · "
                + Positions.Name(db.Players.BestPosition(player)) + " · "
                + db.ClubName(db.Players.Club[player]),
                Theme.FontTiny, Theme.Muted);
            detail.style.width = Theme.S(200);
            row.Add(detail);

            Label price = Widgets.Text(Money.Format(market.AskingPrice(player)), Theme.FontSmall,
                Theme.Gold);
            price.style.width = Theme.S(80);
            row.Add(price);

            bool listed = market.Shortlist.Contains(player);
            Button star = new Button(() => { market.ToggleShortlist(player); Refresh(); });
            star.text = listed ? "★" : "☆";
            star.style.width = Theme.S(44);
            star.style.height = Theme.S(Theme.MinTouchTarget * 0.8f);
            star.style.backgroundColor = Theme.CharcoalLighter;
            star.style.color = listed ? Theme.Gold : Theme.Dim;
            Widgets.SetBorderWidth(star, 0f);
            Widgets.SetBorderRadius(star, 3f);
            row.Add(star);

            Button bid = Widgets.PrimaryButton("Bid", () => OpenOfferBuilder(player));
            bid.style.width = Theme.S(72);
            bid.style.height = Theme.S(Theme.MinTouchTarget * 0.8f);
            row.Add(bid);

            return row;
        }

        // ---- offer construction ---------------------------------------------------

        /// <summary>
        /// The offer builder. Fee, instalments, bonuses and a sell-on clause, with the deal's
        /// present value shown live — because that is the number the selling club actually judges,
        /// and spreading payments over four years is worth visibly less than paying up front.
        /// </summary>
        private void OpenOfferBuilder(int player)
        {
            WorldDatabase db = Context.World;
            TransferMarket market = Context.Transfers;
            int club = Context.ClubId;

            long asking = market.AskingPrice(player);

            long fee = asking;
            int instalments = 1;
            long appearanceBonus = 0;
            long goalBonus = 0;
            int sellOn = 0;

            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(62f);
            panel.style.height = Length.Percent(80f);

            panel.Add(Widgets.Title("Offer for " + db.PlayerName(player)));
            panel.Add(Widgets.Text(
                db.ClubName(db.Players.Club[player]) + " value him at about "
                + Money.Format(asking) + ".", Theme.FontSmall, Theme.Muted));
            panel.Add(Widgets.Gap(8f));

            VisualElement controls = Widgets.Column();
            panel.Add(controls);

            Label valuation = Widgets.Text("", Theme.FontSmall, Theme.Gold);
            valuation.style.whiteSpace = WhiteSpace.Normal;

            Label response = Widgets.Text("", Theme.FontSmall, Theme.Muted);
            response.style.whiteSpace = WhiteSpace.Normal;
            response.style.marginTop = Theme.S(8);

            // Rebuilding the control stack on every change keeps the displayed values and the
            // captured locals in step; the panel is small enough that this costs nothing.
            System.Action rebuild = null;
            rebuild = () =>
            {
                controls.Clear();

                long step = System.Math.Max(100000L, asking / 20L);

                controls.Add(Widgets.Stepper("Fee", Money.Format(fee),
                    fee > 0, fee < db.Clubs.TransferBudget[club],
                    () => { fee = System.Math.Max(0, fee - step); rebuild(); },
                    () => { fee = System.Math.Min(db.Clubs.TransferBudget[club], fee + step); rebuild(); }));

                controls.Add(Widgets.Stepper("Instalments",
                    instalments == 1 ? "Paid up front" : instalments + " yearly payments",
                    instalments > 1, instalments < 5,
                    () => { instalments--; rebuild(); },
                    () => { instalments++; rebuild(); }));

                controls.Add(Widgets.Stepper("Appearance bonus", Money.Format(appearanceBonus),
                    appearanceBonus > 0, appearanceBonus < asking / 2,
                    () => { appearanceBonus = System.Math.Max(0, appearanceBonus - step / 4); rebuild(); },
                    () => { appearanceBonus += step / 4; rebuild(); }));

                controls.Add(Widgets.Stepper("Goal bonus", Money.Format(goalBonus),
                    goalBonus > 0, goalBonus < asking / 2,
                    () => { goalBonus = System.Math.Max(0, goalBonus - step / 4); rebuild(); },
                    () => { goalBonus += step / 4; rebuild(); }));

                controls.Add(Widgets.Stepper("Sell-on clause", sellOn + "%",
                    sellOn > 0, sellOn < 50,
                    () => { sellOn = System.Math.Max(0, sellOn - 5); rebuild(); },
                    () => { sellOn = System.Math.Min(50, sellOn + 5); rebuild(); }));

                TransferOffer preview = new TransferOffer();
                preview.Fee = fee;
                preview.Instalments = instalments;
                preview.AppearanceBonus = appearanceBonus;
                preview.GoalBonus = goalBonus;

                long present = preview.PresentValue();
                valuation.text = "They will value this package at roughly "
                                 + Money.Format(present)
                                 + (instalments > 1
                                     ? " — instalments are discounted, so a staged deal is worth less than the headline fee."
                                     : ".");
                valuation.style.color = present >= asking ? Theme.Positive : Theme.Warning;
            };

            rebuild();

            panel.Add(Widgets.Gap(6f));
            panel.Add(valuation);
            panel.Add(response);
            panel.Add(Widgets.Gap(10f));

            VisualElement buttons = Widgets.Row();

            Button submit = Widgets.PrimaryButton("Submit Offer", () =>
            {
                TransferOffer offer = market.MakeOffer(club, player, fee, instalments,
                    appearanceBonus, goalBonus, sellOn);

                OfferState state = market.Respond(offer);
                response.text = offer.LastResponse;
                response.style.color = state == OfferState.Accepted ? Theme.Positive
                    : state == OfferState.Countered ? Theme.Warning : Theme.Negative;

                if (state == OfferState.Accepted)
                {
                    Owner.PopOverlay();
                    OpenContractTalks(offer);
                }
                else if (state == OfferState.Countered)
                {
                    fee = offer.Fee;
                    rebuild();
                }
            });
            submit.style.flexGrow = 1f;
            buttons.Add(submit);

            buttons.Add(Widgets.Gap(6f));

            Button cancel = Widgets.SecondaryButton("Cancel", Owner.PopOverlay);
            cancel.style.width = Theme.S(110);
            buttons.Add(cancel);

            panel.Add(buttons);
            Owner.PushOverlay(panel);
        }

        /// <summary>
        /// Personal terms. A separate negotiation from the fee, and one that can fail on its own —
        /// an ambitious player at a bigger club will turn down a step sideways however good the wage.
        /// </summary>
        private void OpenContractTalks(TransferOffer offer)
        {
            WorldDatabase db = Context.World;
            TransferMarket market = Context.Transfers;
            int club = Context.ClubId;
            int player = offer.Player;

            int wage = market.WageDemand(player, club);
            int years = market.PreferredContractYears(player);

            VisualElement panel = PlayerProfilePanel.Panel();
            panel.style.width = Length.Percent(52f);
            panel.style.height = Length.Auto();

            panel.Add(Widgets.Title("Personal terms"));
            panel.Add(Widgets.Text(
                db.ClubName(offer.ToClub) + " have accepted " + Money.Format(offer.Fee)
                + ". Now agree terms with " + db.PlayerName(player) + ".",
                Theme.FontSmall, Theme.Muted));
            panel.Add(Widgets.Gap(8f));

            VisualElement controls = Widgets.Column();
            panel.Add(controls);

            Label verdict = Widgets.Text("", Theme.FontSmall, Theme.Muted);
            verdict.style.whiteSpace = WhiteSpace.Normal;
            verdict.style.marginTop = Theme.S(8);

            System.Action rebuild = null;
            rebuild = () =>
            {
                controls.Clear();

                int step = Mathf.Max(250, wage / 20);

                controls.Add(Widgets.Stepper("Weekly wage", Money.FormatWeekly(wage),
                    wage > 500, true,
                    () => { wage = Mathf.Max(500, wage - step); rebuild(); },
                    () => { wage += step; rebuild(); }));

                controls.Add(Widgets.Stepper("Contract length", years + (years == 1 ? " year" : " years"),
                    years > 1, years < 6,
                    () => { years--; rebuild(); },
                    () => { years++; rebuild(); }));

                int room = db.Clubs.WageBudget[club] - db.Clubs.WageSpend[club];
                controls.Add(Widgets.Text(
                    "Wage room after this deal: " + Money.FormatWeekly(room - wage),
                    Theme.FontTiny, room - wage < 0 ? Theme.Negative : Theme.Muted));
            };

            rebuild();

            panel.Add(verdict);
            panel.Add(Widgets.Gap(10f));

            VisualElement buttons = Widgets.Row();

            Button agree = Widgets.PrimaryButton("Offer Contract", () =>
            {
                string reason;
                if (!market.WouldAcceptContract(player, club, wage, years, out reason))
                {
                    verdict.text = reason;
                    verdict.style.color = Theme.Negative;
                    return;
                }

                market.Complete(offer, wage, years);
                Owner.PopOverlay();
                Refresh();
            });
            agree.style.flexGrow = 1f;
            buttons.Add(agree);

            buttons.Add(Widgets.Gap(6f));

            Button walk = Widgets.SecondaryButton("Walk Away", () =>
            {
                offer.State = OfferState.Withdrawn;
                Owner.PopOverlay();
                Refresh();
            });
            walk.style.width = Theme.S(120);
            buttons.Add(walk);

            panel.Add(buttons);
            Owner.PushOverlay(panel);
        }

        // ---- offers in flight ------------------------------------------------------

        private void BuildOutgoing()
        {
            WorldDatabase db = Context.World;
            Context.Transfers.CollectOutgoing(_offers);

            VisualElement card = Widgets.Card("Offers You Have Made");

            if (_offers.Count == 0)
            {
                card.Add(Widgets.Text("No offers outstanding.", Theme.FontSmall, Theme.Dim));
            }

            for (int i = 0; i < _offers.Count; i++)
            {
                TransferOffer offer = _offers[i];

                VisualElement row = Widgets.Row(Theme.RowHeight);

                Label name = Widgets.LinkLabel(db.PlayerName(offer.Player), Theme.FontSmall,
                    () => Owner.OpenPlayerProfile(offer.Player), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(db.ClubName(offer.ToClub), Theme.FontTiny, Theme.Muted));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Text(Money.Format(offer.Fee), Theme.FontSmall, Theme.Gold));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Badge(offer.State.ToString().ToUpperInvariant(),
                    StateColour(offer.State), Theme.Black));

                card.Add(row);

                if (!string.IsNullOrEmpty(offer.LastResponse))
                {
                    Label said = Widgets.Text("“" + offer.LastResponse + "”", Theme.FontTiny, Theme.Muted);
                    said.style.whiteSpace = WhiteSpace.Normal;
                    said.style.marginBottom = Theme.S(6);
                    card.Add(said);
                }

                if (offer.State == OfferState.Accepted)
                {
                    TransferOffer captured = offer;
                    Button proceed = Widgets.PrimaryButton("Agree Terms",
                        () => OpenContractTalks(captured));
                    proceed.style.marginBottom = Theme.S(8);
                    card.Add(proceed);
                }
            }

            _body.Add(card);
        }

        private void BuildIncoming()
        {
            WorldDatabase db = Context.World;
            TransferMarket market = Context.Transfers;
            market.CollectIncoming(_offers);

            VisualElement card = Widgets.Card("Offers For Your Players");

            if (_offers.Count == 0)
            {
                card.Add(Widgets.Text(
                    "No clubs have bid for your players. List someone if you want to invite offers.",
                    Theme.FontSmall, Theme.Dim));
            }

            for (int i = 0; i < _offers.Count; i++)
            {
                TransferOffer offer = _offers[i];
                TransferOffer captured = offer;

                VisualElement block = Widgets.Column();
                block.style.marginBottom = Theme.S(10);

                VisualElement row = Widgets.Row(Theme.RowHeight);

                Label name = Widgets.LinkLabel(db.PlayerName(offer.Player), Theme.FontSmall,
                    () => Owner.OpenPlayerProfile(captured.Player), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text("from " + db.ClubName(offer.FromClub), Theme.FontTiny, Theme.Muted));
                row.Add(Widgets.Gap(8f));
                row.Add(Widgets.Text(Money.Format(offer.Fee), Theme.FontLarge, Theme.Gold, FontStyle.Bold));
                block.Add(row);

                // What the deal is actually worth once instalments are discounted.
                long present = offer.PresentValue();
                long asking = market.AskingPrice(offer.Player);
                string verdict = present >= asking
                    ? "At or above our valuation."
                    : "Below our valuation of " + Money.Format(asking) + ".";

                if (offer.Instalments > 1)
                {
                    verdict += " Paid over " + offer.Instalments + " years, worth "
                               + Money.Format(present) + " today.";
                }
                if (offer.SellOnPercent > 0)
                {
                    verdict += " Includes a " + offer.SellOnPercent + "% sell-on clause.";
                }

                Label detail = Widgets.Text(verdict, Theme.FontTiny,
                    present >= asking ? Theme.Positive : Theme.Warning);
                detail.style.whiteSpace = WhiteSpace.Normal;
                block.Add(detail);

                VisualElement buttons = Widgets.Row();
                buttons.style.marginTop = Theme.S(6);

                Button accept = Widgets.PrimaryButton("Accept", () =>
                {
                    string reason;
                    if (market.AcceptIncomingOffer(captured, out reason))
                    {
                        Context.News.BoardMessage(Context.ClubId, "Transfer completed",
                            db.PlayerName(captured.Player) + " has joined "
                            + db.ClubName(captured.FromClub) + ".", false);
                    }
                    Refresh();
                });
                accept.style.width = Theme.S(120);
                buttons.Add(accept);

                buttons.Add(Widgets.Gap(6f));

                Button reject = Widgets.SecondaryButton("Reject", () =>
                {
                    market.RejectIncomingOffer(captured);
                    Refresh();
                });
                reject.style.width = Theme.S(120);
                buttons.Add(reject);

                block.Add(buttons);
                card.Add(block);
            }

            _body.Add(card);
        }

        // ---- own squad --------------------------------------------------------------

        private void BuildSquadListing()
        {
            WorldDatabase db = Context.World;
            TransferMarket market = Context.Transfers;
            int club = Context.ClubId;

            VisualElement card = Widgets.Card("Your Squad");
            card.Add(Widgets.Text(
                "Listing a player invites offers and lowers what clubs expect to pay.",
                Theme.FontTiny, Theme.Muted));
            card.Add(Widgets.Gap(6f));

            List<int> squad = db.Clubs.Squad[club];
            List<int> ordered = new List<int>(squad);
            ordered.Sort((a, b) => db.Players.Value[b].CompareTo(db.Players.Value[a]));

            for (int i = 0; i < ordered.Count; i++)
            {
                int player = ordered[i];
                VisualElement row = Widgets.ListRow(i);

                Label name = Widgets.LinkLabel(db.PlayerName(player), Theme.FontSmall,
                    () => Owner.OpenPlayerProfile(player), Theme.White);
                name.style.flexGrow = 1f;
                row.Add(name);

                row.Add(Widgets.Text(Positions.Name(db.Players.BestPosition(player)),
                    Theme.FontTiny, Theme.Gold));
                row.Add(Widgets.Gap(8f));

                Label value = Widgets.Text(Money.Format(db.Players.Value[player]),
                    Theme.FontSmall, Theme.Muted);
                value.style.width = Theme.S(72);
                row.Add(value);

                if (db.Players.Unhappiness[player] > 55)
                {
                    row.Add(Widgets.Badge("UNSETTLED", Theme.Warning, Theme.Black));
                    row.Add(Widgets.Gap(6f));
                }

                bool listed = market.TransferListed.Contains(player);
                Button toggle = new Button(() =>
                {
                    if (listed) market.TransferListed.Remove(player);
                    else market.TransferListed.Add(player);
                    Refresh();
                });
                toggle.text = listed ? "Listed" : "List";
                toggle.style.width = Theme.S(92);
                toggle.style.height = Theme.S(Theme.MinTouchTarget * 0.8f);
                toggle.style.fontSize = Theme.F(Theme.FontTiny);
                toggle.style.backgroundColor = listed ? Theme.GoldDim : Theme.CharcoalLighter;
                toggle.style.color = listed ? Theme.GoldBright : Theme.Muted;
                Widgets.SetBorderWidth(toggle, 0f);
                Widgets.SetBorderRadius(toggle, 3f);
                row.Add(toggle);

                card.Add(row);
            }

            _body.Add(card);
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
}
