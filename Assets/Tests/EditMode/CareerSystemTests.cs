using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using NUnit.Framework;

namespace Dugout.Tests
{
    /// <summary>
    /// Training, staff and the trade-offs between them. As with the tactical tests, the point is to
    /// prove the settings reach the simulation rather than merely being stored.
    /// </summary>
    [TestFixture]
    public class TrainingTests
    {
        private static WorldDatabase Build(out int club)
        {
            WorldDatabase world = WorldGenerator.Generate(3131UL, null);
            club = 0;
            return world;
        }

        private static float AverageCondition(WorldDatabase world, int club)
        {
            List<int> squad = world.Clubs.Squad[club];
            float total = 0f;
            for (int i = 0; i < squad.Count; i++) total += world.Players.Condition[squad[i]];
            return squad.Count == 0 ? 0f : total / squad.Count;
        }

        private static void SetCondition(WorldDatabase world, int club, byte value)
        {
            List<int> squad = world.Clubs.Squad[club];
            for (int i = 0; i < squad.Count; i++) world.Players.Condition[squad[i]] = value;
        }

        [Test]
        public void HarderTrainingDrainsMoreCondition()
        {
            int club;
            WorldDatabase world = Build(out club);

            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Balanced;

            SetCondition(world, club, 100);
            world.Clubs.TrainingIntensity[club] = 0;
            TrainingSystem.RunWeek(world, new Rng(1), club);
            float afterLight = AverageCondition(world, club);

            SetCondition(world, club, 100);
            world.Clubs.TrainingIntensity[club] = 4;
            TrainingSystem.RunWeek(world, new Rng(1), club);
            float afterHard = AverageCondition(world, club);

            Assert.Less(afterHard, afterLight,
                "Very hard training left the squad fresher than very light training.");
        }

        [Test]
        public void RecoveryFocusRestoresCondition()
        {
            int club;
            WorldDatabase world = Build(out club);

            SetCondition(world, club, 60);
            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Recovery;
            world.Clubs.TrainingIntensity[club] = 1;

            TrainingSystem.RunWeek(world, new Rng(2), club);

            Assert.Greater(AverageCondition(world, club), 60f,
                "A recovery week should restore condition, not cost it.");
        }

        [Test]
        public void HarderTrainingDevelopsPlayersFaster()
        {
            // Run many weeks at each intensity and compare total attribute growth. Individual
            // sessions are probabilistic, so this needs volume to be meaningful.
            int lightGrowth = GrowthOverWeeks(0, 40);
            int hardGrowth = GrowthOverWeeks(4, 40);

            Assert.Greater(hardGrowth, lightGrowth,
                "Very hard training produced no more development than very light training.");
        }

        private static int GrowthOverWeeks(byte intensity, int weeks)
        {
            WorldDatabase world = WorldGenerator.Generate(4141UL, null);
            int club = 0;

            world.Clubs.TrainingIntensity[club] = intensity;
            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Technical;

            List<int> squad = world.Clubs.Squad[club];
            int before = TotalAttributes(world, squad);

            Rng rng = new Rng(9);
            for (int w = 0; w < weeks; w++)
            {
                // Keep everyone fit so the comparison isolates development from fatigue.
                for (int i = 0; i < squad.Count; i++) world.Players.Condition[squad[i]] = 100;
                TrainingSystem.RunWeek(world, rng, club);
            }

            return TotalAttributes(world, squad) - before;
        }

        private static int TotalAttributes(WorldDatabase world, List<int> squad)
        {
            int total = 0;
            for (int i = 0; i < squad.Count; i++)
            {
                for (int a = 0; a < Attr.Count; a++) total += world.Players.GetAttr(squad[i], a);
            }
            return total;
        }

