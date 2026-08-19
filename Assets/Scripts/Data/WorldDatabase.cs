using System;
using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>
    /// The whole football universe. One object, a handful of tables, no per-entity GameObjects and
    /// no per-entity managed objects beyond the squad lists.
    ///
    /// Everything above this layer — UI, match engine, world simulation — reads through here using
    /// integer ids, so a screen can show a player from a league that is otherwise dormant without
    /// anything being "loaded".
    /// </summary>
    public sealed class WorldDatabase
    {
        public NameBank Names;
        public NationTable Nations;
        public CompetitionTable Competitions;
        public ClubTable Clubs;
        public PlayerTable Players;
        public StaffTable Staff;
        public CareerHistory Careers;
        public HistoryStore History;

        public GameDate Today;
        public ulong Seed;

        /// <summary>Indexed by competition id; null for competitions that aren't round-robin.</summary>
        public LeagueStandings[] Standings;

        /// <summary>Indexed by competition id; null for competitions that aren't knockouts.</summary>
        public CupState[] Cups;

        /// <summary>Every scheduled match this season, sorted by date.</summary>
        public List<Fixture> Fixtures;

        /// <summary>First fixture index on or after <see cref="Today"/>; kept as a cursor so
        /// advancing a day is O(matches today) rather than O(all fixtures).</summary>
        public int FixtureCursor;

        public WorldDatabase()
        {
            Fixtures = new List<Fixture>(40000);
            History = new HistoryStore();
        }

        // ---- display helpers --------------------------------------------------

        public string PlayerName(int player)
        {
            if (player < 0 || player >= Players.Count) return "Unknown";
            return Names.Get(Players.FirstName[player]) + " " + Names.Get(Players.LastName[player]);
        }

        public string PlayerShortName(int player)
        {
            if (player < 0 || player >= Players.Count) return "Unknown";
            string first = Names.Get(Players.FirstName[player]);
            string last = Names.Get(Players.LastName[player]);
            if (first.Length == 0) return last;
            return first.Substring(0, 1) + ". " + last;
        }

        public string StaffName(int staff)
        {
            if (staff < 0 || staff >= Staff.Count) return "Vacant";
            return Names.Get(Staff.FirstName[staff]) + " " + Names.Get(Staff.LastName[staff]);
        }

        public string ClubName(int club)
        {
            if (club < 0 || club >= Clubs.Count) return "Unknown";
            return Names.Get(Clubs.Name[club]);
        }

        public string ClubShortName(int club)
        {
            if (club < 0 || club >= Clubs.Count) return "—";
            return Names.Get(Clubs.ShortName[club]);
        }

        public string CompetitionName(int competition)
        {
            if (competition < 0 || competition >= Competitions.Count) return "Unknown";
            return Names.Get(Competitions.Name[competition]);
        }

        public string NationName(int nation)
        {
            if (nation < 0 || nation >= Nations.Count) return "Unknown";
            return Names.Get(Nations.Name[nation]);
        }

        // ---- queries ----------------------------------------------------------

        public LeagueStandings StandingsFor(int competition)
        {
            if (Standings == null || competition < 0 || competition >= Standings.Length) return null;
            return Standings[competition];
        }

        public CupState CupFor(int competition)
        {
            if (Cups == null || competition < 0 || competition >= Cups.Length) return null;
            return Cups[competition];
        }

        /// <summary>
        /// Whether a fixture must produce a winner on the night. A continental group match is played
        /// under a knockout competition but is emphatically not a tie — it is allowed to be drawn.
        /// </summary>
        public bool NeedsDecisiveResult(int competition, int round)
        {
            if (!Competitions.IsKnockout(competition)) return false;
            CupState cup = CupFor(competition);
            return cup == null || !cup.IsGroupFixture(round);
        }

        public int LeagueOf(int club)
        {
            if (club < 0 || club >= Clubs.Count) return -1;
            return Clubs.League[club];
        }

        public int LeaguePositionOf(int club)
        {
            int league = LeagueOf(club);
            LeagueStandings table = StandingsFor(league);
            return table == null ? 0 : table.PositionOf(club);
        }

        /// <summary>Fixtures involving a club, soonest first. Allocation-free into the caller's list.</summary>
        public void CollectFixtures(int club, int howMany, bool includePlayed, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < Fixtures.Count && into.Count < howMany; i++)
            {
                Fixture f = Fixtures[i];
                if (!f.InvolvesClub(club)) continue;
                if (!includePlayed && f.Played) continue;
                into.Add(i);
            }
        }

        /// <summary>Most recent completed matches for a club, newest first.</summary>
        public void CollectRecentResults(int club, int howMany, List<int> into)
        {
            into.Clear();
            for (int i = Fixtures.Count - 1; i >= 0 && into.Count < howMany; i--)
            {
                Fixture f = Fixtures[i];
                if (!f.Played || !f.InvolvesClub(club)) continue;
                into.Add(i);
            }
        }

        public int NextFixtureFor(int club)
        {
            for (int i = FixtureCursor; i < Fixtures.Count; i++)
            {
                Fixture f = Fixtures[i];
                if (!f.Played && f.InvolvesClub(club)) return i;
            }
            return -1;
        }

        /// <summary>W/D/L string for the club's last few matches, newest last — "WWDLW".</summary>
        public string RecentForm(int club, int howMany)
        {
            List<int> scratch = new List<int>(howMany);
            CollectRecentResults(club, howMany, scratch);
            char[] chars = new char[scratch.Count];
            for (int i = 0; i < scratch.Count; i++)
            {
                Fixture f = Fixtures[scratch[scratch.Count - 1 - i]];
                int mine = f.IsHomeFor(club) ? f.HomeGoals : f.AwayGoals;
                int theirs = f.IsHomeFor(club) ? f.AwayGoals : f.HomeGoals;
                chars[i] = mine > theirs ? 'W' : (mine == theirs ? 'D' : 'L');
            }
            return new string(chars);
        }

        /// <summary>
        /// Every competition a club is currently entered in. Small and called rarely, so a fresh
        /// list is fine here.
        /// </summary>
        public void CollectCompetitions(int club, List<int> into)
        {
            into.Clear();
            for (int c = 0; c < Competitions.Count; c++)
            {
                if (Competitions.Clubs[c] != null && Competitions.Clubs[c].Contains(club)) into.Add(c);
            }
        }

        /// <summary>
        /// Substring search across players, clubs, staff and competitions. Deliberately linear:
        /// 32,000 name comparisons is well under a frame on a low-end phone, and an index would
        /// have to be rebuilt on every transfer and youth intake.
        /// </summary>
        public void Search(string query, int limit, List<SearchHit> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(query)) return;
            string needle = query.Trim().ToLowerInvariant();
            if (needle.Length == 0) return;

            for (int i = 0; i < Clubs.Count && into.Count < limit; i++)
            {
                if (ClubName(i).ToLowerInvariant().Contains(needle))
                {
                    into.Add(new SearchHit(SearchHitKind.Club, i));
                }
            }

            for (int i = 0; i < Competitions.Count && into.Count < limit; i++)
            {
                if (CompetitionName(i).ToLowerInvariant().Contains(needle))
                {
                    into.Add(new SearchHit(SearchHitKind.Competition, i));
                }
            }

            for (int i = 0; i < Players.Count && into.Count < limit; i++)
            {
                if (Players.State[i] == (byte)PlayerStatus.Retired) continue;
                if (PlayerName(i).ToLowerInvariant().Contains(needle))
                {
                    into.Add(new SearchHit(SearchHitKind.Player, i));
                }
            }

            for (int i = 0; i < Staff.Count && into.Count < limit; i++)
            {
                if (StaffName(i).ToLowerInvariant().Contains(needle))
                {
                    into.Add(new SearchHit(SearchHitKind.Staff, i));
                }
            }

            for (int i = 0; i < Nations.Count && into.Count < limit; i++)
            {
                if (NationName(i).ToLowerInvariant().Contains(needle))
                {
                    into.Add(new SearchHit(SearchHitKind.Nation, i));
                }
            }
        }

        /// <summary>Approximate live memory footprint of the world's arrays, for the debug overlay.</summary>
        public long ApproximateBytes()
        {
            long bytes = 0;
            bytes += (long)Players.Count * (Attr.Count + Hidden.Count + Positions.Count + 120);
            bytes += (long)Clubs.Count * 160;
            bytes += (long)Staff.Count * (StaffAttr.Count + 80);
            bytes += (long)Fixtures.Count * 32;
            bytes += (long)Careers.Count * 24;
            return bytes;
        }
    }

    public enum SearchHitKind : byte
    {
        Player = 0,
        Club = 1,
        Staff = 2,
        Competition = 3,
        Nation = 4
    }

    public struct SearchHit
    {
        public SearchHitKind Kind;
        public int Index;

        public SearchHit(SearchHitKind kind, int index)
        {
            Kind = kind;
            Index = index;
        }
    }
}
