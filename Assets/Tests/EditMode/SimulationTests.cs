using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;
using Dugout.Simulation;
using NUnit.Framework;

namespace Dugout.Tests
{
    /// <summary>
    /// Tests for the engine-free layers. These need no Unity runtime, no scene and no device,
    /// which is the practical payoff of keeping the simulation out of the engine assemblies.
    /// </summary>
    public class CalendarTests
    {
        [Test]
        public void RoundTripsYearMonthDay()
        {
            for (int year = 2000; year < 2060; year += 7)
            {
                for (int month = 1; month <= 12; month++)
                {
                    GameDate date = GameDate.FromYmd(year, month, 15);
                    int y, m, d;
                    date.ToYmd(out y, out m, out d);

                    Assert.AreEqual(year, y);
                    Assert.AreEqual(month, m);
                    Assert.AreEqual(15, d);
                }
            }
        }

        [Test]
        public void HandlesLeapYears()
        {
            Assert.AreEqual(29, GameDate.DaysInMonth(2024, 2));
            Assert.AreEqual(28, GameDate.DaysInMonth(2023, 2));
            Assert.AreEqual(29, GameDate.DaysInMonth(2000, 2));
            Assert.AreEqual(28, GameDate.DaysInMonth(2100, 2));
        }

        [Test]
        public void AgeIsWholeYears()
        {
            GameDate born = GameDate.FromYmd(2000, 6, 15);

            Assert.AreEqual(24, GameDate.YearsBetween(born, GameDate.FromYmd(2024, 6, 15)));
            Assert.AreEqual(23, GameDate.YearsBetween(born, GameDate.FromYmd(2024, 6, 14)));
            Assert.AreEqual(24, GameDate.YearsBetween(born, GameDate.FromYmd(2024, 12, 31)));
        }

        [Test]
        public void SeasonRollsOverInJuly()
        {
            Assert.AreEqual(2025, GameDate.FromYmd(2025, 8, 1).SeasonStartYear);
            Assert.AreEqual(2024, GameDate.FromYmd(2025, 5, 1).SeasonStartYear);
            Assert.AreEqual(2025, GameDate.FromYmd(2025, 7, 1).SeasonStartYear);
        }

        [Test]
        public void AddMonthsClampsShortMonths()
        {
            GameDate january31 = GameDate.FromYmd(2025, 1, 31);
            GameDate february = january31.AddMonths(1);

            int y, m, d;
            february.ToYmd(out y, out m, out d);
            Assert.AreEqual(2, m);
            Assert.AreEqual(28, d);
        }
    }

    public class RandomTests
    {
        [Test]
        public void SameSeedProducesSameSequence()
        {
            Rng a = new Rng(12345);
            Rng b = new Rng(12345);

            for (int i = 0; i < 1000; i++)
            {
                Assert.AreEqual(a.NextULong(), b.NextULong());
            }
        }

        [Test]
        public void DifferentSeedsDiverge()
        {
            Rng a = new Rng(1);
            Rng b = new Rng(2);

            bool differs = false;
            for (int i = 0; i < 32 && !differs; i++)
            {
                if (a.NextULong() != b.NextULong()) differs = true;
            }

            Assert.IsTrue(differs, "Two different seeds produced identical output.");
        }

        [Test]
        public void ValueStaysInUnitInterval()
        {
            Rng rng = new Rng(99);
            for (int i = 0; i < 20000; i++)
            {
                float value = rng.Value();
                Assert.GreaterOrEqual(value, 0f);
                Assert.Less(value, 1f);
            }
        }

        [Test]
        public void RangeRespectsBounds()
        {
            Rng rng = new Rng(7);
            for (int i = 0; i < 10000; i++)
            {
                int value = rng.Range(5, 9);
                Assert.GreaterOrEqual(value, 5);
                Assert.Less(value, 9);
            }
        }

        [Test]
        public void StateSaveRestoresSequence()
        {
            Rng rng = new Rng(4242);
            for (int i = 0; i < 50; i++) rng.NextULong();

            ulong s0, s1;
            rng.SaveState(out s0, out s1);
            ulong expected = rng.NextULong();

            rng.LoadState(s0, s1);
            Assert.AreEqual(expected, rng.NextULong());
        }
    }

