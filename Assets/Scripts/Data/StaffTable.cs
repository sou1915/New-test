using System;
using System.Collections.Generic;
using Dugout.Core;

namespace Dugout.Data
{
    /// <summary>Coaching and scouting attribute indices, 1..20 like player attributes.</summary>
    public static class StaffAttr
    {
        public const int Attacking = 0;
        public const int Defending = 1;
        public const int Fitness = 2;
        public const int GoalkeeperCoaching = 3;
        public const int Mental = 4;
        public const int Tactical = 5;
        public const int Technical = 6;
        public const int WorkingWithYouth = 7;
        public const int JudgingAbility = 8;
        public const int JudgingPotential = 9;
        public const int Negotiating = 10;
        public const int ManManagement = 11;
        public const int Motivating = 12;
        public const int Discipline = 13;
        public const int Determination = 14;
        public const int Adaptability = 15;
        public const int Physiotherapy = 16;
        public const int Analysis = 17;

        public const int Count = 18;

        public static readonly string[] Names =
        {
            "Attacking", "Defending", "Fitness", "Goalkeeper Coaching", "Mental", "Tactical",
            "Technical", "Working With Youth", "Judging Ability", "Judging Potential",
            "Negotiating", "Man Management", "Motivating", "Discipline", "Determination",
            "Adaptability", "Physiotherapy", "Analysis"
        };
    }

    /// <summary>
    /// Everyone at a club who isn't a footballer — including managers, the player's own included.
    /// Managers being ordinary rows here is what lets an AI manager be sacked by one club and
    /// hired by another without any special-casing, and lets a retired player become one.
    /// </summary>
    public sealed class StaffTable
    {
        public int Count;
        private int _capacity;

        public int[] FirstName;
        public int[] LastName;
        public short[] Nation;
        public int[] BirthDate;
        public byte[] Role;              // StaffRole
        public int[] Club;               // -1 = unemployed
        public short[] Reputation;
        public int[] Wage;
        public int[] ContractExpiry;
        public byte[] Attributes;        // Count * StaffAttr.Count

        // ---- manager-specific career record (zero for non-managers)
        public int[] MatchesManaged;
        public int[] Wins;
        public int[] Draws;
        public int[] Losses;
        public short[] TrophiesWon;
        public byte[] PreferredFormation;   // index into FormationLibrary
        public byte[] TacticalIdentity;     // TacticalIdentities
        public byte[] ManagerStyleFlags;    // bit set of ManagerIdentity traits earned
        public int[] CareerStartDate;
        public byte[] IsHuman;              // 1 for the player's own manager

        /// <summary>Knowledge of a nation's players, 0..20. Scouts use it; managers benefit too.</summary>
        public Dictionary<int, byte>[] NationKnowledge;

        public StaffTable(int capacity)
        {
            _capacity = capacity < 32 ? 32 : capacity;
            Allocate(_capacity);
            Count = 0;
        }

        private void Allocate(int cap)
        {
            FirstName = new int[cap];
            LastName = new int[cap];
            Nation = new short[cap];
            BirthDate = new int[cap];
            Role = new byte[cap];
            Club = new int[cap];
            Reputation = new short[cap];
            Wage = new int[cap];
            ContractExpiry = new int[cap];
            Attributes = new byte[cap * StaffAttr.Count];

            MatchesManaged = new int[cap];
            Wins = new int[cap];
            Draws = new int[cap];
            Losses = new int[cap];
            TrophiesWon = new short[cap];
            PreferredFormation = new byte[cap];
            TacticalIdentity = new byte[cap];
            ManagerStyleFlags = new byte[cap];
            CareerStartDate = new int[cap];
            IsHuman = new byte[cap];
            NationKnowledge = new Dictionary<int, byte>[cap];
        }