        [Test]
        public void PlayersInheritSquadTrainingByDefault()
        {
            int club;
            WorldDatabase world = Build(out club);

            int player = world.Clubs.Squad[club][0];
            Assert.AreEqual(PlayerTable.InheritClubTraining, world.Players.TrainingFocus[player]);

            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Defending;
            Assert.AreEqual(TrainingFocuses.Defending,
                TrainingSystem.ResolveFocus(world, player, club));
        }

        [Test]
        public void IndividualFocusOverridesTheSquad()
        {
            int club;
            WorldDatabase world = Build(out club);

            int player = world.Clubs.Squad[club][0];
            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Defending;
            world.Players.TrainingFocus[player] = (byte)TrainingFocuses.SetPieces;

            Assert.AreEqual(TrainingFocuses.SetPieces,
                TrainingSystem.ResolveFocus(world, player, club));

            // And his team-mates are unaffected.
            int mate = world.Clubs.Squad[club][1];
            Assert.AreEqual(TrainingFocuses.Defending, TrainingSystem.ResolveFocus(world, mate, club));
        }

        [Test]
        public void FocusDirectsWhichAttributesImprove()
        {
            WorldDatabase world = WorldGenerator.Generate(5151UL, null);
            int club = 0;
            List<int> squad = world.Clubs.Squad[club];

            world.Clubs.TrainingIntensity[club] = 4;
            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.SetPieces;

            int[] targeted = TrainingFocuses.AttributesFor(TrainingFocuses.SetPieces);
            int before = SumOf(world, squad, targeted);

            Rng rng = new Rng(11);
            for (int w = 0; w < 60; w++)
            {
                for (int i = 0; i < squad.Count; i++) world.Players.Condition[squad[i]] = 100;
                TrainingSystem.RunWeek(world, rng, club);
            }

            int after = SumOf(world, squad, targeted);
            Assert.Greater(after, before, "Set-piece training did not improve set-piece attributes.");
        }

        private static int SumOf(WorldDatabase world, List<int> squad, int[] attributes)
        {
            int total = 0;
            for (int i = 0; i < squad.Count; i++)
            {
                for (int a = 0; a < attributes.Length; a++)
                {
                    total += world.Players.GetAttr(squad[i], attributes[a]);
                }
            }
            return total;
        }
    }

    [TestFixture]
    public class StaffMarketTests
    {
        private static WorldDatabase World()
        {
            return WorldGenerator.Generate(6161UL, null);
        }

        [Test]
        public void CandidatesExcludeOwnStaffAndOverQualifiedOnes()
        {
            WorldDatabase world = World();
            int club = 0;

            List<int> candidates = new List<int>();
            StaffMarket.Candidates(world, club, StaffRole.Coach, 25, candidates);

            for (int i = 0; i < candidates.Count; i++)
            {
                int staff = candidates[i];
                Assert.AreNotEqual(club, world.Staff.Club[staff], "Own staff appeared as a candidate.");
                Assert.AreEqual((byte)StaffRole.Coach, world.Staff.Role[staff]);
                Assert.LessOrEqual(world.Staff.Reputation[staff] - world.Clubs.Reputation[club], 45);
            }
        }

        [Test]
        public void CandidatesAreOrderedBestFirst()
        {
            WorldDatabase world = World();
            int club = 0;

            List<int> candidates = new List<int>();
            StaffMarket.Candidates(world, club, StaffRole.Scout, 20, candidates);

            for (int i = 1; i < candidates.Count; i++)
            {
                float previous = StaffMarket.Rating(world, candidates[i - 1], StaffRole.Scout);
                float current = StaffMarket.Rating(world, candidates[i], StaffRole.Scout);
                Assert.GreaterOrEqual(previous, current, "Candidate list is not sorted.");
            }
        }