    public class FormationTests
    {
        [Test]
        public void EveryFormationHasElevenSlots()
        {
            for (int i = 0; i < FormationCatalogue.Count; i++)
            {
                Formation formation = FormationCatalogue.Get(i);
                Assert.AreEqual(Formation.SlotCount, formation.Slots.Length,
                    formation.Name + " does not have eleven slots.");
            }
        }

        [Test]
        public void EveryFormationHasExactlyOneGoalkeeper()
        {
            for (int i = 0; i < FormationCatalogue.Count; i++)
            {
                Formation formation = FormationCatalogue.Get(i);

                int keepers = 0;
                for (int s = 0; s < formation.Slots.Length; s++)
                {
                    if (formation.Slots[s].Position == Position.GK) keepers++;
                }

                Assert.AreEqual(1, keepers, formation.Name + " has " + keepers + " goalkeepers.");
            }
        }

        [Test]
        public void FormationSlotsAreInsideThePitch()
        {
            for (int i = 0; i < FormationCatalogue.Count; i++)
            {
                Formation formation = FormationCatalogue.Get(i);
                for (int s = 0; s < formation.Slots.Length; s++)
                {
                    FormationSlot slot = formation.Slots[s];
                    Assert.That(slot.X, Is.InRange(0f, 100f), formation.Name + " slot " + s + " X");
                    Assert.That(slot.Y, Is.InRange(0f, 100f), formation.Name + " slot " + s + " Y");
                }
            }
        }

        [Test]
        public void DefaultRolesAreValidForTheirPositions()
        {
            for (int i = 0; i < FormationCatalogue.Count; i++)
            {
                Formation formation = FormationCatalogue.Get(i);
                for (int s = 0; s < formation.Slots.Length; s++)
                {
                    Position position = formation.Slots[s].Position;
                    int role = Roles.DefaultFor(position);

                    Assert.IsTrue(Roles.Allows(role, position),
                        Roles.NameOf(role) + " is not valid at " + Positions.Name(position));
                    Assert.IsTrue(Roles.AllowsDuty(role, Roles.DefaultDutyFor(position)),
                        Roles.NameOf(role) + " does not allow its default duty.");
                }
            }
        }
    }

    public class TacticOptionTests
    {
        [Test]
        public void EveryOptionIsDefined()
        {
            for (int i = 0; i < Tactic.Count; i++)
            {
                TacticOptionDef def = Tactic.Def(i);
                Assert.IsNotNull(def.Labels, "Option " + i + " has no labels.");
                Assert.GreaterOrEqual(def.Labels.Length, 2, "Option " + i + " needs at least two steps.");
                Assert.IsNotEmpty(def.Name, "Option " + i + " has no name.");
                Assert.Less(def.Default, def.Labels.Length, "Option " + i + " default is out of range.");
            }
        }

        [Test]
        public void EveryOptionBelongsToExactlyOneCategory()
        {
            int total = 0;
            for (int c = 0; c < TacticCategories.Count; c++)
            {
                total += Tactic.InCategory((TacticCategory)c).Length;
            }

            Assert.AreEqual(Tactic.Count, total,
                "Options are missing from, or duplicated across, the category listings.");
        }

        [Test]
        public void SpecRequiresAtLeastSixtyOptions()
        {
            Assert.GreaterOrEqual(Tactic.Count, 60);
        }
    }

    /// <summary>
    /// The important ones: proof that changing an instruction actually changes the numbers the
    /// match engine runs on, rather than merely being stored.
    /// </summary>
    public class TacticalModelTests
    {
        private static TacticalModel Build(System.Action<TeamTactics> configure)
        {
            TeamTactics tactics = new TeamTactics();
            if (configure != null) configure(tactics);

            TacticalModel model = new TacticalModel();
            model.Rebuild(tactics, MatchSituation.Neutral());
            return model;
        }

