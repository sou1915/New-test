using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Everything that happens between seasons: champions crowned, clubs promoted and relegated,
    /// careers ended, and a new generation brought through.
    ///
    /// This is what makes a long save interesting. A club that overperforms rises, its finances
    /// improve, it attracts better players and better youth — and the reverse spiral is just as
    /// real, which is how a giant collapses over a decade without anything scripting it.
    /// </summary>
    public static class SeasonRollover
    {
        public static void Run(WorldDatabase db, Rng rng, NewsSystem news, int playerClub)
        {
            RecordTitles(db, news, playerClub);
            ApplyPrizeMoney(db);
            PromoteAndRelegate(db, news);
            AgeAndDevelop(db, rng);
            Retirements(db, rng, news, playerClub);
            YouthIntake(db, rng, news, playerClub);
            ExpireContracts(db, rng);
            ArchiveSeasonStats(db);
            AdjustClubReputations(db);
            ResetSeasonState(db);
        }

        // ---- honours -----------------------------------------------------------

        private static void RecordTitles(WorldDatabase db, NewsSystem news, int playerClub)
        {
            short season = (short)db.Today.SeasonStartYear;

            for (int c = 0; c < db.Competitions.Count; c++)
            {
                int winner = -1;
                int runnerUp = -1;

                LeagueStandings table = db.StandingsFor(c);
                if (table != null && table.Size >= 2)
                {
                    winner = table.ClubAtPosition(1);
                    runnerUp = table.ClubAtPosition(2);
                }
                else if (db.Cups != null && c < db.Cups.Length && db.Cups[c] != null)
                {
                    winner = db.Cups[c].Winner;
                }

                if (winner < 0) continue;

                TitleRecord record = new TitleRecord();
                record.Competition = c;
                record.SeasonStartYear = season;
                record.Winner = winner;
                record.RunnerUp = runnerUp;
                record.WinningManager = db.Clubs.ManagerId[winner];
                FindTopScorer(db, c, out record.TopScorerPlayer, out record.TopScorerGoals);
                record.PlayerOfTheSeason = record.TopScorerPlayer;

                db.History.RecordTitle(record);
                news.TitleWon(winner, c, playerClub);

                int manager = db.Clubs.ManagerId[winner];
                if (manager >= 0) db.Staff.TrophiesWon[manager]++;

                List<int> squad = db.Clubs.Squad[winner];
                if (squad != null)
                {
                    for (int i = 0; i < squad.Count; i++) db.Players.CareerTrophies[squad[i]]++;
                }
            }
        }

        private static void FindTopScorer(WorldDatabase db, int competition, out int player, out short goals)
        {
            player = -1;
            goals = 0;

            List<int> clubs = db.Competitions.Clubs[competition];
            if (clubs == null) return;

            for (int i = 0; i < clubs.Count; i++)
            {
                List<int> squad = db.Clubs.Squad[clubs[i]];
                if (squad == null) continue;

                for (int j = 0; j < squad.Count; j++)
                {
                    int p = squad[j];
                    if (db.Players.SeasonGoals[p] > goals)
                    {
                        goals = db.Players.SeasonGoals[p];
                        player = p;
                    }
                }
            }
        }

        private static void ApplyPrizeMoney(WorldDatabase db)
        {
            for (int c = 0; c < db.Competitions.Count; c++)
            {
                LeagueStandings table = db.StandingsFor(c);
                if (table == null) continue;

                long winnerPrize = db.Competitions.PrizeMoneyWinner[c];
                long perPlace = db.Competitions.PrizeMoneyPerPosition[c];

                for (int position = 1; position <= table.Size; position++)
                {
                    int club = table.ClubAtPosition(position);
                    if (club < 0) continue;

                    long money = perPlace * (table.Size - position + 1);
                    if (position == 1) money += winnerPrize;

                    db.Clubs.Balance[club] += money;
                    db.Clubs.TransferBudget[club] += money / 3;
                }
            }
        }

        // ---- promotion and relegation -------------------------------------------

        private static void PromoteAndRelegate(WorldDatabase db, NewsSystem news)
        {
            for (int c = 0; c < db.Competitions.Count; c++)
            {
                if (!db.Competitions.IsLeague(c)) continue;

                int above = db.Competitions.PromotesTo[c];
                if (above < 0) continue;

                LeagueStandings lower = db.StandingsFor(c);
                LeagueStandings upper = db.StandingsFor(above);
                if (lower == null || upper == null) continue;

                int slots = MathX.Min(db.Competitions.PromotionSlots[c],
                    MathX.Min(lower.Size, upper.Size) - 1);
                if (slots <= 0) continue;

                List<int> promoted = new List<int>(slots);
                List<int> relegated = new List<int>(slots);

                for (int i = 1; i <= slots; i++)
                {
                    int up = lower.ClubAtPosition(i);
                    int down = upper.ClubAtPosition(upper.Size - i + 1);
                    if (up >= 0) promoted.Add(up);
                    if (down >= 0) relegated.Add(down);
                }

                for (int i = 0; i < promoted.Count; i++)
                {
                    MoveClub(db, promoted[i], c, above);
                }
                for (int i = 0; i < relegated.Count; i++)
                {
                    MoveClub(db, relegated[i], above, c);
                }

                if (promoted.Count > 0)
                {
                    news.Push(NewsCategory.Competition,
                        db.ClubName(promoted[0]) + " promoted to the " + db.CompetitionName(above),
                        db.ClubName(promoted[0]) + " go up as champions.", promoted[0], -1, false);
                }
            }
        }

        private static void MoveClub(WorldDatabase db, int club, int from, int to)
        {
            db.Competitions.Clubs[from].Remove(club);
            if (!db.Competitions.Clubs[to].Contains(club)) db.Competitions.Clubs[to].Add(club);
            db.Clubs.League[club] = to;
        }

        // ---- players ------------------------------------------------------------

        private static void AgeAndDevelop(WorldDatabase db, Rng rng)
        {
            for (int p = 0; p < db.Players.Count; p++)
            {
                if (db.Players.State[p] != (byte)PlayerStatus.Active) continue;
                db.Players.LastSeasonAbility[p] = db.Players.CurrentAbility[p];

                // Loans expire in the summer.
                if (db.Players.ParentClub[p] >= 0 && db.Players.LoanUntil[p] <= db.Today.Day)
                {
                    int parent = db.Players.ParentClub[p];
                    int current = db.Players.Club[p];
                    if (current >= 0) db.Clubs.Unregister(current, p);
                    db.Clubs.Register(parent, p, db.Players);
                    db.Players.ParentClub[p] = -1;
                }
            }
        }

        private static void Retirements(WorldDatabase db, Rng rng, NewsSystem news, int playerClub)
        {
            for (int p = 0; p < db.Players.Count; p++)
            {
                if (db.Players.State[p] != (byte)PlayerStatus.Active) continue;

                int age = db.Players.Age(p, db.Today);
                float chance = DevelopmentCurves.RetirementChance(age, db.Players.CurrentAbility[p]);
                if (chance <= 0f || !rng.Chance(chance)) continue;

                int club = db.Players.Club[p];
                db.Players.State[p] = (byte)PlayerStatus.Retired;
                if (club >= 0) db.Clubs.Unregister(club, p);
                db.Players.Club[p] = -1;

                news.PlayerRetires(p, playerClub);

                // Some of them come back on the other side of the touchline, which is what keeps
                // the staff pool refreshed with recognisable names across a long save.
                if (rng.Chance(0.18f)) ConvertToStaff(db, rng, p);
            }
        }

        private static void ConvertToStaff(WorldDatabase db, Rng rng, int player)
        {
            int s = db.Staff.Add();

            db.Staff.FirstName[s] = db.Players.FirstName[player];
            db.Staff.LastName[s] = db.Players.LastName[player];
            db.Staff.Nation[s] = db.Players.Nation[player];
            db.Staff.BirthDate[s] = db.Players.BirthDate[player];
            db.Staff.Club[s] = -1;

            bool becomesManager = rng.Chance(0.35f);
            db.Staff.Role[s] = (byte)(becomesManager ? StaffRole.Manager
                : rng.Chance(0.5f) ? StaffRole.Coach : StaffRole.Scout);

            // A great player does not automatically make a great coach, but reputation carries over.
            float basis = MathX.Remap(db.Players.CurrentAbility[player], 40f, 190f, 7f, 13f);
            for (int a = 0; a < StaffAttr.Count; a++)
            {
                db.Staff.SetAttr(s, a, MathX.RoundToInt(rng.Gaussian(basis, 3.2f)));
            }

            db.Staff.Reputation[s] = (short)MathX.Clamp(db.Players.Reputation[player] * 0.7f, 20f, 190f);
            db.Staff.Wage[s] = MathX.Max(800, db.Staff.Reputation[s] * 60);
            db.Staff.CareerStartDate[s] = db.Today.Day;

            if (becomesManager)
            {
                db.Staff.PreferredFormation[s] = (byte)rng.Next(FormationCatalogue.Count);
                db.Staff.TacticalIdentity[s] = (byte)rng.Next(TacticalIdentities.Count);
            }
        }

        // ---- youth --------------------------------------------------------------

        /// <summary>
        /// Every club produces an intake. Quality tracks youth facilities, recruitment and club
        /// reputation, so investing in the academy genuinely changes what comes through — and a
        /// small club with good facilities can out-produce a bigger one that neglected them.
        /// </summary>
        private static void YouthIntake(WorldDatabase db, Rng rng, NewsSystem news, int playerClub)
        {
            for (int club = 0; club < db.Clubs.Count; club++)
            {
                int facilities = db.Clubs.YouthFacilities[club];
                int recruitment = db.Clubs.YouthRecruitment[club];
                int reputation = db.Clubs.Reputation[club];

                int count = MathX.Clamp(2 + recruitment / 6 + rng.Next(3), 2, 7);

                int best = -1;
                int bestPotential = 0;

                for (int i = 0; i < count; i++)
                {
                    int p = CreateYouthPlayer(db, rng, club, facilities, recruitment, reputation);
                    if (db.Players.PotentialAbility[p] > bestPotential)
                    {
                        bestPotential = db.Players.PotentialAbility[p];
                        best = p;
                    }
                }

                if (club == playerClub) news.YouthIntake(club, count, best, playerClub);
            }
        }

        private static int CreateYouthPlayer(WorldDatabase db, Rng rng, int club, int facilities,
            int recruitment, int reputation)
        {
            int p = db.Players.Add();

            int nation = db.Clubs.Nation[club];
            int region = db.Nations.NameRegion[nation];
            string[] firstNames = NameData.FirstNames(region);
            string[] lastNames = NameData.LastNames(region);

            db.Players.FirstName[p] = db.Names.Intern(firstNames[rng.Next(firstNames.Length)]);
            db.Players.LastName[p] = db.Names.Intern(lastNames[rng.Next(lastNames.Length)]);
            db.Players.Nation[p] = (short)nation;
            db.Players.SecondNation[p] = -1;

            int age = rng.Range(15, 18);
            db.Players.BirthDate[p] = GameDate.FromYmd(
                db.Today.Year - age, rng.Range(1, 13), rng.Range(1, 28)).Day;

            // Potential is where the academy investment pays off.
            float centre = MathX.Remap(recruitment * 0.4f + facilities * 0.3f + reputation * 0.06f,
                2f, 26f, 55f, 145f);
            int potential = MathX.Clamp(MathX.RoundToInt(rng.Gaussian(centre, 22f)), 30, 200);

            // The occasional generational talent, regardless of the club.
            if (rng.Chance(0.008f)) potential = MathX.Clamp(potential + rng.Range(25, 55), 30, 200);

            int current = MathX.Clamp(
                MathX.RoundToInt(potential * DevelopmentCurves.MaturityAt(age) * rng.Range(0.75f, 0.95f)),
                15, potential);

            db.Players.PotentialAbility[p] = (short)potential;
            db.Players.CurrentAbility[p] = (short)current;
            db.Players.LastSeasonAbility[p] = (short)current;
            db.Players.Reputation[p] = (short)MathX.Clamp(current * 0.5f, 10f, 120f);
            db.Players.DevelopmentCurve[p] = (byte)rng.Next(DevelopmentCurves.Count);
            db.Players.Status[p] = (byte)SquadStatus.Youth;
            db.Players.Condition[p] = 100;
            db.Players.Sharpness[p] = 40;
            db.Players.Morale[p] = 80;
            db.Players.Form[p] = 55;
            db.Players.Foot[p] = (byte)(rng.Chance(0.75f) ? Foot.Right : Foot.Left);
            db.Players.Height[p] = (byte)MathX.Clamp(MathX.RoundToInt(rng.Gaussian(40f, 5f)), 20, 70);
            db.Players.Weight[p] = (byte)MathX.Clamp(MathX.RoundToInt(rng.Gaussian(33f, 5f)), 15, 60);

            Position position = PickYouthPosition(rng);
            db.Players.SetPositionRating(p, position, 20);
            if (position != Position.GK) db.Players.SetPositionRating(p, Position.GK, 0);

            float[] weights = RoleWeights.For(position);
            float mean = MathX.Remap(current, 20f, 200f, 3.5f, 17f);

            for (int a = 0; a < Attr.Count; a++)
            {
                float target = weights[a] > 0f ? mean * MathX.Remap(weights[a], 0f, 5f, 0.9f, 1.35f)
                    : mean * 0.62f;
                bool keeperAttr = a >= Attr.GoalkeepingStart;
                if (keeperAttr && position != Position.GK) target = rng.Range(1f, 4f);
                db.Players.SetAttr(p, a, MathX.RoundToInt(rng.Gaussian(target, 2f)));
            }

            for (int h = 0; h < Hidden.Count; h++)
            {
                db.Players.SetHidden(p, h, MathX.RoundToInt(rng.Gaussian(10.5f, 3.8f)));
            }

            int traits = rng.Range(1, 3);
            for (int i = 0; i < traits; i++)
            {
                db.Players.AddTrait(p, Traits.All[rng.Next(Traits.All.Length)]);
            }

            db.Players.Wage[p] = rng.Range(300, 900);
            db.Players.ContractExpiry[p] = GameDate.FromYmd(db.Today.Year + 3, 6, 30).Day;
            db.Players.Value[p] = WorldGenerator.MarketValue(current, potential, age, reputation);
            db.Players.SquadNumber[p] = (byte)rng.Range(30, 60);

            db.Clubs.Register(club, p, db.Players);
            return p;
        }

        private static Position PickYouthPosition(Rng rng)
        {
            // Roughly the distribution of a real academy year group.
            int roll = rng.Next(100);
            if (roll < 9) return Position.GK;
            if (roll < 24) return Position.DC;
            if (roll < 33) return Position.DL;
            if (roll < 42) return Position.DR;
            if (roll < 52) return Position.DM;
            if (roll < 68) return Position.MC;
            if (roll < 76) return Position.AML;
            if (roll < 84) return Position.AMR;
            if (roll < 90) return Position.AMC;
            return Position.ST;
        }

        // ---- contracts and bookkeeping -------------------------------------------

        private static void ExpireContracts(WorldDatabase db, Rng rng)
        {
            for (int p = 0; p < db.Players.Count; p++)
            {
                if (db.Players.State[p] != (byte)PlayerStatus.Active) continue;
                if (db.Players.ContractExpiry[p] > db.Today.Day) continue;

                int club = db.Players.Club[p];
                if (club < 0) continue;

                // Most contracts get renewed quietly; the rest walk away on a free.
                bool renew = rng.Chance(MathX.Remap(db.Players.Unhappiness[p], 0f, 100f, 0.85f, 0.2f));

                if (renew)
                {
                    db.Players.ContractExpiry[p] =
                        GameDate.FromYmd(db.Today.Year + rng.Range(2, 5), 6, 30).Day;
                    db.Players.Wage[p] = MathX.RoundToInt(db.Players.Wage[p] * rng.Range(1.0f, 1.25f));
                }
                else
                {
                    db.Clubs.Unregister(club, p);
                    db.Players.Club[p] = -1;
                    db.Players.State[p] = (byte)PlayerStatus.FreeAgent;
                }
            }
        }

        private static void ArchiveSeasonStats(WorldDatabase db)
        {
            short season = (short)db.Today.SeasonStartYear;

            for (int p = 0; p < db.Players.Count; p++)
            {
                if (db.Players.SeasonApps[p] == 0 && db.Players.SeasonSubApps[p] == 0) continue;

                CareerSpell spell = new CareerSpell();
                spell.Club = db.Players.Club[p];
                spell.SeasonStartYear = season;
                spell.Apps = (short)(db.Players.SeasonApps[p] + db.Players.SeasonSubApps[p]);
                spell.Goals = db.Players.SeasonGoals[p];
                spell.Assists = db.Players.SeasonAssists[p];
                spell.Ability = db.Players.CurrentAbility[p];
                spell.AverageRating = db.Players.AverageRating(p);

                db.Careers.Add(db.Players, p, spell);
            }
        }

        /// <summary>
        /// Club reputation follows results over time. This is the slow engine behind the whole
        /// world moving: reputation drives finances, which drive signings, which drive results.
        /// </summary>
        private static void AdjustClubReputations(WorldDatabase db)
        {
            for (int c = 0; c < db.Competitions.Count; c++)
            {
                LeagueStandings table = db.StandingsFor(c);
                if (table == null || table.Size < 2) continue;

                int leagueReputation = db.Competitions.Reputation[c];

                for (int position = 1; position <= table.Size; position++)
                {
                    int club = table.ClubAtPosition(position);
                    if (club < 0) continue;

                    // Finishing high in a strong league is worth more than winning a weak one.
                    float placeValue = MathX.Remap(position, 1f, table.Size, 1f, 0f);
                    float target = leagueReputation * (0.72f + placeValue * 0.45f);

                    db.Clubs.Reputation[club] = (short)MathX.Clamp(
                        MathX.Lerp(db.Clubs.Reputation[club], target, 0.12f), 20f, 200f);
                }
            }
        }

        private static void ResetSeasonState(WorldDatabase db)
        {
            for (int p = 0; p < db.Players.Count; p++)
            {
                db.Players.ResetSeasonStats(p);
                db.Players.Suspension[p] = 0;
                db.Players.DisciplinaryPoints[p] = 0;
            }

            for (int club = 0; club < db.Clubs.Count; club++)
            {
                db.Clubs.RecalculateWageSpend(club, db.Players);
                db.Clubs.BoardExpectation[club] = (byte)ExpectationFor(db, club);
                db.Clubs.BoardConfidence[club] = (byte)MathX.Clamp(
                    db.Clubs.BoardConfidence[club] * 0.5f + 32f, 15f, 90f);
            }
        }

        private static int ExpectationFor(WorldDatabase db, int club)
        {
            int league = db.Clubs.League[club];
            if (league < 0) return BoardExpectations.RespectableFinish;

            List<int> clubs = db.Competitions.Clubs[league];
            int better = 0;
            for (int i = 0; i < clubs.Count; i++)
            {
                if (db.Clubs.Reputation[clubs[i]] > db.Clubs.Reputation[club]) better++;
            }

            float fraction = clubs.Count <= 1 ? 0.5f : (float)better / (clubs.Count - 1);

            if (db.Competitions.Tier[league] > 1)
            {
                return fraction <= 0.25f ? BoardExpectations.Promotion : BoardExpectations.RespectableFinish;
            }

            if (fraction <= 0.08f) return BoardExpectations.WinTheLeague;
            if (fraction <= 0.20f) return BoardExpectations.ChallengeForTitle;
            if (fraction <= 0.38f) return BoardExpectations.QualifyForContinental;
            if (fraction <= 0.60f) return BoardExpectations.TopHalf;
            if (fraction <= 0.80f) return BoardExpectations.RespectableFinish;
            return BoardExpectations.AvoidRelegation;
        }
    }
}