        [Test]
        public void HiringMovesStaffAndSetsAWage()
        {
            WorldDatabase world = World();
            int club = 0;

            // Give the club plenty of room so the wage check is not what is being tested.
            world.Clubs.WageBudget[club] = int.MaxValue / 4;
            world.Clubs.WageSpend[club] = 0;

            List<int> candidates = new List<int>();
            StaffMarket.Candidates(world, club, StaffRole.Physio, 20, candidates);
            Assert.Greater(candidates.Count, 0, "No physio candidates to test with.");

            // Free agents accept deterministically; find one so the test does not depend on a roll.
            int target = -1;
            for (int i = 0; i < candidates.Count && target < 0; i++)
            {
                if (world.Staff.Club[candidates[i]] < 0) target = candidates[i];
            }
            Assert.GreaterOrEqual(target, 0, "No unemployed physio available.");

            string reason;
            Assert.IsTrue(StaffMarket.Hire(world, new Rng(1), target, club, out reason), reason);
            Assert.AreEqual(club, world.Staff.Club[target]);
            Assert.Greater(world.Staff.Wage[target], 0);
        }

        [Test]
        public void HiringFailsWhenTheWageBudgetIsExhausted()
        {
            WorldDatabase world = World();
            int club = 0;

            world.Clubs.WageBudget[club] = 100;
            world.Clubs.WageSpend[club] = 100;

            List<int> candidates = new List<int>();
            StaffMarket.Candidates(world, club, StaffRole.Analyst, 20, candidates);
            Assert.Greater(candidates.Count, 0);

            string reason;
            Assert.IsFalse(StaffMarket.Hire(world, new Rng(1), candidates[0], club, out reason));
            Assert.IsNotNull(reason, "A refusal must explain itself.");
        }

        [Test]
        public void DismissalCostsTheRemainderOfTheContract()
        {
            WorldDatabase world = World();
            int club = 0;

            int staff = -1;
            for (int s = 0; s < world.Staff.Count && staff < 0; s++)
            {
                if (world.Staff.Club[s] == club && world.Staff.Role[s] != (byte)StaffRole.Manager)
                {
                    staff = s;
                }
            }
            Assert.GreaterOrEqual(staff, 0, "No dismissable staff at the club.");

            world.Clubs.Balance[club] = 100000000L;
            long balanceBefore = world.Clubs.Balance[club];

            string reason;
            long payoff;
            Assert.IsTrue(StaffMarket.Dismiss(world, staff, club, out reason, out payoff), reason);

            Assert.Greater(payoff, 0, "Dismissing staff mid-contract should cost something.");
            Assert.AreEqual(balanceBefore - payoff, world.Clubs.Balance[club]);
            Assert.AreEqual(-1, world.Staff.Club[staff]);
        }

        [Test]
        public void TheHumanManagerCannotBeDismissed()
        {
            WorldDatabase world = World();
            int club = 0;

            int manager = world.Staff.Add();
            world.Staff.Role[manager] = (byte)StaffRole.Manager;
            world.Staff.Club[manager] = club;
            world.Staff.IsHuman[manager] = 1;

            string reason;
            long payoff;
            Assert.IsFalse(StaffMarket.Dismiss(world, manager, club, out reason, out payoff));
            Assert.IsNotNull(reason);
        }
    }

    [TestFixture]
    public class TrainingPersistenceTests
    {
        [Test]
        public void TrainingSettingsSurviveSaveAndLoad()
        {
            WorldDatabase world = WorldGenerator.Generate(7171UL, null);
            int club = 3;

            world.Clubs.TrainingFocus[club] = (byte)TrainingFocuses.Attacking;
            world.Clubs.TrainingIntensity[club] = 4;

            int player = world.Clubs.Squad[club][0];
            world.Players.TrainingFocus[player] = (byte)TrainingFocuses.SetPieces;

            CareerState career = new CareerState();
            career.ClubId = club;

            CareerState loadedCareer;
            WorldDatabase loaded = WorldSerializer.Load(
                WorldSerializer.Save(world, career), out loadedCareer);

            Assert.IsNotNull(loaded);
            Assert.AreEqual((byte)TrainingFocuses.Attacking, loaded.Clubs.TrainingFocus[club]);
            Assert.AreEqual(4, loaded.Clubs.TrainingIntensity[club]);
            Assert.AreEqual((byte)TrainingFocuses.SetPieces, loaded.Players.TrainingFocus[player]);

            // And an untouched player still inherits.
            int other = world.Clubs.Squad[club][1];
            Assert.AreEqual(PlayerTable.InheritClubTraining, loaded.Players.TrainingFocus[other]);
        }
    }
}

