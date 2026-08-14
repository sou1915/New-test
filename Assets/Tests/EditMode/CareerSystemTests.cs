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
