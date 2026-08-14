using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    public enum OfferKind : byte
    {
        Enquiry = 0,
        Transfer = 1,
        Loan = 2,
        Exchange = 3
    }

    public enum OfferState : byte
    {
        Pending = 0,
        Accepted = 1,
        Rejected = 2,
        Countered = 3,
        Withdrawn = 4,
        Completed = 5
    }

    /// <summary>
    /// A bid. Structured payments are first-class because they are how real deals get done and how
    /// a smaller club can afford a player it otherwise could not.
    /// </summary>
    public sealed class TransferOffer
    {
        public OfferKind Kind;
        public OfferState State;
        public int Player;
        public int FromClub;      // the buying club
        public int ToClub;        // the selling club
        public long Fee;
        public int Instalments;   // number of yearly payments, 1 = up front
        public long AppearanceBonus;
        public long GoalBonus;
        public int SellOnPercent;
        public int ExchangePlayer = -1;
        public int LoanWeeks;
        public int WageContributionPercent;
        public int Date;
        public string LastResponse;

        /// <summary>What the deal is actually worth to the selling club today.</summary>
        public long PresentValue()
        {
            // Money later is worth less. A four-year instalment plan is discounted accordingly.
            float discount = Instalments <= 1 ? 1f : MathX.Lerp(1f, 0.82f, (Instalments - 1) / 4f);
            long addOns = (AppearanceBonus + GoalBonus) / 2;
            return (long)(Fee * discount) + addOns;
        }
    }

    /// <summary>
    /// Buying, selling, loans and the negotiation around them.
    ///
    /// AI clubs are not uniform: a Hardline board holds out for full value, a Selling club will
    /// take an instalment plan, and a Desperate one accepts less than the player is worth. That is
    /// what makes negotiating feel like negotiating rather than clearing a price check.
    /// </summary>
    public sealed class TransferMarket
    {
        private readonly WorldDatabase _db;
        private readonly Rng _rng;
        private readonly NewsSystem _news;

        public readonly List<TransferOffer> Offers = new List<TransferOffer>(64);

        /// <summary>Players their clubs are actively willing to sell.</summary>
        public readonly HashSet<int> TransferListed = new HashSet<int>();

        /// <summary>Players the human manager is tracking. Purely a convenience for the UI.</summary>
        public readonly List<int> Shortlist = new List<int>(32);

        public int PlayerClub = -1;

        /// <summary>Optional: set by the world simulation so departures can unsettle friends.</summary>
        public RelationshipSystem Relationships;

        public TransferMarket(WorldDatabase db, Rng rng, NewsSystem news)
        {
            _db = db;
            _rng = rng;
            _news = news;
        }

        // ---- valuation ---------------------------------------------------------

        /// <summary>
        /// What the selling club wants. Always at or above market value: clubs do not sell their
        /// best players at the estimate, and a long contract pushes the price up further.
        /// </summary>
        public long AskingPrice(int player)
        {
            int club = _db.Players.Club[player];
            long value = _db.Players.Value[player];

            if (club < 0) return 0;

            float multiplier = 1.25f;

            // Contract length: two years left is leverage for the club, six months is not.
            int daysLeft = _db.Players.ContractExpiry[player] - _db.Today.Day;
            multiplier *= MathX.Remap(daysLeft, 0f, 1460f, 0.45f, 1.35f);

            // Squad importance.
            switch ((SquadStatus)_db.Players.Status[player])
            {
                case SquadStatus.Star: multiplier *= 1.65f; break;
                case SquadStatus.Important: multiplier *= 1.3f; break;
                case SquadStatus.Fringe: multiplier *= 0.8f; break;
                case SquadStatus.Youth: multiplier *= 0.9f; break;
            }

            // Negotiating posture.
            switch ((NegotiationStyle)_db.Clubs.Negotiation[club])
            {
                case NegotiationStyle.Hardline: multiplier *= 1.35f; break;
                case NegotiationStyle.Businesslike: multiplier *= 1.1f; break;
                case NegotiationStyle.Desperate: multiplier *= 0.7f; break;
                case NegotiationStyle.Selling: multiplier *= 0.85f; break;
                case NegotiationStyle.Opportunistic: multiplier *= 1.2f; break;
            }

            if (TransferListed.Contains(player)) multiplier *= 0.75f;
            if (_db.Players.Unhappiness[player] > 60) multiplier *= 0.8f;

            // A release clause caps everything.
            if (_db.Players.ReleaseClause[player] > 0)
            {
                return MathX.Min(_db.Players.ReleaseClause[player],
                    (int)MathX.Clamp(value * multiplier, 1000f, int.MaxValue / 2));
            }

            return (long)(value * multiplier);
        }

        /// <summary>Weekly wage the player will insist on to sign for a given club.</summary>
        public int WageDemand(int player, int buyingClub)
        {
            int current = _db.Players.Wage[player];
            float ambition = MathX.Remap(_db.Players.GetHidden(player, Hidden.Ambition), 1f, 20f, 1.05f, 1.35f);

            int fromClub = _db.Players.Club[player];
            float step = 1.2f;

            if (fromClub >= 0)
            {
                // Moving up is worth a rise; dropping down needs one to compensate.
                int gap = _db.Clubs.Reputation[buyingClub] - _db.Clubs.Reputation[fromClub];
                step = MathX.Remap(gap, -60f, 60f, 1.55f, 1.10f);
            }

            return MathX.Max(500, MathX.RoundToInt(current * step * ambition));
        }

        // ---- offers ------------------------------------------------------------

        public TransferOffer MakeOffer(int buyingClub, int player, long fee, int instalments,
            long appearanceBonus, long goalBonus, int sellOnPercent)
        {
            TransferOffer offer = new TransferOffer();
            offer.Kind = OfferKind.Transfer;
            offer.State = OfferState.Pending;
            offer.Player = player;
            offer.FromClub = buyingClub;
            offer.ToClub = _db.Players.Club[player];
            offer.Fee = fee;
            offer.Instalments = MathX.Max(1, instalments);
            offer.AppearanceBonus = appearanceBonus;
            offer.GoalBonus = goalBonus;
            offer.SellOnPercent = MathX.Clamp(sellOnPercent, 0, 50);
            offer.Date = _db.Today.Day;

            Offers.Add(offer);
            return offer;
        }

        public TransferOffer MakeLoanOffer(int buyingClub, int player, int weeks, int wageShare)
        {
            TransferOffer offer = new TransferOffer();
            offer.Kind = OfferKind.Loan;
            offer.State = OfferState.Pending;
            offer.Player = player;
            offer.FromClub = buyingClub;
            offer.ToClub = _db.Players.Club[player];
            offer.LoanWeeks = weeks;
            offer.WageContributionPercent = MathX.Clamp(wageShare, 0, 100);
            offer.Date = _db.Today.Day;

            Offers.Add(offer);
            return offer;
        }

        /// <summary>
        /// The selling club's answer. Returns the updated state and fills in a human-readable
        /// response so the negotiation screen can show what the club actually said.
        /// </summary>
        public OfferState Respond(TransferOffer offer)
        {
            int seller = offer.ToClub;
            if (seller < 0)
            {
                offer.State = OfferState.Accepted;
                offer.LastResponse = "The player is a free agent — terms are between you and him.";
                return offer.State;
            }

            if (offer.Kind == OfferKind.Loan)
            {
                return RespondToLoan(offer);
            }

            long asking = AskingPrice(offer.Player);
            long offered = offer.PresentValue();

            // Sell-on clauses have real value to the selling club.
            offered += (long)(asking * offer.SellOnPercent * 0.004f);

            float ratio = asking <= 0 ? 2f : (float)offered / asking;

            // Release clause: the club has no say.
            if (_db.Players.ReleaseClause[offer.Player] > 0
                && offer.Fee >= _db.Players.ReleaseClause[offer.Player]
                && offer.Instalments == 1)
            {
                offer.State = OfferState.Accepted;
                offer.LastResponse = "The release clause has been met. We cannot stand in his way.";
                return offer.State;
            }

            NegotiationStyle style = (NegotiationStyle)_db.Clubs.Negotiation[seller];
            float acceptThreshold = style == NegotiationStyle.Hardline ? 1.0f
                : style == NegotiationStyle.Desperate ? 0.72f
                : style == NegotiationStyle.Selling ? 0.85f
                : 0.94f;

            if (ratio >= acceptThreshold)
            {
                offer.State = OfferState.Accepted;
                offer.LastResponse = "We accept your offer for " + _db.PlayerName(offer.Player) + ".";
            }
            else if (ratio >= acceptThreshold * 0.7f)
            {
                offer.State = OfferState.Countered;
                offer.Fee = (long)(asking * _rng.Range(0.98f, 1.12f));
                offer.LastResponse = "Not enough. We would do business at " + Money.Format(offer.Fee) + ".";
            }
            else
            {
                offer.State = OfferState.Rejected;
                offer.LastResponse = ratio < 0.4f
                    ? "That offer is nowhere near our valuation."
                    : "We have rejected your offer and consider the matter closed for now.";
            }

            return offer.State;
        }

        private OfferState RespondToLoan(TransferOffer offer)
        {
            int player = offer.Player;

            SquadStatus status = (SquadStatus)_db.Players.Status[player];
            bool wantedAtHome = status == SquadStatus.Star || status == SquadStatus.Important;

            if (wantedAtHome)
            {
                offer.State = OfferState.Rejected;
                offer.LastResponse = "He is central to our plans. He is not available on loan.";
                return offer.State;
            }

            // A club is happier to loan out a youngster if the wage burden goes with him.
            int required = status == SquadStatus.Youth ? 40 : 70;
            if (offer.WageContributionPercent >= required)
            {
                offer.State = OfferState.Accepted;
                offer.LastResponse = "Agreed — we would like him playing regularly.";
            }
            else
            {
                offer.State = OfferState.Countered;
                offer.WageContributionPercent = required;
                offer.LastResponse = "We would need you to cover " + required + "% of his wages.";
            }

            return offer.State;
        }

        /// <summary>
        /// Completes an accepted transfer: moves the player, moves the money, updates squads and
        /// records the deal in the world's history.
        /// </summary>
        public bool Complete(TransferOffer offer, int wage, int contractYears)
        {
            if (offer.State != OfferState.Accepted) return false;

            int player = offer.Player;
            int from = offer.ToClub;
            int to = offer.FromClub;

            if (offer.Kind == OfferKind.Loan)
            {
                _db.Players.ParentClub[player] = from;
                _db.Players.LoanUntil[player] = _db.Today.AddDays(offer.LoanWeeks * 7).Day;
                if (from >= 0) _db.Clubs.Unregister(from, player);
                _db.Clubs.Register(to, player, _db.Players);
                offer.State = OfferState.Completed;
                return true;
            }

            if (from >= 0)
            {
                // Friends of a departing player take it badly, so do this before he is removed.
                if (Relationships != null) Relationships.PlayerLeft(_db, player, from);

                _db.Clubs.Unregister(from, player);
                _db.Clubs.Balance[from] += offer.Fee;
                _db.Clubs.TransferBudget[from] += offer.Fee / 2;
            }

            _db.Clubs.Register(to, player, _db.Players);
            _db.Clubs.Balance[to] -= offer.Fee;
            _db.Clubs.TransferBudget[to] = MathX.Max(0, _db.Clubs.TransferBudget[to] - offer.Fee);

            _db.Players.Wage[player] = wage;
            _db.Players.ContractExpiry[player] =
                GameDate.FromYmd(_db.Today.Year + MathX.Clamp(contractYears, 1, 6), 6, 30).Day;
            _db.Players.Unhappiness[player] = 0;
            _db.Players.Morale[player] = 75;
            _db.Players.ReleaseClause[player] = 0;

            TransferListed.Remove(player);

            _db.Clubs.RecalculateWageSpend(to, _db.Players);
            if (from >= 0) _db.Clubs.RecalculateWageSpend(from, _db.Players);

            TransferRecord record = new TransferRecord();
            record.Player = player;
            record.FromClub = from;
            record.ToClub = to;
            record.Date = _db.Today.Day;
            record.Fee = offer.Fee;
            _db.History.RecordTransfer(record);

            _news.TransferCompleted(player, from, to, offer.Fee, PlayerClub);

            offer.State = OfferState.Completed;
            return true;
        }

        // ---- AI activity -------------------------------------------------------

        /// <summary>
        /// AI clubs buy, sell and loan players once a week. Kept deliberately cheap: a sample of
        /// clubs acts each week rather than all two thousand, which keeps the market moving without
        /// making Monday the slowest day of the season on a phone.
        /// </summary>
        public void RunWeeklyAiActivity(bool windowOpen)
        {
            HandleUnhappyPlayers();
            ExpireOffers();

            if (!windowOpen) return;

            GenerateIncomingOffers();

            int clubCount = _db.Clubs.Count;
            int sample = MathX.Max(8, clubCount / 12);

            for (int i = 0; i < sample; i++)
            {
                int club = _rng.Next(clubCount);
                if (club == PlayerClub) continue;
                RunClubTransferLogic(club);
            }
        }

        private void RunClubTransferLogic(int club)
        {
            List<int> squad = _db.Clubs.Squad[club];
            if (squad == null) return;

            // Sell surplus: a bloated squad lists its fringe players.
            if (squad.Count > 26)
            {
                int weakest = -1;
                for (int i = 0; i < squad.Count; i++)
                {
                    int p = squad[i];
                    if ((SquadStatus)_db.Players.Status[p] != SquadStatus.Fringe) continue;
                    if (weakest < 0 || _db.Players.CurrentAbility[p] < _db.Players.CurrentAbility[weakest])
                    {
                        weakest = p;
                    }
                }
                if (weakest >= 0) TransferListed.Add(weakest);
            }

            // Buy: find the squad's weakest position and look for an upgrade it can afford.
            long budget = _db.Clubs.TransferBudget[club];
            if (budget < 500000L || squad.Count > 30) return;

            Position need = WeakestPosition(club);
            int targetPlayer = FindTarget(club, need, budget);
            if (targetPlayer < 0) return;

            long asking = AskingPrice(targetPlayer);
            if (asking > budget) return;

            TransferOffer offer = MakeOffer(club, targetPlayer, asking, 1, 0, 0, 0);
            if (Respond(offer) == OfferState.Accepted)
            {
                int wage = WageDemand(targetPlayer, club);
                if (wage * 52L < _db.Clubs.WageBudget[club] * 52L)
                {
                    Complete(offer, wage, _rng.Range(2, 6));
                }
            }

            Offers.Remove(offer);
        }

        private Position WeakestPosition(int club)
        {
            List<int> squad = _db.Clubs.Squad[club];
            float worst = float.MaxValue;
            Position weakest = Position.MC;

            for (int p = 0; p < Positions.Count; p++)
            {
                Position position = (Position)p;
                float best = 0f;

                for (int i = 0; i < squad.Count; i++)
                {
                    float rating = _db.Players.EffectiveAbility(squad[i], position);
                    if (rating > best) best = rating;
                }

                if (best < worst)
                {
                    worst = best;
                    weakest = position;
                }
            }

            return weakest;
        }

        private int FindTarget(int club, Position position, long budget)
        {
            int best = -1;
            float bestScore = 0f;
            int clubReputation = _db.Clubs.Reputation[club];

            // Sample rather than scan all 40,000: a club's scouting network is finite anyway.
            int attempts = 220;
            for (int i = 0; i < attempts; i++)
            {
                int p = _rng.Next(_db.Players.Count);
                if (_db.Players.State[p] != (byte)PlayerStatus.Active) continue;

                int owner = _db.Players.Club[p];
                if (owner == club || owner < 0) continue;

                // A club will not chase someone far above its standing.
                if (_db.Players.Reputation[p] > clubReputation + 30) continue;
                if (_db.Players.GetPositionRating(p, position) < 14) continue;
                if (AskingPrice(p) > budget) continue;

                float score = _db.Players.EffectiveAbility(p, position);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }

            return best;
        }

        /// <summary>
        /// Unhappy players agitate. Enough unhappiness and a transfer request lands on the
        /// manager's desk — which is how transfer sagas start without being scripted.
        /// </summary>
        private void HandleUnhappyPlayers()
        {
            for (int p = 0; p < _db.Players.Count; p++)
            {
                if (_db.Players.State[p] != (byte)PlayerStatus.Active) continue;
                if (_db.Players.Unhappiness[p] < 75) continue;

                int club = _db.Players.Club[p];
                if (club < 0) continue;

                float chance = MathX.Remap(_db.Players.Unhappiness[p], 75f, 100f, 0.02f, 0.18f);
                chance *= MathX.Remap(_db.Players.GetHidden(p, Hidden.Loyalty), 20f, 1f, 0.6f, 1.6f);

                if (!_rng.Chance(chance)) continue;

                TransferListed.Add(p);
                _news.TransferRequest(p, club, PlayerClub);
                _db.Players.Unhappiness[p] = 60;
            }
        }

        private void ExpireOffers()
        {
            for (int i = Offers.Count - 1; i >= 0; i--)
            {
                TransferOffer offer = Offers[i];
                if (offer.State == OfferState.Completed || offer.State == OfferState.Withdrawn)
                {
                    Offers.RemoveAt(i);
                    continue;
                }

                if (_db.Today.Day - offer.Date > 21)
                {
                    offer.State = OfferState.Withdrawn;
                    Offers.RemoveAt(i);
                }
            }
        }

        // ---- the player's own decision -------------------------------------------

        /// <summary>
        /// Whether the footballer accepts personal terms. Separate from the fee entirely: a club
        /// can agree a transfer and still lose the player because he did not fancy the move, which
        /// is where a lot of real transfer sagas actually die.
        /// </summary>
        public bool WouldAcceptContract(int player, int club, int wage, int years, out string reason)
        {
            int demand = WageDemand(player, club);

            if (wage < demand * 0.9f)
            {
                reason = "He is looking for closer to " + Money.FormatWeekly(demand) + ".";
                return false;
            }

            int fromClub = _db.Players.Club[player];
            if (fromClub >= 0)
            {
                int gap = _db.Clubs.Reputation[fromClub] - _db.Clubs.Reputation[club];
                int ambition = _db.Players.GetHidden(player, Hidden.Ambition);

                // An ambitious player at a bigger club needs more than money to drop down.
                if (gap > 25 && ambition >= 14 && wage < demand * 1.35f)
                {
                    reason = "He does not see this as a step forward in his career.";
                    return false;
                }

                // Homesickness makes a move abroad a harder sell.
                bool abroad = _db.Clubs.Nation[club] != _db.Players.Nation[player];
                if (abroad && _db.Players.HasTrait(player, Trait.Homesick) && !_rng.Chance(0.35f))
                {
                    reason = "He is reluctant to move abroad.";
                    return false;
                }
            }

            // Very short or very long deals suit different players.
            int age = _db.Players.Age(player, _db.Today);
            if (age >= 32 && years > 3)
            {
                reason = "At his age he will not commit to that length of contract.";
                return false;
            }

            reason = null;
            return true;
        }

        /// <summary>Contract length the player would prefer, used to seed the negotiation screen.</summary>
        public int PreferredContractYears(int player)
        {
            int age = _db.Players.Age(player, _db.Today);
            if (age <= 21) return 5;
            if (age <= 27) return 4;
            if (age <= 30) return 3;
            if (age <= 33) return 2;
            return 1;
        }

        // ---- incoming interest ----------------------------------------------------

        /// <summary>
        /// Offers arriving for the manager's own players. Generated weekly during a window: rival
        /// clubs bid for anyone listed, unsettled, or simply good enough to attract attention.
        /// </summary>
        public void GenerateIncomingOffers()
        {
            if (PlayerClub < 0) return;

            List<int> squad = _db.Clubs.Squad[PlayerClub];
            if (squad == null || squad.Count == 0) return;

            int attempts = 4;
            for (int a = 0; a < attempts; a++)
            {
                int player = squad[_rng.Next(squad.Count)];

                bool listed = TransferListed.Contains(player);
                bool unsettled = _db.Players.Unhappiness[player] > 55;
                int reputation = _db.Players.Reputation[player];

                // Unlisted, settled, unremarkable players are mostly left alone.
                float chance = listed ? 0.45f : unsettled ? 0.25f : reputation > 130 ? 0.10f : 0.02f;
                if (!_rng.Chance(chance)) continue;

                int buyer = FindPlausibleBuyer(player);
                if (buyer < 0) continue;

                // Already bidding for him?
                bool duplicate = false;
                for (int i = 0; i < Offers.Count && !duplicate; i++)
                {
                    if (Offers[i].Player == player && Offers[i].FromClub == buyer) duplicate = true;
                }
                if (duplicate) continue;

                long asking = AskingPrice(player);

                // A serious bid, sometimes below the asking price to open negotiations.
                long bid = (long)(asking * _rng.Range(listed ? 0.75f : 0.85f, 1.15f));
                if (bid > _db.Clubs.TransferBudget[buyer]) continue;

                TransferOffer offer = new TransferOffer();
                offer.Kind = OfferKind.Transfer;
                offer.State = OfferState.Pending;
                offer.Player = player;
                offer.FromClub = buyer;
                offer.ToClub = PlayerClub;
                offer.Fee = bid;
                offer.Instalments = _rng.Chance(0.3f) ? _rng.Range(2, 5) : 1;
                offer.SellOnPercent = _rng.Chance(0.25f) ? _rng.Range(5, 20) : 0;
                offer.Date = _db.Today.Day;
                offer.LastResponse = _db.ClubName(buyer) + " have made an offer for "
                                     + _db.PlayerName(player) + ".";

                Offers.Add(offer);

                _news.Push(NewsCategory.Transfer,
                    _db.ClubName(buyer) + " bid " + Money.Format(bid) + " for " + _db.PlayerName(player),
                    "The offer is on the table and awaits your response.",
                    PlayerClub, player, true);
            }
        }

        /// <summary>A club that could plausibly want, and afford, this player.</summary>
        private int FindPlausibleBuyer(int player)
        {
            int reputation = _db.Players.Reputation[player];
            long asking = AskingPrice(player);

            for (int attempt = 0; attempt < 40; attempt++)
            {
                int club = _rng.Next(_db.Clubs.Count);
                if (club == PlayerClub) continue;
                if (_db.Clubs.TransferBudget[club] < asking) continue;

                // Clubs shop near their own level.
                int gap = _db.Clubs.Reputation[club] - reputation;
                if (gap < -20 || gap > 70) continue;

                return club;
            }

            return -1;
        }

        /// <summary>
        /// Accepts an incoming bid: the buying club then has to agree terms with the player, which
        /// it may fail to do. Returns false with a reason when the deal collapses.
        /// </summary>
        public bool AcceptIncomingOffer(TransferOffer offer, out string reason)
        {
            if (offer.ToClub != PlayerClub)
            {
                reason = "That is not our player.";
                return false;
            }

            offer.State = OfferState.Accepted;

            int wage = WageDemand(offer.Player, offer.FromClub);
            int years = PreferredContractYears(offer.Player);

            string personalTerms;
            if (!WouldAcceptContract(offer.Player, offer.FromClub, wage, years, out personalTerms))
            {
                offer.State = OfferState.Rejected;
                offer.LastResponse = "The move collapsed over personal terms. " + personalTerms;
                reason = offer.LastResponse;
                return false;
            }

            Complete(offer, wage, years);
            reason = null;
            return true;
        }

        public void RejectIncomingOffer(TransferOffer offer)
        {
            offer.State = OfferState.Rejected;
            offer.LastResponse = "You rejected the offer.";
        }

        /// <summary>Offers currently awaiting the manager's decision.</summary>
        public void CollectIncoming(List<TransferOffer> into)
        {
            into.Clear();
            for (int i = 0; i < Offers.Count; i++)
            {
                if (Offers[i].ToClub != PlayerClub) continue;
                if (Offers[i].State != OfferState.Pending) continue;
                into.Add(Offers[i]);
            }
        }

        /// <summary>Offers the manager has made that are still live.</summary>
        public void CollectOutgoing(List<TransferOffer> into)
        {
            into.Clear();
            for (int i = 0; i < Offers.Count; i++)
            {
                if (Offers[i].FromClub != PlayerClub) continue;
                if (Offers[i].State == OfferState.Completed
                    || Offers[i].State == OfferState.Withdrawn) continue;
                into.Add(Offers[i]);
            }
        }

        /// <summary>
        /// Searches the world for transfer targets. Sampled rather than exhaustive for the same
        /// reason the AI's search is: 40,000 players is more than any scouting network sees.
        /// </summary>
        public void FindTargets(Position position, int maxAge, long maxFee, int minAbility,
            int limit, List<int> into)
        {
            into.Clear();
            if (PlayerClub < 0) return;

            for (int p = 0; p < _db.Players.Count && into.Count < limit; p++)
            {
                if (_db.Players.State[p] != (byte)PlayerStatus.Active) continue;
                if (_db.Players.Club[p] == PlayerClub) continue;
                if (_db.Players.Age(p, _db.Today) > maxAge) continue;
                if (_db.Players.GetPositionRating(p, position) < 14) continue;
                if (_db.Players.CurrentAbility[p] < minAbility) continue;
                if (AskingPrice(p) > maxFee) continue;

                into.Add(p);
            }

            into.Sort((a, b) => _db.Players.CurrentAbility[b].CompareTo(_db.Players.CurrentAbility[a]));
            if (into.Count > limit) into.RemoveRange(limit, into.Count - limit);
        }

        public void ToggleShortlist(int player)
        {
            if (!Shortlist.Remove(player)) Shortlist.Add(player);
        }

        /// <summary>Rival interest in the player's own squad, which unsettles people.</summary>
        public void GenerateInterest()
        {
            if (PlayerClub < 0) return;

            List<int> squad = _db.Clubs.Squad[PlayerClub];
            if (squad == null || squad.Count == 0) return;

            int p = squad[_rng.Next(squad.Count)];
            if (_db.Players.Reputation[p] < 100) return;

            int suitor = _rng.Next(_db.Clubs.Count);
            if (suitor == PlayerClub) return;
            if (_db.Clubs.Reputation[suitor] < _db.Players.Reputation[p]) return;

            _news.InterestInPlayer(p, suitor, PlayerClub);

            // Interest from a bigger club is unsettling, especially for the ambitious.
            float unsettle = MathX.Remap(_db.Players.GetHidden(p, Hidden.Ambition), 1f, 20f, 2f, 10f);
            _db.Players.Unhappiness[p] = (byte)MathX.Clamp(
                _db.Players.Unhappiness[p] + unsettle, 0f, 100f);
        }
    }
}