namespace Dugout.Tests
{
    /// <summary>
    /// The transfer market as the manager now drives it: constructing offers, the selling club's
    /// answer, and the separate question of whether the footballer himself is interested.
    /// </summary>
    [TestFixture]
    public class TransferNegotiationTests
    {
        private static WorldDatabase World(out TransferMarket market, out int club)
        {
            WorldDatabase world = WorldGenerator.Generate(8181UL, null);
            Rng rng = new Rng(8181);
            NewsSystem news = new NewsSystem(world);

            market = new TransferMarket(world, rng, news);
            club = 0;
            market.PlayerClub = club;

            // Remove money as a variable except where a test is specifically about it.
            world.Clubs.TransferBudget[club] = 500000000L;
            world.Clubs.WageBudget[club] = 10000000;
            world.Clubs.WageSpend[club] = 0;

            return world;
        }

        private static int SomeoneElsesPlayer(WorldDatabase world, int club)
        {
            for (int p = 0; p < world.Players.Count; p++)
            {
                if (world.Players.Club[p] >= 0 && world.Players.Club[p] != club) return p;
            }
            return -1;
        }

        [Test]
        public void InstalmentsReduceWhatAnOfferIsWorth()
        {
            TransferOffer upFront = new TransferOffer();
            upFront.Fee = 10000000L;
            upFront.Instalments = 1;

            TransferOffer staged = new TransferOffer();
            staged.Fee = 10000000L;
            staged.Instalments = 5;

            Assert.Greater(upFront.PresentValue(), staged.PresentValue(),
                "Paying over five years should be worth less than paying today.");
        }

        [Test]
        public void AGenerousOfferIsAcceptedAndALowballIsNot()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);
            Assert.GreaterOrEqual(target, 0);

            long asking = market.AskingPrice(target);

            TransferOffer generous = market.MakeOffer(club, target, (long)(asking * 1.6f), 1, 0, 0, 0);
            Assert.AreEqual(OfferState.Accepted, market.Respond(generous));