        public int Add()
        {
            if (Count >= _capacity)
            {
                int cap = _capacity * 2;
                Array.Resize(ref FirstName, cap);
                Array.Resize(ref LastName, cap);
                Array.Resize(ref Nation, cap);
                Array.Resize(ref BirthDate, cap);
                Array.Resize(ref Role, cap);
                Array.Resize(ref Club, cap);
                Array.Resize(ref Reputation, cap);
                Array.Resize(ref Wage, cap);
                Array.Resize(ref ContractExpiry, cap);
                Array.Resize(ref Attributes, cap * StaffAttr.Count);
                Array.Resize(ref MatchesManaged, cap);
                Array.Resize(ref Wins, cap);
                Array.Resize(ref Draws, cap);
                Array.Resize(ref Losses, cap);
                Array.Resize(ref TrophiesWon, cap);
                Array.Resize(ref PreferredFormation, cap);
                Array.Resize(ref TacticalIdentity, cap);
                Array.Resize(ref ManagerStyleFlags, cap);
                Array.Resize(ref CareerStartDate, cap);
                Array.Resize(ref IsHuman, cap);
                Array.Resize(ref NationKnowledge, cap);
                _capacity = cap;
            }

            int i = Count++;
            Club[i] = -1;
            return i;
        }

        public byte GetAttr(int staff, int attr)
        {
            return Attributes[staff * StaffAttr.Count + attr];
        }

        public void SetAttr(int staff, int attr, int value)
        {
            Attributes[staff * StaffAttr.Count + attr] = (byte)MathX.Clamp(value, 1, 20);
        }

        public int Age(int staff, GameDate today)
        {
            return GameDate.YearsBetween(new GameDate(BirthDate[staff]), today);
        }

        public bool IsManager(int staff)
        {
            return Role[staff] == (byte)StaffRole.Manager;
        }

        public float WinRate(int staff)
        {
            if (MatchesManaged[staff] <= 0) return 0f;
            return (float)Wins[staff] / MatchesManaged[staff];
        }

        public byte KnowledgeOf(int staff, int nation)
        {
            Dictionary<int, byte> map = NationKnowledge[staff];
            if (map == null) return 0;
            byte value;
            return map.TryGetValue(nation, out value) ? value : (byte)0;
        }

        public void SetKnowledge(int staff, int nation, int value)
        {
            if (NationKnowledge[staff] == null) NationKnowledge[staff] = new Dictionary<int, byte>(4);
            NationKnowledge[staff][nation] = (byte)MathX.Clamp(value, 0, 20);
        }
    }

    /// <summary>
    /// Managerial identities the game infers from how someone actually manages, rather than from a
    /// setting they chose. Stored as flags on <see cref="StaffTable.ManagerStyleFlags"/>.
    /// </summary>
    public static class ManagerIdentity
    {
        public const int Possession = 1 << 0;
        public const int CounterAttacking = 1 << 1;
        public const int DefensiveSpecialist = 1 << 2;
        public const int PressingSpecialist = 1 << 3;
        public const int YouthDeveloper = 1 << 4;
        public const int TransferSpecialist = 1 << 5;
        public const int TacticalInnovator = 1 << 6;
        public const int ManMotivator = 1 << 7;

        public static readonly int[] All =
        {
            Possession, CounterAttacking, DefensiveSpecialist, PressingSpecialist,
            YouthDeveloper, TransferSpecialist, TacticalInnovator, ManMotivator
        };

        public static string Name(int flag)
        {
            switch (flag)
            {
                case Possession: return "Possession Manager";
                case CounterAttacking: return "Counter-Attacking Manager";
                case DefensiveSpecialist: return "Defensive Specialist";
                case PressingSpecialist: return "Pressing Specialist";
                case YouthDeveloper: return "Youth Developer";
                case TransferSpecialist: return "Transfer Specialist";
                case TacticalInnovator: return "Tactical Innovator";
                case ManMotivator: return "Motivator";
                default: return "Undefined";
            }
        }
    }
}
