using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Save and load.
    ///
    /// The whole world is arrays, so a save is largely a sequence of block copies rather than an
    /// object graph walk. That is what makes it fast enough to run off the UI thread on a phone and
    /// small enough to keep several slots — a 40,000-player world lands in a handful of megabytes,
    /// where the same data as JSON would be an order of magnitude larger and would spend seconds
    /// in the garbage collector on the way out.
    /// </summary>
    public static class WorldSerializer
    {
        public const int FormatVersion = 3;
        private const uint Magic = 0x44475431; // "DGT1"

        public static byte[] Save(WorldDatabase db, CareerState career)
        {
            return Save(db, career, null);
        }

        public static byte[] Save(WorldDatabase db, CareerState career, RelationshipSystem relationships)
        {
            SaveWriter w = new SaveWriter(8 * 1024 * 1024);

            w.Int(unchecked((int)Magic));
            w.Int(FormatVersion);
            w.ULong(db.Seed);
            w.Date(db.Today);

            db.Names.Write(w);
            WriteNations(w, db.Nations);
            WriteCompetitions(w, db.Competitions);
            WriteClubs(w, db.Clubs);
            WritePlayers(w, db.Players);
            WriteStaff(w, db.Staff);
            WriteFixtures(w, db.Fixtures, db.FixtureCursor);
            WriteStandings(w, db);
            WriteHistory(w, db.History);
            WriteCareer(w, career);

            w.Bool(relationships != null);
            if (relationships != null) relationships.Write(w);

            WriteCups(w, db);

            return w.ToArray();
        }

        public static WorldDatabase Load(byte[] data, out CareerState career)
        {
            RelationshipSystem ignored;
            return Load(data, out career, out ignored);
        }

        public static WorldDatabase Load(byte[] data, out CareerState career,
            out RelationshipSystem relationships)
        {
            career = null;
            relationships = null;
            SaveReader r = new SaveReader(data);

            uint magic = unchecked((uint)r.Int());
            if (magic != Magic) return null;

            int version = r.Int();
            if (version > FormatVersion) return null;

            WorldDatabase db = new WorldDatabase();
            db.Seed = r.ULong();
            db.Today = r.Date();

            db.Names = NameBank.Read(r);
            db.Nations = ReadNations(r);
            db.Competitions = ReadCompetitions(r);
            db.Clubs = ReadClubs(r);
            db.Players = ReadPlayers(r);
            db.Staff = ReadStaff(r);
            ReadFixtures(r, db);
            ReadStandings(r, db);
            db.History = ReadHistory(r);
            db.Careers = new CareerHistory(4096);
            career = ReadCareer(r);

            // Version 1 saves stop here; anything older simply has no dressing room recorded.
            if (version >= 2 && !r.AtEnd && r.Bool())
            {
                relationships = RelationshipSystem.Read(r, db.Players.Count + 4096);
            }

            // Version 2 and earlier did not record cup progress, so those saves resume with the
            // brackets empty rather than with a half-finished competition.
            if (version >= 3 && !r.AtEnd) ReadCups(r, db);

            RebuildSquads(db);
            return db;
        }

        // ---- nations -----------------------------------------------------------

        private static void WriteNations(SaveWriter w, NationTable t)
        {
            w.Int(t.Count);
            for (int i = 0; i < t.Count; i++)
            {
                w.Int(t.Name[i]);
                w.Byte(t.Confederation[i]);
                w.Short(t.Reputation[i]);
                w.Byte(t.NameRegion[i]);
                w.Byte(t.LeagueCount[i]);
                w.Int(t.TopLeague[i]);
                w.Int(t.Cup[i]);
            }
        }

        private static NationTable ReadNations(SaveReader r)
        {
            int count = r.Int();
            NationTable t = new NationTable(count + 8);
            for (int i = 0; i < count; i++)
            {
                int n = t.Add();
                t.Name[n] = r.Int();
                t.Confederation[n] = r.Byte();
                t.Reputation[n] = r.Short();
                t.NameRegion[n] = r.Byte();
                t.LeagueCount[n] = r.Byte();
                t.TopLeague[n] = r.Int();
                t.Cup[n] = r.Int();
            }
            return t;
        }

        // ---- competitions -------------------------------------------------------

        private static void WriteCompetitions(SaveWriter w, CompetitionTable t)
        {
            w.Int(t.Count);
            for (int i = 0; i < t.Count; i++)
            {
                w.Int(t.Name[i]);
                w.Byte(t.Kind[i]);
                w.Short(t.Nation[i]);
                w.Byte(t.Confederation[i]);
                w.Byte(t.Tier[i]);
                w.Short(t.Reputation[i]);
                w.Byte(t.SimTier[i]);
                w.Byte(t.PromotionSlots[i]);
                w.Byte(t.RelegationSlots[i]);
                w.Byte(t.ContinentalSlots[i]);
                w.Byte(t.SecondaryContinentalSlots[i]);
                w.Int(t.PromotesTo[i]);
                w.Int(t.RelegatesTo[i]);
                w.Long(t.PrizeMoneyWinner[i]);
                w.Long(t.PrizeMoneyPerPosition[i]);
                w.Byte(t.RoundsPerSeason[i]);

                List<int> clubs = t.Clubs[i];
                w.Int(clubs.Count);
                for (int c = 0; c < clubs.Count; c++) w.Int(clubs[c]);
            }
        }

        private static CompetitionTable ReadCompetitions(SaveReader r)
        {
            int count = r.Int();
            CompetitionTable t = new CompetitionTable(count + 8);
            for (int i = 0; i < count; i++)
            {
                int c = t.Add();
                t.Name[c] = r.Int();
                t.Kind[c] = r.Byte();
                t.Nation[c] = r.Short();
                t.Confederation[c] = r.Byte();
                t.Tier[c] = r.Byte();
                t.Reputation[c] = r.Short();
                t.SimTier[c] = r.Byte();
                t.PromotionSlots[c] = r.Byte();
                t.RelegationSlots[c] = r.Byte();
                t.ContinentalSlots[c] = r.Byte();
                t.SecondaryContinentalSlots[c] = r.Byte();
                t.PromotesTo[c] = r.Int();
                t.RelegatesTo[c] = r.Int();
                t.PrizeMoneyWinner[c] = r.Long();
                t.PrizeMoneyPerPosition[c] = r.Long();
                t.RoundsPerSeason[c] = r.Byte();

                int clubCount = r.Int();
                for (int k = 0; k < clubCount; k++) t.Clubs[c].Add(r.Int());
            }
            return t;
        }

        // ---- clubs --------------------------------------------------------------

        private static void WriteClubs(SaveWriter w, ClubTable t)
        {
            w.Int(t.Count);
            for (int i = 0; i < t.Count; i++)
            {
                w.Int(t.Name[i]);
                w.Int(t.ShortName[i]);
                w.Int(t.StadiumName[i]);
                w.Short(t.Nation[i]);
                w.Int(t.League[i]);
                w.Short(t.FoundedYear[i]);
                w.Short(t.Reputation[i]);
                w.Long(t.Balance[i]);
                w.Long(t.TransferBudget[i]);
                w.Int(t.WageBudget[i]);
                w.Int(t.WageSpend[i]);
                w.Int(t.StadiumCapacity[i]);
                w.Byte(t.TrainingFacilities[i]);
                w.Byte(t.YouthFacilities[i]);
                w.Byte(t.YouthRecruitment[i]);
                w.Byte(t.ScoutingRange[i]);
                w.Byte(t.Philosophy[i]);
                w.Byte(t.Negotiation[i]);
                w.Byte(t.BoardConfidence[i]);
                w.Byte(t.FanConfidence[i]);
                w.Byte(t.BoardExpectation[i]);
                w.Int(t.ManagerId[i]);
                w.Int(t.PrimaryColour[i]);
                w.Int(t.SecondaryColour[i]);
                w.Int(t.ShortsColour[i]);
                w.Short(t.SeasonTicketPrice[i]);
                w.Byte(t.TacticalIdentity[i]);
                w.Byte(t.TrainingFocus[i]);
                w.Byte(t.TrainingIntensity[i]);

                for (int rv = 0; rv < ClubTable.MaxRivals; rv++)
                {
                    w.Int(t.Rivals[i * ClubTable.MaxRivals + rv]);
                }
            }
        }

        private static ClubTable ReadClubs(SaveReader r)
        {
            int count = r.Int();
            ClubTable t = new ClubTable(count + 8);
            for (int i = 0; i < count; i++)
            {
                int c = t.Add();
                t.Name[c] = r.Int();
                t.ShortName[c] = r.Int();
                t.StadiumName[c] = r.Int();
                t.Nation[c] = r.Short();
                t.League[c] = r.Int();
                t.FoundedYear[c] = r.Short();
                t.Reputation[c] = r.Short();
                t.Balance[c] = r.Long();
                t.TransferBudget[c] = r.Long();
                t.WageBudget[c] = r.Int();
                t.WageSpend[c] = r.Int();
                t.StadiumCapacity[c] = r.Int();
                t.TrainingFacilities[c] = r.Byte();
                t.YouthFacilities[c] = r.Byte();
                t.YouthRecruitment[c] = r.Byte();
                t.ScoutingRange[c] = r.Byte();
                t.Philosophy[c] = r.Byte();
                t.Negotiation[c] = r.Byte();
                t.BoardConfidence[c] = r.Byte();
                t.FanConfidence[c] = r.Byte();
                t.BoardExpectation[c] = r.Byte();
                t.ManagerId[c] = r.Int();
                t.PrimaryColour[c] = r.Int();
                t.SecondaryColour[c] = r.Int();
                t.ShortsColour[c] = r.Int();
                t.SeasonTicketPrice[c] = r.Short();
                t.TacticalIdentity[c] = r.Byte();
                t.TrainingFocus[c] = r.Byte();
                t.TrainingIntensity[c] = r.Byte();

                for (int rv = 0; rv < ClubTable.MaxRivals; rv++)
                {
                    t.Rivals[c * ClubTable.MaxRivals + rv] = r.Int();
                }
            }
            return t;
        }

        // ---- players ------------------------------------------------------------

        /// <summary>
        /// Players are written column by column rather than row by row: each field is one
        /// contiguous array, so the whole table goes out in about thirty block copies instead of
        /// forty thousand field writes.
        /// </summary>
        private static void WritePlayers(SaveWriter w, PlayerTable t)
        {
            int n = t.Count;
            w.Int(n);

            w.IntArray(t.FirstName, n);
            w.IntArray(t.LastName, n);
            w.ShortArray(t.Nation, n);
            w.ShortArray(t.SecondNation, n);
            w.IntArray(t.BirthDate, n);
            w.IntArray(t.Club, n);
            w.IntArray(t.ParentClub, n);
            w.IntArray(t.LoanUntil, n);
            w.IntArray(t.Wage, n);
            w.IntArray(t.ContractExpiry, n);
            w.IntArray(t.Value, n);
            w.IntArray(t.ReleaseClause, n);
            w.ByteArray(t.SquadNumber, n);
            w.ByteArray(t.Status, n);
            w.ByteArray(t.State, n);
            w.ShortArray(t.CurrentAbility, n);
            w.ShortArray(t.PotentialAbility, n);
            w.ShortArray(t.Reputation, n);
            w.ByteArray(t.Attributes, n * Attr.Count);
            w.ByteArray(t.HiddenAttributes, n * Hidden.Count);
            w.ByteArray(t.PositionRating, n * Positions.Count);
            w.ByteArray(t.Foot, n);
            w.ByteArray(t.Height, n);
            w.ByteArray(t.Weight, n);
            w.IntArray(t.TraitFlags, n);
            w.ByteArray(t.Condition, n);
            w.ByteArray(t.Sharpness, n);
            w.ByteArray(t.Morale, n);
            w.ByteArray(t.Form, n);
            w.ByteArray(t.Injury, n);
            w.ShortArray(t.InjuryDays, n);
            w.ByteArray(t.Suspension, n);
            w.ByteArray(t.DisciplinaryPoints, n);
            w.ByteArray(t.Unhappiness, n);
            w.ShortArray(t.SeasonApps, n);
            w.ShortArray(t.SeasonSubApps, n);
            w.ShortArray(t.SeasonGoals, n);
            w.ShortArray(t.SeasonAssists, n);
            w.IntArray(t.SeasonMinutes, n);
            w.ShortArray(t.SeasonYellow, n);
            w.ShortArray(t.SeasonRed, n);
            w.ShortArray(t.SeasonCleanSheets, n);
            w.ShortArray(t.SeasonConceded, n);
            w.FloatArray(t.SeasonRatingSum, n);
            w.IntArray(t.CareerApps, n);
            w.IntArray(t.CareerGoals, n);
            w.IntArray(t.CareerAssists, n);
            w.IntArray(t.CareerMinutes, n);
            w.ShortArray(t.CareerTrophies, n);
            w.ByteArray(t.DevelopmentCurve, n);
            w.ByteArray(t.TrainingFocus, n);
            w.ShortArray(t.LastSeasonAbility, n);
            w.IntArray(t.HistoryHead, n);
        }

        private static PlayerTable ReadPlayers(SaveReader r)
        {
            int n = r.Int();
            PlayerTable t = new PlayerTable(n + 64);
            t.Count = n;

            t.FirstName = r.IntArray();
            t.LastName = r.IntArray();
            t.Nation = r.ShortArray();
            t.SecondNation = r.ShortArray();
            t.BirthDate = r.IntArray();
            t.Club = r.IntArray();
            t.ParentClub = r.IntArray();
            t.LoanUntil = r.IntArray();
            t.Wage = r.IntArray();
            t.ContractExpiry = r.IntArray();
            t.Value = r.IntArray();
            t.ReleaseClause = r.IntArray();
            t.SquadNumber = r.ByteArray();
            t.Status = r.ByteArray();
            t.State = r.ByteArray();
            t.CurrentAbility = r.ShortArray();
            t.PotentialAbility = r.ShortArray();
            t.Reputation = r.ShortArray();
            t.Attributes = r.ByteArray();
            t.HiddenAttributes = r.ByteArray();
            t.PositionRating = r.ByteArray();
            t.Foot = r.ByteArray();
            t.Height = r.ByteArray();
            t.Weight = r.ByteArray();
            t.TraitFlags = r.IntArray();
            t.Condition = r.ByteArray();
            t.Sharpness = r.ByteArray();
            t.Morale = r.ByteArray();
            t.Form = r.ByteArray();
            t.Injury = r.ByteArray();
            t.InjuryDays = r.ShortArray();
            t.Suspension = r.ByteArray();
            t.DisciplinaryPoints = r.ByteArray();
            t.Unhappiness = r.ByteArray();
            t.SeasonApps = r.ShortArray();
            t.SeasonSubApps = r.ShortArray();
            t.SeasonGoals = r.ShortArray();
            t.SeasonAssists = r.ShortArray();
            t.SeasonMinutes = r.IntArray();
            t.SeasonYellow = r.ShortArray();
            t.SeasonRed = r.ShortArray();
            t.SeasonCleanSheets = r.ShortArray();
            t.SeasonConceded = r.ShortArray();
            t.SeasonRatingSum = r.FloatArray();
            t.CareerApps = r.IntArray();
            t.CareerGoals = r.IntArray();
            t.CareerAssists = r.IntArray();
            t.CareerMinutes = r.IntArray();
            t.CareerTrophies = r.ShortArray();
            t.DevelopmentCurve = r.ByteArray();
            t.TrainingFocus = r.ByteArray();
            t.LastSeasonAbility = r.ShortArray();
            t.HistoryHead = r.IntArray();

            return t;
        }

        // ---- staff --------------------------------------------------------------

        private static void WriteStaff(SaveWriter w, StaffTable t)
        {
            w.Int(t.Count);
            for (int i = 0; i < t.Count; i++)
            {
                w.Int(t.FirstName[i]);
                w.Int(t.LastName[i]);
                w.Short(t.Nation[i]);
                w.Int(t.BirthDate[i]);
                w.Byte(t.Role[i]);
                w.Int(t.Club[i]);
                w.Short(t.Reputation[i]);
                w.Int(t.Wage[i]);
                w.Int(t.ContractExpiry[i]);
                w.Int(t.MatchesManaged[i]);
                w.Int(t.Wins[i]);
                w.Int(t.Draws[i]);
                w.Int(t.Losses[i]);
                w.Short(t.TrophiesWon[i]);
                w.Byte(t.PreferredFormation[i]);
                w.Byte(t.TacticalIdentity[i]);
                w.Byte(t.ManagerStyleFlags[i]);
                w.Int(t.CareerStartDate[i]);
                w.Byte(t.IsHuman[i]);

                for (int a = 0; a < StaffAttr.Count; a++) w.Byte(t.GetAttr(i, a));

                Dictionary<int, byte> knowledge = t.NationKnowledge[i];
                w.Int(knowledge == null ? 0 : knowledge.Count);
                if (knowledge != null)
                {
                    foreach (KeyValuePair<int, byte> pair in knowledge)
                    {
                        w.Int(pair.Key);
                        w.Byte(pair.Value);
                    }
                }
            }
        }

        private static StaffTable ReadStaff(SaveReader r)
        {
            int count = r.Int();
            StaffTable t = new StaffTable(count + 32);
            for (int i = 0; i < count; i++)
            {
                int s = t.Add();
                t.FirstName[s] = r.Int();
                t.LastName[s] = r.Int();
                t.Nation[s] = r.Short();
                t.BirthDate[s] = r.Int();
                t.Role[s] = r.Byte();
                t.Club[s] = r.Int();
                t.Reputation[s] = r.Short();
                t.Wage[s] = r.Int();
                t.ContractExpiry[s] = r.Int();
                t.MatchesManaged[s] = r.Int();
                t.Wins[s] = r.Int();
                t.Draws[s] = r.Int();
                t.Losses[s] = r.Int();
                t.TrophiesWon[s] = r.Short();
                t.PreferredFormation[s] = r.Byte();
                t.TacticalIdentity[s] = r.Byte();
                t.ManagerStyleFlags[s] = r.Byte();
                t.CareerStartDate[s] = r.Int();
                t.IsHuman[s] = r.Byte();

                for (int a = 0; a < StaffAttr.Count; a++) t.SetAttr(s, a, r.Byte());

                int knowledgeCount = r.Int();
                for (int k = 0; k < knowledgeCount; k++)
                {
                    int nation = r.Int();
                    byte value = r.Byte();
                    t.SetKnowledge(s, nation, value);
                }
            }
            return t;
        }

        // ---- fixtures and tables -------------------------------------------------

        private static void WriteFixtures(SaveWriter w, List<Fixture> fixtures, int cursor)
        {
            w.Int(fixtures.Count);
            w.Int(cursor);
            for (int i = 0; i < fixtures.Count; i++)
            {
                Fixture f = fixtures[i];
                w.Int(f.Competition);
                w.Int(f.Home);
                w.Int(f.Away);
                w.Int(f.Date);
                w.Short(f.Round);
                w.Bool(f.Played);
                w.Byte(f.HomeGoals);
                w.Byte(f.AwayGoals);
                w.Int(f.PenaltyWinner);
                w.Byte(f.HomePenalties);
                w.Byte(f.AwayPenalties);
            }
        }

        private static void ReadFixtures(SaveReader r, WorldDatabase db)
        {
            int count = r.Int();
            db.FixtureCursor = r.Int();
            db.Fixtures.Clear();

            for (int i = 0; i < count; i++)
            {
                Fixture f = new Fixture();
                f.Competition = r.Int();
                f.Home = r.Int();
                f.Away = r.Int();
                f.Date = r.Int();
                f.Round = r.Short();
                f.Played = r.Bool();
                f.HomeGoals = r.Byte();
                f.AwayGoals = r.Byte();
                f.PenaltyWinner = r.Int();
                f.HomePenalties = r.Byte();
                f.AwayPenalties = r.Byte();
                db.Fixtures.Add(f);
            }
        }

        private static void WriteStandings(SaveWriter w, WorldDatabase db)
        {
            int count = db.Standings == null ? 0 : db.Standings.Length;
            w.Int(count);

            for (int i = 0; i < count; i++)
            {
                LeagueStandings table = db.Standings[i];
                if (table == null)
                {
                    w.Int(0);
                    continue;
                }

                w.Int(table.Size);
                for (int s = 0; s < table.Size; s++)
                {
                    w.Int(table.Clubs[s]);
                    w.Short(table.Played[s]);
                    w.Short(table.Won[s]);
                    w.Short(table.Drawn[s]);
                    w.Short(table.Lost[s]);
                    w.Short(table.GoalsFor[s]);
                    w.Short(table.GoalsAgainst[s]);
                    w.Short(table.Points[s]);
                }
            }
        }

        private static void ReadStandings(SaveReader r, WorldDatabase db)
        {
            int count = r.Int();
            db.Standings = new LeagueStandings[MathX.Max(count, db.Competitions.Count)];
            db.Cups = new CupState[db.Standings.Length];

            for (int i = 0; i < count; i++)
            {
                int size = r.Int();
                if (size == 0) continue;

                List<int> clubs = new List<int>(size);
                short[] played = new short[size];
                short[] won = new short[size];
                short[] drawn = new short[size];
                short[] lost = new short[size];
                short[] goalsFor = new short[size];
                short[] goalsAgainst = new short[size];
                short[] points = new short[size];

                for (int s = 0; s < size; s++)
                {
                    clubs.Add(r.Int());
                    played[s] = r.Short();
                    won[s] = r.Short();
                    drawn[s] = r.Short();
                    lost[s] = r.Short();
                    goalsFor[s] = r.Short();
                    goalsAgainst[s] = r.Short();
                    points[s] = r.Short();
                }

                LeagueStandings table = new LeagueStandings(i, clubs);
                for (int s = 0; s < size; s++)
                {
                    table.Played[s] = played[s];
                    table.Won[s] = won[s];
                    table.Drawn[s] = drawn[s];
                    table.Lost[s] = lost[s];
                    table.GoalsFor[s] = goalsFor[s];
                    table.GoalsAgainst[s] = goalsAgainst[s];
                    table.Points[s] = points[s];
                }
                table.Sort();

                db.Standings[i] = table;
            }
        }

        // ---- cups -----------------------------------------------------------------

        /// <summary>
        /// Cup progress: the surviving field, the round reached, and any group tables. Without this a
        /// career reloaded in November would resume with every cup back at the first round, which was
        /// survivable while cups were one-week brackets and is not once a group phase spans four
        /// months.
        /// </summary>
        private static void WriteCups(SaveWriter w, WorldDatabase db)
        {
            int count = db.Cups == null ? 0 : db.Cups.Length;
            w.Int(count);

            for (int i = 0; i < count; i++)
            {
                CupState cup = db.Cups[i];
                w.Bool(cup != null);
                if (cup == null) continue;

                w.Int(cup.Round);
                w.Int(cup.TotalRounds);
                w.Int(cup.Winner);
                w.Int(cup.GroupRounds);
                w.Int(cup.QualifyPerGroup);

                w.Int(cup.Remaining.Count);
                for (int j = 0; j < cup.Remaining.Count; j++) w.Int(cup.Remaining[j]);

                w.Int(cup.GroupCount);
                for (int g = 0; g < cup.GroupCount; g++) WriteGroupTable(w, cup.Groups[g]);
            }
        }

        private static void ReadCups(SaveReader r, WorldDatabase db)
        {
            int count = r.Int();
            if (db.Cups == null || db.Cups.Length < count)
            {
                db.Cups = new CupState[MathX.Max(count, db.Competitions.Count)];
            }

            for (int i = 0; i < count; i++)
            {
                if (!r.Bool()) continue;

                int round = r.Int();
                int totalRounds = r.Int();
                int winner = r.Int();
                int groupRounds = r.Int();
                int qualifyPerGroup = r.Int();

                int remainingCount = r.Int();
                List<int> remaining = new List<int>(remainingCount);
                for (int j = 0; j < remainingCount; j++) remaining.Add(r.Int());

                int groupCount = r.Int();
                LeagueStandings[] groups = groupCount > 0 ? new LeagueStandings[groupCount] : null;
                for (int g = 0; g < groupCount; g++) groups[g] = ReadGroupTable(r, i);

                CupState cup = new CupState(i, remaining);
                cup.Round = round;
                cup.TotalRounds = totalRounds;
                cup.Winner = winner;
                cup.Groups = groups;
                cup.GroupRounds = groupRounds;
                cup.QualifyPerGroup = qualifyPerGroup;
                cup.RebuildGroupIndex();

                if (i < db.Cups.Length) db.Cups[i] = cup;
            }
        }

        private static void WriteGroupTable(SaveWriter w, LeagueStandings table)
        {
            int size = table == null ? 0 : table.Size;
            w.Int(size);

            for (int s = 0; s < size; s++)
            {
                w.Int(table.Clubs[s]);
                w.Short(table.Played[s]);
                w.Short(table.Won[s]);
                w.Short(table.Drawn[s]);
                w.Short(table.Lost[s]);
                w.Short(table.GoalsFor[s]);
                w.Short(table.GoalsAgainst[s]);
                w.Short(table.Points[s]);
            }
        }

        private static LeagueStandings ReadGroupTable(SaveReader r, int competition)
        {
            int size = r.Int();
            if (size == 0) return null;

            List<int> clubs = new List<int>(size);
            short[] played = new short[size];
            short[] won = new short[size];
            short[] drawn = new short[size];
            short[] lost = new short[size];
            short[] goalsFor = new short[size];
            short[] goalsAgainst = new short[size];
            short[] points = new short[size];

            for (int s = 0; s < size; s++)
            {
                clubs.Add(r.Int());
                played[s] = r.Short();
                won[s] = r.Short();
                drawn[s] = r.Short();
                lost[s] = r.Short();
                goalsFor[s] = r.Short();
                goalsAgainst[s] = r.Short();
                points[s] = r.Short();
            }

            LeagueStandings table = new LeagueStandings(competition, clubs);
            for (int s = 0; s < size; s++)
            {
                table.Played[s] = played[s];
                table.Won[s] = won[s];
                table.Drawn[s] = drawn[s];
                table.Lost[s] = lost[s];
                table.GoalsFor[s] = goalsFor[s];
                table.GoalsAgainst[s] = goalsAgainst[s];
                table.Points[s] = points[s];
            }
            table.Sort();
            return table;
        }

        // ---- history and career --------------------------------------------------

        private static void WriteHistory(SaveWriter w, HistoryStore history)
        {
            w.Int(history.Titles.Count);
            for (int i = 0; i < history.Titles.Count; i++)
            {
                TitleRecord t = history.Titles[i];
                w.Int(t.Competition);
                w.Short(t.SeasonStartYear);
                w.Int(t.Winner);
                w.Int(t.RunnerUp);
                w.Int(t.TopScorerPlayer);
                w.Short(t.TopScorerGoals);
                w.Int(t.PlayerOfTheSeason);
                w.Int(t.WinningManager);
            }

            w.Int(history.Transfers.Count);
            for (int i = 0; i < history.Transfers.Count; i++)
            {
                TransferRecord t = history.Transfers[i];
                w.Int(t.Player);
                w.Int(t.FromClub);
                w.Int(t.ToClub);
                w.Int(t.Date);
                w.Long(t.Fee);
                w.Bool(t.Loan);
            }

            w.Int(history.ManagerSpells.Count);
            for (int i = 0; i < history.ManagerSpells.Count; i++)
            {
                ManagerSpellRecord m = history.ManagerSpells[i];
                w.Int(m.Manager);
                w.Int(m.Club);
                w.Int(m.StartDate);
                w.Int(m.EndDate);
                w.Int(m.Matches);
                w.Int(m.Wins);
                w.Short(m.Trophies);
                w.Byte(m.EndReason);
            }
        }

        private static HistoryStore ReadHistory(SaveReader r)
        {
            HistoryStore history = new HistoryStore();

            int titles = r.Int();
            for (int i = 0; i < titles; i++)
            {
                TitleRecord t = new TitleRecord();
                t.Competition = r.Int();
                t.SeasonStartYear = r.Short();
                t.Winner = r.Int();
                t.RunnerUp = r.Int();
                t.TopScorerPlayer = r.Int();
                t.TopScorerGoals = r.Short();
                t.PlayerOfTheSeason = r.Int();
                t.WinningManager = r.Int();
                history.Titles.Add(t);
            }

            int transfers = r.Int();
            for (int i = 0; i < transfers; i++)
            {
                TransferRecord t = new TransferRecord();
                t.Player = r.Int();
                t.FromClub = r.Int();
                t.ToClub = r.Int();
                t.Date = r.Int();
                t.Fee = r.Long();
                t.Loan = r.Bool();
                history.Transfers.Add(t);
            }

            int spells = r.Int();
            for (int i = 0; i < spells; i++)
            {
                ManagerSpellRecord m = new ManagerSpellRecord();
                m.Manager = r.Int();
                m.Club = r.Int();
                m.StartDate = r.Int();
                m.EndDate = r.Int();
                m.Matches = r.Int();
                m.Wins = r.Int();
                m.Trophies = r.Short();
                m.EndReason = r.Byte();
                history.ManagerSpells.Add(m);
            }

            return history;
        }

        private static void WriteCareer(SaveWriter w, CareerState career)
        {
            w.Bool(career != null);
            if (career == null) return;

            w.Int(career.ManagerStaffId);
            w.Int(career.ClubId);
            w.Int(career.CurrentSpellIndex);
            w.Int(career.SeasonsManaged);

            WriteTactics(w, career.Tactics);
        }

        private static CareerState ReadCareer(SaveReader r)
        {
            if (!r.Bool()) return null;

            CareerState career = new CareerState();
            career.ManagerStaffId = r.Int();
            career.ClubId = r.Int();
            career.CurrentSpellIndex = r.Int();
            career.SeasonsManaged = r.Int();
            career.Tactics = ReadTactics(r);
            return career;
        }

        private static void WriteTactics(SaveWriter w, TeamTactics tactics)
        {
            w.Int(tactics.FormationIndex);
            w.ByteArray(tactics.Settings, tactics.Settings.Length);
            w.IntArray(tactics.Selection, tactics.Selection.Length);
            w.ByteArray(tactics.SlotRole, tactics.SlotRole.Length);
            w.ByteArray(tactics.SlotDuty, tactics.SlotDuty.Length);
            w.ByteArray(tactics.Individual, tactics.Individual.Length);
            w.IntArray(tactics.Bench, tactics.Bench.Length);
            w.Int(tactics.BenchCount);
            w.Int(tactics.Captain);
            w.Int(tactics.PenaltyTaker);
            w.Int(tactics.CornerTaker);
            w.Int(tactics.FreeKickTaker);

            w.Bool(tactics.CustomSlots != null);
            if (tactics.CustomSlots != null)
            {
                w.Int(tactics.CustomSlots.Length);
                for (int i = 0; i < tactics.CustomSlots.Length; i++)
                {
                    w.Byte((byte)tactics.CustomSlots[i].Position);
                    w.Float(tactics.CustomSlots[i].X);
                    w.Float(tactics.CustomSlots[i].Y);
                }
            }
        }

        private static TeamTactics ReadTactics(SaveReader r)
        {
            TeamTactics tactics = new TeamTactics();
            tactics.FormationIndex = r.Int();

            CopyInto(r.ByteArray(), tactics.Settings);
            CopyInto(r.IntArray(), tactics.Selection);
            CopyInto(r.ByteArray(), tactics.SlotRole);
            CopyInto(r.ByteArray(), tactics.SlotDuty);
            CopyInto(r.ByteArray(), tactics.Individual);

            tactics.Bench = r.IntArray();
            tactics.BenchCount = r.Int();
            tactics.Captain = r.Int();
            tactics.PenaltyTaker = r.Int();
            tactics.CornerTaker = r.Int();
            tactics.FreeKickTaker = r.Int();

            if (r.Bool())
            {
                int count = r.Int();
                FormationSlot[] slots = new FormationSlot[count];
                for (int i = 0; i < count; i++)
                {
                    Position position = (Position)r.Byte();
                    float x = r.Float();
                    float y = r.Float();
                    slots[i] = new FormationSlot(position, x, y);
                }
                tactics.CustomSlots = slots;
            }

            return tactics;
        }

        private static void CopyInto(byte[] source, byte[] destination)
        {
            int n = MathX.Min(source.Length, destination.Length);
            for (int i = 0; i < n; i++) destination[i] = source[i];
        }

        private static void CopyInto(int[] source, int[] destination)
        {
            int n = MathX.Min(source.Length, destination.Length);
            for (int i = 0; i < n; i++) destination[i] = source[i];
        }

        /// <summary>
        /// Squad lists are derived from the players' club field rather than stored, which keeps the
        /// save smaller and makes it impossible for the two to disagree after a load.
        /// </summary>
        private static void RebuildSquads(WorldDatabase db)
        {
            for (int c = 0; c < db.Clubs.Count; c++)
            {
                db.Clubs.Squad[c].Clear();
            }

            for (int p = 0; p < db.Players.Count; p++)
            {
                int club = db.Players.Club[p];
                if (club < 0 || club >= db.Clubs.Count) continue;
                db.Clubs.Squad[club].Add(p);
            }

            for (int c = 0; c < db.Clubs.Count; c++)
            {
                db.Clubs.RecalculateWageSpend(c, db.Players);
            }
        }
    }

    /// <summary>The human manager's own career state, saved alongside the world.</summary>
    public sealed class CareerState
    {
        public int ManagerStaffId = -1;
        public int ClubId = -1;
        public int CurrentSpellIndex = -1;
        public int SeasonsManaged;
        public TeamTactics Tactics = new TeamTactics();
    }
}