            TransferOffer lowball = market.MakeOffer(club, target, asking / 10, 1, 0, 0, 0);
            Assert.AreEqual(OfferState.Rejected, market.Respond(lowball));
            Assert.IsNotNull(lowball.LastResponse);
        }

        [Test]
        public void ANearMissDrawsACounterOffer()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);
            long asking = market.AskingPrice(target);

            // Deliberately in the counter band: short of acceptance, well above dismissal.
            TransferOffer offer = market.MakeOffer(club, target, (long)(asking * 0.78f), 1, 0, 0, 0);
            OfferState state = market.Respond(offer);

            Assert.That(state, Is.EqualTo(OfferState.Countered).Or.EqualTo(OfferState.Accepted));

            if (state == OfferState.Countered)
            {
                Assert.Greater(offer.Fee, asking * 0.8f, "A counter should ask for more.");
                Assert.IsNotNull(offer.LastResponse);
            }
        }

        [Test]
        public void MeetingAReleaseClauseForcesTheSale()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);

            // A hardline club that would otherwise never sell.
            world.Clubs.Negotiation[world.Players.Club[target]] = (byte)NegotiationStyle.Hardline;
            world.Players.Status[target] = (byte)SquadStatus.Star;
            world.Players.ReleaseClause[target] = 40000000;

            TransferOffer offer = market.MakeOffer(club, target, 40000000L, 1, 0, 0, 0);
            Assert.AreEqual(OfferState.Accepted, market.Respond(offer),
                "A met release clause must override the club's wishes.");
        }

        [Test]
        public void PersonalTermsCanFailAfterAFeeIsAgreed()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);
            int demand = market.WageDemand(target, club);

            string reason;
            Assert.IsFalse(market.WouldAcceptContract(target, club, demand / 4, 3, out reason),
                "A quarter of his wage demand should not be accepted.");
            Assert.IsNotNull(reason);

            Assert.IsTrue(market.WouldAcceptContract(target, club, (int)(demand * 1.5f),
                market.PreferredContractYears(target), out reason), reason);
        }

        [Test]
        public void VeteransRefuseLongContracts()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int veteran = -1;
            for (int p = 0; p < world.Players.Count && veteran < 0; p++)
            {
                if (world.Players.Club[p] < 0 || world.Players.Club[p] == club) continue;
                if (world.Players.Age(p, world.Today) >= 33) veteran = p;
            }

            Assert.GreaterOrEqual(veteran, 0, "No veteran in the generated world to test with.");

            int generous = market.WageDemand(veteran, club) * 3;
            string reason;
            Assert.IsFalse(market.WouldAcceptContract(veteran, club, generous, 5, out reason),
                "A 33-year-old should not sign a five-year deal.");
            Assert.IsNotNull(reason);
        }

        [Test]
        public void CompletingATransferMovesThePlayerAndTheMoney()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);
            int seller = world.Players.Club[target];

            long buyerBalance = world.Clubs.Balance[club];
            long sellerBalance = world.Clubs.Balance[seller];
            int squadBefore = world.Clubs.Squad[club].Count;

            long asking = market.AskingPrice(target);
            TransferOffer offer = market.MakeOffer(club, target, (long)(asking * 1.6f), 1, 0, 0, 0);
            Assert.AreEqual(OfferState.Accepted, market.Respond(offer));

            Assert.IsTrue(market.Complete(offer, market.WageDemand(target, club), 4));

            Assert.AreEqual(club, world.Players.Club[target]);
            Assert.AreEqual(squadBefore + 1, world.Clubs.Squad[club].Count);
            Assert.IsFalse(world.Clubs.Squad[seller].Contains(target));
            Assert.Less(world.Clubs.Balance[club], buyerBalance);
            Assert.Greater(world.Clubs.Balance[seller], sellerBalance);
            Assert.AreEqual(OfferState.Completed, offer.State);

            // And the deal is on the historical record.
            Assert.Greater(world.History.Transfers.Count, 0);
        }

        [Test]
        public void ListedPlayersAreCheaper()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);
            long before = market.AskingPrice(target);

            market.TransferListed.Add(target);
            long after = market.AskingPrice(target);

            Assert.Less(after, before, "Listing a player should lower his asking price.");
        }

        [Test]
        public void IncomingOffersOnlyTargetOurOwnPlayers()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            // List a few to make bids likely, then generate several rounds.
            List<int> squad = world.Clubs.Squad[club];
            for (int i = 0; i < squad.Count && i < 5; i++) market.TransferListed.Add(squad[i]);

            for (int round = 0; round < 40; round++) market.GenerateIncomingOffers();

            List<TransferOffer> incoming = new List<TransferOffer>();
            market.CollectIncoming(incoming);

            for (int i = 0; i < incoming.Count; i++)
            {
                Assert.AreEqual(club, incoming[i].ToClub);
                Assert.AreNotEqual(club, incoming[i].FromClub);
                Assert.AreEqual(club, world.Players.Club[incoming[i].Player],
                    "A club bid for someone who is not ours.");
            }
        }

        [Test]
        public void OutgoingAndIncomingAreKeptApart()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);
            market.MakeOffer(club, target, market.AskingPrice(target), 1, 0, 0, 0);

            List<TransferOffer> outgoing = new List<TransferOffer>();
            List<TransferOffer> incoming = new List<TransferOffer>();

            market.CollectOutgoing(outgoing);
            market.CollectIncoming(incoming);

            Assert.AreEqual(1, outgoing.Count);
            Assert.AreEqual(0, incoming.Count);
            Assert.AreEqual(club, outgoing[0].FromClub);
        }

        [Test]
        public void TargetSearchRespectsItsFilters()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            List<int> results = new List<int>();
            market.FindTargets(Position.ST, 24, 20000000L, 120, 20, results);

            for (int i = 0; i < results.Count; i++)
            {
                int p = results[i];
                Assert.LessOrEqual(world.Players.Age(p, world.Today), 24);
                Assert.GreaterOrEqual(world.Players.CurrentAbility[p], 120);
                Assert.GreaterOrEqual(world.Players.GetPositionRating(p, Position.ST), 14);
                Assert.LessOrEqual(market.AskingPrice(p), 20000000L);
                Assert.AreNotEqual(club, world.Players.Club[p]);
            }
        }

        [Test]
        public void ShortlistTogglesOnAndOff()
        {
            TransferMarket market;
            int club;
            WorldDatabase world = World(out market, out club);

            int target = SomeoneElsesPlayer(world, club);

            market.ToggleShortlist(target);
            Assert.IsTrue(market.Shortlist.Contains(target));

            market.ToggleShortlist(target);
            Assert.IsFalse(market.Shortlist.Contains(target));
        }
    }
}

