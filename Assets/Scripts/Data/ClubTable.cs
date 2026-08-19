using System;
using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>
    /// All clubs in the world. Same structure-of-arrays approach as <see cref="PlayerTable"/>.
    /// Squads are the one exception: they are genuinely variable-length and change on transfer
    /// days only, so a list per club is cheaper than maintaining a packed index.
    /// </summary>
    public sealed class ClubTable
    {
        public int Count;
        private int _capacity;

        public int[] Name;            // NameBank index
        public int[] ShortName;
        public int[] StadiumName;
        public short[] Nation;
        public int[] League;          // CompetitionId of the club's league, -1 if unattached
        public short[] FoundedYear;

        public short[] Reputation;    // 1..200
        public long[] Balance;
        public long[] TransferBudget;
        public int[] WageBudget;      // per week
        public int[] WageSpend;       // per week, derived on squad change

        public int[] StadiumCapacity;
        public byte[] TrainingFacilities;   // 1..20
        public byte[] YouthFacilities;      // 1..20
        public byte[] YouthRecruitment;     // 1..20
        public byte[] ScoutingRange;        // 1..20
        public byte[] Philosophy;           // ClubPhilosophy
        public byte[] Negotiation;          // NegotiationStyle

        public byte[] BoardConfidence;      // 0..100
        public byte[] FanConfidence;        // 0..100
        public byte[] BoardExpectation;     // index into BoardExpectations

        public int[] ManagerId;             // StaffTable index, -1 while vacant
        public int[] PrimaryColour;         // packed 0xRRGGBB, used by the kit renderer
        public int[] SecondaryColour;
        public int[] ShortsColour;

        public short[] SeasonTicketPrice;
        public byte[] TacticalIdentity;     // index into TacticalIdentities, shapes AI team setup

        /// <summary>Squad-wide training emphasis, index into TrainingFocuses.</summary>
        public byte[] TrainingFocus;

        /// <summary>0 (very light) to 4 (very hard). The manager's development/fatigue trade.</summary>
        public byte[] TrainingIntensity;

        /// <summary>Registered players, first-team and youth alike.</summary>
        public List<int>[] Squad;

        /// <summary>Up to three rivals, ordered by intensity. -1 terminates.</summary>
        public int[] Rivals;                // Count * 3
        public const int MaxRivals = 3;

        public ClubTable(int capacity)
        {
            _capacity = capacity < 32 ? 32 : capacity;
            Allocate(_capacity);
            Count = 0;
        }

        private void Allocate(int cap)
        {
            Name = new int[cap];
            ShortName = new int[cap];
            StadiumName = new int[cap];
            Nation = new short[cap];
            League = new int[cap];
            FoundedYear = new short[cap];

            Reputation = new short[cap];
            Balance = new long[cap];
            TransferBudget = new long[cap];
            WageBudget = new int[cap];
            WageSpend = new int[cap];

            StadiumCapacity = new int[cap];
            TrainingFacilities = new byte[cap];
            YouthFacilities = new byte[cap];
            YouthRecruitment = new byte[cap];
            ScoutingRange = new byte[cap];
            Philosophy = new byte[cap];
            Negotiation = new byte[cap];

            BoardConfidence = new byte[cap];
            FanConfidence = new byte[cap];
            BoardExpectation = new byte[cap];

            ManagerId = new int[cap];
            PrimaryColour = new int[cap];
            SecondaryColour = new int[cap];
            ShortsColour = new int[cap];

            SeasonTicketPrice = new short[cap];
            TacticalIdentity = new byte[cap];
            TrainingFocus = new byte[cap];
            TrainingIntensity = new byte[cap];

            Squad = new List<int>[cap];
            Rivals = new int[cap * MaxRivals];
        }

        private void Grow()
        {
            int cap = _capacity * 2;

            Array.Resize(ref Name, cap);
            Array.Resize(ref ShortName, cap);
            Array.Resize(ref StadiumName, cap);
            Array.Resize(ref Nation, cap);
            Array.Resize(ref League, cap);
            Array.Resize(ref FoundedYear, cap);

            Array.Resize(ref Reputation, cap);
            Array.Resize(ref Balance, cap);
            Array.Resize(ref TransferBudget, cap);
            Array.Resize(ref WageBudget, cap);
            Array.Resize(ref WageSpend, cap);

            Array.Resize(ref StadiumCapacity, cap);
            Array.Resize(ref TrainingFacilities, cap);
            Array.Resize(ref YouthFacilities, cap);
            Array.Resize(ref YouthRecruitment, cap);
            Array.Resize(ref ScoutingRange, cap);
            Array.Resize(ref Philosophy, cap);
            Array.Resize(ref Negotiation, cap);

            Array.Resize(ref BoardConfidence, cap);
            Array.Resize(ref FanConfidence, cap);
            Array.Resize(ref BoardExpectation, cap);

            Array.Resize(ref ManagerId, cap);
            Array.Resize(ref PrimaryColour, cap);
            Array.Resize(ref SecondaryColour, cap);
            Array.Resize(ref ShortsColour, cap);

            Array.Resize(ref SeasonTicketPrice, cap);
            Array.Resize(ref TacticalIdentity, cap);
            Array.Resize(ref TrainingFocus, cap);
            Array.Resize(ref TrainingIntensity, cap);

            Array.Resize(ref Squad, cap);
            Array.Resize(ref Rivals, cap * MaxRivals);

            _capacity = cap;
        }

        public int Add()
        {
            if (Count >= _capacity) Grow();
            int i = Count++;
            Squad[i] = new List<int>(30);
            ManagerId[i] = -1;
            League[i] = -1;
            TrainingIntensity[i] = 2;
            BoardConfidence[i] = 65;
            FanConfidence[i] = 65;
            for (int r = 0; r < MaxRivals; r++) Rivals[i * MaxRivals + r] = -1;
            return i;
        }

        public void AddRival(int club, int rival)
        {
            int baseIndex = club * MaxRivals;
            for (int r = 0; r < MaxRivals; r++)
            {
                if (Rivals[baseIndex + r] == rival) return;
                if (Rivals[baseIndex + r] < 0)
                {
                    Rivals[baseIndex + r] = rival;
                    return;
                }
            }
        }

        public bool AreRivals(int a, int b)
        {
            int baseIndex = a * MaxRivals;
            for (int r = 0; r < MaxRivals; r++)
            {
                if (Rivals[baseIndex + r] == b) return true;
            }
            return false;
        }

        public void Register(int club, int player, PlayerTable players)
        {
            if (club < 0) return;
            List<int> squad = Squad[club];
            if (!squad.Contains(player)) squad.Add(player);
            players.Club[player] = club;
        }

        public void Unregister(int club, int player)
        {
            if (club < 0) return;
            Squad[club].Remove(player);
        }

        public void RecalculateWageSpend(int club, PlayerTable players)
        {
            List<int> squad = Squad[club];
            long total = 0;
            for (int i = 0; i < squad.Count; i++) total += players.Wage[squad[i]];
            WageSpend[club] = (int)MathX.Clamp((float)total, 0f, int.MaxValue);
        }

        /// <summary>
        /// Mean ability of the best eleven, used everywhere a single "how good is this team"
        /// number is needed: league seeding, transfer interest, and background match results.
        /// </summary>
        public float SquadStrength(int club, PlayerTable players)
        {
            List<int> squad = Squad[club];
            if (squad.Count == 0) return 40f;

            // Partial selection of the top 11 without allocating a sorted copy.
            Span<short> best = stackalloc short[11];
            int filled = 0;
            for (int i = 0; i < squad.Count; i++)
            {
                short ability = players.CurrentAbility[squad[i]];
                if (filled < 11)
                {
                    best[filled++] = ability;
                    if (filled == 11) SortDescending(best);
                }
                else if (ability > best[10])
                {
                    // best is sorted descending, so index 10 is the weakest of the current eleven.
                    best[10] = ability;
                    SortDescending(best);
                }
            }

            if (filled == 0) return 40f;
            int used = filled < 11 ? filled : 11;
            int sum = 0;
            for (int i = 0; i < used; i++) sum += best[i];
            return (float)sum / used;
        }

        private static void SortDescending(Span<short> values)
        {
            for (int i = 1; i < values.Length; i++)
            {
                short key = values[i];
                int j = i - 1;
                while (j >= 0 && values[j] < key)
                {
                    values[j + 1] = values[j];
                    j--;
                }
                values[j + 1] = key;
            }
        }
    }

    public static class BoardExpectations
    {
        public const int AvoidRelegation = 0;
        public const int RespectableFinish = 1;
        public const int TopHalf = 2;
        public const int QualifyForContinental = 3;
        public const int ChallengeForTitle = 4;
        public const int WinTheLeague = 5;
        public const int WinContinental = 6;
        public const int DevelopYouth = 7;
        public const int StabiliseFinances = 8;
        public const int Promotion = 9;

        public const int Count = 10;

        public static readonly string[] Names =
        {
            "Avoid relegation", "Achieve a respectable finish", "Finish in the top half",
            "Qualify for continental football", "Challenge for the title", "Win the league",
            "Win a continental trophy", "Develop young players", "Stabilise the club's finances",
            "Win promotion"
        };

        /// <summary>League position that satisfies the expectation, as a fraction of the table.</summary>
        public static readonly float[] TargetPositionFraction =
        {
            0.82f, 0.65f, 0.50f, 0.28f, 0.14f, 0.05f, 0.30f, 0.60f, 0.60f, 0.12f
        };
    }

    public static class TacticalIdentities
    {
        public const int Balanced = 0;
        public const int Possession = 1;
        public const int CounterAttack = 2;
        public const int HighPress = 3;
        public const int Defensive = 4;
        public const int DirectPhysical = 5;
        public const int WingPlay = 6;

        public const int Count = 7;

        public static readonly string[] Names =
        {
            "Balanced", "Possession", "Counter-Attacking", "High Pressing", "Defensive",
            "Direct and Physical", "Wing Play"
        };
    }
}
