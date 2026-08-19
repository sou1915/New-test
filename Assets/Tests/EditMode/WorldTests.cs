using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using NUnit.Framework;

namespace Dugout.Tests
{
    /// <summary>
    /// End-to-end checks on a generated world. These are slower than the unit tests above because
    /// they build the whole universe, but they are the only thing that proves the spec's scale
    /// requirements are actually met rather than merely intended.
    /// </summary>
    [TestFixture]
    public class WorldGenerationTests
    {
        private static WorldDatabase _world;

        /// <summary>Generated once and shared: building it takes long enough to matter.</summary>
        private static WorldDatabase World
        {
            get
            {
                if (_world == null) _world = WorldGenerator.Generate(20260813UL, null);
                return _world;
            }
        }

        [Test]
        public void MeetsTheRequiredScale()
        {
            Assert.GreaterOrEqual(World.Players.Count, 32000, "The spec requires 32,000+ players.");
            Assert.GreaterOrEqual(World.Clubs.Count, 250, "The spec requires 250+ clubs.");
            Assert.GreaterOrEqual(World.Nations.Count, 50, "The spec requires 50+ countries.");

            int leagues = 0;
            for (int c = 0; c < World.Competitions.Count; c++)
            {
                if (World.Competitions.IsLeague(c)) leagues++;
            }
            Assert.GreaterOrEqual(leagues, 100, "The spec requires 100+ leagues.");
        }

        [Test]
        public void CoversEveryConfederation()
        {
            bool[] seen = new bool[Confederations.Count];
            for (int n = 0; n < World.Nations.Count; n++)
            {
                seen[World.Nations.Confederation[n]] = true;
            }

            for (int c = 0; c < Confederations.Count; c++)
            {
                Assert.IsTrue(seen[c], "No nations in " + Confederations.Names[c]);
            }
        }

        [Test]
        public void EveryClubHasAPlayableSquad()
        {
            for (int club = 0; club < World.Clubs.Count; club++)
            {
                List<int> squad = World.Clubs.Squad[club];
                Assert.GreaterOrEqual(squad.Count, 16,
                    World.ClubName(club) + " has only " + squad.Count + " players.");

                int keepers = 0;
                for (int i = 0; i < squad.Count; i++)
                {
                    if (World.Players.BestPosition(squad[i]) == Position.GK) keepers++;
                }

                Assert.GreaterOrEqual(keepers, 1, World.ClubName(club) + " has no goalkeeper.");
            }
        }

        [Test]
        public void AbilityNeverExceedsPotential()
        {
            for (int p = 0; p < World.Players.Count; p++)
            {
                Assert.LessOrEqual(World.Players.CurrentAbility[p], World.Players.PotentialAbility[p],
                    "Player " + p + " is better than his own potential.");
            }
        }

        [Test]
        public void AttributesAreInRange()
        {
            for (int p = 0; p < World.Players.Count; p += 37)
            {
                for (int a = 0; a < Attr.Count; a++)
                {
                    byte value = World.Players.GetAttr(p, a);
                    Assert.That(value, Is.InRange((byte)1, (byte)20),
                        "Player " + p + " attribute " + Attr.Name(a) + " is " + value);
                }
            }
        }

        [Test]
        public void OutfieldPlayersAreNotSecretGoalkeepers()
        {
            int checkedPlayers = 0;

            for (int p = 0; p < World.Players.Count && checkedPlayers < 4000; p++)
            {
                if (World.Players.BestPosition(p) == Position.GK) continue;
                checkedPlayers++;

                Assert.AreEqual(0, World.Players.GetPositionRating(p, Position.GK),
                    "An outfield player has a goalkeeping rating.");
            }
        }

        [Test]
        public void EveryClubBelongsToItsLeague()
        {
            for (int club = 0; club < World.Clubs.Count; club++)
            {
                int league = World.Clubs.League[club];
                Assert.GreaterOrEqual(league, 0, World.ClubName(club) + " has no league.");
                Assert.IsTrue(World.Competitions.Clubs[league].Contains(club),
                    World.ClubName(club) + " is not listed in its own league.");
            }
        }