namespace Dugout.Tests
{
    /// <summary>
    /// The dressing room. As with tactics and training, the tests are mostly about proving the
    /// modelling reaches something the player can feel — chemistry into passing, mentoring into
    /// development — rather than sitting inertly in a data structure.
    /// </summary>
    [TestFixture]
    public class RelationshipTests
    {
        [Test]
        public void BondsAreSymmetricAndFoundFromEitherEnd()
        {
            RelationshipSystem system = new RelationshipSystem(64);

            system.Adjust(3, 7, 40);

            Assert.GreaterOrEqual(system.Find(3, 7), 0);
            Assert.AreEqual(system.Find(3, 7), system.Find(7, 3),
                "The same bond should be found from either participant.");

            List<int> fromThree = new List<int>();
            List<int> fromSeven = new List<int>();
            system.Collect(3, fromThree);
            system.Collect(7, fromSeven);

            Assert.AreEqual(1, fromThree.Count);
            Assert.AreEqual(1, fromSeven.Count);
        }

        [Test]
        public void StrengthAccumulatesAndClamps()
        {
            RelationshipSystem system = new RelationshipSystem(64);

            for (int i = 0; i < 50; i++) system.Adjust(1, 2, 10);
            Assert.AreEqual(100, system.Get(system.Find(1, 2)).Strength);

            for (int i = 0; i < 100; i++) system.Adjust(1, 2, -10);
            Assert.AreEqual(-100, system.Get(system.Find(1, 2)).Strength);
        }

        [Test]
        public void KindFollowsStrength()
        {
            RelationshipSystem system = new RelationshipSystem(64);

            system.Adjust(1, 2, 80);
            Assert.AreEqual((byte)RelationshipKind.CloseFriend, system.Get(system.Find(1, 2)).Kind);

            // A friendship that sours becomes a feud without anything deciding that separately.
            system.Adjust(1, 2, -160);
            Assert.AreEqual((byte)RelationshipKind.Feud, system.Get(system.Find(1, 2)).Kind);
        }

        [Test]
        public void MentoringIsDirectional()
        {
            RelationshipSystem system = new RelationshipSystem(64);
            system.SetMentor(10, 20);

            Assert.AreEqual(10, system.MentorOf(20), "The senior player should mentor the junior.");
            Assert.AreEqual(-1, system.MentorOf(10), "Mentoring must not be read backwards.");
        }

