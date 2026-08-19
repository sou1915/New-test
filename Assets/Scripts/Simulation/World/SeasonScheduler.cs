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

        /// <summary>Clubs per continental group. Four is what every real confederation settled on.</summary>
        public const int GroupSize = 4;

        /// <summary>How many of each group reach the knockout.</summary>
        public const int QualifyPerGroup = 2;

        /// <summary>Days after the season's first weekend that the group phase kicks off.</summary>
        private const int GroupPhaseStartOffset = 45;

        /// <summary>Days between group matchdays.</summary>
        private const int GroupMatchdayGap = 14;

        /// <summary>
        /// Winter break between the last group match and the first knockout round, which is what
        /// keeps the round of 16 in February rather than a fortnight after the group finishes.
        /// </summary>
        private const int KnockoutResumeGap = 70;

        /// <summary>
        /// One continental entrant, carrying enough context to order the field the way a real
        /// coefficient does: champions before runners-up, and within each of those, strong leagues
        /// before weak ones.
        /// </summary>
        private struct Entrant
        {
            public int Club;
            public int Slot;
            public int LeagueReputation;
        }

        private static void BuildContinentalCups(WorldDatabase db, GameDate start, Rng rng)
        {
            List<Entrant> field = new List<Entrant>(64);

            for (int c = 0; c < db.Competitions.Count; c++)
            {
                byte kind = db.Competitions.Kind[c];
                bool continental = kind == (byte)CompetitionKind.Continental
                                   || kind == (byte)CompetitionKind.ContinentalSecondary;
                if (!continental) continue;

                int confederation = db.Competitions.Confederation[c];
                bool primary = kind == (byte)CompetitionKind.Continental;

                CollectContinentalField(db, confederation, primary, field);
                if (field.Count < 4) continue;

                // Champions first, best leagues first within each qualifying slot, so trimming the
                // field removes a weak league's fourth qualifier rather than a small nation's
                // champion.
                field.Sort(CompareEntrants);

                int groups = primary ? GroupsFor(field.Count) : 0;

                if (groups > 0)
                {
                    int size = groups * GroupSize;
                    List<int> drawn = SeedGroups(db, field, groups, size, rng);

                    db.Competitions.Clubs[c].Clear();
                    db.Competitions.Clubs[c].AddRange(drawn);

                    CupState cup = new CupState(c, drawn, GroupSize, QualifyPerGroup);
                    db.Cups[c] = cup;
                    BuildGroupFixtures(db, c, cup, start.AddDays(GroupPhaseStartOffset), rng);
                }
                else
                {
                    // Straight knockout: cap the field at a power of two so the bracket is clean.
                    int size = 4;
                    while (size * 2 <= field.Count && size < 64) size *= 2;

                    List<int> entrants = new List<int>(size);
                    for (int i = 0; i < size; i++) entrants.Add(field[i].Club);
                    rng.Shuffle(entrants);

                    db.Competitions.Clubs[c].Clear();
                    db.Competitions.Clubs[c].AddRange(entrants);
                    db.Cups[c] = new CupState(c, entrants);

                    ScheduleCupRound(db, c, start.AddDays(GroupPhaseStartOffset));
                }
            }
        }

        /// <summary>
        /// Everyone eligible for one continental competition, taken from each top-tier league's
        /// allocation. In the first season entry is by reputation; later seasons use last year's
        /// final table, applied by the season rollover.
        /// </summary>
        private static void CollectContinentalField(WorldDatabase db, int confederation, bool primary,
            List<Entrant> into)
        {
            into.Clear();

            for (int league = 0; league < db.Competitions.Count; league++)
            {
                if (!db.Competitions.IsLeague(league)) continue;
                if (db.Competitions.Tier[league] != 1) continue;
                if (db.Competitions.Confederation[league] != confederation) continue;

                int slots = primary
                    ? db.Competitions.ContinentalSlots[league]
                    : db.Competitions.SecondaryContinentalSlots[league];
                if (slots <= 0) continue;

                List<int> clubs = new List<int>(db.Competitions.Clubs[league]);
                clubs.Sort((a, b) => db.Clubs.Reputation[b].CompareTo(db.Clubs.Reputation[a]));

                int offset = primary ? 0 : db.Competitions.ContinentalSlots[league];
                for (int i = 0; i < slots && offset + i < clubs.Count; i++)
                {
                    Entrant e = new Entrant();
                    e.Club = clubs[offset + i];
                    e.Slot = i;
                    e.LeagueReputation = db.Competitions.Reputation[league];
                    into.Add(e);
                }
            }
        }

        private static int CompareEntrants(Entrant a, Entrant b)
        {
            if (a.Slot != b.Slot) return a.Slot - b.Slot;
            if (a.LeagueReputation != b.LeagueReputation) return b.LeagueReputation - a.LeagueReputation;
            return a.Club - b.Club;
        }

        /// <summary>
        /// Group count for a field size: eight groups when there are enough clubs for it, four
        /// otherwise, and none at all below sixteen. Both give a power-of-two knockout field when two
        /// clubs qualify from each group, which is why those are the only two answers.
        /// </summary>
        public static int GroupsFor(int fieldSize)
        {
            if (fieldSize >= 8 * GroupSize) return 8;
            if (fieldSize >= 4 * GroupSize) return 4;
            return 0;
        }

        /// <summary>
        /// The draw. The ordered field is cut into pots — the strongest <paramref name="groups"/>
        /// clubs are pot one, the next are pot two, and so on — and each group takes one club from
        /// every pot. Returned group-major, so the first <see cref="GroupSize"/> entries are group A.
        ///
        /// Two clubs from the same country are kept apart where a swap inside the pot allows it,
        /// which is the one draw restriction every confederation applies.
        /// </summary>
        private static List<int> SeedGroups(WorldDatabase db, List<Entrant> field, int groups, int size,
            Rng rng)
        {
            int[] slots = new int[size];
            for (int i = 0; i < size; i++) slots[i] = -1;

            List<int> pot = new List<int>(groups);

            for (int p = 0; p < GroupSize; p++)
            {
                pot.Clear();
                for (int g = 0; g < groups; g++) pot.Add(field[p * groups + g].Club);
                rng.Shuffle(pot);

                for (int g = 0; g < groups; g++)
                {
                    int club = pot[g];

                    // If this club shares a nation with someone already in the group, look for
                    // another group later in the pot willing to trade.
                    if (p > 0 && NationClash(db, slots, g, p, club))
                    {
                        for (int other = g + 1; other < groups; other++)
                        {
                            int candidate = pot[other];
                            if (NationClash(db, slots, g, p, candidate)) continue;
                            if (NationClash(db, slots, other, p, club)) continue;

                            pot[other] = club;
                            pot[g] = candidate;
                            club = candidate;
                            break;
                        }
                    }

                    slots[g * GroupSize + p] = club;
                }
            }

            List<int> drawn = new List<int>(size);
            for (int i = 0; i < size; i++) drawn.Add(slots[i]);
            return drawn;
        }

        /// <summary>Whether a club's nation is already represented in a group's first filled pots.</summary>
        private static bool NationClash(WorldDatabase db, int[] slots, int group, int filled, int club)
        {
            int nation = db.Clubs.Nation[club];
            for (int p = 0; p < filled; p++)
            {
                int seated = slots[group * GroupSize + p];
                if (seated >= 0 && db.Clubs.Nation[seated] == nation) return true;
            }
            return false;
        }

        /// <summary>
        /// Every group fixture for the whole phase, generated up front — unlike a knockout, who
        /// plays whom is known the moment the draw is made. Circle method within each group, played
        /// home and away, with all groups sharing matchday dates the way a real competition does.
        /// </summary>
        private static void BuildGroupFixtures(WorldDatabase db, int competition, CupState cup,
            GameDate first, Rng rng)
        {
            for (int g = 0; g < cup.GroupCount; g++)
            {
                LeagueStandings table = cup.Groups[g];

                List<int> wheel = new List<int>(table.Size);
                for (int i = 0; i < table.Size; i++) wheel.Add(table.Clubs[i]);
                rng.Shuffle(wheel);

                bool hasBye = (wheel.Count & 1) == 1;
                if (hasBye) wheel.Add(-1);

                int teams = wheel.Count;
                int roundsPerLeg = teams - 1;

                for (int leg = 0; leg < 2; leg++)
                {
                    for (int round = 0; round < roundsPerLeg; round++)
                    {
                        for (int m = 0; m < teams / 2; m++)
                        {
                            int home = wheel[m];
                            int away = wheel[teams - 1 - m];
                            if (home < 0 || away < 0) continue;

                            // Second leg reverses the venue, so every pairing is played both ways.
                            bool flip = leg == 0 ? (round % 2 == 0) : (round % 2 != 0);

                            Fixture f = new Fixture();
                            f.Competition = competition;
                            f.Home = flip ? home : away;
                            f.Away = flip ? away : home;
                            f.Round = (short)(leg * roundsPerLeg + round + 1);
                            f.Date = first.AddDays((f.Round - 1) * GroupMatchdayGap).Day;
                            f.PenaltyWinner = -1;
                            db.Fixtures.Add(f);
                        }

                        Rotate(wheel);
                    }
                }
            }
        }

        /// <summary>
        /// Advances a cup after a round finishes: records the winners, and if more than one club
        /// remains, schedules the next round a fortnight later. During a group phase it instead
        /// counts off matchdays and, when the last one is played, makes the knockout draw.
        /// </summary>
        public static void AdvanceCupRound(WorldDatabase db, int competition, GameDate today, Rng rng)
        {
            CupState cup = db.Cups[competition];
            if (cup == null || cup.IsComplete) return;

            if (cup.InGroupPhase)
            {
                AdvanceGroupPhase(db, cup, today, rng);
                return;
            }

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

        /// <summary>
        /// Group-phase bookkeeping. Every matchday is already on the calendar, so there is nothing to
        /// schedule until the last one is played — at which point the qualifiers are known and the
        /// knockout draw is made.
        /// </summary>
        private static void AdvanceGroupPhase(WorldDatabase db, CupState cup, GameDate today, Rng rng)
        {
            int matchday = cup.Round + 1;
            bool anyPlayed = false;

            for (int i = 0; i < db.Fixtures.Count; i++)
            {
                Fixture f = db.Fixtures[i];
                if (f.Competition != cup.Competition || f.Round != matchday) continue;
                if (!f.Played) return; // matchday still in progress
                anyPlayed = true;
            }

            if (!anyPlayed) return;

            cup.Round++;
            if (cup.InGroupPhase) return; // more matchdays to come

            List<int> qualifiers = DrawKnockoutFromGroups(cup, rng);
            cup.BeginKnockout(qualifiers);

            // Competitions.Clubs stays as the full entrant list — it answers "who was in this
            // competition this season", which is what an eliminated club needs to still be shown its
            // group. Who is alive is CupState.Remaining.
            if (cup.IsComplete) return;

            ScheduleCupRound(db, cup.Competition, today.AddDays(KnockoutResumeGap));
            db.Fixtures.Sort(CompareFixtureDate);
        }

        /// <summary>
        /// The knockout draw. Group winners are paired with runners-up from a different group, which
        /// is both the real restriction and the reason winning your group is worth something. The
        /// returned list is consecutive pairs, ready for <see cref="ScheduleCupRound"/>.
        ///
        /// Beyond two qualifiers per group there is no winner/runner-up asymmetry left to protect, so
        /// the extra qualifiers are simply shuffled in.
        /// </summary>
        private static List<int> DrawKnockoutFromGroups(CupState cup, Rng rng)
        {
            int groups = cup.GroupCount;
            List<int> winners = new List<int>(groups);
            List<int> others = new List<int>(groups * 2);
            List<int> winnerGroup = new List<int>(groups);
            List<int> otherGroup = new List<int>(groups * 2);

            for (int g = 0; g < groups; g++)
            {
                LeagueStandings table = cup.Groups[g];
                if (table == null) continue;

                table.Sort();
                for (int position = 1; position <= cup.QualifyPerGroup && position <= table.Size; position++)
                {
                    int club = table.ClubAtPosition(position);
                    if (club < 0) continue;

                    if (position == 1)
                    {
                        winners.Add(club);
                        winnerGroup.Add(g);
                    }
                    else
                    {
                        others.Add(club);
                        otherGroup.Add(g);
                    }
                }
            }

            Shuffle(winners, winnerGroup, rng);
            Shuffle(others, otherGroup, rng);

            List<int> draw = new List<int>(winners.Count + others.Count);

            for (int i = 0; i < winners.Count; i++)
            {
                draw.Add(winners[i]);
                if (others.Count == 0) continue;

                // Prefer an opponent from another group; take the first one if every remaining
                // runner-up is a group-mate, which only happens at the very end of the draw.
                int pick = 0;
                for (int j = 0; j < others.Count; j++)
                {
                    if (otherGroup[j] != winnerGroup[i]) { pick = j; break; }
                }

                draw.Add(others[pick]);
                others.RemoveAt(pick);
                otherGroup.RemoveAt(pick);
            }

            // Anything left over (three or more qualifying per group) fills the bracket behind them.
            for (int i = 0; i < others.Count; i++) draw.Add(others[i]);

            return draw;
        }

        /// <summary>Shuffles two lists in lockstep, so a club keeps the group label it came from.</summary>
        private static void Shuffle(List<int> a, List<int> b, Rng rng)
        {
            for (int i = a.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);

                int swapA = a[i]; a[i] = a[j]; a[j] = swapA;
                int swapB = b[i]; b[i] = b[j]; b[j] = swapB;
            }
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
