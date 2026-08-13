using System.Collections.Generic;
using Dugout.Core;
using Dugout.Data;

namespace Dugout.Simulation
{
    /// <summary>
    /// Builds a season's calendar: league fixtures by circle method, cup rounds on midweek dates,
    /// and continental group and knockout stages.
    ///
    /// Fixtures for every league in the world are generated, including the ones nobody will watch.
    /// They are cheap — a flat struct each — and having them means a distant league has a real
    /// calendar rather than results appearing from nowhere.
    /// </summary>
    public static class SeasonScheduler
    {
        public const int SeasonStartMonth = 8;
        public const int SeasonEndMonth = 5;

        public static void BuildSeason(WorldDatabase db, Rng rng)
        {
            db.Fixtures.Clear();
            db.FixtureCursor = 0;

            int seasonYear = db.Today.Month >= 7 ? db.Today.Year : db.Today.Year - 1;
            GameDate firstWeekend = FirstSaturdayOnOrAfter(GameDate.FromYmd(seasonYear, SeasonStartMonth, 1));

            db.Standings = new LeagueStandings[db.Competitions.Count];
            db.Cups = new CupState[db.Competitions.Count];

            for (int c = 0; c < db.Competitions.Count; c++)
            {
                if (db.Competitions.IsLeague(c))
                {
                    BuildLeagueFixtures(db, c, firstWeekend, rng);
                }
            }

            BuildDomesticCups(db, firstWeekend, rng);
            BuildContinentalCups(db, firstWeekend, rng);

            db.Fixtures.Sort(CompareFixtureDate);
            db.FixtureCursor = 0;
        }

        private static int CompareFixtureDate(Fixture a, Fixture b)
        {
            if (a.Date != b.Date) return a.Date.CompareTo(b.Date);
            return a.Competition.CompareTo(b.Competition);
        }

        private static GameDate FirstSaturdayOnOrAfter(GameDate date)
        {
            // Day 0 of the calendar is a Saturday, so DayOfWeek == 0 means Saturday.
            int guard = 0;
            while (date.DayOfWeek != 0 && guard++ < 10) date = date.AddDays(1);
            return date;
        }

        /// <summary>
        /// Standard circle-method round robin, played twice with the venues reversed.
        /// A bye is inserted for odd-sized leagues.
        /// </summary>
        private static void BuildLeagueFixtures(WorldDatabase db, int competition, GameDate start, Rng rng)
        {
            List<int> clubs = db.Competitions.Clubs[competition];
            if (clubs.Count < 2) return;

            db.Standings[competition] = new LeagueStandings(competition, clubs);

            List<int> wheel = new List<int>(clubs);
            rng.Shuffle(wheel);

            bool hasBye = (wheel.Count & 1) == 1;
            if (hasBye) wheel.Add(-1);

            int teams = wheel.Count;
            int roundsPerHalf = teams - 1;
            int matchesPerRound = teams / 2;
            int rounds = db.Competitions.RoundsPerSeason[competition];

            GameDate matchday = start;

            for (int leg = 0; leg < rounds; leg++)
            {
                for (int round = 0; round < roundsPerHalf; round++)
                {
                    for (int m = 0; m < matchesPerRound; m++)
                    {
                        int home = wheel[m];
                        int away = wheel[teams - 1 - m];
                        if (home < 0 || away < 0) continue;

                        // Alternate venues so no club has a run of home games in one leg.
                        bool flip = (round % 2 == 0) == (leg % 2 == 0);
                        int actualHome = flip ? home : away;
                        int actualAway = flip ? away : home;

                        Fixture f = new Fixture();
                        f.Competition = competition;
                        f.Home = actualHome;
                        f.Away = actualAway;
                        f.Date = matchday.Day;
                        f.Round = (short)(leg * roundsPerHalf + round + 1);
                        f.PenaltyWinner = -1;
                        db.Fixtures.Add(f);
                    }

                    Rotate(wheel);
                    matchday = matchday.AddDays(7);
                }
            }
        }

        /// <summary>Circle method: the first entry stays put and the rest rotate around it.</summary>
        private static void Rotate(List<int> wheel)
        {
            if (wheel.Count < 3) return;
            int last = wheel[wheel.Count - 1];
            for (int i = wheel.Count - 1; i > 1; i--) wheel[i] = wheel[i - 1];
            wheel[1] = last;
        }

        private static void BuildDomesticCups(WorldDatabase db, GameDate start, Rng rng)
        {
            for (int c = 0; c < db.Competitions.Count; c++)
            {
                if (db.Competitions.Kind[c] != (byte)CompetitionKind.DomesticCup) continue;

                int nation = db.Competitions.Nation[c];
                if (nation < 0) continue;

                List<int> entrants = new List<int>(64);
                for (int club = 0; club < db.Clubs.Count; club++)
                {
                    if (db.Clubs.Nation[club] == nation) entrants.Add(club);
                }

                if (entrants.Count < 2) continue;

                rng.Shuffle(entrants);
                db.Competitions.Clubs[c].Clear();
                db.Competitions.Clubs[c].AddRange(entrants);
                db.Cups[c] = new CupState(c, entrants);

                // First round is a midweek in early September; later rounds are scheduled as the
                // bracket resolves, because who plays whom is not known yet.
                GameDate first = start.AddDays(24);
                ScheduleCupRound(db, c, first);
            }
        }