        [Test]
        public void MultipleBondsPerPlayerAreAllReachable()
        {
            RelationshipSystem system = new RelationshipSystem(64);

            system.Adjust(1, 2, 30);
            system.Adjust(1, 3, 30);
            system.Adjust(1, 4, -40);
            system.Adjust(5, 1, 20);

            List<int> bonds = new List<int>();
            system.Collect(1, bonds);

            Assert.AreEqual(4, bonds.Count, "Every bond should be on the player's chain.");
        }

        [Test]
        public void CapacityGrowsForPlayersBeyondTheInitialSize()
        {
            RelationshipSystem system = new RelationshipSystem(8);

            system.Adjust(2, 5000, 25);
            Assert.GreaterOrEqual(system.Find(2, 5000), 0);
            Assert.AreEqual(25, system.Get(system.Find(2, 5000)).Strength);
        }

        [Test]
        public void ChemistryRespondsToTheSquadsBonds()
        {
            WorldDatabase world = WorldGenerator.Generate(9191UL, null);
            int club = 0;
            List<int> squad = world.Clubs.Squad[club];

            RelationshipSystem happy = new RelationshipSystem(world.Players.Count + 64);
            RelationshipSystem hostile = new RelationshipSystem(world.Players.Count + 64);

            for (int i = 0; i + 1 < squad.Count; i++)
            {
                happy.Adjust(squad[i], squad[i + 1], 90);
                hostile.Adjust(squad[i], squad[i + 1], -90);
            }

            Assert.Greater(happy.Chemistry(world, club), hostile.Chemistry(world, club),
                "A squad full of friends should out-score one full of feuds.");
        }

        [Test]
        public void ChemistryIsNeutralWithoutAnyBonds()
        {
            WorldDatabase world = WorldGenerator.Generate(9292UL, null);
            RelationshipSystem system = new RelationshipSystem(world.Players.Count + 64);

            float chemistry = system.Chemistry(world, 0);
            Assert.That(chemistry, Is.InRange(0.3f, 0.7f),
                "With no relationships recorded, chemistry should sit near neutral.");
        }

        [Test]
        public void SellingAFriendUpsetsThoseLeftBehind()
        {
            WorldDatabase world = WorldGenerator.Generate(9393UL, null);
            int club = 0;
            List<int> squad = world.Clubs.Squad[club];

            RelationshipSystem system = new RelationshipSystem(world.Players.Count + 64);

            int leaving = squad[0];
            int friend = squad[1];
            system.Adjust(leaving, friend, 85);

            world.Players.Morale[friend] = 80;
            byte before = world.Players.Morale[friend];

            system.PlayerLeft(world, leaving, club);

            Assert.Less(world.Players.Morale[friend], before,
                "Losing a close friend should cost morale.");
        }

        [Test]
        public void WeeklyLifeProducesBondsWithoutError()
        {
            WorldDatabase world = WorldGenerator.Generate(9494UL, null);
            RelationshipSystem system = new RelationshipSystem(world.Players.Count + 64);
            Rng rng = new Rng(5);

            for (int week = 0; week < 40; week++) system.RunWeek(world, rng, 0);

            Assert.Greater(system.Count, 0, "Forty weeks together should produce some bonds.");
        }