        [Test]
        public void HigherDefensiveLinePushesTheBackLineUp()
        {
            TacticalModel deep = Build(t => t.Set(Tactic.DefensiveLine, 0));
            TacticalModel high = Build(t => t.Set(Tactic.DefensiveLine, 4));

            Assert.Greater(high.DefensiveLineY, deep.DefensiveLineY + 15f,
                "Very High should sit well over fifteen metres higher than Very Deep.");
        }

        [Test]
        public void PressingIntensityDrivesRadiusAndStaminaCost()
        {
            TacticalModel low = Build(t => t.Set(Tactic.PressingIntensity, 0));
            TacticalModel high = Build(t => t.Set(Tactic.PressingIntensity, 4));

            Assert.Greater(high.PressingRadius, low.PressingRadius);
            Assert.Greater(high.PressingAggression, low.PressingAggression);

            // Pressing must cost something, or it would always be correct to press maximally.
            Assert.Greater(high.StaminaDrainMultiplier, low.StaminaDrainMultiplier);
        }

        [Test]
        public void NeverPressingAlmostEliminatesClosingDown()
        {
            TacticalModel never = Build(t => t.Set(Tactic.PressingTrigger, 0));
            TacticalModel always = Build(t => t.Set(Tactic.PressingTrigger, 4));

            Assert.Less(never.PressingRadius, always.PressingRadius * 0.5f);
        }

        [Test]
        public void PassingDirectnessChangesPassLength()
        {
            TacticalModel shortPassing = Build(t => t.Set(Tactic.PassingDirectness, 0));
            TacticalModel direct = Build(t => t.Set(Tactic.PassingDirectness, 4));

            Assert.Less(shortPassing.PassLengthMean, 12f);
            Assert.Greater(direct.PassLengthMean, 28f);
        }

        [Test]
        public void TempoChangesTimeOnBall()
        {
            TacticalModel slow = Build(t => t.Set(Tactic.Tempo, 0));
            TacticalModel fast = Build(t => t.Set(Tactic.Tempo, 4));

            Assert.Greater(slow.TimeOnBall, fast.TimeOnBall * 2f);
        }

        [Test]
        public void ChannelInstructionsBiasTheAttack()
        {
            TacticalModel left = Build(t => t.Set(Tactic.PlayDownLeft, 1));
            TacticalModel centre = Build(t => t.Set(Tactic.PlayThroughMiddle, 1));

            Assert.Greater(left.LeftChannelWeight, left.RightChannelWeight);
            Assert.Greater(centre.CentreChannelWeight, centre.LeftChannelWeight);
        }

