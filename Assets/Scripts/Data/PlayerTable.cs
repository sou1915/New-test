using System;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>
    /// Every footballer in the world, stored as parallel arrays rather than objects.
    ///
    /// At 32,000 players a class-per-player design costs roughly 32,000 managed objects that the
    /// GC must trace on every collection, plus header overhead per instance. Here the whole
    /// population is about thirty arrays; a full sweep of "everyone in this league" touches
    /// contiguous memory, saving is a block copy, and the collector never walks the population at
    /// all. Access goes through the small helpers at the bottom so call sites stay readable.
    /// </summary>
    public sealed class PlayerTable
    {
        public int Count;
        private int _capacity;

        // ---- identity
        public int[] FirstName;      // index into NameBank
        public int[] LastName;       // index into NameBank
        public short[] Nation;
        public short[] SecondNation;
        public int[] BirthDate;      // GameDate.Day

        // ---- club and contract
        public int[] Club;           // ClubId index, -1 = free agent
        public int[] ParentClub;     // owning club while out on loan, else -1
        public int[] LoanUntil;      // GameDate.Day, valid while ParentClub >= 0
        public int[] Wage;           // per week, in the world's single currency unit
        public int[] ContractExpiry; // GameDate.Day
        public int[] Value;
        public int[] ReleaseClause;  // 0 = none
        public byte[] SquadNumber;
        public byte[] Status;        // SquadStatus
        public byte[] State;         // PlayerStatus

        // ---- ability
        public short[] CurrentAbility;   // 1..200
        public short[] PotentialAbility; // 1..200
        public short[] Reputation;       // 1..200, drives interest and wage demands
        public byte[] Attributes;        // Count * Attr.Count, values 1..20
        public byte[] HiddenAttributes;  // Count * Hidden.Count, values 1..20
        public byte[] PositionRating;    // Count * Positions.Count, 0..20 familiarity
        public byte[] Foot;
        public byte[] Height;            // centimetres - 140
        public byte[] Weight;            // kilograms - 40
        public int[] TraitFlags;

        // ---- condition and mood
        public byte[] Condition;     // 0..100, drains during matches, recovers with rest
        public byte[] Sharpness;     // 0..100, match fitness, only training and minutes raise it
        public byte[] Morale;        // 0..100
        public byte[] Form;          // 0..100, rolling recent performance
        public byte[] Injury;        // InjuryType
        public short[] InjuryDays;
        public byte[] Suspension;    // matches remaining
        public byte[] DisciplinaryPoints;
        public byte[] Unhappiness;   // 0..100, feeds transfer requests

        // ---- season statistics
        public short[] SeasonApps;
        public short[] SeasonSubApps;
        public short[] SeasonGoals;
        public short[] SeasonAssists;
        public int[] SeasonMinutes;
        public short[] SeasonYellow;
        public short[] SeasonRed;
        public short[] SeasonCleanSheets;
        public short[] SeasonConceded;
        public float[] SeasonRatingSum;

        // ---- career totals
        public int[] CareerApps;
        public int[] CareerGoals;
        public int[] CareerAssists;
        public int[] CareerMinutes;
        public short[] CareerTrophies;

        // ---- development
        public byte[] DevelopmentCurve;  // index into DevelopmentCurves
        public byte[] TrainingFocus;     // index into TrainingFocuses
        public short[] LastSeasonAbility; // for the development graph

        /// <summary>
        /// Individual training emphasis. <see cref="InheritClubTraining"/> means "whatever the
        /// squad is doing", which is what almost every player uses.
        /// </summary>
        public const byte InheritClubTraining = 255;

        /// <summary>Per-player singly linked list into <see cref="CareerHistory"/>.</summary>
        public int[] HistoryHead;

        public PlayerTable(int capacity)
        {
            _capacity = capacity < 64 ? 64 : capacity;
            Allocate(_capacity);
            Count = 0;
        }

        private void Allocate(int cap)
        {
            FirstName = new int[cap];
            LastName = new int[cap];
            Nation = new short[cap];
            SecondNation = new short[cap];
            BirthDate = new int[cap];

            Club = new int[cap];
            ParentClub = new int[cap];
            LoanUntil = new int[cap];
            Wage = new int[cap];
            ContractExpiry = new int[cap];
            Value = new int[cap];
            ReleaseClause = new int[cap];
            SquadNumber = new byte[cap];
            Status = new byte[cap];
            State = new byte[cap];

            CurrentAbility = new short[cap];
            PotentialAbility = new short[cap];
            Reputation = new short[cap];
            Attributes = new byte[cap * Attr.Count];
            HiddenAttributes = new byte[cap * Hidden.Count];
            PositionRating = new byte[cap * Positions.Count];
            Foot = new byte[cap];
            Height = new byte[cap];
            Weight = new byte[cap];
            TraitFlags = new int[cap];

            Condition = new byte[cap];
            Sharpness = new byte[cap];
            Morale = new byte[cap];
            Form = new byte[cap];
            Injury = new byte[cap];
            InjuryDays = new short[cap];
            Suspension = new byte[cap];
            DisciplinaryPoints = new byte[cap];
            Unhappiness = new byte[cap];

            SeasonApps = new short[cap];
            SeasonSubApps = new short[cap];
            SeasonGoals = new short[cap];
            SeasonAssists = new short[cap];
            SeasonMinutes = new int[cap];
            SeasonYellow = new short[cap];
            SeasonRed = new short[cap];
            SeasonCleanSheets = new short[cap];
            SeasonConceded = new short[cap];
            SeasonRatingSum = new float[cap];

            CareerApps = new int[cap];
            CareerGoals = new int[cap];
            CareerAssists = new int[cap];
            CareerMinutes = new int[cap];
            CareerTrophies = new short[cap];

            DevelopmentCurve = new byte[cap];
            TrainingFocus = new byte[cap];
            LastSeasonAbility = new short[cap];
            HistoryHead = new int[cap];
        }

        private void Grow()
        {
            int cap = _capacity * 2;

            Array.Resize(ref FirstName, cap);
            Array.Resize(ref LastName, cap);
            Array.Resize(ref Nation, cap);
            Array.Resize(ref SecondNation, cap);
            Array.Resize(ref BirthDate, cap);

            Array.Resize(ref Club, cap);
            Array.Resize(ref ParentClub, cap);
            Array.Resize(ref LoanUntil, cap);
            Array.Resize(ref Wage, cap);
            Array.Resize(ref ContractExpiry, cap);
            Array.Resize(ref Value, cap);
            Array.Resize(ref ReleaseClause, cap);
            Array.Resize(ref SquadNumber, cap);
            Array.Resize(ref Status, cap);
            Array.Resize(ref State, cap);

            Array.Resize(ref CurrentAbility, cap);
            Array.Resize(ref PotentialAbility, cap);
            Array.Resize(ref Reputation, cap);
            Array.Resize(ref Attributes, cap * Attr.Count);
            Array.Resize(ref HiddenAttributes, cap * Hidden.Count);
            Array.Resize(ref PositionRating, cap * Positions.Count);
            Array.Resize(ref Foot, cap);
            Array.Resize(ref Height, cap);
            Array.Resize(ref Weight, cap);
            Array.Resize(ref TraitFlags, cap);

            Array.Resize(ref Condition, cap);
            Array.Resize(ref Sharpness, cap);
            Array.Resize(ref Morale, cap);
            Array.Resize(ref Form, cap);
            Array.Resize(ref Injury, cap);
            Array.Resize(ref InjuryDays, cap);
            Array.Resize(ref Suspension, cap);
            Array.Resize(ref DisciplinaryPoints, cap);
            Array.Resize(ref Unhappiness, cap);

            Array.Resize(ref SeasonApps, cap);
            Array.Resize(ref SeasonSubApps, cap);
            Array.Resize(ref SeasonGoals, cap);
            Array.Resize(ref SeasonAssists, cap);
            Array.Resize(ref SeasonMinutes, cap);
            Array.Resize(ref SeasonYellow, cap);
            Array.Resize(ref SeasonRed, cap);
            Array.Resize(ref SeasonCleanSheets, cap);
            Array.Resize(ref SeasonConceded, cap);
            Array.Resize(ref SeasonRatingSum, cap);

            Array.Resize(ref CareerApps, cap);
            Array.Resize(ref CareerGoals, cap);
            Array.Resize(ref CareerAssists, cap);
            Array.Resize(ref CareerMinutes, cap);
            Array.Resize(ref CareerTrophies, cap);

            Array.Resize(ref DevelopmentCurve, cap);
            Array.Resize(ref TrainingFocus, cap);
            Array.Resize(ref LastSeasonAbility, cap);
            Array.Resize(ref HistoryHead, cap);

            // The flattened blocks above stay valid on resize: a row's offset is index * stride,
            // which does not depend on capacity, so existing rows keep their addresses and the
            // new tail is zero-filled by Array.Resize.
            _capacity = cap;
        }

        public int Add()
        {
            if (Count >= _capacity) Grow();
            int i = Count++;
            HistoryHead[i] = -1;
            Club[i] = -1;
            ParentClub[i] = -1;
            State[i] = (byte)PlayerStatus.Active;
            Condition[i] = 100;
            Sharpness[i] = 70;
            Morale[i] = 70;
            Form[i] = 60;
            TrainingFocus[i] = InheritClubTraining;
            return i;
        }

        // ---- attribute access -------------------------------------------------

        public byte GetAttr(int player, int attr)
        {
            return Attributes[player * Attr.Count + attr];
        }

        public void SetAttr(int player, int attr, int value)
        {
            Attributes[player * Attr.Count + attr] = (byte)MathX.Clamp(value, 1, 20);
        }

        public byte GetHidden(int player, int attr)
        {
            return HiddenAttributes[player * Hidden.Count + attr];
        }

        public void SetHidden(int player, int attr, int value)
        {
            HiddenAttributes[player * Hidden.Count + attr] = (byte)MathX.Clamp(value, 1, 20);
        }

        public byte GetPositionRating(int player, Position p)
        {
            return PositionRating[player * Positions.Count + (int)p];
        }

        public void SetPositionRating(int player, Position p, int value)
        {
            PositionRating[player * Positions.Count + (int)p] = (byte)MathX.Clamp(value, 0, 20);
        }

        /// <summary>The position the player is most comfortable in.</summary>
        public Position BestPosition(int player)
        {
            int best = 0;
            int bestValue = -1;
            int baseIndex = player * Positions.Count;
            for (int p = 0; p < Positions.Count; p++)
            {
                int v = PositionRating[baseIndex + p];
                if (v > bestValue)
                {
                    bestValue = v;
                    best = p;
                }
            }
            return (Position)best;
        }

        public bool HasTrait(int player, Trait t)
        {
            return (TraitFlags[player] & (int)t) != 0;
        }

        public void AddTrait(int player, Trait t)
        {
            TraitFlags[player] |= (int)t;
        }

        public int Age(int player, GameDate today)
        {
            return GameDate.YearsBetween(new GameDate(BirthDate[player]), today);
        }

        public bool IsAvailable(int player)
        {
            return Injury[player] == (byte)InjuryType.None
                   && Suspension[player] == 0
                   && State[player] == (byte)PlayerStatus.Active;
        }

        public float AverageRating(int player)
        {
            int apps = SeasonApps[player] + SeasonSubApps[player];
            if (apps <= 0) return 0f;
            return SeasonRatingSum[player] / apps;
        }

        /// <summary>
        /// How effective this player is if asked to play a given position right now. Combines raw
        /// ability, positional familiarity, condition and form into the single number the match
        /// engine and the squad screen both read.
        /// </summary>
        public float EffectiveAbility(int player, Position p)
        {
            float familiarity = GetPositionRating(player, p) / 20f;
            // Out of position is a real penalty but never total: a 20-rated player at left back is
            // still a footballer.
            float positional = 0.45f + 0.55f * familiarity;
            float condition = 0.70f + 0.30f * (Condition[player] / 100f);
            float sharpness = 0.85f + 0.15f * (Sharpness[player] / 100f);
            float form = 0.90f + 0.20f * (Form[player] / 100f);
            float morale = 0.94f + 0.12f * (Morale[player] / 100f);
            return CurrentAbility[player] * positional * condition * sharpness * form * morale;
        }

        public void ResetSeasonStats(int player)
        {
            SeasonApps[player] = 0;
            SeasonSubApps[player] = 0;
            SeasonGoals[player] = 0;
            SeasonAssists[player] = 0;
            SeasonMinutes[player] = 0;
            SeasonYellow[player] = 0;
            SeasonRed[player] = 0;
            SeasonCleanSheets[player] = 0;
            SeasonConceded[player] = 0;
            SeasonRatingSum[player] = 0f;
        }
    }
}