        [Test]
        public void RelationshipsSurviveSaveAndLoad()
        {
            WorldDatabase world = WorldGenerator.Generate(9595UL, null);
            RelationshipSystem system = new RelationshipSystem(world.Players.Count + 64);

            system.Adjust(4, 9, 65);
            system.Adjust(4, 12, -70);
            system.SetMentor(20, 31);

            CareerState career = new CareerState();
            career.ClubId = 0;

            byte[] bytes = WorldSerializer.Save(world, career, system);

            CareerState loadedCareer;
            RelationshipSystem loaded;
            WorldDatabase loadedWorld = WorldSerializer.Load(bytes, out loadedCareer, out loaded);

            Assert.IsNotNull(loadedWorld);
            Assert.IsNotNull(loaded, "The dressing room should come back with the save.");

            Assert.AreEqual(65, loaded.Get(loaded.Find(4, 9)).Strength);
            Assert.AreEqual(-70, loaded.Get(loaded.Find(4, 12)).Strength);
            Assert.AreEqual(20, loaded.MentorOf(31), "Mentoring direction must survive the round trip.");

            // And the reconstructed chains are walkable from both ends.
            List<int> bonds = new List<int>();
            loaded.Collect(4, bonds);
            Assert.AreEqual(2, bonds.Count);
        }

        [Test]
        public void ASaveWithoutADressingRoomStillLoads()
        {
            WorldDatabase world = WorldGenerator.Generate(9696UL, null);
            CareerState career = new CareerState();

            // The two-argument overload writes no relationships at all.
            byte[] bytes = WorldSerializer.Save(world, career);

            CareerState loadedCareer;
            RelationshipSystem loaded;
            Assert.IsNotNull(WorldSerializer.Load(bytes, out loadedCareer, out loaded));
            Assert.IsNull(loaded, "No dressing room was written, so none should come back.");
        }
    }

    [TestFixture]
    public class ChemistryInMatchTests
    {
        private static void Prepare(WorldDatabase world, TeamTactics tactics, int club)
        {
            List<int> squad = world.Clubs.Squad[club];
            HashSet<int> used = new HashSet<int>();
            FormationSlot[] slots = tactics.Slots();

            for (int slot = 0; slot < Formation.SlotCount && slot < slots.Length; slot++)
            {
                Position position = slots[slot].Position;
                int best = -1;
                float bestScore = -1f;

                for (int i = 0; i < squad.Count; i++)
                {
                    int player = squad[i];
                    if (used.Contains(player)) continue;

                    float score = world.Players.EffectiveAbility(player, position);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = player;
                    }
                }

                tactics.Selection[slot] = best;
                if (best >= 0) used.Add(best);
            }
        }

        [Test]
        public void ChemistryDefaultsToNeutral()
        {
            WorldDatabase world = WorldGenerator.Generate(9797UL, null);
            MatchEngine engine = new MatchEngine(world, 1UL);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics homeTactics = new TeamTactics();
            TeamTactics awayTactics = new TeamTactics();
            Prepare(world, homeTactics, home);
            Prepare(world, awayTactics, away);

            engine.Setup(home, away, homeTactics, awayTactics);

            Assert.AreEqual(0.5f, engine.Home.Chemistry, 0.001f,
                "An engine given no chemistry must behave neutrally.");
        }

        [Test]
        public void AHappyDressingRoomPassesMoreAccurately()
        {
            // Same fixture, same seed, same tactics — only chemistry differs.
            float poor = PassAccuracyWithChemistry(0f);
            float excellent = PassAccuracyWithChemistry(1f);

            Assert.Greater(excellent, poor,
                "A settled squad should complete a higher share of its passes.");
        }

        private static float PassAccuracyWithChemistry(float chemistry)
        {
            WorldDatabase world = WorldGenerator.Generate(9898UL, null);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics homeTactics = new TeamTactics();
            TeamTactics awayTactics = new TeamTactics();
            Prepare(world, homeTactics, home);
            Prepare(world, awayTactics, away);

            MatchEngine engine = new MatchEngine(world, 4242UL);
            engine.Setup(home, away, homeTactics, awayTactics);
            engine.SetChemistry(0, chemistry);

            int guard = 0;
            while (!engine.IsFinished && guard++ < 400)
            {
                if (engine.Phase == MatchPhase.HalfTime) engine.StartSecondHalf();
                engine.Advance(30f);
            }

            return engine.Home.Stats.PassAccuracy;
        }
    }
}