        [Test]
        public void ChannelWeightsAlwaysSumToOne()
        {
            TacticalModel model = Build(t =>
            {
                t.Set(Tactic.PlayDownLeft, 1);
                t.Set(Tactic.PlayDownRight, 1);
                t.Set(Tactic.PlayThroughMiddle, 1);
                t.Set(Tactic.FinalThirdFocus, 0);
            });

            float sum = model.LeftChannelWeight + model.CentreChannelWeight + model.RightChannelWeight;
            Assert.That(sum, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void WorkBallIntoBoxSuppressesLongRangeShooting()
        {
            TacticalModel free = Build(t => t.Set(Tactic.ShootOnSight, 4));
            TacticalModel patient = Build(t =>
            {
                t.Set(Tactic.ShootOnSight, 4);
                t.Set(Tactic.WorkBallIntoBox, 1);
            });

            Assert.Less(patient.ShootDistanceThreshold, free.ShootDistanceThreshold);
            Assert.Less(patient.ShootAppetite, free.ShootAppetite);
        }

        [Test]
        public void CompactnessNarrowsTheVerticalBlock()
        {
            TacticalModel loose = Build(t => t.Set(Tactic.Compactness, 0));
            TacticalModel compact = Build(t => t.Set(Tactic.Compactness, 4));

            Assert.Greater(loose.VerticalCompression, compact.VerticalCompression);
        }

        [Test]
        public void TeamWidthChangesTheShapeSpread()
        {
            TacticalModel narrow = Build(t => t.Set(Tactic.TeamWidth, 0));
            TacticalModel wide = Build(t => t.Set(Tactic.TeamWidth, 4));

            Assert.Less(narrow.WidthScale, wide.WidthScale);

            // And it must actually move players, not just the scale factor.
            float narrowSpread = Spread(narrow);
            float wideSpread = Spread(wide);
            Assert.Greater(wideSpread, narrowSpread);
        }

        private static float Spread(TacticalModel model)
        {
            float min = float.MaxValue;
            float max = float.MinValue;

            for (int i = 1; i < Formation.SlotCount; i++)
            {
                float x = model.SlotBase[i].X;
                if (x < min) min = x;
                if (x > max) max = x;
            }

            return max - min;
        }

        [Test]
        public void ProtectingALeadMakesTheTeamMoreConservative()
        {
            TeamTactics tactics = new TeamTactics();
            tactics.Set(Tactic.ProtectTheLead, 2);

            MatchSituation level = MatchSituation.Neutral();
            level.MinutesPlayed = 80;

            MatchSituation ahead = MatchSituation.Neutral();
            ahead.MinutesPlayed = 80;
            ahead.GoalDifference = 2;

            TacticalModel levelModel = new TacticalModel();
            levelModel.Rebuild(tactics, level);

            TacticalModel aheadModel = new TacticalModel();
            aheadModel.Rebuild(tactics, ahead);

            Assert.Less(aheadModel.DefensiveLineY, levelModel.DefensiveLineY,
                "A two-goal lead with Protect The Lead on should drop the line.");
            Assert.Greater(aheadModel.TimeWastingFactor, levelModel.TimeWastingFactor);
        }

        [Test]
        public void ChasingTheGamePushesTheTeamUp()
        {
            TeamTactics tactics = new TeamTactics();
            tactics.Set(Tactic.ChaseTheGame, 2);

            MatchSituation behind = MatchSituation.Neutral();
            behind.MinutesPlayed = 85;
            behind.GoalDifference = -2;

            MatchSituation level = MatchSituation.Neutral();
            level.MinutesPlayed = 85;

            TacticalModel behindModel = new TacticalModel();
            behindModel.Rebuild(tactics, behind);

            TacticalModel levelModel = new TacticalModel();
            levelModel.Rebuild(tactics, level);

            Assert.Greater(behindModel.DefensiveLineY, levelModel.DefensiveLineY);
        }

        [Test]
        public void FalseNineDropsTheStrikerOff()
        {
            TeamTactics normal = new TeamTactics();
            normal.ChangeFormation(FormationCatalogue.IndexOf("4-3-3"), false);

            TeamTactics falseNine = new TeamTactics();
            falseNine.ChangeFormation(FormationCatalogue.IndexOf("4-3-3"), false);
            falseNine.Set(Tactic.FalseNine, 1);

            TacticalModel normalModel = new TacticalModel();
            normalModel.Rebuild(normal, MatchSituation.Neutral());

            TacticalModel falseNineModel = new TacticalModel();
            falseNineModel.Rebuild(falseNine, MatchSituation.Neutral());

            int strikerSlot = -1;
            FormationSlot[] slots = normal.Slots();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Position == Position.ST) strikerSlot = i;
            }

            Assert.GreaterOrEqual(strikerSlot, 0, "4-3-3 should contain a striker.");
            Assert.Less(falseNineModel.SlotBase[strikerSlot].Y, normalModel.SlotBase[strikerSlot].Y,
                "A false nine should start deeper than an ordinary striker.");
        }

        [Test]
        public void PresetsProduceCoherentlyDifferentModels()
        {
            TeamTactics pressing = new TeamTactics();
            pressing.ApplyPreset(TacticalIdentities.HighPress);

            TeamTactics defensive = new TeamTactics();
            defensive.ApplyPreset(TacticalIdentities.Defensive);

            TacticalModel pressingModel = new TacticalModel();
            pressingModel.Rebuild(pressing, MatchSituation.Neutral());

            TacticalModel defensiveModel = new TacticalModel();
            defensiveModel.Rebuild(defensive, MatchSituation.Neutral());

            Assert.Greater(pressingModel.DefensiveLineY, defensiveModel.DefensiveLineY);
            Assert.Greater(pressingModel.PressingAggression, defensiveModel.PressingAggression);
        }
    }

