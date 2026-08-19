using System;
using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Data
{
    public sealed class NationTable
    {
        public int Count;
        private int _capacity;

        public int[] Name;
        public byte[] Confederation;
        public short[] Reputation;      // 1..200, drives league strength and youth quality
        public byte[] NameRegion;       // index into NameData regions
        public byte[] LeagueCount;
        public int[] TopLeague;         // CompetitionId of tier 1, -1 if none modelled
        public int[] Cup;               // CompetitionId of the domestic cup, -1 if none

        public NationTable(int capacity)
        {
            _capacity = capacity < 16 ? 16 : capacity;
            Name = new int[_capacity];
            Confederation = new byte[_capacity];
            Reputation = new short[_capacity];
            NameRegion = new byte[_capacity];
            LeagueCount = new byte[_capacity];
            TopLeague = new int[_capacity];
            Cup = new int[_capacity];
            Count = 0;
        }

        public int Add()
        {
            if (Count >= _capacity)
            {
                int cap = _capacity * 2;
                Array.Resize(ref Name, cap);
                Array.Resize(ref Confederation, cap);
                Array.Resize(ref Reputation, cap);
                Array.Resize(ref NameRegion, cap);
                Array.Resize(ref LeagueCount, cap);
                Array.Resize(ref TopLeague, cap);
                Array.Resize(ref Cup, cap);
                _capacity = cap;
            }

            int i = Count++;
            TopLeague[i] = -1;
            Cup[i] = -1;
            return i;
        }
    }

    /// <summary>
    /// Leagues, cups and continental tournaments all live here. Rules are data, not code, so a new
    /// competition can be added by appending a row rather than by writing a new class — which is
    /// what makes the world extensible without touching the simulation.
    /// </summary>
    public sealed class CompetitionTable
    {
        public int Count;
        private int _capacity;

        public int[] Name;
        public byte[] Kind;                  // CompetitionKind
        public short[] Nation;               // -1 for continental and international
        public byte[] Confederation;
        public byte[] Tier;                  // 1 = top flight
        public short[] Reputation;
        public byte[] SimTier;               // SimulationTier, recomputed as the player moves

        public byte[] PromotionSlots;
        public byte[] RelegationSlots;
        public byte[] ContinentalSlots;
        public byte[] SecondaryContinentalSlots;
        public int[] PromotesTo;             // CompetitionId, -1 if top flight
        public int[] RelegatesTo;            // CompetitionId, -1 if bottom flight

        public long[] PrizeMoneyWinner;
        public long[] PrizeMoneyPerPosition; // paid per place above bottom
        public byte[] RoundsPerSeason;       // 2 = home and away

        public List<int>[] Clubs;

        public CompetitionTable(int capacity)
        {
            _capacity = capacity < 16 ? 16 : capacity;
            Allocate(_capacity);
            Count = 0;
        }

        private void Allocate(int cap)
        {
            Name = new int[cap];
            Kind = new byte[cap];
            Nation = new short[cap];
            Confederation = new byte[cap];
            Tier = new byte[cap];
            Reputation = new short[cap];
            SimTier = new byte[cap];
            PromotionSlots = new byte[cap];
            RelegationSlots = new byte[cap];
            ContinentalSlots = new byte[cap];
            SecondaryContinentalSlots = new byte[cap];
            PromotesTo = new int[cap];
            RelegatesTo = new int[cap];
            PrizeMoneyWinner = new long[cap];
            PrizeMoneyPerPosition = new long[cap];
            RoundsPerSeason = new byte[cap];
            Clubs = new List<int>[cap];
        }

        public int Add()
        {
            if (Count >= _capacity)
            {
                int cap = _capacity * 2;
                Array.Resize(ref Name, cap);
                Array.Resize(ref Kind, cap);
                Array.Resize(ref Nation, cap);
                Array.Resize(ref Confederation, cap);
                Array.Resize(ref Tier, cap);
                Array.Resize(ref Reputation, cap);
                Array.Resize(ref SimTier, cap);
                Array.Resize(ref PromotionSlots, cap);
                Array.Resize(ref RelegationSlots, cap);
                Array.Resize(ref ContinentalSlots, cap);
                Array.Resize(ref SecondaryContinentalSlots, cap);
                Array.Resize(ref PromotesTo, cap);
                Array.Resize(ref RelegatesTo, cap);
                Array.Resize(ref PrizeMoneyWinner, cap);
                Array.Resize(ref PrizeMoneyPerPosition, cap);
                Array.Resize(ref RoundsPerSeason, cap);
                Array.Resize(ref Clubs, cap);
                _capacity = cap;
            }

            int i = Count++;
            Clubs[i] = new List<int>(20);
            Nation[i] = -1;
            PromotesTo[i] = -1;
            RelegatesTo[i] = -1;
            RoundsPerSeason[i] = 2;
            SimTier[i] = (byte)SimulationTier.Background;
            return i;
        }

        public bool IsLeague(int competition)
        {
            return Kind[competition] == (byte)CompetitionKind.League;
        }

        public bool IsKnockout(int competition)
        {
            byte k = Kind[competition];
            return k == (byte)CompetitionKind.DomesticCup
                   || k == (byte)CompetitionKind.LeagueCup
                   || k == (byte)CompetitionKind.Continental
                   || k == (byte)CompetitionKind.ContinentalSecondary;
        }
    }

    /// <summary>One scheduled match. Flat struct so a whole season's calendar is a single array.</summary>
    public struct Fixture
    {
        public int Competition;
        public int Home;
        public int Away;
        public int Date;           // GameDate.Day
        public short Round;
        public bool Played;
        public byte HomeGoals;
        public byte AwayGoals;
        /// <summary>Set when the tie went to penalties; the shoot-out winner is stored here.</summary>
        public int PenaltyWinner;
        public byte HomePenalties;
        public byte AwayPenalties;

        public bool InvolvesClub(int club)
        {
            return Home == club || Away == club;
        }

        public int Opponent(int club)
        {
            return Home == club ? Away : Home;
        }

        public bool IsHomeFor(int club)
        {
            return Home == club;
        }
    }

    /// <summary>
    /// League standings for one competition in one season. Rebuilt from scratch each season rather
    /// than accumulated forever, and the history goes to <see cref="HistoryStore"/>.
    /// </summary>
    public sealed class LeagueStandings
    {
        public readonly int Competition;
        public readonly int[] Clubs;
        public readonly short[] Played;
        public readonly short[] Won;
        public readonly short[] Drawn;
        public readonly short[] Lost;
        public readonly short[] GoalsFor;
        public readonly short[] GoalsAgainst;
        public readonly short[] Points;

        /// <summary>Club indices ordered by rank; index 0 is top of the table.</summary>
        public readonly int[] Order;

        private readonly Dictionary<int, int> _slotOf;

        public LeagueStandings(int competition, List<int> clubs)
        {
            Competition = competition;
            int n = clubs.Count;
            Clubs = new int[n];
            for (int i = 0; i < n; i++) Clubs[i] = clubs[i];

            Played = new short[n];
            Won = new short[n];
            Drawn = new short[n];
            Lost = new short[n];
            GoalsFor = new short[n];
            GoalsAgainst = new short[n];
            Points = new short[n];
            Order = new int[n];

            _slotOf = new Dictionary<int, int>(n);
            for (int i = 0; i < n; i++)
            {
                _slotOf[Clubs[i]] = i;
                Order[i] = i;
            }
        }

        public int Size { get { return Clubs.Length; } }

        public int SlotOf(int club)
        {
            int slot;
            return _slotOf.TryGetValue(club, out slot) ? slot : -1;
        }

        public int GoalDifference(int slot)
        {
            return GoalsFor[slot] - GoalsAgainst[slot];
        }

        public void ApplyResult(int homeClub, int awayClub, int homeGoals, int awayGoals)
        {
            int h = SlotOf(homeClub);
            int a = SlotOf(awayClub);
            if (h < 0 || a < 0) return;

            Played[h]++;
            Played[a]++;
            GoalsFor[h] += (short)homeGoals;
            GoalsAgainst[h] += (short)awayGoals;
            GoalsFor[a] += (short)awayGoals;
            GoalsAgainst[a] += (short)homeGoals;

            if (homeGoals > awayGoals)
            {
                Won[h]++; Lost[a]++; Points[h] += 3;
            }
            else if (awayGoals > homeGoals)
            {
                Won[a]++; Lost[h]++; Points[a] += 3;
            }
            else
            {
                Drawn[h]++; Drawn[a]++; Points[h]++; Points[a]++;
            }

            Sort();
        }

        /// <summary>Points, then goal difference, then goals scored — the near-universal ordering.</summary>
        public void Sort()
        {
            for (int i = 1; i < Order.Length; i++)
            {
                int key = Order[i];
                int j = i - 1;
                while (j >= 0 && Compare(Order[j], key) > 0)
                {
                    Order[j + 1] = Order[j];
                    j--;
                }
                Order[j + 1] = key;
            }
        }

        private int Compare(int slotA, int slotB)
        {
            if (Points[slotA] != Points[slotB]) return Points[slotB] - Points[slotA];
            int gdA = GoalDifference(slotA);
            int gdB = GoalDifference(slotB);
            if (gdA != gdB) return gdB - gdA;
            if (GoalsFor[slotA] != GoalsFor[slotB]) return GoalsFor[slotB] - GoalsFor[slotA];
            return slotA - slotB;
        }

        /// <summary>1-based league position of a club.</summary>
        public int PositionOf(int club)
        {
            int slot = SlotOf(club);
            if (slot < 0) return 0;
            for (int i = 0; i < Order.Length; i++)
            {
                if (Order[i] == slot) return i + 1;
            }
            return 0;
        }

        public int ClubAtPosition(int position)
        {
            if (position < 1 || position > Order.Length) return -1;
            return Clubs[Order[position - 1]];
        }
    }

    /// <summary>
    /// A cup competition in progress: an optional group phase followed by a knockout bracket.
    ///
    /// Held separately from the league standings because a knockout only needs the surviving set and
    /// the current round. Group tables reuse <see cref="LeagueStandings"/> — a group *is* a tiny
    /// league, and reusing it means the sorting rules, the tie-breaks and the UI table renderer are
    /// shared rather than written twice.
    ///
    /// <see cref="Round"/> counts rounds completed across the whole competition, group matchdays
    /// included, so a fixture's round number is unique for its competition and the knockout can be
    /// advanced by the same "is round N finished?" scan whether or not groups were played.
    /// </summary>
    public sealed class CupState
    {
        public readonly int Competition;
        public List<int> Remaining;
        public int Round;
        public int TotalRounds;
        public int Winner;

        /// <summary>Group tables, or null for a straight knockout.</summary>
        public LeagueStandings[] Groups;

        /// <summary>Matchdays in the group phase; rounds 1..GroupRounds are group fixtures.</summary>
        public int GroupRounds;

        /// <summary>How many clubs from each group reach the knockout.</summary>
        public int QualifyPerGroup;

        private Dictionary<int, int> _groupOf;

        public CupState(int competition, List<int> entrants)
        {
            Competition = competition;
            Remaining = new List<int>(entrants);
            Round = 0;
            Winner = -1;
            Groups = null;
            GroupRounds = 0;
            QualifyPerGroup = 0;
            TotalRounds = RoundsToResolve(Remaining.Count);
        }

        /// <summary>
        /// A group-stage competition. <paramref name="entrants"/> is consumed in blocks of
        /// <paramref name="groupSize"/>: the caller has already done the seeded draw, so the first
        /// <paramref name="groupSize"/> clubs are group A and so on.
        /// </summary>
        public CupState(int competition, List<int> entrants, int groupSize, int qualifyPerGroup)
        {
            Competition = competition;
            Winner = -1;
            Round = 0;

            int groupCount = groupSize > 0 ? entrants.Count / groupSize : 0;
            if (groupCount < 2 || groupSize < 3)
            {
                // Not enough for a sensible group phase — fall back to a straight knockout rather
                // than producing a two-team group nobody would recognise.
                Remaining = new List<int>(entrants);
                Groups = null;
                GroupRounds = 0;
                QualifyPerGroup = 0;
                TotalRounds = RoundsToResolve(Remaining.Count);
                return;
            }

            QualifyPerGroup = MathX.Clamp(qualifyPerGroup, 1, groupSize - 1);
            Groups = new LeagueStandings[groupCount];
            _groupOf = new Dictionary<int, int>(groupCount * groupSize);

            List<int> members = new List<int>(groupSize);
            for (int g = 0; g < groupCount; g++)
            {
                members.Clear();
                for (int i = 0; i < groupSize; i++)
                {
                    int club = entrants[g * groupSize + i];
                    members.Add(club);
                    _groupOf[club] = g;
                }
                Groups[g] = new LeagueStandings(competition, members);
            }

            // Home and away. An odd group size needs a bye each matchday, which costs one extra
            // round per leg — the same arithmetic the fixture generator uses.
            int roundsPerLeg = (groupSize % 2 == 0) ? groupSize - 1 : groupSize;
            GroupRounds = roundsPerLeg * 2;

            // Everyone is still involved until the groups finish; Remaining doubles as "who is left".
            Remaining = new List<int>(entrants);
            TotalRounds = GroupRounds + RoundsToResolve(groupCount * QualifyPerGroup);
        }

        private static int RoundsToResolve(int fieldSize)
        {
            int n = 1;
            int rounds = 0;
            while (n < fieldSize)
            {
                n *= 2;
                rounds++;
            }
            return rounds;
        }

        public bool HasGroups { get { return Groups != null && Groups.Length > 0; } }

        /// <summary>True while group fixtures are still being played.</summary>
        public bool InGroupPhase { get { return HasGroups && Round < GroupRounds; } }

        /// <summary>
        /// Whether a fixture's round number belongs to the group phase. Asked of a *fixture* rather
        /// than of the competition's current phase, so a result recorded on the same day the phase
        /// changes is still routed to the table it belongs to.
        /// </summary>
        public bool IsGroupFixture(int round)
        {
            return HasGroups && round >= 1 && round <= GroupRounds;
        }

        public bool IsComplete
        {
            get { return Winner >= 0 || (!InGroupPhase && Remaining.Count <= 1); }
        }

        public int GroupCount { get { return Groups == null ? 0 : Groups.Length; } }

        public int GroupOf(int club)
        {
            if (_groupOf == null) return -1;
            int group;
            return _groupOf.TryGetValue(club, out group) ? group : -1;
        }

        public LeagueStandings GroupTableFor(int club)
        {
            int group = GroupOf(club);
            return group < 0 ? null : Groups[group];
        }

        /// <summary>
        /// Rebuilds the club-to-group lookup from <see cref="Groups"/>. A load restores the group
        /// tables directly rather than replaying the draw, so the index has to be derived afterwards.
        /// </summary>
        public void RebuildGroupIndex()
        {
            if (Groups == null)
            {
                _groupOf = null;
                return;
            }

            _groupOf = new Dictionary<int, int>(Groups.Length * 4);
            for (int g = 0; g < Groups.Length; g++)
            {
                LeagueStandings table = Groups[g];
                if (table == null) continue;
                for (int i = 0; i < table.Size; i++) _groupOf[table.Clubs[i]] = g;
            }
        }

        /// <summary>"A", "B", "C"… beyond Z it keeps counting numerically rather than wrapping.</summary>
        public static string GroupLabel(int group)
        {
            if (group < 0) return "—";
            if (group < 26) return ((char)('A' + group)).ToString();
            return (group + 1).ToString();
        }

        /// <summary>
        /// Ends the group phase and installs the knockout field. The caller supplies the draw
        /// already ordered as consecutive pairs, because avoiding same-group ties is a scheduling
        /// decision rather than something this container should invent.
        /// </summary>
        public void BeginKnockout(List<int> qualifiers)
        {
            Remaining = new List<int>(qualifiers);
            Round = GroupRounds;
            TotalRounds = GroupRounds + RoundsToResolve(Remaining.Count);
            if (Remaining.Count <= 1)
            {
                Winner = Remaining.Count == 1 ? Remaining[0] : -1;
            }
        }

        public string RoundName()
        {
            if (InGroupPhase) return "Group Stage — Matchday " + (Round + 1);

            int left = Remaining.Count;
            if (left <= 2) return "Final";
            if (left <= 4) return "Semi-Final";
            if (left <= 8) return "Quarter-Final";
            if (left <= 16) return "Round of 16";
            if (left <= 32) return "Round of 32";
            return "Round " + (Round - GroupRounds + 1);
        }
    }
}