        [Test]
        public void EveryClubHasAManager()
        {
            for (int club = 0; club < World.Clubs.Count; club++)
            {
                int manager = World.Clubs.ManagerId[club];
                Assert.GreaterOrEqual(manager, 0, World.ClubName(club) + " has no manager.");
                Assert.AreEqual((byte)StaffRole.Manager, World.Staff.Role[manager]);
            }
        }

        [Test]
        public void GenerationIsDeterministic()
        {
            WorldDatabase a = WorldGenerator.Generate(4242UL, null);
            WorldDatabase b = WorldGenerator.Generate(4242UL, null);

            Assert.AreEqual(a.Players.Count, b.Players.Count);
            Assert.AreEqual(a.Clubs.Count, b.Clubs.Count);

            for (int i = 0; i < a.Players.Count; i += 991)
            {
                Assert.AreEqual(a.PlayerName(i), b.PlayerName(i));
                Assert.AreEqual(a.Players.CurrentAbility[i], b.Players.CurrentAbility[i]);
            }
        }

        [Test]
        public void MarketValuesRespondToAbilityAndAge()
        {
            int youngStar = WorldGenerator.MarketValue(160, 190, 20, 180);
            int oldStar = WorldGenerator.MarketValue(160, 160, 34, 180);
            int average = WorldGenerator.MarketValue(110, 115, 26, 180);

            Assert.Greater(youngStar, oldStar, "A 20-year-old should be worth more than a 34-year-old.");
            Assert.Greater(oldStar, average, "A 160-rated veteran should still beat a 110-rated player.");
        }
    }

    [TestFixture]
    public class SeasonTests
    {
        [Test]
        public void FixturesGiveEveryClubTheRightNumberOfMatches()
        {
            WorldDatabase world = WorldGenerator.Generate(777UL, null);
            SeasonScheduler.BuildSeason(world, new Rng(777));

            // Check one league thoroughly rather than all of them.
            int league = -1;
            for (int c = 0; c < world.Competitions.Count && league < 0; c++)
            {
                if (world.Competitions.IsLeague(c) && world.Competitions.Clubs[c].Count >= 14) league = c;
            }

            Assert.GreaterOrEqual(league, 0, "No league large enough to test.");

            List<int> clubs = world.Competitions.Clubs[league];
            int expected = (clubs.Count - 1) * world.Competitions.RoundsPerSeason[league];

            Dictionary<int, int> counts = new Dictionary<int, int>();
            Dictionary<int, int> homeCounts = new Dictionary<int, int>();

            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (f.Competition != league) continue;

                counts[f.Home] = counts.ContainsKey(f.Home) ? counts[f.Home] + 1 : 1;
                counts[f.Away] = counts.ContainsKey(f.Away) ? counts[f.Away] + 1 : 1;
                homeCounts[f.Home] = homeCounts.ContainsKey(f.Home) ? homeCounts[f.Home] + 1 : 1;
            }

            for (int i = 0; i < clubs.Count; i++)
            {
                int club = clubs[i];
                Assert.IsTrue(counts.ContainsKey(club), world.ClubName(club) + " has no fixtures.");
                Assert.AreEqual(expected, counts[club],
                    world.ClubName(club) + " has the wrong number of fixtures.");

                // Home and away should be close to balanced.
                int home = homeCounts.ContainsKey(club) ? homeCounts[club] : 0;
                Assert.That(home, Is.InRange(expected / 2 - 2, expected / 2 + 2),
                    world.ClubName(club) + " has an unbalanced home/away split.");
            }
        }