    public class TeamTacticsTests
    {
        [Test]
        public void DefaultsMatchTheRegistry()
        {
            TeamTactics tactics = new TeamTactics();
            for (int i = 0; i < Tactic.Count; i++)
            {
                Assert.AreEqual(Tactic.DefaultOf(i), tactics.Get(i));
            }
            Assert.AreEqual(0, tactics.ChangedFromDefaultCount());
        }

        [Test]
        public void SettingsClampToTheirRange()
        {
            TeamTactics tactics = new TeamTactics();
            tactics.Set(Tactic.Mentality, 99);
            Assert.AreEqual(Tactic.StepsOf(Tactic.Mentality) - 1, tactics.Get(Tactic.Mentality));

            tactics.Set(Tactic.Mentality, -5);
            Assert.AreEqual(0, tactics.Get(Tactic.Mentality));
        }

        [Test]
        public void IndividualInstructionsFallBackToTheTeam()
        {
            TeamTactics tactics = new TeamTactics();
            Assert.AreEqual(2, tactics.ResolveIndividual(0, PlayerInstr.ClosingDown, 2));

            tactics.SetIndividual(0, PlayerInstr.ClosingDown, 4);
            Assert.AreEqual(4, tactics.ResolveIndividual(0, PlayerInstr.ClosingDown, 2));

            tactics.ClearIndividual(0, PlayerInstr.ClosingDown);
            Assert.AreEqual(2, tactics.ResolveIndividual(0, PlayerInstr.ClosingDown, 2));
        }

        [Test]
        public void ChangingShapeReconcilesInvalidRoles()
        {
            TeamTactics tactics = new TeamTactics();
            tactics.ChangeFormation(FormationCatalogue.IndexOf("4-3-3"), false);

            // Force a winger's role onto every slot, then switch to a shape with no wingers.
            for (int i = 0; i < Formation.SlotCount; i++) tactics.SlotRole[i] = (byte)Roles.Winger;

            tactics.ChangeFormation(FormationCatalogue.IndexOf("5-3-2"), true);

            FormationSlot[] slots = tactics.Slots();
            for (int i = 0; i < Formation.SlotCount && i < slots.Length; i++)
            {
                Assert.IsTrue(Roles.Allows(tactics.SlotRole[i], slots[i].Position),
                    "Slot " + i + " kept a role its position does not allow.");
            }
        }

        [Test]
        public void CloneIsIndependent()
        {
            TeamTactics original = new TeamTactics();
            original.Set(Tactic.Mentality, 4);

            TeamTactics copy = original.Clone();
            copy.Set(Tactic.Mentality, 0);

            Assert.AreEqual(4, original.Get(Tactic.Mentality));
            Assert.AreEqual(0, copy.Get(Tactic.Mentality));
        }
    }

    public class SaveStreamTests
    {
        [Test]
        public void RoundTripsPrimitives()
        {
            SaveWriter w = new SaveWriter(64);
            w.Int(-12345);
            w.Short(-321);
            w.Byte(200);
            w.Bool(true);
            w.Bool(false);
            w.Long(-9876543210L);
            w.Float(3.14159f);
            w.String("Ashford Rovers");
            w.ULong(18446744073709551615UL);
            w.Date(GameDate.FromYmd(2031, 3, 9));

            SaveReader r = new SaveReader(w.ToArray());
            Assert.AreEqual(-12345, r.Int());
            Assert.AreEqual(-321, r.Short());
            Assert.AreEqual(200, r.Byte());
            Assert.IsTrue(r.Bool());
            Assert.IsFalse(r.Bool());
            Assert.AreEqual(-9876543210L, r.Long());
            Assert.That(r.Float(), Is.EqualTo(3.14159f).Within(0.00001f));
            Assert.AreEqual("Ashford Rovers", r.String());
            Assert.AreEqual(18446744073709551615UL, r.ULong());
            Assert.AreEqual(GameDate.FromYmd(2031, 3, 9), r.Date());
        }