        /// <summary>
        /// Pairs the remaining entrants and writes one round of fixtures. Called again after each
        /// round completes, which is how a knockout progresses without pre-computing a bracket.
        /// </summary>
        public static void ScheduleCupRound(WorldDatabase db, int competition, GameDate date)
        {
            CupState cup = db.Cups[competition];
            if (cup == null || cup.IsComplete) return;

            List<int> remaining = cup.Remaining;
            if (remaining.Count < 2) return;

            // Odd number: the club drawn last receives a bye into the next round.
            int pairs = remaining.Count / 2;
            for (int i = 0; i < pairs; i++)
            {
                Fixture f = new Fixture();
                f.Competition = competition;
                f.Home = remaining[i * 2];
                f.Away = remaining[i * 2 + 1];
                f.Date = date.Day;
                f.Round = (short)(cup.Round + 1);
                f.PenaltyWinner = -1;
                db.Fixtures.Add(f);
            }
        }

        private static void BuildContinentalCups(WorldDatabase db, GameDate start, Rng rng)
        {
            for (int c = 0; c < db.Competitions.Count; c++)
            {
                byte kind = db.Competitions.Kind[c];
                bool continental = kind == (byte)CompetitionKind.Continental
                                   || kind == (byte)CompetitionKind.ContinentalSecondary;
                if (!continental) continue;

                int confederation = db.Competitions.Confederation[c];
                bool primary = kind == (byte)CompetitionKind.Continental;

                List<int> entrants = new List<int>(48);

                for (int league = 0; league < db.Competitions.Count; league++)
                {
                    if (!db.Competitions.IsLeague(league)) continue;
                    if (db.Competitions.Tier[league] != 1) continue;
                    if (db.Competitions.Confederation[league] != confederation) continue;

                    int slots = primary
                        ? db.Competitions.ContinentalSlots[league]
                        : db.Competitions.SecondaryContinentalSlots[league];
                    if (slots <= 0) continue;

                    // In the first season, entry is by reputation; later seasons use last year's
                    // final table, applied by the season rollover.
                    List<int> clubs = new List<int>(db.Competitions.Clubs[league]);
                    clubs.Sort((a, b) => db.Clubs.Reputation[b].CompareTo(db.Clubs.Reputation[a]));

                    int offset = primary ? 0 : db.Competitions.ContinentalSlots[league];
                    for (int i = 0; i < slots && offset + i < clubs.Count; i++)
                    {
                        entrants.Add(clubs[offset + i]);
                    }
                }

                if (entrants.Count < 4) continue;

                // Cap the field at a power of two so the bracket is clean.
                int size = 4;
                while (size * 2 <= entrants.Count && size < 64) size *= 2;
                if (entrants.Count > size) entrants.RemoveRange(size, entrants.Count - size);

                rng.Shuffle(entrants);
                db.Competitions.Clubs[c].Clear();
                db.Competitions.Clubs[c].AddRange(entrants);
                db.Cups[c] = new CupState(c, entrants);

                ScheduleCupRound(db, c, start.AddDays(45));
            }
        }

        /// <summary>
        /// Advances a knockout after a round finishes: records the winners, and if more than one
        /// club remains, schedules the next round a fortnight later.
        /// </summary>
        public static void AdvanceCupRound(WorldDatabase db, int competition, GameDate today)
        {
            CupState cup = db.Cups[competition];
            if (cup == null || cup.IsComplete) return;

            List<int> winners = new List<int>(cup.Remaining.Count / 2 + 1);
            int expectedRound = cup.Round + 1;
            bool anyPlayed = false;

            for (int i = 0; i < db.Fixtures.Count; i++)
            {
                Fixture f = db.Fixtures[i];
                if (f.Competition != competition || f.Round != expectedRound) continue;
                if (!f.Played) return; // round still in progress
                anyPlayed = true;

                int winner;
                if (f.HomeGoals > f.AwayGoals) winner = f.Home;
                else if (f.AwayGoals > f.HomeGoals) winner = f.Away;
                else winner = f.PenaltyWinner >= 0 ? f.PenaltyWinner : f.Home;

                winners.Add(winner);
            }

            if (!anyPlayed) return;

            // Anyone who received a bye carries through.
            if ((cup.Remaining.Count & 1) == 1)
            {
                winners.Add(cup.Remaining[cup.Remaining.Count - 1]);
            }

            cup.Remaining = winners;
            cup.Round++;

            if (winners.Count <= 1)
            {
                cup.Winner = winners.Count == 1 ? winners[0] : -1;
                return;
            }

            ScheduleCupRound(db, competition, today.AddDays(14));
            db.Fixtures.Sort(CompareFixtureDate);
        }

        /// <summary>Fixtures taking place on a given date, appended to the caller's list.</summary>
        public static void CollectFixturesOn(WorldDatabase db, GameDate date, List<int> into)
        {
            into.Clear();
            for (int i = db.FixtureCursor; i < db.Fixtures.Count; i++)
            {
                Fixture f = db.Fixtures[i];
                if (f.Date > date.Day) break;
                if (f.Played) continue;
                if (f.Date == date.Day) into.Add(i);
            }
        }

        /// <summary>
        /// Moves the cursor past everything already played, so the daily scan stays cheap even in
        /// May of the twentieth season.
        /// </summary>
        public static void AdvanceCursor(WorldDatabase db, GameDate today)
        {
            while (db.FixtureCursor < db.Fixtures.Count)
            {
                Fixture f = db.Fixtures[db.FixtureCursor];
                if (f.Date >= today.Day && !f.Played) break;
                if (!f.Played && f.Date < today.Day) break;
                db.FixtureCursor++;
            }
        }
    }
}