        [Test]
        public void NoClubPlaysTwiceOnTheSameDay()
        {
            WorldDatabase world = WorldGenerator.Generate(555UL, null);
            SeasonScheduler.BuildSeason(world, new Rng(555));

            HashSet<long> seen = new HashSet<long>();

            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (!world.Competitions.IsLeague(f.Competition)) continue;

                long homeKey = (long)f.Date * 100000L + f.Home;
                long awayKey = (long)f.Date * 100000L + f.Away;

                Assert.IsTrue(seen.Add(homeKey),
                    world.ClubName(f.Home) + " plays twice on day " + f.Date);
                Assert.IsTrue(seen.Add(awayKey),
                    world.ClubName(f.Away) + " plays twice on day " + f.Date);
            }
        }

        [Test]
        public void FixturesAreSortedByDate()
        {
            WorldDatabase world = WorldGenerator.Generate(31UL, null);
            SeasonScheduler.BuildSeason(world, new Rng(31));

            for (int i = 1; i < world.Fixtures.Count; i++)
            {
                Assert.LessOrEqual(world.Fixtures[i - 1].Date, world.Fixtures[i].Date);
            }
        }

        [Test]
        public void QuickMatchFavoursTheStrongerSide()
        {
            WorldDatabase world = WorldGenerator.Generate(99UL, null);
            Rng rng = new Rng(99);

            // Find the strongest and weakest clubs in one league.
            int league = -1;
            for (int c = 0; c < world.Competitions.Count && league < 0; c++)
            {
                if (world.Competitions.IsLeague(c) && world.Competitions.Clubs[c].Count >= 14) league = c;
            }

            List<int> clubs = new List<int>(world.Competitions.Clubs[league]);
            clubs.Sort((a, b) => world.Clubs.Reputation[b].CompareTo(world.Clubs.Reputation[a]));

            int strong = clubs[0];
            int weak = clubs[clubs.Count - 1];

            int strongWins = 0;
            const int trials = 400;

            for (int i = 0; i < trials; i++)
            {
                QuickResult result = QuickMatch.Play(world, rng, strong, weak,
                    SimulationTier.Background, league);
                if (result.HomeGoals > result.AwayGoals) strongWins++;
            }

            // Football is noisy, but the best team in a league should beat the worst at home well
            // over half the time.
            Assert.Greater(strongWins, trials * 0.5f,
                "The strongest club only won " + strongWins + " of " + trials + " home games.");
        }
    }

    [TestFixture]
    public class SaveRoundTripTests
    {
        [Test]
        public void WorldSurvivesSaveAndLoad()
        {
            WorldDatabase original = WorldGenerator.Generate(2024UL, null);
            SeasonScheduler.BuildSeason(original, new Rng(2024));

            CareerState career = new CareerState();
            career.ManagerStaffId = 3;
            career.ClubId = 5;
            career.SeasonsManaged = 2;
            career.Tactics.Set(Tactic.PressingIntensity, 4);
            career.Tactics.Set(Tactic.DefensiveLine, 0);
            career.Tactics.Selection[0] = original.Clubs.Squad[5][0];

            byte[] bytes = WorldSerializer.Save(original, career);
            Assert.Greater(bytes.Length, 1000);

            CareerState loadedCareer;
            WorldDatabase loaded = WorldSerializer.Load(bytes, out loadedCareer);

            Assert.IsNotNull(loaded, "The save failed to load.");
            Assert.IsNotNull(loadedCareer);

            Assert.AreEqual(original.Players.Count, loaded.Players.Count);
            Assert.AreEqual(original.Clubs.Count, loaded.Clubs.Count);
            Assert.AreEqual(original.Competitions.Count, loaded.Competitions.Count);
            Assert.AreEqual(original.Fixtures.Count, loaded.Fixtures.Count);
            Assert.AreEqual(original.Today, loaded.Today);
            Assert.AreEqual(original.Seed, loaded.Seed);

            Assert.AreEqual(career.ClubId, loadedCareer.ClubId);
            Assert.AreEqual(career.SeasonsManaged, loadedCareer.SeasonsManaged);
            Assert.AreEqual(4, loadedCareer.Tactics.Get(Tactic.PressingIntensity));
            Assert.AreEqual(0, loadedCareer.Tactics.Get(Tactic.DefensiveLine));
            Assert.AreEqual(career.Tactics.Selection[0], loadedCareer.Tactics.Selection[0]);

            // Spot-check the population itself.
            for (int p = 0; p < original.Players.Count; p += 733)
            {
                Assert.AreEqual(original.PlayerName(p), loaded.PlayerName(p));
                Assert.AreEqual(original.Players.CurrentAbility[p], loaded.Players.CurrentAbility[p]);
                Assert.AreEqual(original.Players.Club[p], loaded.Players.Club[p]);
                Assert.AreEqual(original.Players.GetAttr(p, Attr.Passing),
                    loaded.Players.GetAttr(p, Attr.Passing));
            }

            // Squads are rebuilt from the player table, so they must come back identical.
            for (int club = 0; club < original.Clubs.Count; club += 29)
            {
                Assert.AreEqual(original.Clubs.Squad[club].Count, loaded.Clubs.Squad[club].Count,
                    "Squad size differs for " + original.ClubName(club));
            }
        }

        [Test]
        public void RejectsCorruptData()
        {
            byte[] rubbish = { 1, 2, 3, 4, 5, 6, 7, 8 };
            CareerState career;
            Assert.IsNull(WorldSerializer.Load(rubbish, out career));
        }
    }

    [TestFixture]
    public class MatchEngineTests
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

            tactics.BenchCount = 0;
            for (int i = 0; i < squad.Count && tactics.BenchCount < tactics.Bench.Length; i++)
            {
                if (used.Contains(squad[i])) continue;
                tactics.Bench[tactics.BenchCount++] = squad[i];
                used.Add(squad[i]);
            }
        }

        private static MatchEngine PlayFullMatch(WorldDatabase world, ulong seed,
            int homeClub, int awayClub, TeamTactics home, TeamTactics away)
        {
            MatchEngine engine = new MatchEngine(world, seed);
            engine.Setup(homeClub, awayClub, home, away);

            int guard = 0;
            while (!engine.IsFinished && guard++ < 400)
            {
                if (engine.Phase == MatchPhase.HalfTime) engine.StartSecondHalf();
                engine.Advance(30f);
            }

            return engine;
        }

        [Test]
        public void PlaysAFullMatchAndProducesPlausibleNumbers()
        {
            WorldDatabase world = WorldGenerator.Generate(1234UL, null);

            int home = world.Competitions.Clubs[world.Nations.TopLeague[0]][0];
            int away = world.Competitions.Clubs[world.Nations.TopLeague[0]][1];

            TeamTactics homeTactics = new TeamTactics();
            TeamTactics awayTactics = new TeamTactics();
            Prepare(world, homeTactics, home);
            Prepare(world, awayTactics, away);

            MatchEngine engine = PlayFullMatch(world, 1234UL, home, away, homeTactics, awayTactics);

            Assert.IsTrue(engine.IsFinished, "The match did not reach full time.");
            Assert.GreaterOrEqual(engine.Clock, MatchEngine.HalfLengthSeconds * 2f);

            // Scorelines should be football-shaped, not basketball-shaped.
            Assert.That(engine.Home.Score, Is.InRange(0, 9));
            Assert.That(engine.Away.Score, Is.InRange(0, 9));

            // Both sides should have had the ball.
            Assert.Greater(engine.Home.Stats.PossessionSeconds, 0f);
            Assert.Greater(engine.Away.Stats.PossessionSeconds, 0f);

            // And there should be a reasonable number of passes in ninety minutes.
            Assert.Greater(engine.Home.Stats.Passes + engine.Away.Stats.Passes, 100);
        }

        [Test]
        public void IsDeterministicForAGivenSeed()
        {
            WorldDatabase world = WorldGenerator.Generate(88UL, null);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics homeA = new TeamTactics();
            TeamTactics awayA = new TeamTactics();
            Prepare(world, homeA, home);
            Prepare(world, awayA, away);

            MatchEngine first = PlayFullMatch(world, 5150UL, home, away, homeA, awayA);
            int firstHome = first.Home.Score;
            int firstAway = first.Away.Score;

            TeamTactics homeB = new TeamTactics();
            TeamTactics awayB = new TeamTactics();
            Prepare(world, homeB, home);
            Prepare(world, awayB, away);

            MatchEngine second = PlayFullMatch(world, 5150UL, home, away, homeB, awayB);

            Assert.AreEqual(firstHome, second.Home.Score);
            Assert.AreEqual(firstAway, second.Away.Score);
        }

        [Test]
        public void PressingHardCostsMoreStamina()
        {
            WorldDatabase world = WorldGenerator.Generate(64UL, null);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics pressing = new TeamTactics();
            pressing.Set(Tactic.PressingIntensity, 4);
            pressing.Set(Tactic.PressingTrigger, 4);
            pressing.Set(Tactic.CounterPress, 1);
            Prepare(world, pressing, home);

            TeamTactics passive = new TeamTactics();
            passive.Set(Tactic.PressingIntensity, 0);
            passive.Set(Tactic.PressingTrigger, 0);
            Prepare(world, passive, away);

            MatchEngine engine = PlayFullMatch(world, 64UL, home, away, pressing, passive);

            float pressingStamina = AverageStamina(engine.Home);
            float passiveStamina = AverageStamina(engine.Away);

            Assert.Less(pressingStamina, passiveStamina,
                "A high-pressing side finished the match fresher than a passive one.");
        }

        private static float AverageStamina(MatchTeam team)
        {
            float total = 0f;
            int count = 0;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch) continue;
                total += p.Stamina;
                count++;
            }

            return count == 0 ? 100f : total / count;
        }

        [Test]
        public void ADeepLineConcedesTerritory()
        {
            WorldDatabase world = WorldGenerator.Generate(21UL, null);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics deep = new TeamTactics();
            deep.Set(Tactic.DefensiveLine, 0);
            deep.Set(Tactic.LineOfEngagement, 0);
            deep.Set(Tactic.DefensiveBlock, 0);
            Prepare(world, deep, home);

            TeamTactics high = new TeamTactics();
            high.Set(Tactic.DefensiveLine, 4);
            high.Set(Tactic.LineOfEngagement, 4);
            high.Set(Tactic.DefensiveBlock, 2);
            Prepare(world, high, away);

            MatchEngine engine = PlayFullMatch(world, 21UL, home, away, deep, high);

            // The deep side should have spent less time in the opposition third.
            Assert.LessOrEqual(engine.Home.Stats.FinalThirdSeconds,
                engine.Away.Stats.FinalThirdSeconds * 1.35f,
                "A team sitting very deep dominated territory against a high line.");
        }

        [Test]
        public void SubstitutionsAreLimitedAndTracked()
        {
            WorldDatabase world = WorldGenerator.Generate(11UL, null);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics homeTactics = new TeamTactics();
            TeamTactics awayTactics = new TeamTactics();
            Prepare(world, homeTactics, home);
            Prepare(world, awayTactics, away);

            MatchEngine engine = new MatchEngine(world, 11UL);
            engine.Setup(home, away, homeTactics, awayTactics);
            engine.Advance(600f);

            MatchControl control = new MatchControl(engine);

            int off = engine.Home.OnPitch[10].PlayerId;
            int on = homeTactics.Bench[0];

            string reason;
            Assert.IsTrue(control.Substitute(0, off, on, out reason), reason);
            Assert.AreEqual(1, engine.Home.SubsUsed);

            // The same player cannot come off twice.
            Assert.IsFalse(control.Substitute(0, off, homeTactics.Bench[1], out reason));
            Assert.IsNotNull(reason);
        }

        [Test]
        public void ChangingFormationMovesPlayers()
        {
            WorldDatabase world = WorldGenerator.Generate(13UL, null);

            int league = world.Nations.TopLeague[0];
            int home = world.Competitions.Clubs[league][0];
            int away = world.Competitions.Clubs[league][1];

            TeamTactics homeTactics = new TeamTactics();
            homeTactics.ChangeFormation(FormationCatalogue.IndexOf("5-4-1"), false);
            TeamTactics awayTactics = new TeamTactics();
            Prepare(world, homeTactics, home);
            Prepare(world, awayTactics, away);

            MatchEngine engine = new MatchEngine(world, 13UL);
            engine.Setup(home, away, homeTactics, awayTactics);
            engine.Advance(60f);

            float before = AverageHeight(engine.Home);

            MatchControl control = new MatchControl(engine);
            Assert.IsTrue(control.ChangeFormation(0, FormationCatalogue.IndexOf("4-2-4")));

            engine.Advance(90f);
            float after = AverageHeight(engine.Home);

            Assert.Greater(after, before,
                "Switching from 5-4-1 to 4-2-4 did not push the team up the pitch.");

            // And the change must be on the record for the post-match analysis.
            Assert.Greater(engine.Timeline.Entries.Count, 0);
        }

        private static float AverageHeight(MatchTeam team)
        {
            float total = 0f;
            int count = 0;

            for (int slot = 0; slot < Formation.SlotCount; slot++)
            {
                MatchPlayer p = team.OnPitch[slot];
                if (p == null || !p.OnPitch || p.IsGoalkeeper) continue;
                total += PlayerBrain.AdvancedY(team, p.Pos);
                count++;
            }

            return count == 0 ? 0f : total / count;
        }
    }

    /// <summary>
    /// The continental group phase. These are the tests that stop group stages being decorative:
    /// a group has to be a real double round robin, a group match has to be allowed to end level,
    /// and the whole competition has to resolve to a winner without human help.
    /// </summary>
    [TestFixture]
    public class ContinentalGroupTests
    {
        private static WorldDatabase BuildWorld(ulong seed)
        {
            WorldDatabase world = WorldGenerator.Generate(seed, null);
            SeasonScheduler.BuildSeason(world, new Rng(seed));
            return world;
        }

        /// <summary>The first continental competition that drew groups, or -1.</summary>
        private static int FindGroupCompetition(WorldDatabase world)
        {
            for (int c = 0; c < world.Competitions.Count; c++)
            {
                CupState cup = world.CupFor(c);
                if (cup != null && cup.HasGroups) return c;
            }
            return -1;
        }

        [Test]
        public void BigContinentalCupsDrawGroups()
        {
            WorldDatabase world = BuildWorld(4001UL);
            int competition = FindGroupCompetition(world);

            Assert.GreaterOrEqual(competition, 0,
                "No continental competition drew a group phase.");

            CupState cup = world.CupFor(competition);
            Assert.That(cup.GroupCount, Is.EqualTo(4).Or.EqualTo(8),
                "Group counts other than four or eight do not give a power-of-two knockout field.");

            HashSet<int> seen = new HashSet<int>();
            for (int g = 0; g < cup.GroupCount; g++)
            {
                LeagueStandings table = cup.Groups[g];
                Assert.AreEqual(SeasonScheduler.GroupSize, table.Size,
                    "Group " + CupState.GroupLabel(g) + " is the wrong size.");

                for (int i = 0; i < table.Size; i++)
                {
                    Assert.IsTrue(seen.Add(table.Clubs[i]),
                        world.ClubName(table.Clubs[i]) + " is in two groups at once.");
                    Assert.AreEqual(g, cup.GroupOf(table.Clubs[i]),
                        "The club-to-group index disagrees with the group table.");
                }
            }
        }

        [Test]
        public void EveryGroupIsADoubleRoundRobin()
        {
            WorldDatabase world = BuildWorld(4002UL);
            int competition = FindGroupCompetition(world);
            Assert.GreaterOrEqual(competition, 0);

            CupState cup = world.CupFor(competition);

            Dictionary<int, int> played = new Dictionary<int, int>();
            HashSet<long> pairings = new HashSet<long>();

            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (f.Competition != competition) continue;
                if (!cup.IsGroupFixture(f.Round)) continue;

                Assert.AreEqual(cup.GroupOf(f.Home), cup.GroupOf(f.Away),
                    "A group fixture pairs clubs from different groups.");

                played[f.Home] = played.ContainsKey(f.Home) ? played[f.Home] + 1 : 1;
                played[f.Away] = played.ContainsKey(f.Away) ? played[f.Away] + 1 : 1;

                // Ordered pair, so home and away legs are distinct entries.
                Assert.IsTrue(pairings.Add((long)f.Home * 1000000L + f.Away),
                    "The same fixture is scheduled twice at the same venue.");
            }

            int expected = (SeasonScheduler.GroupSize - 1) * 2;

            for (int g = 0; g < cup.GroupCount; g++)
            {
                LeagueStandings table = cup.Groups[g];
                for (int i = 0; i < table.Size; i++)
                {
                    int club = table.Clubs[i];
                    Assert.IsTrue(played.ContainsKey(club),
                        world.ClubName(club) + " has no group fixtures.");
                    Assert.AreEqual(expected, played[club],
                        world.ClubName(club) + " does not play everyone home and away.");
                }
            }
        }

        [Test]
        public void GroupMatchdaysAreSharedAndSpacedOut()
        {
            WorldDatabase world = BuildWorld(4003UL);
            int competition = FindGroupCompetition(world);
            Assert.GreaterOrEqual(competition, 0);

            CupState cup = world.CupFor(competition);
            Dictionary<int, int> dateOfRound = new Dictionary<int, int>();

            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (f.Competition != competition || !cup.IsGroupFixture(f.Round)) continue;

                if (dateOfRound.ContainsKey(f.Round))
                {
                    Assert.AreEqual(dateOfRound[f.Round], f.Date,
                        "Matchday " + f.Round + " is spread over more than one date.");
                }
                else
                {
                    dateOfRound[f.Round] = f.Date;
                }
            }

            Assert.AreEqual(cup.GroupRounds, dateOfRound.Count,
                "The number of matchdays does not match the group phase length.");

            for (int round = 2; round <= cup.GroupRounds; round++)
            {
                Assert.Greater(dateOfRound[round], dateOfRound[round - 1],
                    "Matchdays are not in chronological order.");
            }
        }

        [Test]
        public void AGroupMatchIsAllowedToBeDrawn()
        {
            WorldDatabase world = BuildWorld(4004UL);
            int competition = FindGroupCompetition(world);
            Assert.GreaterOrEqual(competition, 0);

            CupState cup = world.CupFor(competition);

            Assert.IsFalse(world.NeedsDecisiveResult(competition, 1),
                "A group match must be allowed to end level.");
            Assert.IsTrue(world.NeedsDecisiveResult(competition, cup.GroupRounds + 1),
                "A knockout tie must produce a winner.");

            // A domestic cup has no groups at all, so every round is decisive.
            for (int c = 0; c < world.Competitions.Count; c++)
            {
                if (world.Competitions.Kind[c] != (byte)CompetitionKind.DomesticCup) continue;
                if (world.CupFor(c) == null) continue;
                Assert.IsTrue(world.NeedsDecisiveResult(c, 1));
                break;
            }
        }

        [Test]
        public void PlayingTheGroupsOutProducesAKnockoutAndAWinner()
        {
            WorldDatabase world = BuildWorld(4005UL);
            int competition = FindGroupCompetition(world);
            Assert.GreaterOrEqual(competition, 0);

            CupState cup = world.CupFor(competition);
            int groups = cup.GroupCount;

            Rng rng = new Rng(4005);
            WorldSimulation sim = new WorldSimulation(world, rng);

            bool sawKnockout = false;
            int guard = 0;

            while (!cup.IsComplete && guard++ < 64)
            {
                int date = NextUnplayedDate(world, competition);
                if (date < 0) break;

                for (int i = 0; i < world.Fixtures.Count; i++)
                {
                    Fixture f = world.Fixtures[i];
                    if (f.Competition != competition || f.Played || f.Date != date) continue;

                    QuickResult result = QuickMatch.Play(world, rng, f.Home, f.Away,
                        SimulationTier.Background, competition);
                    sim.ApplyResult(i, result, SimulationTier.Background);
                }

                SeasonScheduler.AdvanceCupRound(world, competition, new GameDate(date), rng);
                if (!cup.InGroupPhase) sawKnockout = true;
            }

            Assert.IsTrue(sawKnockout, "The competition never left the group phase.");
            Assert.GreaterOrEqual(cup.Winner, 0, "The competition finished without a winner.");
            Assert.AreEqual(cup.TotalRounds, cup.Round,
                "The competition did not play every round it declared.");

            // Everyone played their six group games, and the tables add up.
            for (int g = 0; g < groups; g++)
            {
                LeagueStandings table = cup.Groups[g];
                int goalsFor = 0;
                int goalsAgainst = 0;

                for (int i = 0; i < table.Size; i++)
                {
                    Assert.AreEqual((SeasonScheduler.GroupSize - 1) * 2, table.Played[i],
                        "A group table records the wrong number of matches.");
                    goalsFor += table.GoalsFor[i];
                    goalsAgainst += table.GoalsAgainst[i];
                }

                Assert.AreEqual(goalsFor, goalsAgainst,
                    "Group " + CupState.GroupLabel(g) + " scored and conceded different totals.");
            }

            // Group matches were never taken to penalties; knockout ties always found a winner.
            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (f.Competition != competition || !f.Played) continue;

                if (cup.IsGroupFixture(f.Round))
                {
                    Assert.AreEqual(-1, f.PenaltyWinner,
                        "A group match went to a shoot-out.");
                }
                else if (f.HomeGoals == f.AwayGoals)
                {
                    Assert.GreaterOrEqual(f.PenaltyWinner, 0,
                        "A drawn knockout tie has no shoot-out winner.");
                }
            }

            // The winner is one of the clubs that qualified from a group.
            Assert.GreaterOrEqual(cup.GroupOf(cup.Winner), 0,
                "The winner was never in a group.");
        }

        [Test]
        public void KnockoutDrawKeepsGroupWinnersApartFromTheirOwnRunnersUp()
        {
            WorldDatabase world = BuildWorld(4006UL);
            int competition = FindGroupCompetition(world);
            Assert.GreaterOrEqual(competition, 0);

            CupState cup = world.CupFor(competition);
            Rng rng = new Rng(4006);
            WorldSimulation sim = new WorldSimulation(world, rng);

            int guard = 0;
            while (cup.InGroupPhase && guard++ < 32)
            {
                int date = NextUnplayedDate(world, competition);
                if (date < 0) break;

                for (int i = 0; i < world.Fixtures.Count; i++)
                {
                    Fixture f = world.Fixtures[i];
                    if (f.Competition != competition || f.Played || f.Date != date) continue;

                    QuickResult result = QuickMatch.Play(world, rng, f.Home, f.Away,
                        SimulationTier.Background, competition);
                    sim.ApplyResult(i, result, SimulationTier.Background);
                }

                SeasonScheduler.AdvanceCupRound(world, competition, new GameDate(date), rng);
            }

            Assert.IsFalse(cup.InGroupPhase, "The group phase never finished.");
            Assert.AreEqual(cup.GroupCount * cup.QualifyPerGroup, cup.Remaining.Count,
                "The knockout field is not two clubs from every group.");

            int firstKnockoutRound = cup.GroupRounds + 1;
            int ties = 0;

            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (f.Competition != competition || f.Round != firstKnockoutRound) continue;

                ties++;
                Assert.AreNotEqual(cup.GroupOf(f.Home), cup.GroupOf(f.Away),
                    world.ClubName(f.Home) + " drew a club from its own group.");
            }

            Assert.AreEqual(cup.Remaining.Count / 2, ties,
                "The first knockout round does not pair up the whole field.");
        }

        /// <summary>Earliest date with an unplayed fixture in a competition, or -1 when there are none.</summary>
        private static int NextUnplayedDate(WorldDatabase world, int competition)
        {
            int date = -1;
            for (int i = 0; i < world.Fixtures.Count; i++)
            {
                Fixture f = world.Fixtures[i];
                if (f.Competition != competition || f.Played) continue;
                if (date < 0 || f.Date < date) date = f.Date;
            }
            return date;
        }
    }

}