        [Test]
        public void RoundTripsArrays()
        {
            int[] ints = { 1, -2, 3, -4, 500000 };
            short[] shorts = { 7, -8, 9 };
            float[] floats = { 0.5f, -1.25f };
            byte[] bytes = { 1, 2, 3, 250 };

            SaveWriter w = new SaveWriter(64);
            w.IntArray(ints, ints.Length);
            w.ShortArray(shorts, shorts.Length);
            w.FloatArray(floats, floats.Length);
            w.ByteArray(bytes, bytes.Length);

            SaveReader r = new SaveReader(w.ToArray());
            CollectionAssert.AreEqual(ints, r.IntArray());
            CollectionAssert.AreEqual(shorts, r.ShortArray());
            CollectionAssert.AreEqual(floats, r.FloatArray());
            CollectionAssert.AreEqual(bytes, r.ByteArray());
        }

        [Test]
        public void EmptyAndNullStringsSurvive()
        {
            SaveWriter w = new SaveWriter(16);
            w.String(null);
            w.String(string.Empty);
            w.String("x");

            SaveReader r = new SaveReader(w.ToArray());
            Assert.AreEqual(string.Empty, r.String());
            Assert.AreEqual(string.Empty, r.String());
            Assert.AreEqual("x", r.String());
        }
    }

    public class NameBankTests
    {
        [Test]
        public void InterningIsStable()
        {
            NameBank bank = new NameBank(8);
            int a = bank.Intern("Rossi");
            int b = bank.Intern("Rossi");
            int c = bank.Intern("Bianchi");

            Assert.AreEqual(a, b);
            Assert.AreNotEqual(a, c);
            Assert.AreEqual("Rossi", bank.Get(a));
            Assert.AreEqual("Bianchi", bank.Get(c));
        }

        [Test]
        public void SurvivesSaveAndLoad()
        {
            NameBank bank = new NameBank(8);
            int rossi = bank.Intern("Rossi");
            int bianchi = bank.Intern("Bianchi");

            SaveWriter w = new SaveWriter(64);
            bank.Write(w);

            NameBank loaded = NameBank.Read(new SaveReader(w.ToArray()));
            Assert.AreEqual("Rossi", loaded.Get(rossi));
            Assert.AreEqual("Bianchi", loaded.Get(bianchi));
        }
    }

    public class LeagueTableTests
    {
        private static LeagueStandings MakeTable(int clubs)
        {
            List<int> ids = new List<int>(clubs);
            for (int i = 0; i < clubs; i++) ids.Add(i);
            return new LeagueStandings(0, ids);
        }

        [Test]
        public void AwardsThreePointsForAWin()
        {
            LeagueStandings table = MakeTable(4);
            table.ApplyResult(0, 1, 2, 0);

            Assert.AreEqual(3, table.Points[table.SlotOf(0)]);
            Assert.AreEqual(0, table.Points[table.SlotOf(1)]);
            Assert.AreEqual(1, table.PositionOf(0));
        }

        [Test]
        public void DrawsGiveBothSidesAPoint()
        {
            LeagueStandings table = MakeTable(4);
            table.ApplyResult(0, 1, 1, 1);

            Assert.AreEqual(1, table.Points[table.SlotOf(0)]);
            Assert.AreEqual(1, table.Points[table.SlotOf(1)]);
        }

        [Test]
        public void GoalDifferenceSeparatesEqualPoints()
        {
            LeagueStandings table = MakeTable(4);
            table.ApplyResult(0, 2, 5, 0); // club 0: +5
            table.ApplyResult(1, 3, 1, 0); // club 1: +1

            Assert.AreEqual(1, table.PositionOf(0));
            Assert.AreEqual(2, table.PositionOf(1));
        }

        [Test]
        public void GoalsScoredSeparatesEqualDifference()
        {
            LeagueStandings table = MakeTable(4);
            table.ApplyResult(0, 2, 3, 1); // +2, scored 3
            table.ApplyResult(1, 3, 2, 0); // +2, scored 2

            Assert.AreEqual(1, table.PositionOf(0));
            Assert.AreEqual(2, table.PositionOf(1));
        }
    }
}
